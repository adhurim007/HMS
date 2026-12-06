using System.Globalization;
using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Staff;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Staff.Roster;

// ───────────────────────────── shared ─────────────────────────────

internal static class Roster
{
    public static bool Manages(ICurrentUserService u) =>
        u.IsSuperAdmin || u.IsInRole(SystemRoles.HospitalAdmin) || u.IsInRole(SystemRoles.Manager);

    public static int HospitalOf(ICurrentUserService u) =>
        u.HospitalId ?? throw new InvalidOperationException(Tr.T("Choose a hospital first."));

    /// <summary>Staff assigned to at least one facility of the hospital.</summary>
    public static IQueryable<StaffMember> StaffOf(IHrmsDbContext db, int hospitalId) =>
        db.StaffMembers.Where(s => s.FacilityAssignments.Any(a => db.Facilities.Any(f => f.Id == a.FacilityId && f.HospitalId == hospitalId)));

    public static bool TryTime(string? s, out TimeSpan t)
    {
        t = default;
        return !string.IsNullOrWhiteSpace(s)
               && TimeSpan.TryParseExact(s.Trim(), ["h\\:mm", "hh\\:mm"], CultureInfo.InvariantCulture, out t)
               && t >= TimeSpan.Zero && t < TimeSpan.FromDays(1);
    }

    public static DateTime ToUtc(DateTime local, TimeZoneInfo tz)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(local)) local = local.AddHours(1);   // inside the spring-forward gap
        return TimeZoneInfo.ConvertTimeToUtc(local, tz);
    }

    public static DateTime ToLocal(DateTime utc, TimeZoneInfo tz) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz);

    /// <summary>Local window of a shift: the end is on the next day when it is not after the start; an on-call shift may last a full day.</summary>
    public static (DateTime Start, DateTime End) Window(DateOnly date, TimeSpan start, TimeSpan end)
    {
        var s = date.ToDateTime(TimeOnly.MinValue).Add(start);
        var e = date.ToDateTime(TimeOnly.MinValue).Add(end);
        if (e <= s) e = e.AddDays(1);
        return (s, e);
    }

    public static async Task EnsureFreeAsync(IHrmsDbContext db, int staffId, DateTime startUtc, DateTime endUtc, int? ignoreShiftId,
        TimeZoneInfo tz, CancellationToken ct)
    {
        var clash = await db.StaffShifts.AsNoTracking()
            .Where(x => x.StaffMemberId == staffId && x.Id != ignoreShiftId && x.StartsAt < endUtc && x.EndsAt > startUtc)
            .Select(x => new { x.StartsAt, x.EndsAt }).FirstOrDefaultAsync(ct);
        if (clash is not null)
            throw new InvalidOperationException(Tr.F("The staff member already has a shift {0}–{1}.",
                ToLocal(clash.StartsAt, tz).ToString("dd.MM HH:mm"), ToLocal(clash.EndsAt, tz).ToString("HH:mm")));

        var startDay = DateOnly.FromDateTime(ToLocal(startUtc, tz));
        var endDay = DateOnly.FromDateTime(ToLocal(endUtc.AddMinutes(-1), tz));
        if (await db.StaffLeaves.AnyAsync(l => l.StaffMemberId == staffId && l.Status == StaffLeaveStatus.Approved &&
                                               l.FromDate <= endDay && l.ToDate >= startDay, ct))
            throw new InvalidOperationException(Tr.T("The staff member is on approved leave then."));
    }
}

// ───────────────────────────── roster query ─────────────────────────────

public sealed record RosterShiftDto(int Id, DateOnly Date, string Start, string End, StaffShiftKind Kind, decimal Hours, int? DepartmentId, string? Note);

public sealed record RosterLeaveDto(int Id, DateOnly FromDate, DateOnly ToDate, StaffLeaveKind Kind, StaffLeaveStatus Status);

public sealed record RosterStaffDto(int Id, string FullName, StaffType StaffType, int? DepartmentId, string? DepartmentName, decimal Hours,
    IReadOnlyList<RosterShiftDto> Shifts, IReadOnlyList<RosterLeaveDto> Leaves);

public sealed record RosterDayDto(DateOnly Date, int OnShift, IReadOnlyList<string> OnCall, int OnLeave);

