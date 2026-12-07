using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Appointments.Commands;
using HrmsH.Application.Appointments.Dtos;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Common.Security;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Staff;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Appointments.Calendar;

/// <summary>Working hours of one doctor on one date (local time).</summary>
public sealed record CalendarWorkHoursDto(DateTime Date, DateTime Start, DateTime End);

public sealed record CalendarDoctorDto(int Id, string FullName, int? DepartmentId, int SlotMinutes, IReadOnlyList<CalendarWorkHoursDto> Hours);

public sealed record CalendarAppointmentDto(
    int Id, int DoctorId, int PatientId, string PatientName, string? MedicalRecordNumber, DateTime Start, DateTime End,
    AppointmentStatus Status, string? Reason, bool CanMove);

/// <summary>Everything a day or week grid needs: doctors with their hours, and the booked appointments.</summary>
public sealed record AppointmentCalendarDto(
    DateTime From, DateTime To, int DayStartMinutes, int DayEndMinutes, IReadOnlyList<CalendarDoctorDto> Doctors,
    IReadOnlyList<CalendarAppointmentDto> Appointments);

public static class AppointmentCalendar
{
    public const int MaxDays = 14;
    public const int DefaultSlotMinutes = 30;

    /// <summary>Statuses whose appointments can still be moved.</summary>
    public static bool CanMove(AppointmentStatus s) => s is AppointmentStatus.Pending or AppointmentStatus.Confirmed;

    /// <summary>
    /// The visible part of the day: from the earliest start to the latest end of anyone's hours or appointments,
    /// rounded out to whole hours; 08:00–16:00 when nothing is known.
    /// </summary>
    public static (int Start, int End) VisibleRange(IEnumerable<(TimeSpan Start, TimeSpan End)> spans)
    {
        var list = spans.ToList();
        if (list.Count == 0) return (8 * 60, 16 * 60);
        var start = (int)list.Min(s => s.Start.TotalMinutes);
        var end = (int)list.Max(s => s.End.TotalMinutes);
        start = Math.Max(0, start / 60 * 60);
        end = Math.Min(24 * 60, (end + 59) / 60 * 60);
        if (end <= start) end = Math.Min(24 * 60, start + 60);
        return (start, end);
    }
}

public sealed record GetAppointmentCalendarQuery(DateTime From, DateTime To, IReadOnlyList<int>? DoctorIds, int? FacilityId, int? DepartmentId)
    : IRequest<AppointmentCalendarDto>;

public sealed class GetAppointmentCalendarQueryHandler : IRequestHandler<GetAppointmentCalendarQuery, AppointmentCalendarDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;

    public GetAppointmentCalendarQueryHandler(IHrmsDbContext db, ICurrentClinician clinician) { _db = db; _clinician = clinician; }

    public async Task<AppointmentCalendarDto> Handle(GetAppointmentCalendarQuery r, CancellationToken ct)
    {
        var from = r.From.Date;
        var to = r.To.Date;
        if (to < from || (to - from).TotalDays >= AppointmentCalendar.MaxDays)
            throw new InvalidOperationException(Tr.F("Choose a range of at most {0} days.", AppointmentCalendar.MaxDays));
        var toExclusive = to.AddDays(1);

        var doctors = _db.StaffMembers.AsNoTracking().Where(s => s.StaffType == StaffType.Doctor && s.IsActive);
        if (await _clinician.ScopeAsync(ct) is { } me)
            doctors = doctors.Where(s => s.Id == me.StaffMemberId);
        else
        {
            if (r.DoctorIds is { Count: > 0 } ids) doctors = doctors.Where(s => ids.Contains(s.Id));
            if (r.DepartmentId is int dep) doctors = doctors.Where(s => s.DepartmentId == dep);
            if (r.FacilityId is int fac) doctors = doctors.Where(s => s.FacilityAssignments.Any(a => a.FacilityId == fac));
        }
        var docList = await doctors.OrderBy(s => s.FullName).Select(s => new { s.Id, s.FullName, s.DepartmentId }).Take(30).ToListAsync(ct);
        var docIds = docList.Select(d => d.Id).ToList();

        var slotByDoctor = await _db.DoctorVisitSettings.AsNoTracking().Where(x => docIds.Contains(x.StaffMemberId))
            .ToDictionaryAsync(x => x.StaffMemberId, x => x.MinVisitDurationMinutes, ct);
        var schedule = await _db.DoctorWeeklyScheduleDays.AsNoTracking().Where(x => docIds.Contains(x.StaffMemberId))
            .Select(x => new { x.StaffMemberId, x.DayOfWeek, x.StartTime, x.EndTime }).ToListAsync(ct);

        var lookBack = from.AddDays(-1); // an appointment may start the evening before and run past midnight
        var rows = await (from a in _db.Appointments.AsNoTracking()
                          join p in _db.Patients.AsNoTracking() on a.PatientId equals p.Id
                          where a.DoctorId != null && docIds.Contains(a.DoctorId.Value)
                                && a.Status != AppointmentStatus.Cancelled
                                && a.ScheduledStart < toExclusive && a.ScheduledStart >= lookBack
                          select new { a.Id, DoctorId = a.DoctorId!.Value, a.PatientId, p.FullName, p.MedicalRecordNumber, a.ScheduledStart, a.ScheduledEnd, a.Status, a.Reason })
            .ToListAsync(ct);

        var leaves = await AppointmentRules.LeavesAsync(_db, docIds, from, to, ct);

        int Slot(int doctorId) => slotByDoctor.TryGetValue(doctorId, out var m) && m > 0 ? m : AppointmentCalendar.DefaultSlotMinutes;

        var appointments = rows
            .Select(a => new CalendarAppointmentDto(a.Id, a.DoctorId, a.PatientId, a.FullName, a.MedicalRecordNumber, a.ScheduledStart,
                a.ScheduledEnd ?? a.ScheduledStart.AddMinutes(Slot(a.DoctorId)), a.Status, a.Reason, AppointmentCalendar.CanMove(a.Status)))
            .Where(a => a.End > from)
            .OrderBy(a => a.Start).ToList();

        var calendarDoctors = docList.Select(d =>
        {
            var hours = new List<CalendarWorkHoursDto>();
            for (var day = from; day < toExclusive; day = day.AddDays(1))
            {
                if (AppointmentRules.OnLeave(leaves, d.Id, day)) continue;
                var row = schedule.FirstOrDefault(s => s.StaffMemberId == d.Id && s.DayOfWeek == (int)day.DayOfWeek);
                if (row is not null && row.EndTime > row.StartTime) hours.Add(new CalendarWorkHoursDto(day, day.Add(row.StartTime), day.Add(row.EndTime)));
            }
            return new CalendarDoctorDto(d.Id, d.FullName, d.DepartmentId, Slot(d.Id), hours);
        }).ToList();

        var spans = calendarDoctors.SelectMany(d => d.Hours).Select(h => (h.Start.TimeOfDay, h.End.TimeOfDay))
            .Concat(appointments.Select(a => (a.Start.TimeOfDay, a.End.Date > a.Start.Date ? TimeSpan.FromHours(24) : a.End.TimeOfDay)));
        var (dayStart, dayEnd) = AppointmentCalendar.VisibleRange(spans);

        return new AppointmentCalendarDto(from, to, dayStart, dayEnd, calendarDoctors, appointments);
    }
}

