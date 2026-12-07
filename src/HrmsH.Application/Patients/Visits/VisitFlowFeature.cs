using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Appointments;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Common.Security;
using HrmsH.Application.Patients.Visits.Dtos;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Queue;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Visits;

// ───────────────────────────── start ─────────────────────────────

/// <summary>
/// Opens the visit of an appointment, a waiting-room ticket or a patient who walked in. Starting twice returns the
/// same visit, so a double click or a second tab never creates a duplicate.
/// </summary>
public sealed record StartVisitCommand(int? AppointmentId, int? QueueTicketId, int? PatientId) : IRequest<VisitDto>;

public sealed class StartVisitCommandValidator : AbstractValidator<StartVisitCommand>
{
    public StartVisitCommandValidator() =>
        RuleFor(x => x).Must(x => x.AppointmentId > 0 || x.QueueTicketId > 0 || x.PatientId > 0).WithMessage("Patient is required.");
}

public sealed class StartVisitCommandHandler : IRequestHandler<StartVisitCommand, VisitDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public StartVisitCommandHandler(IHrmsDbContext db, ICurrentClinician clinician, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _clinician = clinician;
        _facility = facility;
        _clock = clock;
    }

    public async Task<VisitDto> Handle(StartVisitCommand r, CancellationToken ct)
    {
        await _clinician.ScopeAsync(ct);   // a doctor account without a staff record is refused
        var me = await _clinician.GetAsync(ct);
        var today = AppointmentRules.LocalNow(_clock).Date;

        QueueTicket? ticket = null;
        if (r.QueueTicketId is int tid)
            ticket = await _db.QueueTickets.FirstOrDefaultAsync(t => t.Id == tid, ct) ?? throw new NotFoundException(Tr.T("Queue ticket not found."));

        Appointment? appointment = null;
        if ((r.AppointmentId ?? ticket?.AppointmentId) is int aid)
            appointment = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == aid, ct) ?? throw new NotFoundException(Tr.T("Appointment not found."));

        if (ticket is null && appointment is not null)
            ticket = await _db.QueueTickets.Where(t => t.AppointmentId == appointment.Id && t.ServiceDate == today &&
                    (t.Status == QueueTicketStatus.Waiting || t.Status == QueueTicketStatus.Called || t.Status == QueueTicketStatus.InService))
                .OrderByDescending(t => t.Id).FirstOrDefaultAsync(ct);

        var patientId = appointment?.PatientId ?? ticket?.PatientId ?? r.PatientId!.Value;
        if (!await _db.Patients.AnyAsync(p => p.Id == patientId, ct))
            throw new NotFoundException(Tr.T("Patient not found."));
        if (ticket is not null && ticket.PatientId != patientId)
            throw new InvalidOperationException(Tr.T("The appointment belongs to another patient."));

        if (appointment is not null)
        {
            await _clinician.EnsureOwnsAsync(appointment.DoctorId, "appointment", ct);
            if (appointment.Status == AppointmentStatus.Cancelled)
                throw new InvalidOperationException(Tr.T("The appointment was cancelled."));
            if (appointment.ScheduledStart.Date > today)
                throw new InvalidOperationException(Tr.T("The appointment is on another day."));
        }
        if (ticket?.DoctorId is int td)
            await _clinician.EnsureOwnsAsync(td, "ticket", ct);

        var doctorId = _clinician.IsDoctorOnly ? me!.StaffMemberId : appointment?.DoctorId ?? ticket?.DoctorId ?? me?.StaffMemberId;

        var existing = await FindAsync(appointment, ticket, patientId, doctorId, ct);
        if (existing is null)
        {
            var template = await VisitFormTemplateResolver.ResolveForDoctorAsync(_db, doctorId, ct);
            existing = new Visit
            {
                FacilityId = appointment?.FacilityId ?? ticket?.FacilityId ?? _facility.ActiveFacilityId,
                PatientId = patientId,
                DoctorId = doctorId,
                VisitDate = _clock.UtcNow,
                ChiefComplaint = appointment?.Reason ?? ticket?.Notes,
                VisitFormTemplate = template,
                AppointmentId = appointment?.Id,
                QueueTicketId = ticket?.Id,
                Status = VisitStatus.Open
            };
            if (appointment?.ServiceItemId is int sid &&
                await _db.ServiceItems.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid, ct) is { } service)
                existing.VisitServices.Add(new VisitService { ServiceItemId = service.Id, Quantity = 1, UnitPrice = service.Price });
            _db.Visits.Add(existing);
        }

        if (existing.Status == VisitStatus.Open)
        {
            if (appointment is { Status: AppointmentStatus.Pending or AppointmentStatus.NoShow })
            {
                appointment.Status = AppointmentStatus.Confirmed;
                appointment.StatusReason = null;
            }
            if (ticket is { Status: QueueTicketStatus.Waiting or QueueTicketStatus.Called or QueueTicketStatus.NoShow })
            {
                ticket.Status = QueueTicketStatus.InService;
                ticket.CalledAt ??= _clock.UtcNow;
                ticket.ServiceStartedAt = _clock.UtcNow;
                ticket.CompletedAt = null;
                ticket.DoctorId ??= doctorId;
            }
        }
        await _db.SaveChangesAsync(ct);
        return await VisitDtoFactory.FromEntityAsync(_db, existing, ct);
    }

    private async Task<Visit?> FindAsync(Appointment? appointment, QueueTicket? ticket, int patientId, int? doctorId, CancellationToken ct)
    {
        if (appointment is not null && await _db.Visits.FirstOrDefaultAsync(v => v.AppointmentId == appointment.Id, ct) is { } byAppointment)
            return byAppointment;
        if (ticket is not null && await _db.Visits.FirstOrDefaultAsync(v => v.QueueTicketId == ticket.Id, ct) is { } byTicket)
            return byTicket;
        if (appointment is not null || ticket is not null) return null;
        // Walk-in: a visit of this doctor with this patient that is still open today.
        var since = _clock.UtcNow.AddHours(-12);
        return await _db.Visits.Where(v => v.PatientId == patientId && v.DoctorId == doctorId && v.Status == VisitStatus.Open && v.VisitDate >= since)
            .OrderByDescending(v => v.Id).FirstOrDefaultAsync(ct);
    }
}

