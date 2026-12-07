using HrmsH.Application.Billing.CreditNotes;
using HrmsH.Domain.Billing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class CreditNoteTests
{
    /// <summary>Consultation 30 € + 2 × lab test 10 € = 50 €, of which <paramref name="paid"/> is paid.</summary>
    private static async Task<Invoice> InvoiceAsync(TestDb t, decimal paid)
    {
        var patient = await t.AddPatientAsync();
        var invoice = new Invoice
        {
            InvoiceNumber = "INV-1", PatientId = patient.Id, TotalAmount = 50, PaidAmount = paid,
            Status = paid == 0 ? InvoiceStatus.Unpaid : paid >= 50 ? InvoiceStatus.Paid : InvoiceStatus.PartiallyPaid,
            Items =
            {
                new InvoiceItem { Description = "Konsultë", Quantity = 1, UnitPrice = 30, LineTotal = 30 },
                new InvoiceItem { Description = "Hemogram", Quantity = 2, UnitPrice = 10, LineTotal = 20 },
            }
        };
        if (paid > 0) invoice.Payments.Add(new Payment { Amount = paid, Method = "Cash" });
        t.Db.Invoices.Add(invoice);
        await t.Db.SaveChangesAsync();
        return invoice;
    }

    private static IssueCreditNoteCommandHandler Handler(TestDb t) => new(t.Db, t.User, t.Facility, t.Clock);

    [Fact]
    public async Task Crediting_an_unpaid_line_lowers_what_is_owed_without_a_refund()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t, paid: 0);
        var hemogram = invoice.Items.Single(i => i.Description == "Hemogram");

        var note = await Handler(t).Handle(new IssueCreditNoteCommand(invoice.Id, "Një analizë nuk u krye", false,
            [new CreditLineInput(hemogram.Id, 1, null, null)], null), default);

        Assert.Equal(10, note.Amount);
        Assert.Equal(0, note.RefundAmount);
        Assert.StartsWith("NK-2026-", note.Number);
        var saved = await t.Db.Invoices.SingleAsync();
        Assert.Equal((40m, 10m, InvoiceStatus.Unpaid), (saved.TotalAmount, saved.CreditedAmount, saved.Status));

        var info = await new GetInvoiceCreditInfoQueryHandler(t.Db).Handle(new GetInvoiceCreditInfoQuery(invoice.Id), default);
        Assert.Equal(1, info.Items.Single(i => i.InvoiceItemId == hemogram.Id).RemainingQuantity);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(t).Handle(new IssueCreditNoteCommand(invoice.Id, "Sërish", false,
            [new CreditLineInput(hemogram.Id, 2, null, null)], null), default));   // only 1 left
    }

    [Fact]
    public async Task Crediting_below_what_was_paid_refunds_the_difference_as_a_negative_payment()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t, paid: 50);
        await t.OpenShiftAsync();
        var consult = invoice.Items.Single(i => i.Description == "Konsultë");

        var note = await Handler(t).Handle(new IssueCreditNoteCommand(invoice.Id, "Vizitë e anuluar", false,
            [new CreditLineInput(consult.Id, null, null, null), new CreditLineInput(null, null, "Zbritje", 5)], "Card"), default);

        Assert.Equal(35, note.Amount);
        Assert.Equal(35, note.RefundAmount);
        var refund = await t.Db.Payments.SingleAsync(p => p.Amount < 0);
        Assert.Equal((-35m, "Card", note.Number), (refund.Amount, refund.Method, refund.Reference));
        var saved = await t.Db.Invoices.SingleAsync();
        Assert.Equal((15m, 15m, InvoiceStatus.Paid), (saved.TotalAmount, saved.PaidAmount, saved.Status));
    }

    [Fact]
    public async Task A_full_credit_cancels_the_invoice_and_refunds_the_partial_payment()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t, paid: 20);
        await t.OpenShiftAsync();

        var note = await Handler(t).Handle(new IssueCreditNoteCommand(invoice.Id, "Faturë e gabuar", true, null, null), default);

        Assert.Equal(50, note.Amount);
        Assert.Equal(20, note.RefundAmount);
        Assert.Equal("Cash", note.RefundMethod);
        var saved = await t.Db.Invoices.SingleAsync();
        Assert.Equal((0m, 0m, InvoiceStatus.Cancelled), (saved.TotalAmount, saved.PaidAmount, saved.Status));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(t).Handle(new IssueCreditNoteCommand(invoice.Id, "Sërish", true, null, null), default));
    }

    [Fact]
    public async Task A_cancelled_invoice_releases_its_services_and_tests_and_the_doctors_share()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync();
        var doctor = new HrmsH.Domain.Staff.StaffMember { FullName = "Dr. Test", StaffType = HrmsH.Domain.Staff.StaffType.Doctor };
        var service = new ServiceItem { Code = "CONS", Name = "Consultation", Price = 30m };
        var order = new HrmsH.Domain.Diagnostics.LaboratoryOrder { PatientId = patient.Id, OrderedAt = t.Clock.UtcNow };
        order.Items.Add(new() { Price = 10m, DiagnosticTest = new() { Code = "CBC", Name = "CBC" } });
        t.Db.AddRange(doctor, service, order);
        await t.Db.SaveChangesAsync();
        var visit = new HrmsH.Domain.Patients.Visit { PatientId = patient.Id, DoctorId = doctor.Id, VisitDate = t.Clock.UtcNow };
        visit.VisitServices.Add(new() { ServiceItemId = service.Id, UnitPrice = 30m, Quantity = 1 });
        t.Db.Visits.Add(visit);
        t.Db.DoctorRevenueRules.Add(new() { DoctorId = doctor.Id, MinVisitsPerDay = 1, DoctorSharePercent = 40m, HospitalSharePercent = 60m, IsActive = true });
        await t.Db.SaveChangesAsync();

        var vs = visit.VisitServices.Single();
        var test = order.Items.Single();
        var create = new HrmsH.Application.Billing.Invoices.Commands.CreateInvoiceCommandHandler(t.Db, t.Facility, t.Clock);
        var cmd = new HrmsH.Application.Billing.Invoices.Commands.CreateInvoiceCommand(null, patient.Id, null,
            [new(vs.Id, null, null, null, "", 0m, 1), new(null, test.Id, null, null, "", 0m, 1)]);
        var first = await create.Handle(cmd, default);
        await new HrmsH.Application.Billing.Payments.Commands.AddPaymentCommandHandler(t.Db, t.Facility, t.User, t.Clock)
            .Handle(new(null, first.Id, 40m, "Card", null, null), default);
        Assert.True(order.IsPaid);

        // A partial credit keeps the invoice, so nothing is released.
        await Handler(t).Handle(new IssueCreditNoteCommand(first.Id, "Zbritje", false, [new CreditLineInput(null, null, "Zbritje", 5)], "Card"), default);
        Assert.True(vs.IsBilled);
        Assert.Equal(1, await t.Db.DoctorRevenueShares.CountAsync());

        await Handler(t).Handle(new IssueCreditNoteCommand(first.Id, "Faturë e gabuar", true, null, "Card"), default);
        Assert.False(vs.IsBilled);
        Assert.False(test.IsBilled);
        Assert.False(order.IsPaid);
        Assert.Equal(HrmsH.Domain.Diagnostics.LaboratoryOrderStatus.Ordered, order.Status);
        Assert.Equal(0, await t.Db.DoctorRevenueShares.CountAsync());

        var second = await create.Handle(cmd, default);
        Assert.Equal(40m, second.TotalAmount);
        Assert.Equal(second.Id, (await t.Db.InvoiceItems.SingleAsync(i => i.LaboratoryOrderItemId == test.Id)).InvoiceId);
        Assert.Equal(second.Id, (await t.Db.DoctorRevenueShares.SingleAsync()).InvoiceId);
    }

    [Fact]
    public async Task Insured_invoices_and_oversized_credits_are_refused()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t, paid: 0);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(t).Handle(new IssueCreditNoteCommand(invoice.Id, "Zbritje", false,
            [new CreditLineInput(null, null, "Zbritje", 60)], null), default));

        invoice.InsurerAmount = 25;
        await t.Db.SaveChangesAsync();
        var info = await new GetInvoiceCreditInfoQueryHandler(t.Db).Handle(new GetInvoiceCreditInfoQuery(invoice.Id), default);
        Assert.False(info.CanCredit);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(t).Handle(new IssueCreditNoteCommand(invoice.Id, "Zbritje", true, null, null), default));
    }

    [Fact]
    public async Task The_credit_note_pdf_renders_with_the_hospital_brand()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t, paid: 50);
        await t.OpenShiftAsync();
        var note = await Handler(t).Handle(new IssueCreditNoteCommand(invoice.Id, "Vizitë e anuluar", true, null, null), default);

        var pdf = await new GetCreditNotePdfQueryHandler(t.Db, new HrmsH.Infrastructure.Documents.QuestPdfBillingDocumentRenderer(), t.User, t.Clock)
            .Handle(new GetCreditNotePdfQuery(note.Id), default);

        Assert.Equal($"{note.Number}.pdf", pdf.FileName);
        Assert.True(pdf.Content.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf.Content, 0, 4));
    }
}
