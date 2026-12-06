using System.Text;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Clinical.Prescriptions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Diagnostics.Laboratory;
using HrmsH.Application.Pharmacy.Sales.Commands;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Staff;
using HrmsH.Infrastructure.Documents;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class LaboratoryWorkflowTests
{
    private static async Task<(int PatientId, StaffMember Tech, DiagnosticTest Glucose, DiagnosticTest Potassium)> SeedAsync(TestDb t)
    {
        var patient = await t.AddPatientAsync();
        var tech = new StaffMember { FullName = "Lab Tech", StaffType = StaffType.Other };
        var glucose = new DiagnosticTest { Code = "GLU", Name = "Glucose", Price = 3m };
        var potassium = new DiagnosticTest { Code = "K", Name = "Potassium", Price = 4m };
        t.Db.AddRange(tech, glucose, potassium);
        await t.Db.SaveChangesAsync();
        return (patient.Id, tech, glucose, potassium);
    }

    private static Task<LaboratoryOrderDto> CreateAsync(TestDb t, int patientId, params int[] testIds) =>
        new CreateLaboratoryOrderCommandHandler(t.Db, t.Facility, t.Clock).Handle(new CreateLaboratoryOrderCommand(
            patientId, null, null, "check", LabPriority.Normal, testIds.Select(id => new LaboratoryOrderItemInput(id, null)).ToList()), default);

    [Fact]
    public async Task Order_completes_only_when_every_test_has_a_result_and_retest_clears_validation()
    {
        using var t = new TestDb();
        var (pid, tech, glu, k) = await SeedAsync(t);
        var order = await CreateAsync(t, pid, glu.Id, k.Id);
        Assert.Equal(7m, order.TotalAmount);

        var sample = await new CollectLaboratorySampleCommandHandler(t.Db, t.Clock)
            .Handle(new CollectLaboratorySampleCommand(order.Id, "Blood", null, tech.Id, "BC-1"), default);
        var enter = new EnterLaboratoryResultCommandHandler(t.Db, t.Clock);
        var validate = new ValidateLaboratoryResultsCommandHandler(t.Db, t.Clock);
        var gluItem = order.Items.Single(i => i.DiagnosticTestId == glu.Id).Id;
        var kItem = order.Items.Single(i => i.DiagnosticTestId == k.Id).Id;

        var afterOne = await enter.Handle(new EnterLaboratoryResultCommand(order.Id, gluItem, sample.Id, "7.9", "mmol/L", "3.9-5.5", LaboratoryResultFlag.Normal, tech.Id), default);
        Assert.Equal(LaboratoryOrderStatus.InProcess, afterOne.Status);          // previously jumped straight to Completed
        Assert.Equal(LaboratoryResultFlag.High, afterOne.Results.Single().Flag);  // auto-flagged against the range
        await Assert.ThrowsAsync<InvalidOperationException>(() => validate.Handle(new ValidateLaboratoryResultsCommand(order.Id, tech.Id), default));

        var afterTwo = await enter.Handle(new EnterLaboratoryResultCommand(order.Id, kItem, sample.Id, "4.2", "mmol/L", "3.5-5.1", LaboratoryResultFlag.Normal, tech.Id), default);
        Assert.Equal(LaboratoryOrderStatus.Completed, afterTwo.Status);

        await validate.Handle(new ValidateLaboratoryResultsCommand(order.Id, tech.Id), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>   // locked once validated
            enter.Handle(new EnterLaboratoryResultCommand(order.Id, kItem, sample.Id, "9", null, null, LaboratoryResultFlag.Normal, tech.Id), default));

        var change = new ChangeLaboratoryOrderStatusCommandHandler(t.Db, t.Clock);
        await change.Handle(new ChangeLaboratoryOrderStatusCommand(order.Id, LaboratoryOrderTransition.Deliver), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            change.Handle(new ChangeLaboratoryOrderStatusCommand(order.Id, LaboratoryOrderTransition.Cancel), default));
        await change.Handle(new ChangeLaboratoryOrderStatusCommand(order.Id, LaboratoryOrderTransition.Retest), default);

        var stored = await t.Db.LaboratoryOrders.SingleAsync(o => o.Id == order.Id);
        Assert.Equal(LaboratoryOrderStatus.ReTest, stored.Status);
        Assert.Null(stored.ValidatedAt);
        Assert.Null(stored.DeliveredAt);
    }

    [Fact]
    public async Task Samples_need_unique_barcode_active_collector_and_never_move_status_backwards()
    {
        using var t = new TestDb();
        var (pid, tech, glu, _) = await SeedAsync(t);
        var order = await CreateAsync(t, pid, glu.Id);
        var collect = new CollectLaboratorySampleCommandHandler(t.Db, t.Clock);

        await collect.Handle(new CollectLaboratorySampleCommand(order.Id, "Blood", null, tech.Id, "BC-7"), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            collect.Handle(new CollectLaboratorySampleCommand(order.Id, "Blood", null, tech.Id, "BC-7"), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            collect.Handle(new CollectLaboratorySampleCommand(order.Id, "Blood", null, 999, "BC-8"), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            collect.Handle(new CollectLaboratorySampleCommand(order.Id, "Blood", t.Clock.UtcNow.AddHours(2), tech.Id, "BC-9"), default));

        await new StartLaboratoryProcessingCommandHandler(t.Db).Handle(new StartLaboratoryProcessingCommand(order.Id), default);
        await collect.Handle(new CollectLaboratorySampleCommand(order.Id, "Urine", null, tech.Id, "BC-10"), default);
        Assert.Equal(LaboratoryOrderStatus.InProcess, (await t.Db.LaboratoryOrders.SingleAsync()).Status);
    }

    [Fact]
    public async Task Orders_are_refused_for_patients_of_another_hospital_and_for_inactive_tests()
    {
        using var t = new TestDb();
        var (_, _, glu, _) = await SeedAsync(t);
        var foreign = new Patient { HospitalId = 2, FullName = "Other", MedicalRecordNumber = "X-1" };
        t.Db.Patients.Add(foreign);
        await t.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<NotFoundException>(() => CreateAsync(t, foreign.Id, glu.Id));

        var own = await t.AddPatientAsync();
        glu.IsActive = false;
        await t.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateAsync(t, own.Id, glu.Id));
        Assert.False(new CreateLaboratoryOrderCommandValidator().Validate(new CreateLaboratoryOrderCommand(
            own.Id, null, null, null, LabPriority.Normal, [new(1, null), new(1, null)])).IsValid);
    }

    [Theory]
    [InlineData("7.9", "3.9-5.5", LaboratoryResultFlag.Normal, LaboratoryResultFlag.High)]
    [InlineData("3,1", "3,5 – 5,1", LaboratoryResultFlag.Normal, LaboratoryResultFlag.Low)]
    [InlineData("4.4", "3.9-5.5", LaboratoryResultFlag.Normal, LaboratoryResultFlag.Normal)]
    [InlineData("250", "<200", LaboratoryResultFlag.Normal, LaboratoryResultFlag.High)]
    [InlineData("35", ">40", LaboratoryResultFlag.Normal, LaboratoryResultFlag.Low)]
    [InlineData("negative", "negative", LaboratoryResultFlag.Normal, LaboratoryResultFlag.Normal)]
    [InlineData("4.4", "3.9-5.5", LaboratoryResultFlag.Critical, LaboratoryResultFlag.Critical)]
    public void Numeric_results_are_flagged_against_the_reference_range(string value, string range, LaboratoryResultFlag requested, LaboratoryResultFlag expected) =>
        Assert.Equal(expected, LabFlagRules.Resolve(value, range, requested));
}

public sealed class PrescriptionTests
{
    private sealed class DispenseMediator : IMediator
    {
        private readonly TestDb _t;
        public DispenseMediator(TestDb t) => _t = t;

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => request switch
        {
            CreatePharmacySaleCommand c => (Task<TResponse>)(object)new CreatePharmacySaleCommandHandler(_t.Db, _t.Facility, _t.User, _t.Clock).Handle(c, cancellationToken),
            _ => throw new NotSupportedException(request.GetType().Name)
        };

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification => Task.CompletedTask;
    }

    private static async Task<(Visit Visit, StaffMember Doctor)> SeedVisitAsync(TestDb t)
    {
        var patient = await t.AddPatientAsync();
        var doctor = new StaffMember { FullName = "Dr. Own", StaffType = StaffType.Doctor, UserId = 50 };
        t.Db.StaffMembers.Add(doctor);
        await t.Db.SaveChangesAsync();
        var visit = new Visit { PatientId = patient.Id, DoctorId = doctor.Id, Diagnosis = "Acute bronchitis" };
        t.Db.Visits.Add(visit);
        await t.Db.SaveChangesAsync();
        return (visit, doctor);
    }

    [Fact]
    public async Task Doctor_writes_own_prescriptions_only_and_unknown_medicines_are_rejected()
    {
        using var t = new TestDb();
        var (visit, _) = await SeedVisitAsync(t);
        var drug = await t.AddProductAsync(4m);
        var upsert = new UpsertPrescriptionCommandHandler(t.Db, t.User);

        var other = new StaffMember { FullName = "Dr. Other", StaffType = StaffType.Doctor, UserId = 77 };
        t.Db.StaffMembers.Add(other);
        await t.Db.SaveChangesAsync();
        t.User.UserId = 77;
        t.User.Roles.Add("Doctor");
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            upsert.Handle(new UpsertPrescriptionCommand(visit.Id, null, [new(drug.Id, "500mg", "3x", "5 days", 15, null)]), default));

        t.User.UserId = 50;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            upsert.Handle(new UpsertPrescriptionCommand(visit.Id, null, [new(9999, null, null, null, 1, null)]), default));

        var rx = await upsert.Handle(new UpsertPrescriptionCommand(visit.Id, " after meals ", [new(drug.Id, "500mg", "3x daily", "5 days", 15, null)]), default);
        Assert.Equal("after meals", rx.Notes);
        Assert.Equal(15, rx.Items.Single().Quantity);
        Assert.False(new UpsertPrescriptionCommandValidator().Validate(new UpsertPrescriptionCommand(visit.Id, null, [new(drug.Id, null, null, null, 0, null)])).IsValid);
    }

    [Fact]
    public async Task Dispensing_is_fefo_billed_capped_at_prescribed_quantity_and_locks_the_prescription()
    {
        using var t = new TestDb();
        var (visit, _) = await SeedVisitAsync(t);
        var drug = await t.AddProductAsync(4m);
        var late = await t.AddBatchAsync(drug.Id, 20, t.Clock.UtcNow.AddYears(2), 1m);
        var early = await t.AddBatchAsync(drug.Id, 10, t.Clock.UtcNow.AddMonths(3), 2m);
        var rx = await new UpsertPrescriptionCommandHandler(t.Db, t.User)
            .Handle(new UpsertPrescriptionCommand(visit.Id, null, [new(drug.Id, "500mg", "3x", "5 days", 15, null)]), default);
        var line = rx.Items.Single();
        var dispense = new DispensePrescriptionCommandHandler(t.Db, new DispenseMediator(t), t.Facility, t.User, t.Clock);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            dispense.Handle(new DispensePrescriptionCommand(rx.Id, [new(line.Id, 16)]), default));

        var invoiceId = await dispense.Handle(new DispensePrescriptionCommand(rx.Id, [new(line.Id, 12)]), default);
        var invoice = await t.Db.Invoices.Include(i => i.Items).SingleAsync(i => i.Id == invoiceId);
        Assert.Equal(48m, invoice.TotalAmount);                                  // 12 × 4 €
        Assert.Equal(0, (await t.Db.StockBatches.SingleAsync(b => b.Id == early.Id)).QuantityOnHand);   // expires first → used first
        Assert.Equal(18, (await t.Db.StockBatches.SingleAsync(b => b.Id == late.Id)).QuantityOnHand);

        var stored = await t.Db.Prescriptions.Include(p => p.Items).SingleAsync();
        Assert.Equal(PrescriptionStatus.Dispensed, stored.Status);
        Assert.True(stored.Items.Single().IsBilled);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpsertPrescriptionCommandHandler(t.Db, t.User).Handle(new UpsertPrescriptionCommand(visit.Id, null, [new(drug.Id, null, null, null, 1, null)]), default));
    }

    [Fact]
    public async Task Not_enough_stock_leaves_stock_and_billing_untouched()
    {
        using var t = new TestDb();
        var (visit, _) = await SeedVisitAsync(t);
        var a = await t.AddProductAsync(2m);
        var b = await t.AddProductAsync(3m);
        await t.AddBatchAsync(a.Id, 50, t.Clock.UtcNow.AddYears(1));
        await t.AddBatchAsync(b.Id, 1, t.Clock.UtcNow.AddYears(1));
        var rx = await new UpsertPrescriptionCommandHandler(t.Db, t.User).Handle(new UpsertPrescriptionCommand(visit.Id, null,
            [new(a.Id, null, null, null, 10, null), new(b.Id, null, null, null, 5, null)]), default);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new DispensePrescriptionCommandHandler(t.Db, new DispenseMediator(t), t.Facility, t.User, t.Clock).Handle(new DispensePrescriptionCommand(rx.Id, []), default));

        Assert.Empty(await t.Db.Invoices.ToListAsync());
        Assert.Equal(50, (await t.Db.StockBatches.SingleAsync(x => x.ProductId == a.Id)).QuantityOnHand);
        Assert.Equal(PrescriptionStatus.Draft, (await t.Db.Prescriptions.SingleAsync()).Status);
    }

    [Fact]
    public void Prescription_pdf_renders()
    {
        var pdf = new QuestPdfPrescriptionRenderer().RenderPrescription(new PrescriptionPrintModel(
            new DocumentHeader("Spitali", "Prishtinë", "Ambulanta"),
            new DocumentPatient("Arta Krasniqi", "MRN-1", "+383 44 000 000", new DateTime(1990, 5, 1)),
            12, DateTime.Now, "Dr. Own", "Acute bronchitis", "Drink plenty of fluids", PrescriptionStatus.Draft,
            [new PrescriptionPrintLine("Amoxicillin 500mg", "1 caps", "3x daily", "7 days", 21, "After meals")],
            DateTime.Now, "doctor"));
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
