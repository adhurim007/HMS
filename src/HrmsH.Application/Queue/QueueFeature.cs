using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Queue;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Queue;

// ======================= DTOs =======================

public sealed class QueueTicketDto
{
    public int Id { get; init; }
    public required string Code { get; init; }
    public int PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public string? MedicalRecordNumber { get; init; }
    public int? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public int? DoctorId { get; init; }
    public string? DoctorName { get; init; }
    public int? AppointmentId { get; init; }
    public QueuePriority Priority { get; init; }
    public HrmsH.Domain.Clinical.TriageLevel? TriageLevel { get; init; }
    public DateTime? TriagedAt { get; init; }
    /// <summary>Longest wait the triage level allows, in minutes.</summary>
    public int? TriageTargetMinutes { get; init; }
    /// <summary>Still waiting (not yet called) beyond the triage target.</summary>
    public bool IsOverdue { get; init; }
    public QueueTicketStatus Status { get; init; }
    public DateTime CheckedInAt { get; init; }
    public DateTime? CalledAt { get; init; }
    public DateTime? ServiceStartedAt { get; init; }
    public DateTime? CompletedAt { get; init; }
    public int CallCount { get; init; }
    public string? Room { get; init; }
    public string? Notes { get; init; }
    /// <summary>Minutes waited so far (until called, or until now when still waiting).</summary>
    public int WaitMinutes { get; init; }
}

public sealed class QueueBoardDto
{
    public DateTime ServiceDate { get; init; }
    public int Waiting { get; init; }
    public int InProgress { get; init; }
    public int Completed { get; init; }
    public int NoShow { get; init; }
    public int? AverageWaitMinutes { get; init; }
    public IReadOnlyList<QueueTicketDto> Tickets { get; init; } = [];
}

public sealed class QueueDisplayDto
{
    public DateTime GeneratedAtUtc { get; init; }
    /// <summary>Most recent calls, newest first (what the waiting-room screen shows).</summary>
    public IReadOnlyList<QueueDisplayCallDto> Calls { get; init; } = [];
    public IReadOnlyList<string> NextUp { get; init; } = [];
    public int WaitingCount { get; init; }
}

public sealed record QueueDisplayCallDto(int TicketId, string Code, string? Room, string? DepartmentName, DateTime CalledAt, int CallCount);

// ======================= Shared =======================

