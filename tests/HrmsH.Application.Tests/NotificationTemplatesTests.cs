using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Messaging;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Messaging;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public class NotificationTemplatesTests
{
    private static FakeCurrentUser Manager() { var u = new FakeCurrentUser { UserId = 50, UserName = "menaxheri@test", HospitalId = 1 }; u.Roles.Add(SystemRoles.Manager); return u; }

    private static async Task<int> SeedAppointmentAsync(TestDb t, string? email, string? phone)
    {
        if (!t.Db.Hospitals.Any()) t.Db.Hospitals.Add(new Hospital { Id = 1, Name = "Klinika Dardania", Phone = "038 000 111" });
        var p = new Patient { HospitalId = 1, FullName = "Besa Berisha", MedicalRecordNumber = Guid.NewGuid().ToString("N")[..8], Email = email, Phone = phone };
        t.Db.Patients.Add(p);
        await t.Db.SaveChangesAsync();
        t.Db.Appointments.Add(new Appointment { PatientId = p.Id, ScheduledStart = t.Clock.UtcNow.Date.AddDays(1).AddHours(9).AddMinutes(30), Status = AppointmentStatus.Confirmed });
        await t.Db.SaveChangesAsync();
        return p.Id;
    }

    [Fact]
    public async Task Templates_list_defaults_reject_unknown_placeholders_and_reset()
    {
        using var t = new TestDb();
        var manager = Manager();
        var list = await new GetNotificationTemplatesQueryHandler(t.Db, manager).Handle(new GetNotificationTemplatesQuery(), default);
        Assert.Equal(12, list.Count);
        // On by default: the reminder e-mail and the "new message in the portal" e-mail; everything else is opt-in.
        bool onByDefault(NotificationTemplateDto x) => x.Channel == MessageChannel.Email && x.Kind is NotificationKind.AppointmentReminder or NotificationKind.PortalMessage;
        Assert.All(list.Where(onByDefault), x => Assert.True(x.IsActive));
        Assert.All(list.Where(x => !onByDefault(x)), x => Assert.False(x.IsActive));
        Assert.All(list, x => Assert.Empty(NotificationCatalog.UnknownPlaceholders(x.Kind, x.Subject, x.Body)));   // built-in texts are valid

        var save = new SaveNotificationTemplateCommandHandler(t.Db, manager);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => save.Handle(
            new SaveNotificationTemplateCommand(NotificationKind.AppointmentReminder, MessageChannel.Sms, null, "Termini {{date}}, fatura {{invoiceNumber}}", true), default));
        Assert.Contains("{{invoiceNumber}}", ex.Message);
        var saved = await save.Handle(new SaveNotificationTemplateCommand(NotificationKind.AppointmentReminder, MessageChannel.Sms, "ignored",
            "{{ hospital }}: termin neser ne {{time}}", true), default);
        Assert.True(saved.IsCustom);
        Assert.Null(saved.Subject);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new GetNotificationTemplatesQueryHandler(t.Db, t.User).Handle(new GetNotificationTemplatesQuery(), default));

        var preview = await new PreviewNotificationTemplateQueryHandler(t.Db, manager).Handle(
            new PreviewNotificationTemplateQuery(NotificationKind.AppointmentReminder, MessageChannel.Sms, null, "{{patient}} {{time}}"), default);
        Assert.Equal("Arta Krasniqi 09:30", preview.Body);
        Assert.Equal(1, preview.SmsParts);

        await new ResetNotificationTemplateCommandHandler(t.Db, manager).Handle(new ResetNotificationTemplateCommand(NotificationKind.AppointmentReminder, MessageChannel.Sms), default);
        Assert.Empty(t.Db.NotificationTemplates);

        var v = new SaveNotificationTemplateCommandValidator();
        Assert.False(v.Validate(new SaveNotificationTemplateCommand(NotificationKind.ResultReady, MessageChannel.Email, "", "Tekst", true)).IsValid);
        Assert.False(v.Validate(new SaveNotificationTemplateCommand(NotificationKind.ResultReady, MessageChannel.Sms, null, new string('a', 481), true)).IsValid);
    }

    [Fact]
    public async Task Reminders_use_the_hospital_texts_and_send_sms_when_switched_on()
    {
        using var t = new TestDb();
        await SeedAppointmentAsync(t, "besa@example.com", "044 123 456");
        await SeedAppointmentAsync(t, null, "+383 49 111 222");
        await SeedAppointmentAsync(t, null, "abc");   // no usable contact
        var save = new SaveNotificationTemplateCommandHandler(t.Db, Manager());
        await save.Handle(new SaveNotificationTemplateCommand(NotificationKind.AppointmentReminder, MessageChannel.Email,
            "Termini te {{hospital}}", "Pershendetje {{patient}}, neser ne {{time}} te {{doctor}}.", true), default);
        await save.Handle(new SaveNotificationTemplateCommand(NotificationKind.AppointmentReminder, MessageChannel.Sms, null,
            "{{hospital}}: termin neser {{time}}. Tel {{hospitalPhone}}", true), default);

        var processor = new AppointmentReminderProcessor(t.Db, t.Clock, []);
        Assert.Equal(3, await processor.QueueTomorrowsRemindersAsync(default));
        Assert.Equal(0, await processor.QueueTomorrowsRemindersAsync(default));   // once per appointment

        var messages = await t.Db.OutboundMessages.OrderBy(m => m.Id).ToListAsync();
        var email = messages.Single(m => m.Channel == MessageChannel.Email);
        Assert.Equal("Termini te Klinika Dardania", email.Subject);
        Assert.Equal("Pershendetje Besa Berisha, neser ne 09:30 te .", email.Body);   // no doctor: the value is left empty
        Assert.Equal(["044123456", "+38349111222"], messages.Where(m => m.Channel == MessageChannel.Sms).Select(m => m.Recipient));
        Assert.Equal("Klinika Dardania: termin neser 09:30. Tel 038 000 111", messages.First(m => m.Channel == MessageChannel.Sms).Body);
    }

    [Fact]
    public async Task Result_and_invoice_notifications_are_queued_only_when_switched_on()
    {
        using var t = new TestDb();
        var patientId = await SeedAppointmentAsync(t, "besa@example.com", null);
        var values = new Dictionary<string, string?> { ["invoiceNumber"] = "INV-000007", ["amount"] = "35.00", ["date"] = "30.11.2026" };

        Assert.Equal(0, await PatientNotifications.QueueAsync(t.Db, NotificationKind.InvoiceIssued, patientId, 7, values, default));

        await new SaveNotificationTemplateCommandHandler(t.Db, Manager()).Handle(new SaveNotificationTemplateCommand(NotificationKind.InvoiceIssued,
            MessageChannel.Email, "Fatura {{invoiceNumber}}", "Vlera {{amount}} €", true), default);
        Assert.Equal(1, await PatientNotifications.QueueAsync(t.Db, NotificationKind.InvoiceIssued, patientId, 7, values, default));
        await t.Db.SaveChangesAsync();
        Assert.Equal(0, await PatientNotifications.QueueAsync(t.Db, NotificationKind.InvoiceIssued, patientId, 7, values, default));
        var m = await t.Db.OutboundMessages.SingleAsync();
        Assert.Equal(("Fatura INV-000007", "Vlera 35.00 €", "InvoiceIssued"), (m.Subject, m.Body, m.Kind));

        Assert.Null(NotificationCatalog.NormalizePhone("12"));
        Assert.Equal("+38344123456", NotificationCatalog.NormalizePhone("00383 44-123-456"));
    }
}