// ───────────────────────────── finish and reopen ─────────────────────────────

/// <summary>Finishes the visit, and with it the appointment and the waiting-room ticket it came from.</summary>
public sealed record CompleteVisitCommand(int Id) : IRequest<VisitDto>;

public sealed class CompleteVisitCommandValidator : AbstractValidator<CompleteVisitCommand>
{
    public CompleteVisitCommandValidator() => RuleFor(x => x.Id).GreaterThan(0);
}

public sealed class CompleteVisitCommandHandler : IRequestHandler<CompleteVisitCommand, VisitDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IDateTime _clock;

    public CompleteVisitCommandHandler(IHrmsDbContext db, ICurrentClinician clinician, IDateTime clock)
    {
        _db = db;
        _clinician = clinician;
        _clock = clock;
    }

    public async Task<VisitDto> Handle(CompleteVisitCommand r, CancellationToken ct)
    {
        var visit = await _db.Visits.FirstOrDefaultAsync(v => v.Id == r.Id, ct) ?? throw new NotFoundException(Tr.T("Visit not found."));
        await _clinician.EnsureOwnsAsync(visit.DoctorId, "visit", ct);

        if (visit.Status != VisitStatus.Completed)
        {
            if (string.IsNullOrWhiteSpace(visit.Diagnosis) && string.IsNullOrWhiteSpace(visit.DiagnosisCode) && string.IsNullOrWhiteSpace(visit.Notes))
                throw new InvalidOperationException(Tr.T("Write a diagnosis or notes before finishing the visit."));
            visit.Status = VisitStatus.Completed;
            visit.CompletedAt = _clock.UtcNow;

            if (visit.AppointmentId is int aid && await _db.Appointments.FirstOrDefaultAsync(a => a.Id == aid, ct) is { } appointment
                && appointment.Status != AppointmentStatus.Cancelled)
                appointment.Status = AppointmentStatus.Completed;

            if (visit.QueueTicketId is int tid && await _db.QueueTickets.FirstOrDefaultAsync(t => t.Id == tid, ct) is { } ticket
                && ticket.Status is QueueTicketStatus.InService or QueueTicketStatus.Called or QueueTicketStatus.Waiting)
            {
                ticket.Status = QueueTicketStatus.Completed;
                ticket.ServiceStartedAt ??= _clock.UtcNow;
                ticket.CompletedAt = _clock.UtcNow;
            }
            await _db.SaveChangesAsync(ct);
        }
        return await VisitDtoFactory.FromEntityAsync(_db, visit, ct);
    }
}

public sealed record ReopenVisitCommand(int Id) : IRequest<VisitDto>;

public sealed class ReopenVisitCommandValidator : AbstractValidator<ReopenVisitCommand>
{
    public ReopenVisitCommandValidator() => RuleFor(x => x.Id).GreaterThan(0);
}