internal static class QueueQueries
{
    public static DateTime LocalToday(IDateTime clock) =>
        TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow, clock.LocalTimeZone).Date;

    public static IQueryable<QueueTicket> Today(IHrmsDbContext db, IDateTime clock, int? facilityId)
    {
        var today = LocalToday(clock);
        var q = db.QueueTickets.Where(t => t.ServiceDate == today);
        return facilityId is int f ? q.Where(t => t.FacilityId == f) : q;
    }

    public static async Task<List<QueueTicketDto>> ToDtosAsync(IHrmsDbContext db, IQueryable<QueueTicket> query, DateTime nowUtc, CancellationToken ct)
    {
        var rows = await query
            .AsNoTracking()
            .Select(t => new
            {
                Ticket = t,
                PatientName = t.Patient.FullName,
                Mrn = t.Patient.MedicalRecordNumber,
                DepartmentName = db.Departments.Where(d => d.Id == t.DepartmentId).Select(d => d.Name).FirstOrDefault(),
                DoctorName = db.StaffMembers.Where(s => s.Id == t.DoctorId).Select(s => s.FullName).FirstOrDefault(),
            })
            .ToListAsync(ct);

        return rows.Select(r => new QueueTicketDto
        {
            Id = r.Ticket.Id,
            Code = r.Ticket.DisplayCode,
            PatientId = r.Ticket.PatientId,
            PatientName = r.PatientName,
            MedicalRecordNumber = r.Mrn,
            DepartmentId = r.Ticket.DepartmentId,
            DepartmentName = r.DepartmentName,
            DoctorId = r.Ticket.DoctorId,
            DoctorName = r.DoctorName,
            AppointmentId = r.Ticket.AppointmentId,
            Priority = r.Ticket.Priority,
            TriageLevel = r.Ticket.TriageLevel,
            TriagedAt = r.Ticket.TriagedAt,
            TriageTargetMinutes = r.Ticket.TriageLevel is { } level ? HrmsH.Domain.Clinical.TriageRules.TargetMinutes(level) : null,
            IsOverdue = r.Ticket.Status == QueueTicketStatus.Waiting && r.Ticket.TriageLevel is { } lvl &&
                (nowUtc - r.Ticket.CheckedInAt).TotalMinutes > HrmsH.Domain.Clinical.TriageRules.TargetMinutes(lvl),
            Status = r.Ticket.Status,
            CheckedInAt = r.Ticket.CheckedInAt,
            CalledAt = r.Ticket.CalledAt,
            ServiceStartedAt = r.Ticket.ServiceStartedAt,
            CompletedAt = r.Ticket.CompletedAt,
            CallCount = r.Ticket.CallCount,
            Room = r.Ticket.Room,
            Notes = r.Ticket.Notes,
            WaitMinutes = (int)Math.Max(0, ((r.Ticket.CalledAt ?? nowUtc) - r.Ticket.CheckedInAt).TotalMinutes)
        }).ToList();
    }

    /// <summary>
    /// Waiting tickets in call order: triage colour first (red, orange, yellow jump the queue; an untriaged ticket counts as
    /// green, or yellow when checked in as urgent; blue goes last), then priority, then first come first served.
    /// </summary>
    public static IOrderedQueryable<QueueTicket> InCallOrder(IQueryable<QueueTicket> q) =>
        q.OrderBy(t => t.TriageLevel != null ? (int)t.TriageLevel : t.Priority == QueuePriority.Urgent ? 3 : 4)
            .ThenByDescending(t => t.Priority).ThenBy(t => t.CheckedInAt).ThenBy(t => t.Id);
}

// ======================= Check-in =======================

public sealed record CheckInPatientCommand(
    int PatientId,
    int? DepartmentId,
    int? DoctorId,
    int? AppointmentId,
    QueuePriority Priority,
    string? Notes) : IRequest<QueueTicketDto>;

public sealed class CheckInPatientCommandValidator : AbstractValidator<CheckInPatientCommand>
{
    public CheckInPatientCommandValidator()
    {
        RuleFor(x => x.PatientId).GreaterThan(0);
        RuleFor(x => x.Priority).IsInEnum();
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

public sealed class CheckInPatientCommandHandler : IRequestHandler<CheckInPatientCommand, QueueTicketDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public CheckInPatientCommandHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _facility = facility;
        _clock = clock;
    }