public sealed record RosterDto(DateOnly From, DateOnly To, IReadOnlyList<RosterDayDto> Days, IReadOnlyList<RosterStaffDto> Staff, bool CanEdit);

/// <summary>The roster of <paramref name="Days"/> days from <paramref name="From"/>: every active staff member with shifts and leaves.</summary>
public sealed record GetRosterQuery(DateOnly From, int Days = 7, int? DepartmentId = null, StaffType? StaffType = null) : IRequest<RosterDto>;

public sealed class GetRosterQueryValidator : AbstractValidator<GetRosterQuery>
{
    public GetRosterQueryValidator()
    {
        RuleFor(x => x.Days).InclusiveBetween(1, 42);
        RuleFor(x => x.StaffType).IsInEnum().When(x => x.StaffType.HasValue);
    }
}

public sealed class GetRosterQueryHandler : IRequestHandler<GetRosterQuery, RosterDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public GetRosterQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<RosterDto> Handle(GetRosterQuery r, CancellationToken ct)
    {
        var hospitalId = Roster.HospitalOf(_user);
        var tz = _clock.LocalTimeZone;
        var to = r.From.AddDays(r.Days - 1);
        var startUtc = Roster.ToUtc(r.From.ToDateTime(TimeOnly.MinValue), tz);
        var endUtc = Roster.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), tz);

        var staffQ = Roster.StaffOf(_db, hospitalId).AsNoTracking().Where(s => s.IsActive);
        if (r.DepartmentId is int d) staffQ = staffQ.Where(s => s.DepartmentId == d);
        if (r.StaffType is StaffType t) staffQ = staffQ.Where(s => s.StaffType == t);
        var staff = await staffQ.OrderBy(s => s.StaffType).ThenBy(s => s.FullName)
            .Select(s => new { s.Id, s.FullName, s.StaffType, s.DepartmentId, Department = _db.Departments.Where(x => x.Id == s.DepartmentId).Select(x => x.Name).FirstOrDefault() })
            .Take(500).ToListAsync(ct);
        var ids = staff.Select(s => s.Id).ToList();

        var shifts = await _db.StaffShifts.AsNoTracking()
            .Where(x => ids.Contains(x.StaffMemberId) && x.StartsAt < endUtc && x.EndsAt > startUtc)
            .OrderBy(x => x.StartsAt).ToListAsync(ct);
        var leaves = await _db.StaffLeaves.AsNoTracking()
            .Where(l => ids.Contains(l.StaffMemberId) && (l.Status == StaffLeaveStatus.Approved || l.Status == StaffLeaveStatus.Requested)
                        && l.FromDate <= to && l.ToDate >= r.From)
            .ToListAsync(ct);

        RosterShiftDto Map(StaffShift x)
        {
            var s = Roster.ToLocal(x.StartsAt, tz);
            var e = Roster.ToLocal(x.EndsAt, tz);
            return new RosterShiftDto(x.Id, DateOnly.FromDateTime(s), s.ToString("HH:mm"), e.ToString("HH:mm"), x.Kind,
                Math.Round((decimal)(x.EndsAt - x.StartsAt).TotalHours, 2), x.DepartmentId, x.Note);
        }

        var rows = staff.Select(s =>
        {
            var own = shifts.Where(x => x.StaffMemberId == s.Id).Select(Map).ToList();
            var ownLeaves = leaves.Where(l => l.StaffMemberId == s.Id).OrderBy(l => l.FromDate)
                .Select(l => new RosterLeaveDto(l.Id, l.FromDate, l.ToDate, l.Kind, l.Status)).ToList();
            return new RosterStaffDto(s.Id, s.FullName, s.StaffType, s.DepartmentId, s.Department, own.Sum(x => x.Hours), own, ownLeaves);
        }).ToList();

        var names = staff.ToDictionary(s => s.Id, s => s.FullName);
        var days = Enumerable.Range(0, r.Days).Select(i =>
        {
            var day = r.From.AddDays(i);
            var dayShifts = rows.SelectMany(x => x.Shifts.Where(sh => sh.Date == day).Select(sh => (x.Id, sh))).ToList();
            return new RosterDayDto(day, dayShifts.Select(x => x.Id).Distinct().Count(),
                dayShifts.Where(x => x.sh.Kind == StaffShiftKind.OnCall).Select(x => names[x.Id]).Distinct().ToList(),
                leaves.Count(l => l.Status == StaffLeaveStatus.Approved && l.FromDate <= day && l.ToDate >= day));
        }).ToList();

        return new RosterDto(r.From, to, days, rows, Roster.Manages(_user));
    }
}

