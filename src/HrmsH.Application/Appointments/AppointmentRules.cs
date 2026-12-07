using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Staff;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Appointments;

/// <summary>The booking rules, shared by creating, editing and moving an appointment.</summary>
public static class AppointmentRules
{
    /// <summary>An appointment may still be entered this long after it started (someone standing at the desk).</summary>
    public const int PastToleranceMinutes = 15;

    /// <summary>Appointment times are clinic wall-clock times.</summary>
    public static DateTime LocalNow(IDateTime clock) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc), clock.LocalTimeZone);

    public static void EnsureNotPast(DateTime start, IDateTime clock)
    {
        if (start < LocalNow(clock).AddMinutes(-PastToleranceMinutes))
            throw new InvalidOperationException(Tr.T("An appointment cannot be booked in the past."));
    }

    /// <summary>Approved leave days of the doctors that overlap the range.</summary>
    public static async Task<List<StaffLeave>> LeavesAsync(IHrmsDbContext db, List<int> doctorIds, DateTime from, DateTime to, CancellationToken ct)
    {
        var first = DateOnly.FromDateTime(from);
        var last = DateOnly.FromDateTime(to);
        return await db.StaffLeaves.AsNoTracking()
            .Where(l => doctorIds.Contains(l.StaffMemberId) && l.Status == StaffLeaveStatus.Approved && l.FromDate <= last && l.ToDate >= first)
            .ToListAsync(ct);
    }

    public static bool OnLeave(IEnumerable<StaffLeave> leaves, int doctorId, DateTime day)
    {
        var d = DateOnly.FromDateTime(day);
        return leaves.Any(l => l.StaffMemberId == doctorId && l.FromDate <= d && l.ToDate >= d);
    }

    /// <summary>Throws when the time cannot be booked; returns the end of the appointment.</summary>
    public static async Task<DateTime?> CheckAsync(IHrmsDbContext db, int? ignoreId, int patientId, int? doctorId, int? facilityId,
        int? serviceItemId, DateTime start, DateTime? requestedEnd, CancellationToken ct)
    {
        int? serviceMinutes = null;
        if (serviceItemId is int sid)
        {
            var service = await db.ServiceItems.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid, ct)
                ?? throw new NotFoundException(Tr.T("Service item not found."));
            serviceMinutes = service.DurationMinutes;
        }

        var ignore = ignoreId ?? 0;
        var end = requestedEnd ?? (serviceMinutes is int m ? start.AddMinutes(m) : (DateTime?)null);

        if (doctorId is int doctor)
        {
            if (!await db.StaffMembers.AnyAsync(x => x.Id == doctor, ct))
                throw new NotFoundException(Tr.T("Doctor not found."));
            if (facilityId is int f && !await db.StaffFacilityAssignments.AsNoTracking().AnyAsync(x => x.StaffMemberId == doctor && x.FacilityId == f, ct))
                throw new InvalidOperationException(Tr.T("Doctor is not assigned to the selected facility."));

            var own = await db.DoctorVisitSettings.AsNoTracking().Where(x => x.StaffMemberId == doctor)
                .Select(x => x.MinVisitDurationMinutes).FirstOrDefaultAsync(ct);
            if (own <= 0) own = 30;
            // A service with its own length (a ten-minute check-up) overrides the doctor's usual minimum.
            var minimum = serviceMinutes ?? own;

            var until = end ?? start.AddMinutes(own);
            if (until <= start)
                throw new InvalidOperationException(Tr.T("Scheduled end must be later than scheduled start."));
            if ((until - start).TotalMinutes < minimum)
                throw new InvalidOperationException(Tr.F("Scheduled end must be at least {0} minutes after start.", minimum));

            if (OnLeave(await LeavesAsync(db, [doctor], start, start, ct), doctor, start))
                throw new InvalidOperationException(Tr.T("The doctor is on leave on the selected day."));

            var week = await db.DoctorWeeklyScheduleDays.AsNoTracking().Where(x => x.StaffMemberId == doctor)
                .Select(x => new { x.DayOfWeek, x.StartTime, x.EndTime }).ToListAsync(ct);
            if (week.Count > 0)
            {
                var day = week.FirstOrDefault(x => x.DayOfWeek == (int)start.DayOfWeek)
                    ?? throw new InvalidOperationException(Tr.T("Doctor is not available on the selected day."));
                if (start < start.Date.Add(day.StartTime) || until > start.Date.Add(day.EndTime))
                    throw new InvalidOperationException(Tr.T("Appointment must be within doctor's working hours."));
            }

            if (await db.Appointments.AsNoTracking().AnyAsync(a =>
                    a.Id != ignore && a.DoctorId == doctor &&
                    a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.NoShow &&
                    a.ScheduledStart < until && (a.ScheduledEnd ?? a.ScheduledStart.AddMinutes(own)) > start, ct))
                throw new InvalidOperationException(Tr.T("Doctor already has an appointment in this time range."));

            end = until;
        }

        // A patient cannot be booked twice at overlapping times (with any doctor).
        var patientEnd = end ?? start.AddMinutes(30);
        if (await db.Appointments.AsNoTracking().AnyAsync(a =>
                a.Id != ignore && a.PatientId == patientId &&
                (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed) &&
                a.ScheduledStart < patientEnd && (a.ScheduledEnd ?? a.ScheduledStart.AddMinutes(30)) > start, ct))
            throw new InvalidOperationException(Tr.T("The patient already has an appointment at this time."));

        return end;
    }
}