public sealed class ReopenVisitCommandHandler : IRequestHandler<ReopenVisitCommand, VisitDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;

    public ReopenVisitCommandHandler(IHrmsDbContext db, ICurrentClinician clinician) { _db = db; _clinician = clinician; }

    public async Task<VisitDto> Handle(ReopenVisitCommand r, CancellationToken ct)
    {
        var visit = await _db.Visits.FirstOrDefaultAsync(v => v.Id == r.Id, ct) ?? throw new NotFoundException(Tr.T("Visit not found."));
        await _clinician.EnsureOwnsAsync(visit.DoctorId, "visit", ct);
        visit.Status = VisitStatus.Open;
        visit.CompletedAt = null;
        await _db.SaveChangesAsync(ct);
        return await VisitDtoFactory.FromEntityAsync(_db, visit, ct);
    }
}

// ───────────────────────────── my day ─────────────────────────────

public enum MyDayState
{
    /// <summary>The visit is being written.</summary>
    InVisit = 0,
    /// <summary>In the waiting room.</summary>
    Waiting = 1,
    /// <summary>Booked, not arrived yet.</summary>
    Expected = 2,
    Done = 3,
    NoShow = 4
}

public sealed class MyDayRowDto
{
    public MyDayState State { get; set; }
    public int PatientId { get; init; }
    public string PatientName { get; set; } = "";
    public string? MedicalRecordNumber { get; set; }
    public DateTime? DateOfBirth { get; set; }
    public IReadOnlyList<string> Allergies { get; set; } = [];
    public int? AppointmentId { get; init; }
    /// <summary>Clinic time.</summary>
    public DateTime? ScheduledStart { get; init; }
    public string? Reason { get; init; }
    public int? TicketId { get; init; }
    public string? TicketCode { get; init; }
    public QueueTicketStatus? TicketStatus { get; init; }
    public TriageLevel? TriageLevel { get; init; }
    public int? WaitMinutes { get; init; }
    public int? VisitId { get; init; }
    public VisitStatus? VisitStatus { get; init; }
}

public sealed record MyDayOpenVisitDto(int Id, int PatientId, string PatientName, DateTime VisitDate);

public sealed record MyDayDto(DateTime Date, string DoctorName, int StaffMemberId, int? DepartmentId, IReadOnlyList<MyDayRowDto> Rows,
    IReadOnlyList<MyDayOpenVisitDto> UnfinishedVisits);

/// <summary>The doctor's patients today: who is inside, who waits and for how long, who is still expected.</summary>
public sealed record GetMyDayQuery : IRequest<MyDayDto>;