// ───────────────────────────── shifts ─────────────────────────────

/// <param name="Start">Local start "HH:mm".</param>
/// <param name="End">Local end "HH:mm"; not after the start means the next day (night shifts, 24-hour on call).</param>
public sealed record SaveStaffShiftCommand(int? Id, int StaffMemberId, DateOnly Date, string Start, string End, StaffShiftKind Kind,
    int? DepartmentId = null, string? Note = null) : IRequest<int>;

public sealed class SaveStaffShiftCommandValidator : AbstractValidator<SaveStaffShiftCommand>
{
    public SaveStaffShiftCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).When(x => x.Id.HasValue);
        RuleFor(x => x.StaffMemberId).GreaterThan(0).WithMessage("Choose the staff member.");
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Start).Must(s => Roster.TryTime(s, out _)).WithMessage("Write the start time as HH:mm.");
        RuleFor(x => x.End).Must(s => Roster.TryTime(s, out _)).WithMessage("Write the end time as HH:mm.");
        RuleFor(x => x).Must(x => !Roster.TryTime(x.Start, out var s) || !Roster.TryTime(x.End, out var e) || s != e || x.Kind == StaffShiftKind.OnCall)
            .WithMessage("The shift must end after it starts; only an on-call shift may last 24 hours.");
        RuleFor(x => x.DepartmentId).GreaterThan(0).When(x => x.DepartmentId.HasValue);
        RuleFor(x => x.Note).MaximumLength(300);
    }
}

public sealed class SaveStaffShiftCommandHandler : IRequestHandler<SaveStaffShiftCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public SaveStaffShiftCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<int> Handle(SaveStaffShiftCommand r, CancellationToken ct)
    {
        if (!Roster.Manages(_user)) throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
        var hospitalId = Roster.HospitalOf(_user);
        var tz = _clock.LocalTimeZone;
        var staff = await Roster.StaffOf(_db, hospitalId).AsNoTracking().Where(s => s.Id == r.StaffMemberId)
            .Select(s => new { s.IsActive, s.DepartmentId }).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(Tr.T("Staff member not found."));
        if (!staff.IsActive) throw new InvalidOperationException(Tr.T("The staff member is inactive."));
        if (r.DepartmentId is int dep && !await _db.Departments.AnyAsync(d => d.Id == dep && d.Facility.HospitalId == hospitalId, ct))
            throw new NotFoundException(Tr.T("Department not found."));

        Roster.TryTime(r.Start, out var start);
        Roster.TryTime(r.End, out var end);
        var (ls, le) = Roster.Window(r.Date, start, end);
        var startUtc = Roster.ToUtc(ls, tz);
        var endUtc = Roster.ToUtc(le, tz);

        StaffShift shift;
        if (r.Id is int id)
            shift = await _db.StaffShifts.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException(Tr.T("Shift not found."));
        else
        {
            shift = new StaffShift { HospitalId = hospitalId };
            _db.StaffShifts.Add(shift);
        }
        await Roster.EnsureFreeAsync(_db, r.StaffMemberId, startUtc, endUtc, r.Id, tz, ct);

        shift.StaffMemberId = r.StaffMemberId;
        shift.Kind = r.Kind;
        shift.StartsAt = startUtc;
        shift.EndsAt = endUtc;
        shift.DepartmentId = r.DepartmentId ?? staff.DepartmentId;
        shift.Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();
        await _db.SaveChangesAsync(ct);
        return shift.Id;
    }
}

public sealed record DeleteStaffShiftCommand(int Id) : IRequest<Unit>;