    public async Task<QueueTicketDto> Handle(CheckInPatientCommand request, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == request.PatientId, ct))
            throw new NotFoundException("Patient not found.");

        var facilityId = _facility.ActiveFacilityId;
        var today = QueueQueries.LocalToday(_clock);

        var alreadyQueued = await _db.QueueTickets.AnyAsync(t =>
            t.PatientId == request.PatientId &&
            t.ServiceDate == today &&
            t.FacilityId == facilityId &&
            (t.Status == QueueTicketStatus.Waiting || t.Status == QueueTicketStatus.Called || t.Status == QueueTicketStatus.InService),
            ct);
        if (alreadyQueued)
            throw new InvalidOperationException("This patient is already in today's queue.");

        int? departmentId = request.DepartmentId;
        int? doctorId = request.DoctorId;

        if (request.AppointmentId is int appointmentId)
        {
            var appointment = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId, ct)
                ?? throw new NotFoundException("Appointment not found.");
            if (appointment.PatientId != request.PatientId)
                throw new InvalidOperationException("The appointment belongs to another patient.");
            if (appointment.Status is AppointmentStatus.Cancelled or AppointmentStatus.Completed)
                throw new InvalidOperationException(Tr.T("A completed or cancelled appointment can no longer be changed."));
            if (appointment.ScheduledStart.Date != today)
                throw new InvalidOperationException(Tr.T("The appointment is on another day."));
            departmentId ??= appointment.DepartmentId;
            doctorId ??= appointment.DoctorId;
            if (appointment.Status is AppointmentStatus.Pending or AppointmentStatus.NoShow)
                appointment.Status = AppointmentStatus.Confirmed; // patient has arrived
        }

        var prefix = "A";
        if (departmentId is int depId)
        {
            var dept = await _db.Departments.AsNoTracking()
                .Where(d => d.Id == depId)
                .Select(d => new { d.Code, d.Name })
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Department not found.");
            prefix = BuildPrefix(dept.Code, dept.Name);
        }

        var lastNumber = await _db.QueueTickets
            .Where(t => t.ServiceDate == today && t.FacilityId == facilityId && t.Prefix == prefix)
            .MaxAsync(t => (int?)t.Number, ct) ?? 0;

        var ticket = new QueueTicket
        {
            FacilityId = facilityId,
            PatientId = request.PatientId,
            DepartmentId = departmentId,
            DoctorId = doctorId,
            AppointmentId = request.AppointmentId,
            ServiceDate = today,
            Prefix = prefix,
            Number = lastNumber + 1,
            Priority = request.Priority,
            Status = QueueTicketStatus.Waiting,
            CheckedInAt = _clock.UtcNow,
            Notes = request.Notes?.Trim()
        };

        _db.QueueTickets.Add(ticket);
        await _db.SaveChangesAsync(ct);

        return (await QueueQueries.ToDtosAsync(_db, _db.QueueTickets.Where(t => t.Id == ticket.Id), _clock.UtcNow, ct)).Single();
    }

    /// <summary>Department code (letters only, max 3) or the first letter of its name.</summary>
    public static string BuildPrefix(string? code, string name)
    {
        var letters = new string((code ?? string.Empty).Where(char.IsLetter).Take(3).ToArray()).ToUpperInvariant();
        if (letters.Length > 0)
            return letters;
        var first = name.FirstOrDefault(char.IsLetter);
        return first == default ? "A" : char.ToUpperInvariant(first).ToString();
    }
}

// ======================= Call next =======================

public sealed record CallNextPatientCommand(int? DepartmentId, int? DoctorId, string? Room) : IRequest<QueueTicketDto?>;

public sealed class CallNextPatientCommandValidator : AbstractValidator<CallNextPatientCommand>
{
    public CallNextPatientCommandValidator() => RuleFor(x => x.Room).MaximumLength(50);
}

public sealed class CallNextPatientCommandHandler : IRequestHandler<CallNextPatientCommand, QueueTicketDto?>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public CallNextPatientCommandHandler(IHrmsDbContext db, IFacilityContextService facility, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _facility = facility;
        _user = user;
        _clock = clock;
    }

    public async Task<QueueTicketDto?> Handle(CallNextPatientCommand request, CancellationToken ct)
    {
        var waiting = QueueQueries.Today(_db, _clock, _facility.ActiveFacilityId)
            .Where(t => t.Status == QueueTicketStatus.Waiting);

        if (request.DepartmentId is int dep)
            waiting = waiting.Where(t => t.DepartmentId == dep);
        if (request.DoctorId is int doc)
            waiting = waiting.Where(t => t.DoctorId == doc || t.DoctorId == null);

        var next = await QueueQueries.InCallOrder(waiting).FirstOrDefaultAsync(ct);
        if (next is null)
            return null;

        next.Status = QueueTicketStatus.Called;
        next.CalledAt = _clock.UtcNow;
        next.CallCount += 1;
        next.Room = string.IsNullOrWhiteSpace(request.Room) ? next.Room : request.Room.Trim();
        next.CalledByName = _user.UserName;
        if (request.DoctorId is int doctorId)
            next.DoctorId ??= doctorId;

        await _db.SaveChangesAsync(ct);
        return (await QueueQueries.ToDtosAsync(_db, _db.QueueTickets.Where(t => t.Id == next.Id), _clock.UtcNow, ct)).Single();
    }
}

