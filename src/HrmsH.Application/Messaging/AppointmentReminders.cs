using System.Globalization;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Messaging;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Messaging;

/// <summary>Delivers a message over one channel. Implementations live in Infrastructure.</summary>
public interface IMessageSender
{
    MessageChannel Channel { get; }
    /// <summary>False when the channel is not configured; messages are then marked Skipped.</summary>
    bool IsConfigured { get; }
    Task SendAsync(OutboundMessage message, CancellationToken ct);
}

public sealed record ReminderRunResult(int Queued, int Sent, int Failed, int Skipped);

/// <summary>
/// Queues reminders for tomorrow's appointments and delivers pending outbox messages.
/// Called periodically by a background service; safe to run repeatedly (idempotent per appointment).
/// </summary>
public sealed class AppointmentReminderProcessor
{
    public const string Kind = "AppointmentReminder";
    private const int MaxAttempts = 3;

    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    private readonly IEnumerable<IMessageSender> _senders;

    public AppointmentReminderProcessor(IHrmsDbContext db, IDateTime clock, IEnumerable<IMessageSender> senders)
    {
        _db = db;
        _clock = clock;
        _senders = senders;
    }

    public async Task<ReminderRunResult> RunAsync(CancellationToken ct)
    {
        var queued = await QueueTomorrowsRemindersAsync(ct);
        var (sent, failed, skipped) = await DeliverPendingAsync(ct);
        return new ReminderRunResult(queued, sent, failed, skipped);
    }

    public async Task<int> QueueTomorrowsRemindersAsync(CancellationToken ct)
    {
        // Appointment times are clinic-local wall-clock times.
        var localToday = TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _clock.LocalTimeZone).Date;
        var from = localToday.AddDays(1);
        var to = from.AddDays(1);

        var candidates = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.ScheduledStart >= from && a.ScheduledStart < to)
            .Where(a => a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed)
            .Where(a => !_db.OutboundMessages.Any(m => m.Kind == Kind && m.RelatedId == a.Id))
            .Select(a => new
            {
                a.Id,
                a.PatientId,
                a.ScheduledStart,
                Doctor = _db.StaffMembers.Where(s => s.Id == a.DoctorId).Select(s => s.FullName).FirstOrDefault(),
                Facility = _db.Facilities.Where(f => f.Id == a.FacilityId).Select(f => new { f.Name, f.Address }).FirstOrDefault(),
            })
            .ToListAsync(ct);

        // Texts come from the hospital's notification templates (built-in ones when it has none);
        // e-mail and/or SMS depending on which are switched on and what contact the patient has.
        var sq = CultureInfo.GetCultureInfo("sq-AL");
        var count = 0;
        foreach (var a in candidates)
        {
            var values = new Dictionary<string, string?>
            {
                ["date"] = a.ScheduledStart.ToString("dddd, d MMMM yyyy", sq),
                ["time"] = a.ScheduledStart.ToString("HH:mm", CultureInfo.InvariantCulture),
                ["doctor"] = a.Doctor,
                ["facility"] = a.Facility?.Name,
                ["address"] = a.Facility?.Address,
            };
            count += await PatientNotifications.QueueAsync(_db, NotificationKind.AppointmentReminder, a.PatientId, a.Id, values, ct);
        }

        if (count > 0)
            await _db.SaveChangesAsync(ct);
        return count;
    }

    public async Task<(int Sent, int Failed, int Skipped)> DeliverPendingAsync(CancellationToken ct)
    {
        var pending = await _db.OutboundMessages
            .Where(m => m.Status == OutboundMessageStatus.Pending && m.Attempts < MaxAttempts)
            .OrderBy(m => m.Id)
            .Take(50)
            .ToListAsync(ct);

        int sent = 0, failed = 0, skipped = 0;
        foreach (var message in pending)
        {
            var sender = _senders.FirstOrDefault(s => s.Channel == message.Channel);
            if (sender is null || !sender.IsConfigured)
            {
                message.Status = OutboundMessageStatus.Skipped;
                message.LastError = $"{message.Channel} channel is not configured.";
                skipped++;
                continue;
            }

            message.Attempts++;
            try
            {
                await sender.SendAsync(message, ct);
                message.Status = OutboundMessageStatus.Sent;
                message.SentAt = _clock.UtcNow;
                message.LastError = null;
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                if (message.Attempts >= MaxAttempts)
                    message.Status = OutboundMessageStatus.Failed;
                failed++;
            }
        }

        if (pending.Count > 0)
            await _db.SaveChangesAsync(ct);
        return (sent, failed, skipped);
    }
}