public sealed class GetMyDayQueryHandler : IRequestHandler<GetMyDayQuery, MyDayDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public GetMyDayQueryHandler(IHrmsDbContext db, ICurrentClinician clinician, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _clinician = clinician;
        _facility = facility;
        _clock = clock;
    }

    public async Task<MyDayDto> Handle(GetMyDayQuery r, CancellationToken ct)
    {
        var me = await _clinician.GetAsync(ct)
            ?? throw new ForbiddenAccessException(Tr.T("Your account is not linked to a staff profile. Ask an administrator to link it."));
        var name = await _db.StaffMembers.AsNoTracking().Where(s => s.Id == me.StaffMemberId).Select(s => s.FullName).FirstAsync(ct);
        var today = AppointmentRules.LocalNow(_clock).Date;
        var tomorrow = today.AddDays(1);
        var dayStartUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(today, DateTimeKind.Unspecified), _clock.LocalTimeZone);

        var appointments = await _db.Appointments.AsNoTracking()
            .Where(a => a.DoctorId == me.StaffMemberId && a.ScheduledStart >= today && a.ScheduledStart < tomorrow && a.Status != AppointmentStatus.Cancelled)
            .ToListAsync(ct);
        var appointmentIds = appointments.Select(a => a.Id).ToList();

        // My tickets, the tickets of my appointments, and those of my department that nobody has taken yet.
        var ticketQuery = _db.QueueTickets.AsNoTracking().Where(t => t.ServiceDate == today && t.Status != QueueTicketStatus.Cancelled);
        if (_facility.ActiveFacilityId is int f) ticketQuery = ticketQuery.Where(t => t.FacilityId == f);
        var tickets = await ticketQuery
            .Where(t => t.DoctorId == me.StaffMemberId ||
                (t.AppointmentId != null && appointmentIds.Contains(t.AppointmentId.Value)) ||
                (t.DoctorId == null && (t.DepartmentId == null || t.DepartmentId == me.DepartmentId) &&
                    (t.Status == QueueTicketStatus.Waiting || t.Status == QueueTicketStatus.Called)))
            .ToListAsync(ct);

        var visits = await _db.Visits.AsNoTracking()
            .Where(v => v.DoctorId == me.StaffMemberId &&
                (v.VisitDate >= dayStartUtc || v.Status == VisitStatus.Open || (v.AppointmentId != null && appointmentIds.Contains(v.AppointmentId.Value))))
            .Select(v => new { v.Id, v.PatientId, v.AppointmentId, v.QueueTicketId, v.Status, v.VisitDate, v.ChiefComplaint })
            .ToListAsync(ct);

        var rows = new List<MyDayRowDto>();
        var usedTickets = new HashSet<int>();
        var usedVisits = new HashSet<int>();

        MyDayRowDto Row(int patientId, Appointment? a, QueueTicket? t, int? visitId, VisitStatus? visitStatus, string? complaint) => new()
        {
            PatientId = patientId,
            AppointmentId = a?.Id,
            ScheduledStart = a?.ScheduledStart,
            Reason = a?.Reason ?? t?.Notes ?? complaint,
            TicketId = t?.Id,
            TicketCode = t?.DisplayCode,
            TicketStatus = t?.Status,
            TriageLevel = t?.TriageLevel,
            WaitMinutes = t is { Status: QueueTicketStatus.Waiting or QueueTicketStatus.Called } ? (int)Math.Max(0, (_clock.UtcNow - t.CheckedInAt).TotalMinutes) : null,
            VisitId = visitId,
            VisitStatus = visitStatus,
            State = visitStatus == VisitStatus.Open ? MyDayState.InVisit
                : visitStatus == VisitStatus.Completed || a?.Status == AppointmentStatus.Completed || t?.Status == QueueTicketStatus.Completed ? MyDayState.Done
                : a?.Status == AppointmentStatus.NoShow || t?.Status == QueueTicketStatus.NoShow ? MyDayState.NoShow
                : t is not null ? MyDayState.Waiting
                : MyDayState.Expected
        };

        foreach (var a in appointments)
        {
            var t = tickets.Where(x => x.AppointmentId == a.Id).OrderByDescending(x => x.Id).FirstOrDefault();
            var v = visits.FirstOrDefault(x => x.AppointmentId == a.Id);
            foreach (var same in tickets.Where(x => x.AppointmentId == a.Id)) usedTickets.Add(same.Id);
            if (v is not null) usedVisits.Add(v.Id);
            rows.Add(Row(a.PatientId, a, t, v?.Id, v?.Status, v?.ChiefComplaint));
        }
        foreach (var t in tickets.Where(x => !usedTickets.Contains(x.Id)))
        {
            var v = visits.FirstOrDefault(x => x.QueueTicketId == t.Id);
            if (v is not null) usedVisits.Add(v.Id);
            rows.Add(Row(t.PatientId, null, t, v?.Id, v?.Status, v?.ChiefComplaint));
        }
        foreach (var v in visits.Where(x => !usedVisits.Contains(x.Id) && x.VisitDate >= dayStartUtc))
        {
            usedVisits.Add(v.Id);
            rows.Add(Row(v.PatientId, null, null, v.Id, v.Status, v.ChiefComplaint));
        }

        var unfinished = visits.Where(x => !usedVisits.Contains(x.Id) && x.Status == VisitStatus.Open).OrderByDescending(x => x.VisitDate).Take(20).ToList();

        var ids = rows.Select(x => x.PatientId).Concat(unfinished.Select(x => x.PatientId)).Distinct().ToList();
        var patients = await _db.Patients.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.FullName, p.MedicalRecordNumber, p.DateOfBirth }).ToDictionaryAsync(p => p.Id, ct);
        var allergies = await _db.PatientAllergies.AsNoTracking().Where(a => ids.Contains(a.PatientId) && a.IsActive)
            .Select(a => new { a.PatientId, a.Substance }).ToListAsync(ct);
        foreach (var row in rows)
        {
            if (!patients.TryGetValue(row.PatientId, out var p)) continue;
            row.PatientName = p.FullName;
            row.MedicalRecordNumber = p.MedicalRecordNumber;
            row.DateOfBirth = p.DateOfBirth;
            row.Allergies = allergies.Where(a => a.PatientId == row.PatientId).Select(a => a.Substance).ToList();
        }

        var ordered = rows.OrderBy(x => x.State)
            .ThenBy(x => x.State == MyDayState.Waiting ? (x.TriageLevel is { } l ? (int)l : 4) : 0)
            .ThenBy(x => x.State == MyDayState.Waiting ? -(x.WaitMinutes ?? 0) : 0)
            .ThenBy(x => x.ScheduledStart ?? DateTime.MaxValue).ToList();

        return new MyDayDto(today, name, me.StaffMemberId, me.DepartmentId, ordered,
            unfinished.Select(v => new MyDayOpenVisitDto(v.Id, v.PatientId, patients.TryGetValue(v.PatientId, out var p) ? p.FullName : "", v.VisitDate)).ToList());
    }
}