public sealed class DeleteStaffShiftCommandHandler : IRequestHandler<DeleteStaffShiftCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public DeleteStaffShiftCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<Unit> Handle(DeleteStaffShiftCommand r, CancellationToken ct)
    {
        if (!Roster.Manages(_user)) throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
        var s = await _db.StaffShifts.FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException(Tr.T("Shift not found."));
        s.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public sealed record CopyRosterResultDto(int Copied, int Skipped);

/// <summary>Copies a week's shifts to another week; shifts that would clash or fall on approved leave are skipped.</summary>
public sealed record CopyRosterWeekCommand(DateOnly FromWeekStart, DateOnly ToWeekStart, int? DepartmentId = null) : IRequest<CopyRosterResultDto>;

public sealed class CopyRosterWeekCommandValidator : AbstractValidator<CopyRosterWeekCommand>
{
    public CopyRosterWeekCommandValidator() =>
        RuleFor(x => x).Must(x => Math.Abs(x.ToWeekStart.DayNumber - x.FromWeekStart.DayNumber) >= 7)
            .WithMessage("The target week must not overlap the source week.");
}

public sealed class CopyRosterWeekCommandHandler : IRequestHandler<CopyRosterWeekCommand, CopyRosterResultDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public CopyRosterWeekCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<CopyRosterResultDto> Handle(CopyRosterWeekCommand r, CancellationToken ct)
    {
        if (!Roster.Manages(_user)) throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
        var hospitalId = Roster.HospitalOf(_user);
        var tz = _clock.LocalTimeZone;
        var from = Roster.ToUtc(r.FromWeekStart.ToDateTime(TimeOnly.MinValue), tz);
        var until = Roster.ToUtc(r.FromWeekStart.AddDays(7).ToDateTime(TimeOnly.MinValue), tz);
        var offset = r.ToWeekStart.DayNumber - r.FromWeekStart.DayNumber;

        var q = _db.StaffShifts.AsNoTracking().Where(x => x.HospitalId == hospitalId && x.StartsAt >= from && x.StartsAt < until);
        if (r.DepartmentId is int d) q = q.Where(x => x.DepartmentId == d);
        var source = await q.OrderBy(x => x.StartsAt).ToListAsync(ct);

        int copied = 0, skipped = 0;
        foreach (var s in source)
        {
            // Same local clock times on the target day, so a daylight-saving change does not shift the hours.
            var ls = Roster.ToLocal(s.StartsAt, tz).AddDays(offset);
            var le = Roster.ToLocal(s.EndsAt, tz).AddDays(offset);
            var startUtc = Roster.ToUtc(ls, tz);
            var endUtc = Roster.ToUtc(le, tz);
            try
            {
                await Roster.EnsureFreeAsync(_db, s.StaffMemberId, startUtc, endUtc, null, tz, ct);
                if (_db.StaffShifts.Local.Any(x => x.StaffMemberId == s.StaffMemberId && x.Id == 0 && x.StartsAt < endUtc && x.EndsAt > startUtc))
                    throw new InvalidOperationException();
            }
            catch (InvalidOperationException)
            {
                skipped++;
                continue;
            }
            _db.StaffShifts.Add(new StaffShift
            {
                HospitalId = hospitalId, StaffMemberId = s.StaffMemberId, DepartmentId = s.DepartmentId, Kind = s.Kind,
                StartsAt = startUtc, EndsAt = endUtc, Note = s.Note
            });
            copied++;
        }
        await _db.SaveChangesAsync(ct);
        return new CopyRosterResultDto(copied, skipped);
    }
}

// ───────────────────────────── leaves ─────────────────────────────

public sealed record StaffLeaveDto(int Id, int StaffMemberId, string StaffName, StaffLeaveKind Kind, DateOnly FromDate, DateOnly ToDate, int Days,
    StaffLeaveStatus Status, string? Reason, DateTime RequestedAt, string? RequestedByName, DateTime? DecidedAt, string? DecidedByName, string? DecisionNote);

internal static class Leaves
{
    public static IQueryable<StaffLeaveDto> Project(IQueryable<StaffLeave> q) => q.Select(l => new StaffLeaveDto(
        l.Id, l.StaffMemberId, l.StaffMember.FullName, l.Kind, l.FromDate, l.ToDate, l.ToDate.DayNumber - l.FromDate.DayNumber + 1,
        l.Status, l.Reason, l.RequestedAt, l.RequestedByName, l.DecidedAt, l.DecidedByName, l.DecisionNote));