// ======================= Status changes =======================

public enum QueueTicketAction
{
    Recall = 0,
    StartService = 1,
    Complete = 2,
    NoShow = 3,
    Cancel = 4,
    ReturnToQueue = 5
}

public sealed record ChangeQueueTicketCommand(int TicketId, QueueTicketAction Action, string? Room) : IRequest<QueueTicketDto>;

public sealed class ChangeQueueTicketCommandHandler : IRequestHandler<ChangeQueueTicketCommand, QueueTicketDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public ChangeQueueTicketCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<QueueTicketDto> Handle(ChangeQueueTicketCommand request, CancellationToken ct)
    {
        var t = await _db.QueueTickets.FirstOrDefaultAsync(x => x.Id == request.TicketId, ct)
            ?? throw new NotFoundException("Queue ticket not found.");
        var now = _clock.UtcNow;

        void Require(params QueueTicketStatus[] allowed)
        {
            if (!allowed.Contains(t.Status))
                throw new InvalidOperationException($"Ticket {t.DisplayCode} is {t.Status}; this action is not allowed.");
        }

        switch (request.Action)
        {
            case QueueTicketAction.Recall:
                Require(QueueTicketStatus.Called, QueueTicketStatus.Waiting);
                t.Status = QueueTicketStatus.Called;
                t.CalledAt = now;
                t.CallCount += 1;
                t.CalledByName = _user.UserName;
                if (!string.IsNullOrWhiteSpace(request.Room)) t.Room = request.Room.Trim();
                break;
            case QueueTicketAction.StartService:
                Require(QueueTicketStatus.Called, QueueTicketStatus.Waiting);
                t.CalledAt ??= now;
                t.Status = QueueTicketStatus.InService;
                t.ServiceStartedAt = now;
                break;
            case QueueTicketAction.Complete:
                Require(QueueTicketStatus.InService, QueueTicketStatus.Called);
                t.ServiceStartedAt ??= now;
                t.Status = QueueTicketStatus.Completed;
                t.CompletedAt = now;
                break;
            case QueueTicketAction.NoShow:
                Require(QueueTicketStatus.Called, QueueTicketStatus.Waiting);
                t.Status = QueueTicketStatus.NoShow;
                t.CompletedAt = now;
                break;
            case QueueTicketAction.Cancel:
                Require(QueueTicketStatus.Waiting, QueueTicketStatus.Called);
                t.Status = QueueTicketStatus.Cancelled;
                t.CompletedAt = now;
                break;
            case QueueTicketAction.ReturnToQueue:
                Require(QueueTicketStatus.Called, QueueTicketStatus.NoShow);
                t.Status = QueueTicketStatus.Waiting;
                t.CompletedAt = null;
                break;
            default:
                throw new InvalidOperationException("Unknown action.");
        }

        // The appointment follows its ticket, so reception does not have to close it by hand.
        if (t.AppointmentId is int aid && await _db.Appointments.FirstOrDefaultAsync(a => a.Id == aid, ct) is { } appointment)
        {
            if (request.Action == QueueTicketAction.NoShow && appointment.Status is (AppointmentStatus.Pending or AppointmentStatus.Confirmed))
                appointment.Status = AppointmentStatus.NoShow;
            else if (request.Action == QueueTicketAction.ReturnToQueue && appointment.Status == AppointmentStatus.NoShow)
                appointment.Status = AppointmentStatus.Confirmed;
            else if (request.Action == QueueTicketAction.Complete && appointment.Status == AppointmentStatus.Confirmed &&
                     !await _db.Visits.AnyAsync(v => v.AppointmentId == aid && v.Status == HrmsH.Domain.Patients.VisitStatus.Open, ct))
                appointment.Status = AppointmentStatus.Completed;
        }

        await _db.SaveChangesAsync(ct);
        return (await QueueQueries.ToDtosAsync(_db, _db.QueueTickets.Where(x => x.Id == t.Id), now, ct)).Single();
    }
}

