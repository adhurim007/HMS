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