    public static async Task<int?> MyStaffIdAsync(IHrmsDbContext db, ICurrentUserService u, CancellationToken ct) =>
        u.UserId is int uid ? await db.StaffMembers.AsNoTracking().Where(s => s.UserId == uid).Select(s => (int?)s.Id).FirstOrDefaultAsync(ct) : null;
}

/// <summary>Leaves of the hospital (managers) or one's own (everyone else), newest first.</summary>
public sealed record GetStaffLeavesQuery(StaffLeaveStatus? Status = null, int Take = 200) : IRequest<IReadOnlyList<StaffLeaveDto>>;

public sealed class GetStaffLeavesQueryHandler : IRequestHandler<GetStaffLeavesQuery, IReadOnlyList<StaffLeaveDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetStaffLeavesQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<IReadOnlyList<StaffLeaveDto>> Handle(GetStaffLeavesQuery r, CancellationToken ct)
    {
        var q = _db.StaffLeaves.AsNoTracking();
        if (!Roster.Manages(_user))
        {
            var mine = await Leaves.MyStaffIdAsync(_db, _user, ct);
            q = q.Where(l => l.StaffMemberId == mine);
        }
        if (r.Status is StaffLeaveStatus s) q = q.Where(l => l.Status == s);
        return await Leaves.Project(q.OrderByDescending(l => l.FromDate).ThenByDescending(l => l.Id).Take(Math.Clamp(r.Take, 1, 500))).ToListAsync(ct);
    }
}

/// <param name="StaffMemberId">Null = the signed-in user's own staff record. Only managers request for someone else (approved at once).</param>
public sealed record RequestStaffLeaveCommand(int? StaffMemberId, StaffLeaveKind Kind, DateOnly FromDate, DateOnly ToDate, string? Reason) : IRequest<StaffLeaveDto>;

public sealed class RequestStaffLeaveCommandValidator : AbstractValidator<RequestStaffLeaveCommand>
{
    public RequestStaffLeaveCommandValidator()
    {
        RuleFor(x => x.StaffMemberId).GreaterThan(0).When(x => x.StaffMemberId.HasValue);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.ToDate).GreaterThanOrEqualTo(x => x.FromDate).WithMessage("The end date cannot be before the start date.");
        RuleFor(x => x).Must(x => x.ToDate.DayNumber - x.FromDate.DayNumber < 366).WithMessage("A leave can last at most one year.");
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class RequestStaffLeaveCommandHandler : IRequestHandler<RequestStaffLeaveCommand, StaffLeaveDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public RequestStaffLeaveCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<StaffLeaveDto> Handle(RequestStaffLeaveCommand r, CancellationToken ct)
    {
        var hospitalId = Roster.HospitalOf(_user);
        var manager = Roster.Manages(_user);
        var mine = await Leaves.MyStaffIdAsync(_db, _user, ct);
        var staffId = r.StaffMemberId ?? mine ?? throw new InvalidOperationException(Tr.T("Your account is not linked to a staff record."));
        if (staffId != mine && !manager) throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
        if (!await Roster.StaffOf(_db, hospitalId).AnyAsync(s => s.Id == staffId, ct)) throw new NotFoundException(Tr.T("Staff member not found."));
        if (await _db.StaffLeaves.AnyAsync(l => l.StaffMemberId == staffId && (l.Status == StaffLeaveStatus.Requested || l.Status == StaffLeaveStatus.Approved)
                                                && l.FromDate <= r.ToDate && l.ToDate >= r.FromDate, ct))
            throw new InvalidOperationException(Tr.T("These days overlap another leave of the same person."));

        var now = _clock.UtcNow;
        var approveNow = manager && staffId != mine;
        var leave = new StaffLeave
        {
            HospitalId = hospitalId, StaffMemberId = staffId, Kind = r.Kind, FromDate = r.FromDate, ToDate = r.ToDate,
            Reason = string.IsNullOrWhiteSpace(r.Reason) ? null : r.Reason.Trim(), RequestedAt = now, RequestedByName = _user.UserName,
            Status = approveNow ? StaffLeaveStatus.Approved : StaffLeaveStatus.Requested,
            DecidedAt = approveNow ? now : null, DecidedByName = approveNow ? _user.UserName : null
        };
        if (approveNow) await LeaveDecision.ClearShiftsAsync(_db, leave, _clock.LocalTimeZone, removeShifts: false, ct);
        _db.StaffLeaves.Add(leave);
        await _db.SaveChangesAsync(ct);
        return await Leaves.Project(_db.StaffLeaves.AsNoTracking().Where(l => l.Id == leave.Id)).SingleAsync(ct);
    }
}