// ======================= Board & display =======================

public sealed record GetQueueBoardQuery(int? DepartmentId, int? DoctorId) : IRequest<QueueBoardDto>;

public sealed class GetQueueBoardQueryHandler : IRequestHandler<GetQueueBoardQuery, QueueBoardDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public GetQueueBoardQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _facility = facility;
        _clock = clock;
    }

    public async Task<QueueBoardDto> Handle(GetQueueBoardQuery request, CancellationToken ct)
    {
        var q = QueueQueries.Today(_db, _clock, _facility.ActiveFacilityId);
        if (request.DepartmentId is int dep)
            q = q.Where(t => t.DepartmentId == dep);
        if (request.DoctorId is int doc)
            q = q.Where(t => t.DoctorId == doc || t.DoctorId == null);

        var tickets = await QueueQueries.ToDtosAsync(_db, QueueQueries.InCallOrder(q), _clock.UtcNow, ct);

        var waits = tickets.Where(t => t.CalledAt != null).Select(t => t.WaitMinutes).ToList();
        return new QueueBoardDto
        {
            ServiceDate = QueueQueries.LocalToday(_clock),
            Waiting = tickets.Count(t => t.Status == QueueTicketStatus.Waiting),
            InProgress = tickets.Count(t => t.Status is QueueTicketStatus.Called or QueueTicketStatus.InService),
            Completed = tickets.Count(t => t.Status == QueueTicketStatus.Completed),
            NoShow = tickets.Count(t => t.Status == QueueTicketStatus.NoShow),
            AverageWaitMinutes = waits.Count == 0 ? null : (int)Math.Round(waits.Average()),
            Tickets = tickets
        };
    }
}

public sealed record GetQueueDisplayQuery(int? DepartmentId) : IRequest<QueueDisplayDto>;

public sealed class GetQueueDisplayQueryHandler : IRequestHandler<GetQueueDisplayQuery, QueueDisplayDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public GetQueueDisplayQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _facility = facility;
        _clock = clock;
    }

    public async Task<QueueDisplayDto> Handle(GetQueueDisplayQuery request, CancellationToken ct)
    {
        var q = QueueQueries.Today(_db, _clock, _facility.ActiveFacilityId).AsNoTracking();
        if (request.DepartmentId is int dep)
            q = q.Where(t => t.DepartmentId == dep);

        // The display shows only ticket codes and rooms, never patient names.
        var calls = await q
            .Where(t => t.CalledAt != null && (t.Status == QueueTicketStatus.Called || t.Status == QueueTicketStatus.InService))
            .OrderByDescending(t => t.CalledAt)
            .Take(8)
            .Select(t => new
            {
                t.Id, t.Prefix, t.Number, t.Room, t.CalledAt, t.CallCount,
                Dept = _db.Departments.Where(d => d.Id == t.DepartmentId).Select(d => d.Name).FirstOrDefault()
            })
            .ToListAsync(ct);

        var waiting = q.Where(t => t.Status == QueueTicketStatus.Waiting);
        var next = await QueueQueries.InCallOrder(waiting)
            .Take(6)
            .Select(t => new { t.Prefix, t.Number })
            .ToListAsync(ct);

        return new QueueDisplayDto
        {
            GeneratedAtUtc = _clock.UtcNow,
            Calls = calls.Select(c => new QueueDisplayCallDto(c.Id, $"{c.Prefix}-{c.Number:D3}", c.Room, c.Dept, c.CalledAt!.Value, c.CallCount)).ToList(),
            NextUp = next.Select(n => $"{n.Prefix}-{n.Number:D3}").ToList(),
            WaitingCount = await waiting.CountAsync(ct)
        };
    }
}
