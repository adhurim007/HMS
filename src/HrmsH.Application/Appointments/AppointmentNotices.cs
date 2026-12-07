using System.Globalization;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Messaging;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Messaging;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Appointments;

/// <summary>Messages to the patient about an appointment. They go out only when the hospital switched the text on.</summary>
public static class AppointmentNotices
{
    private static readonly List<string> Kinds =
        [nameof(NotificationKind.AppointmentReminder), nameof(NotificationKind.AppointmentBooked), nameof(NotificationKind.AppointmentCancelled)];

    public static Dictionary<string, string?> Values(DateTime start, string? doctor, string? facility, string? address) => new()
    {
        ["date"] = start.ToString("dddd, d MMMM yyyy", CultureInfo.GetCultureInfo("sq-AL")),
        ["time"] = start.ToString("HH:mm", CultureInfo.InvariantCulture),
        ["doctor"] = doctor, ["facility"] = facility, ["address"] = address
    };

    public static Task BookedAsync(IHrmsDbContext db, Appointment a, CancellationToken ct) => SendAsync(db, NotificationKind.AppointmentBooked, a, ct);

    /// <summary>The time or doctor changed: old messages no longer count, so a new confirmation and reminder can go out.</summary>
    public static async Task MovedAsync(IHrmsDbContext db, Appointment a, CancellationToken ct)
    {
        await SupersedeAsync(db, a.Id, ct);
        await SendAsync(db, NotificationKind.AppointmentBooked, a, ct);
    }

    public static async Task CancelledAsync(IHrmsDbContext db, Appointment a, CancellationToken ct)
    {
        await SupersedeAsync(db, a.Id, ct);
        await SendAsync(db, NotificationKind.AppointmentCancelled, a, ct);
    }

    private static async Task SupersedeAsync(IHrmsDbContext db, int appointmentId, CancellationToken ct)
    {
        var old = await db.OutboundMessages.Where(m => m.RelatedId == appointmentId && Kinds.Contains(m.Kind)).ToListAsync(ct);
        foreach (var m in old)
        {
            if (m.Status == OutboundMessageStatus.Pending)
            {
                m.Status = OutboundMessageStatus.Skipped;
                m.LastError = "The appointment was changed.";
            }
            m.RelatedId = null;
        }
        if (old.Count > 0) await db.SaveChangesAsync(ct);
    }

    private static async Task SendAsync(IHrmsDbContext db, NotificationKind kind, Appointment a, CancellationToken ct)
    {
        var doctor = await db.StaffMembers.AsNoTracking().Where(s => s.Id == a.DoctorId).Select(s => s.FullName).FirstOrDefaultAsync(ct);
        var facility = await db.Facilities.AsNoTracking().Where(f => f.Id == a.FacilityId).Select(f => new { f.Name, f.Address }).FirstOrDefaultAsync(ct);
        if (await PatientNotifications.QueueAsync(db, kind, a.PatientId, a.Id, Values(a.ScheduledStart, doctor, facility?.Name, facility?.Address), ct) > 0)
            await db.SaveChangesAsync(ct);
    }
}