internal static class LeaveDecision
{
    /// <summary>Shifts planned during the leave: refused unless the manager asked to remove them.</summary>
    public static async Task ClearShiftsAsync(IHrmsDbContext db, StaffLeave l, TimeZoneInfo tz, bool removeShifts, CancellationToken ct)
    {
        var from = Roster.ToUtc(l.FromDate.ToDateTime(TimeOnly.MinValue), tz);
        var to = Roster.ToUtc(l.ToDate.AddDays(1).ToDateTime(TimeOnly.MinValue), tz);
        var shifts = await db.StaffShifts.Where(s => s.StaffMemberId == l.StaffMemberId && s.StartsAt < to && s.EndsAt > from).ToListAsync(ct);
        if (shifts.Count == 0) return;
        if (!removeShifts)
            throw new InvalidOperationException(Tr.F("{0} shifts are planned during this leave; remove them or approve with removing the shifts.", shifts.Count));
        foreach (var s in shifts) s.IsDeleted = true;
    }
}

public sealed record DecideStaffLeaveCommand(int Id, bool Approve, string? Note, bool RemoveShifts = false) : IRequest<StaffLeaveDto>;

public sealed class DecideStaffLeaveCommandValidator : AbstractValidator<DecideStaffLeaveCommand>
{
    public DecideStaffLeaveCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Note).NotEmpty().When(x => !x.Approve).WithMessage("Write why the leave is rejected.");
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public sealed class DecideStaffLeaveCommandHandler : IRequestHandler<DecideStaffLeaveCommand, StaffLeaveDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public DecideStaffLeaveCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<StaffLeaveDto> Handle(DecideStaffLeaveCommand r, CancellationToken ct)
    {
        if (!Roster.Manages(_user)) throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
        var l = await _db.StaffLeaves.FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException(Tr.T("Leave not found."));
        if (l.Status != StaffLeaveStatus.Requested) throw new InvalidOperationException(Tr.T("This leave has already been decided."));
        if (await Leaves.MyStaffIdAsync(_db, _user, ct) == l.StaffMemberId) throw new InvalidOperationException(Tr.T("You cannot decide your own leave."));
        if (r.Approve) await LeaveDecision.ClearShiftsAsync(_db, l, _clock.LocalTimeZone, r.RemoveShifts, ct);
        l.Status = r.Approve ? StaffLeaveStatus.Approved : StaffLeaveStatus.Rejected;
        l.DecidedAt = _clock.UtcNow;
        l.DecidedByName = _user.UserName;
        l.DecisionNote = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();
        await _db.SaveChangesAsync(ct);
        return await Leaves.Project(_db.StaffLeaves.AsNoTracking().Where(x => x.Id == l.Id)).SingleAsync(ct);
    }
}

/// <summary>Withdraws a leave that has not ended: by the person it belongs to or by a manager.</summary>
public sealed record CancelStaffLeaveCommand(int Id) : IRequest<Unit>;

public sealed class CancelStaffLeaveCommandHandler : IRequestHandler<CancelStaffLeaveCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public CancelStaffLeaveCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<Unit> Handle(CancelStaffLeaveCommand r, CancellationToken ct)
    {
        var l = await _db.StaffLeaves.FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException(Tr.T("Leave not found."));
        if (!Roster.Manages(_user) && await Leaves.MyStaffIdAsync(_db, _user, ct) != l.StaffMemberId) throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
        if (l.Status is StaffLeaveStatus.Rejected or StaffLeaveStatus.Cancelled) throw new InvalidOperationException(Tr.T("This leave is no longer active."));
        var today = DateOnly.FromDateTime(Roster.ToLocal(_clock.UtcNow, _clock.LocalTimeZone));
        if (l.ToDate < today) throw new InvalidOperationException(Tr.T("A leave that has ended cannot be cancelled."));
        l.Status = StaffLeaveStatus.Cancelled;
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