/// <summary>
/// Drag and drop in the calendar: move an appointment to a new start (and optionally another doctor), keeping its length.
/// Every booking rule (working hours, overlaps, facility, a doctor only moves their own) is the one of <see cref="UpdateAppointmentCommand"/>.
/// </summary>
public sealed record RescheduleAppointmentCommand(int Id, DateTime NewStart, int? NewDoctorId) : IRequest<AppointmentDto>;

public sealed class RescheduleAppointmentCommandValidator : AbstractValidator<RescheduleAppointmentCommand>
{
    public RescheduleAppointmentCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.NewStart).NotEmpty();
    }
}

public sealed class RescheduleAppointmentCommandHandler : IRequestHandler<RescheduleAppointmentCommand, AppointmentDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ISender _sender;
    private readonly IDateTime _clock;

    public RescheduleAppointmentCommandHandler(IHrmsDbContext db, ISender sender, IDateTime clock) { _db = db; _sender = sender; _clock = clock; }

    public async Task<AppointmentDto> Handle(RescheduleAppointmentCommand r, CancellationToken ct)
    {
        var a = await _db.Appointments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.Id, ct)
            ?? throw new NotFoundException(Tr.T("Appointment not found."));
        if (!AppointmentCalendar.CanMove(a.Status))
            throw new InvalidOperationException(Tr.T("Only pending or confirmed appointments can be moved."));

        var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc), _clock.LocalTimeZone);
        if (r.NewStart < localNow.AddMinutes(-5))
            throw new InvalidOperationException(Tr.T("An appointment cannot be moved into the past."));

        var doctorId = r.NewDoctorId ?? a.DoctorId;
        var departmentId = a.DepartmentId;
        if (doctorId != a.DoctorId && doctorId is int newDoctor)
            departmentId = await _db.StaffMembers.AsNoTracking().Where(s => s.Id == newDoctor).Select(s => s.DepartmentId).FirstOrDefaultAsync(ct) ?? a.DepartmentId;

        var length = a.ScheduledEnd is { } end && end > a.ScheduledStart ? end - a.ScheduledStart : (TimeSpan?)null;
        // Same doctor: keep the length. Another doctor: their own visit length applies.
        var newEnd = length is { } l && doctorId == a.DoctorId ? r.NewStart.Add(l) : (DateTime?)null;

        return await _sender.Send(new UpdateAppointmentCommand(a.Id, a.FacilityId, doctorId, departmentId, r.NewStart, newEnd, a.Reason, a.ServiceItemId), ct);
    }
}
