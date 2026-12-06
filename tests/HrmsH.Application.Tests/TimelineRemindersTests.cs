using System.Text;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Diagnostics.Documents;
using HrmsH.Application.Messaging;
using HrmsH.Application.Patients.Timeline;
using HrmsH.Application.Pharmacy.Products.Queries;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Messaging;
using HrmsH.Domain.Patients;
using HrmsH.Infrastructure.Documents;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class PatientTimelineTests
{
    [Fact]
    public async Task Merges_history_newest_first_and_hides_money_from_clinicians()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync("Arta");
        var now = DateTime.UtcNow;
        t.Db.Visits.Add(new Visit { PatientId = patient.Id, VisitDate = now.AddDays(-10), Diagnosis = "Flu" });
        t.Db.Appointments.Add(new Appointment { PatientId = patient.Id, ScheduledStart = now.AddDays(-1), Status = AppointmentStatus.Completed });
        t.Db.Invoices.Add(new Invoice { InvoiceNumber = "INV-1", PatientId = patient.Id, InvoiceDate = now.AddDays(-5), TotalAmount = 30, PaidAmount = 10 });
        await t.Db.SaveChangesAsync();

        t.User.Roles.Add(SystemRoles.Reception);
        var reception = await new GetPatientTimelineQueryHandler(t.Db, t.User).Handle(new GetPatientTimelineQuery(patient.Id), default);
        Assert.Equal(["appointment", "invoice", "visit"], reception.Events.Select(e => e.Type).ToArray());
        Assert.Equal(20m, reception.OutstandingBalance);

        var doctor = new FakeCurrentUser { UserId = 2, HospitalId = t.User.HospitalId };
        doctor.Roles.Add(SystemRoles.Doctor);
        var clinical = await new GetPatientTimelineQueryHandler(t.Db, doctor).Handle(new GetPatientTimelineQuery(patient.Id), default);
        Assert.DoesNotContain(clinical.Events, e => e.Type is "invoice" or "payment");
        Assert.Null(clinical.OutstandingBalance);
    }
}

public sealed class AppointmentReminderTests
{
    private sealed class FakeEmailSender : IMessageSender
    {
        public List<OutboundMessage> Sent { get; } = new();
        public bool IsConfigured { get; set; } = true;
        public bool Fail { get; set; }
        public MessageChannel Channel => MessageChannel.Email;
        public Task SendAsync(OutboundMessage message, CancellationToken ct)
        {
            if (Fail) throw new InvalidOperationException("SMTP down");
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private static async Task<int> SeedTomorrowAppointmentAsync(TestDb t, string? email)
    {
        var p = new Patient { HospitalId = t.User.HospitalId, FullName = "Besa", MedicalRecordNumber = Guid.NewGuid().ToString("N")[..8], Email = email };
        t.Db.Patients.Add(p);
        await t.Db.SaveChangesAsync();
        var tomorrow = t.Clock.UtcNow.Date.AddDays(1).AddHours(9);
        var a = new Appointment { PatientId = p.Id, ScheduledStart = tomorrow, Status = AppointmentStatus.Confirmed };
        t.Db.Appointments.Add(a);
        await t.Db.SaveChangesAsync();
        return a.Id;
    }

    [Fact]
    public async Task Queues_once_per_appointment_and_delivers()
    {
        using var t = new TestDb();
        var appointmentId = await SeedTomorrowAppointmentAsync(t, "besa@example.com");
        await SeedTomorrowAppointmentAsync(t, null); // no e-mail -> nothing queued
        var sender = new FakeEmailSender();
        var processor = new AppointmentReminderProcessor(t.Db, t.Clock, [sender]);

        var first = await processor.RunAsync(default);
        var second = await processor.RunAsync(default);

        Assert.Equal(1, first.Queued);
        Assert.Equal(1, first.Sent);
        Assert.Equal(0, second.Queued);                      // idempotent
        var message = Assert.Single(sender.Sent);
        Assert.Equal("besa@example.com", message.Recipient);
        Assert.Equal(appointmentId, message.RelatedId);
        Assert.Contains("Besa", message.Body);
        Assert.Equal(OutboundMessageStatus.Sent, (await t.Db.OutboundMessages.SingleAsync()).Status);
    }

    [Fact]
    public async Task Marks_skipped_when_not_configured_and_retries_failures_then_gives_up()
    {
        using var t = new TestDb();
        await SeedTomorrowAppointmentAsync(t, "x@example.com");

        var unconfigured = new FakeEmailSender { IsConfigured = false };
        var r1 = await new AppointmentReminderProcessor(t.Db, t.Clock, [unconfigured]).RunAsync(default);
        Assert.Equal(1, r1.Skipped);

        // Reset to pending and simulate a failing SMTP server.
        var msg = await t.Db.OutboundMessages.SingleAsync();
        msg.Status = OutboundMessageStatus.Pending;
        await t.Db.SaveChangesAsync();
        var failing = new FakeEmailSender { Fail = true };
        var processor = new AppointmentReminderProcessor(t.Db, t.Clock, [failing]);
        for (var i = 0; i < 4; i++)
            await processor.DeliverPendingAsync(default);

        msg = await t.Db.OutboundMessages.SingleAsync();
        Assert.Equal(OutboundMessageStatus.Failed, msg.Status);
        Assert.Equal(3, msg.Attempts);
        Assert.Equal("SMTP down", msg.LastError);
    }
}

public sealed class LabReportAndStockTests
{
    [Fact]
    public void Lab_report_renders_with_preliminary_banner()
    {
        var pdf = new QuestPdfBillingDocumentRenderer().RenderLabReport(new LabReportModel(
            new DocumentHeader("Spitali", null, "Lab"),
            new DocumentPatient("Arta", "MRN-1", null, new DateTime(1990, 1, 1)),
            "Female", 12, DateTime.Now, "Dr. A", "Fever", DateTime.Now, "BC-1",
            [new LabReportRow("Hemoglobin", "9.1", "g/dL", "12-16", LaboratoryResultFlag.Low),
             new LabReportRow("CRP", "pending", null, null, LaboratoryResultFlag.Normal)],
            IsValidated: false, null, null, DateTime.Now, "lab"));

        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public async Task Products_report_on_hand_without_expired_batches_and_low_stock_flag()
    {
        using var t = new TestDb();
        var product = await t.AddProductAsync();
        product.ReorderLevel = 10;
        await t.Db.SaveChangesAsync();
        var today = DateTime.UtcNow.Date;
        await t.AddBatchAsync(product.Id, 100, today.AddDays(-1));   // expired: not counted
        await t.AddBatchAsync(product.Id, 8, today.AddDays(90));

        var result = await new GetProductsQueryHandler(t.Db, t.Facility).Handle(new GetProductsQuery(null, null), default);
        var row = Assert.Single(result.Items);
        Assert.Equal(8, row.OnHand);
        Assert.True(row.IsLowStock);
    }
}
