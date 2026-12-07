using System.Text;
using HrmsH.Application.Billing.Payments.Commands;
using HrmsH.Application.Billing.Installments.Commands;
using HrmsH.Application.Billing.Documents;
using HrmsH.Infrastructure.Documents;
using HrmsH.Application.Insurance;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Insurance;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class InsuranceTests
{
    /// <summary>Minimal mediator for handlers that return the refreshed invoice view.</summary>
    private sealed class InlineMediator : IMediator
    {
        private readonly TestDb _t;
        public InlineMediator(TestDb t) => _t = t;

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => request switch
        {
            GetInvoiceInsuranceQuery q => (Task<TResponse>)(object)new GetInvoiceInsuranceQueryHandler(_t.Db, _t.Clock).Handle(q, cancellationToken),
            GetClaimsQuery q => (Task<TResponse>)(object)new GetClaimsQueryHandler(_t.Db, _t.Clock, _t.Facility).Handle(q, cancellationToken),
            _ => throw new NotSupportedException(request.GetType().Name)
        };

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification => Task.CompletedTask;
    }

    private sealed record Setup(Patient Patient, Invoice Invoice, PatientInsurance Policy, InsurancePlan Plan);

    /// <summary>Invoice of 100 € consultation + 50 € lab + 20 € medicine; plan 80% / 50% / 0%, co-pay 10 €.</summary>
    private static async Task<Setup> SeedAsync(TestDb t, decimal? annualLimit = null)
    {
        var patient = await t.AddPatientAsync("Insured");
        var insurer = new Insurer { Name = "Sigal", PaymentTermsDays = 30 };
        var plan = new InsurancePlan
        {
            Insurer = insurer, Name = "Standard", ServicesCoveragePercent = 80, LaboratoryCoveragePercent = 50,
            PharmacyCoveragePercent = 0, CopayPerInvoice = 10, AnnualLimit = annualLimit
        };
        var policy = new PatientInsurance { PatientId = patient.Id, InsurancePlan = plan, PolicyNumber = "POL-1", ValidFrom = t.Clock.UtcNow.Date.AddYears(-1) };
        t.Db.PatientInsurances.Add(policy);
        var invoice = new Invoice
        {
            InvoiceNumber = "INV-9", PatientId = patient.Id, InvoiceDate = t.Clock.UtcNow, TotalAmount = 170,
            Items =
            {
                new InvoiceItem { Description = "Consultation", UnitPrice = 100, Quantity = 1, LineTotal = 100 },
                new InvoiceItem { Description = "CRP", UnitPrice = 50, Quantity = 1, LineTotal = 50, LaboratoryOrderItemId = 1 },
                new InvoiceItem { Description = "Paracetamol", UnitPrice = 20, Quantity = 1, LineTotal = 20, ProductId = 1 },
            }
        };
        t.Db.Invoices.Add(invoice);
        await t.Db.SaveChangesAsync();
        return new Setup(patient, invoice, policy, plan);
    }

    [Fact]
    public void Insurer_share_uses_coverage_per_line_kind_copay_and_annual_limit()
    {
        var items = new[]
        {
            new InvoiceItem { LineTotal = 100 },
            new InvoiceItem { LineTotal = 50, LaboratoryOrderItemId = 1 },
            new InvoiceItem { LineTotal = 20, ProductId = 1 },
        };
        var plan = new InsurancePlan { ServicesCoveragePercent = 80, LaboratoryCoveragePercent = 50, PharmacyCoveragePercent = 0, CopayPerInvoice = 10 };

        Assert.Equal(95m, InsuranceMath.InsurerShare(items, plan, 0));          // 80 + 25 + 0 - 10
        plan.AnnualLimit = 500;
        Assert.Equal(30m, InsuranceMath.InsurerShare(items, plan, 470));        // only 30 left this year
        Assert.Equal(0m, InsuranceMath.InsurerShare(items, plan, 600));
    }

    [Fact]
    public async Task Full_claim_cycle_splits_invoice_and_moves_unapproved_amount_to_patient()
    {
        using var t = new TestDb();
        var s = await SeedAsync(t);
        var mediator = new InlineMediator(t);

        var applied = await new ApplyInsuranceCommandHandler(t.Db, mediator).Handle(new ApplyInsuranceCommand(s.Invoice.Id, s.Policy.Id), default);
        Assert.Equal(95m, applied.InsurerAmount);
        Assert.Equal(75m, applied.PatientAmount);
        var claim = applied.Claim!;
        Assert.Equal(ClaimStatus.Draft, claim.Status);
        Assert.StartsWith("CLM-", claim.ClaimNumber);

        await t.OpenShiftAsync();
        // The patient can only pay their share.
        var pay = new AddPaymentCommandHandler(t.Db, t.Facility, t.User, t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => pay.Handle(new AddPaymentCommand(null, s.Invoice.Id, 100m, "Cash", null, null), default));
        await pay.Handle(new AddPaymentCommand(null, s.Invoice.Id, 75m, "Cash", null, null), default);

        await new SubmitClaimsCommandHandler(t.Db, t.Clock).Handle(new SubmitClaimsCommand([claim.Id]), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>                 // coverage frozen after submission
            new ApplyInsuranceCommandHandler(t.Db, mediator).Handle(new ApplyInsuranceCommand(s.Invoice.Id, null), default));

        // Insurer approves 80 of 95: the patient now owes 15 more.
        var decided = await new DecideClaimCommandHandler(t.Db, t.Clock).Handle(new DecideClaimCommand(claim.Id, 80m, "Lab limit"), default);
        Assert.Equal(ClaimStatus.PartiallyApproved, decided.Status);
        var view = await new GetInvoiceInsuranceQueryHandler(t.Db, t.Clock).Handle(new GetInvoiceInsuranceQuery(s.Invoice.Id), default);
        Assert.Equal(90m, view.PatientAmount);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>                 // cannot pay more than approved
            new RecordClaimPaymentCommandHandler(t.Db, t.Clock).Handle(new RecordClaimPaymentCommand(claim.Id, 81m, null, null), default));
        var paid = await new RecordClaimPaymentCommandHandler(t.Db, t.Clock).Handle(new RecordClaimPaymentCommand(claim.Id, 80m, "BANK-7", null), default);
        Assert.Equal(ClaimStatus.Paid, paid.Status);

        await pay.Handle(new AddPaymentCommand(null, s.Invoice.Id, 15m, "Cash", null, null), default);
        var invoice = await t.Db.Invoices.SingleAsync(i => i.Id == s.Invoice.Id);
        Assert.Equal(170m, invoice.PaidAmount);
        Assert.Equal(InvoiceStatus.Paid, invoice.Status);
        Assert.Equal(1, await t.Db.Payments.CountAsync(p => p.InsuranceClaimId == claim.Id && p.Method == "Insurance"));
    }

    [Fact]
    public async Task Rejection_needs_a_reason_and_leaves_everything_to_the_patient()
    {
        using var t = new TestDb();
        var s = await SeedAsync(t);
        var applied = await new ApplyInsuranceCommandHandler(t.Db, new InlineMediator(t)).Handle(new ApplyInsuranceCommand(s.Invoice.Id, s.Policy.Id), default);
        await new SubmitClaimsCommandHandler(t.Db, t.Clock).Handle(new SubmitClaimsCommand([applied.Claim!.Id]), default);

        Assert.False(new DecideClaimCommandValidator().Validate(new DecideClaimCommand(applied.Claim.Id, 0, null)).IsValid);
        var rejected = await new DecideClaimCommandHandler(t.Db, t.Clock).Handle(new DecideClaimCommand(applied.Claim.Id, 0, "Not covered"), default);

        Assert.Equal(ClaimStatus.Rejected, rejected.Status);
        Assert.Equal(0m, (await t.Db.Invoices.SingleAsync()).InsurerAmount);
    }

    [Fact]
    public async Task Policy_must_belong_to_the_patient_and_be_valid_and_annual_limit_counts_other_claims()
    {
        using var t = new TestDb();
        var s = await SeedAsync(t, annualLimit: 100);
        var mediator = new InlineMediator(t);

        // An earlier claim this year already used 70 of the 100 limit.
        var earlier = new Invoice { InvoiceNumber = "INV-1", PatientId = s.Patient.Id, InvoiceDate = t.Clock.UtcNow.AddDays(-10), TotalAmount = 100 };
        t.Db.Invoices.Add(earlier);
        await t.Db.SaveChangesAsync();
        t.Db.InsuranceClaims.Add(new InsuranceClaim { ClaimNumber = "CLM-OLD", InvoiceId = earlier.Id, PatientId = s.Patient.Id,
            PatientInsuranceId = s.Policy.Id, InsurerId = s.Plan.InsurerId, ClaimedAmount = 70, Status = ClaimStatus.Submitted });
        await t.Db.SaveChangesAsync();

        var applied = await new ApplyInsuranceCommandHandler(t.Db, mediator).Handle(new ApplyInsuranceCommand(s.Invoice.Id, s.Policy.Id), default);
        Assert.Equal(30m, applied.InsurerAmount);

        var other = await t.AddPatientAsync("Someone else");
        var foreignPolicy = new PatientInsurance { PatientId = other.Id, InsurancePlanId = s.Plan.Id, PolicyNumber = "X", ValidFrom = t.Clock.UtcNow.AddYears(-1) };
        var expired = new PatientInsurance { PatientId = s.Patient.Id, InsurancePlanId = s.Plan.Id, PolicyNumber = "OLD",
            ValidFrom = t.Clock.UtcNow.AddYears(-3), ValidTo = t.Clock.UtcNow.AddYears(-2) };
        t.Db.PatientInsurances.AddRange(foreignPolicy, expired);
        await t.Db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ApplyInsuranceCommandHandler(t.Db, mediator).Handle(new ApplyInsuranceCommand(s.Invoice.Id, foreignPolicy.Id), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ApplyInsuranceCommandHandler(t.Db, mediator).Handle(new ApplyInsuranceCommand(s.Invoice.Id, expired.Id), default));
    }

    [Fact]
    public async Task Export_lists_claims_as_csv_and_other_hospitals_claims_are_hidden()
    {
        using var t = new TestDb();
        var s = await SeedAsync(t);
        var mediator = new InlineMediator(t);
        await new ApplyInsuranceCommandHandler(t.Db, mediator).Handle(new ApplyInsuranceCommand(s.Invoice.Id, s.Policy.Id), default);

        var (name, content) = await new ExportClaimsQueryHandler(mediator, t.Clock).Handle(new ExportClaimsQuery(null, null), default);
        var csv = Encoding.UTF8.GetString(content);
        Assert.EndsWith(".csv", name);
        Assert.Contains("ClaimNumber;Insurer;PolicyNumber", csv);
        Assert.Contains("\"Sigal\";\"POL-1\";\"Insured\"", csv);
        Assert.Contains(";95.00;", csv);

        using var otherHospital = t.ContextFor(new FakeCurrentUser { UserId = 77, HospitalId = 2 });
        Assert.Equal(0, await otherHospital.InsuranceClaims.CountAsync());
        Assert.Equal(0, await otherHospital.PatientInsurances.CountAsync());
    }

    private async Task<(Setup S, ClaimDto Claim)> ApprovedClaimAsync(TestDb t, decimal approved)
    {
        var s = await SeedAsync(t);
        var applied = await new ApplyInsuranceCommandHandler(t.Db, new InlineMediator(t)).Handle(new ApplyInsuranceCommand(s.Invoice.Id, s.Policy.Id), default);
        await new SubmitClaimsCommandHandler(t.Db, t.Clock).Handle(new SubmitClaimsCommand([applied.Claim!.Id]), default);
        var decided = await new DecideClaimCommandHandler(t.Db, t.Clock).Handle(new DecideClaimCommand(applied.Claim.Id, approved, null), default);
        return (s, decided);
    }

    [Fact]
    public async Task Installment_plans_cover_only_the_patient_share()
    {
        using var t = new TestDb();
        var s = await SeedAsync(t);
        await new ApplyInsuranceCommandHandler(t.Db, new InlineMediator(t)).Handle(new ApplyInsuranceCommand(s.Invoice.Id, s.Policy.Id), default);
        var handler = new CreateInstallmentPlanCommandHandler(t.Db, t.Facility);

        // Patient share is 75 (170 - 95): a plan of 100 is too much, 75 is fine.
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(new CreateInstallmentPlanCommand(null, s.Invoice.Id, null,
            [new CreateInstallmentPlanItemInput(DateTime.UtcNow.AddDays(30), 100)]), default));
        var plan = await handler.Handle(new CreateInstallmentPlanCommand(null, s.Invoice.Id, null,
            [new CreateInstallmentPlanItemInput(DateTime.UtcNow.AddDays(30), 40), new CreateInstallmentPlanItemInput(DateTime.UtcNow.AddDays(60), 35)]), default);
        Assert.Equal(75m, plan.TotalAmount);
    }

    [Fact]
    public async Task Remittance_spreads_one_transfer_over_approved_claims_oldest_first()
    {
        using var t = new TestDb();
        var (s1, c1) = await ApprovedClaimAsync(t, 60m);
        t.Clock.UtcNow = t.Clock.UtcNow.AddMinutes(5);
        var p2 = await t.AddPatientAsync("Second");
        var pol2 = new PatientInsurance { PatientId = p2.Id, InsurancePlanId = s1.Plan.Id, PolicyNumber = "POL-2", ValidFrom = t.Clock.UtcNow.AddYears(-1) };
        var inv2 = new Invoice { InvoiceNumber = "INV-10", PatientId = p2.Id, InvoiceDate = t.Clock.UtcNow, TotalAmount = 100,
            Items = { new InvoiceItem { Description = "Consultation", UnitPrice = 100, Quantity = 1, LineTotal = 100 } } };
        t.Db.AddRange(pol2, inv2);
        await t.Db.SaveChangesAsync();
        var applied2 = await new ApplyInsuranceCommandHandler(t.Db, new InlineMediator(t)).Handle(new ApplyInsuranceCommand(inv2.Id, pol2.Id), default);
        await new SubmitClaimsCommandHandler(t.Db, t.Clock).Handle(new SubmitClaimsCommand([applied2.Claim!.Id]), default);
        await new DecideClaimCommandHandler(t.Db, t.Clock).Handle(new DecideClaimCommand(applied2.Claim.Id, 70m, null), default);

        var result = await new RecordRemittanceCommandHandler(t.Db, t.Clock).Handle(
            new RecordRemittanceCommand(s1.Plan.InsurerId, 100m, "BANK-REM-1", null, null), default);

        Assert.Equal(new RemittanceResult(100m, 0m, 2, 1), result);
        var first = await t.Db.InsuranceClaims.SingleAsync(c => c.Id == c1.Id);
        var second = await t.Db.InsuranceClaims.SingleAsync(c => c.Id == applied2.Claim.Id);
        Assert.Equal(ClaimStatus.Paid, first.Status);              // oldest decision paid in full (60)
        Assert.Equal(40m, second.PaidAmount);                       // the remaining 40 goes to the next claim
        Assert.Equal(2, await t.Db.Payments.CountAsync(p => p.Reference == "BANK-REM-1"));
    }

    [Fact]
    public void Invoice_pdf_prints_the_insurance_split()
    {
        var pdf = new QuestPdfBillingDocumentRenderer().RenderInvoice(new InvoicePrintModel(
            new DocumentHeader("Spitali", null, null), new DocumentPatient("Arta", "MRN-1", null, null),
            "INV-1", DateTime.Now, "PartiallyPaid", [new InvoicePrintLine("Consultation", 1, 100, 100)], [],
            100, 20, DateTime.Now, "cashier",
            new InvoiceInsuranceSplit("Sigal · Standard", "POL-1", "CLM-2026-000001", "Submitted", 75, 0, 25, 20)));
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
