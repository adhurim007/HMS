using System.Text;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Patients.Commands;
using HrmsH.Application.Queue;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Queue;
using HrmsH.Infrastructure.Documents;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class QueueTests
{
    [Fact]
    public async Task Tickets_are_numbered_per_department_prefix_and_urgent_is_called_first()
    {
        using var t = new TestDb();
        var dept = new Department { Name = "Pediatrics", Code = "PED", FacilityId = 1 };
        t.Db.Departments.Add(dept);
        await t.Db.SaveChangesAsync();
        var p1 = await t.AddPatientAsync("One");
        var p2 = await t.AddPatientAsync("Two");
        var p3 = await t.AddPatientAsync("Three");

        var checkIn = new CheckInPatientCommandHandler(t.Db, t.Facility, t.Clock);
        var a1 = await checkIn.Handle(new CheckInPatientCommand(p1.Id, null, null, null, QueuePriority.Normal, null), default);
        var ped1 = await checkIn.Handle(new CheckInPatientCommand(p2.Id, dept.Id, null, null, QueuePriority.Normal, null), default);
        t.Clock.UtcNow = t.Clock.UtcNow.AddMinutes(5);
        var a2 = await checkIn.Handle(new CheckInPatientCommand(p3.Id, null, null, null, QueuePriority.Urgent, null), default);

        Assert.Equal("A-001", a1.Code);
        Assert.Equal("PED-001", ped1.Code);
        Assert.Equal("A-002", a2.Code);

        // Same patient cannot be queued twice while waiting.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            checkIn.Handle(new CheckInPatientCommand(p1.Id, null, null, null, QueuePriority.Normal, null), default));

        var callNext = new CallNextPatientCommandHandler(t.Db, t.Facility, t.User, t.Clock);
        var first = await callNext.Handle(new CallNextPatientCommand(null, null, "3"), default);
        Assert.Equal("A-002", first!.Code);           // urgent jumps the queue
        Assert.Equal(QueueTicketStatus.Called, first.Status);
        Assert.Equal("3", first.Room);

        var second = await callNext.Handle(new CallNextPatientCommand(null, null, "3"), default);
        Assert.Equal("A-001", second!.Code);           // then first come, first served
    }

    [Fact]
    public async Task Status_transitions_are_enforced_and_display_shows_codes_only()
    {
        using var t = new TestDb();
        var p = await t.AddPatientAsync("Secret Name");
        var ticket = await new CheckInPatientCommandHandler(t.Db, t.Facility, t.Clock)
            .Handle(new CheckInPatientCommand(p.Id, null, null, null, QueuePriority.Normal, null), default);

        var change = new ChangeQueueTicketCommandHandler(t.Db, t.User, t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            change.Handle(new ChangeQueueTicketCommand(ticket.Id, QueueTicketAction.Complete, null), default));

        await change.Handle(new ChangeQueueTicketCommand(ticket.Id, QueueTicketAction.Recall, "5"), default);

        var display = await new GetQueueDisplayQueryHandler(t.Db, t.Facility, t.Clock)
            .Handle(new GetQueueDisplayQuery(null), default);
        var call = Assert.Single(display.Calls);
        Assert.Equal("A-001", call.Code);
        Assert.Equal("5", call.Room);
        Assert.DoesNotContain("Secret", System.Text.Json.JsonSerializer.Serialize(display));

        await change.Handle(new ChangeQueueTicketCommand(ticket.Id, QueueTicketAction.StartService, null), default);
        var done = await change.Handle(new ChangeQueueTicketCommand(ticket.Id, QueueTicketAction.Complete, null), default);
        Assert.Equal(QueueTicketStatus.Completed, done.Status);
    }

    [Fact]
    public void Prefix_uses_department_code_letters_or_first_letter_of_name()
    {
        Assert.Equal("PED", CheckInPatientCommandHandler.BuildPrefix("ped-01", "Pediatrics"));
        Assert.Equal("C", CheckInPatientCommandHandler.BuildPrefix(null, "cardiology"));
        Assert.Equal("A", CheckInPatientCommandHandler.BuildPrefix("123", "42"));
    }
}

public sealed class PdfRendererTests
{
    [Fact]
    public void Renders_invoice_and_receipt_as_pdf()
    {
        var renderer = new QuestPdfBillingDocumentRenderer();
        var header = new DocumentHeader("Spitali Test", "Rr. Nëna Terezë 1, Prishtinë", "Klinika Qendrore");
        var patient = new DocumentPatient("Arta Krasniqi", "MRN-001", "+383 44 123 456", new DateTime(1990, 5, 1));

        var invoice = renderer.RenderInvoice(new InvoicePrintModel(
            header, patient, "INV-000123", DateTime.Now, "PartiallyPaid",
            [new InvoicePrintLine("Konsultë", 1, 25m, 25m), new InvoicePrintLine("Analiza e gjakut", 2, 7.5m, 15m)],
            [new InvoicePrintPayment(DateTime.Now, "Cash", null, 20m)],
            40m, 20m, DateTime.Now, "cashier"));

        var receipt = renderer.RenderPaymentReceipt(new PaymentReceiptModel(
            header, patient, 77, "INV-000123", DateTime.Now, "Card", "TX-1", 20m, 40m, 20m, DateTime.Now, "cashier"));

        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(invoice, 0, 4));
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(receipt, 0, 4));
        Assert.True(invoice.Length > 1000);
    }
}

public sealed class PatientValidationTests
{
    private static CreatePatientCommand Cmd(string mrn = "MRN-1", string name = "Arta Krasniqi", DateTime? dob = null,
        string? phone = null, string? blood = null) =>
        new(mrn, name, dob, Gender.Female, phone, null, null, blood, null, null, null, null, null, null, null, null);

    [Theory]
    [InlineData("+383 44 123-456", true)]
    [InlineData("044123456", true)]
    [InlineData("call me", false)]
    public void Phone_format(string phone, bool valid)
    {
        var result = new CreatePatientCommandValidator().Validate(Cmd(phone: phone));
        Assert.Equal(valid, result.IsValid);
    }

    [Fact]
    public void Rejects_future_birth_date_bad_mrn_and_unknown_blood_group()
    {
        var v = new CreatePatientCommandValidator();
        Assert.False(v.Validate(Cmd(dob: DateTime.UtcNow.AddDays(10))).IsValid);
        Assert.False(v.Validate(Cmd(mrn: "MRN 1 <x>")).IsValid);
        Assert.False(v.Validate(Cmd(blood: "Z+")).IsValid);
        Assert.True(v.Validate(Cmd(blood: "0 rh+")).IsValid);   // legacy spelling, normalised to O+
        Assert.Equal("O+", PatientValidationRules.NormalizeBloodGroup("0 rh+"));
    }
}
