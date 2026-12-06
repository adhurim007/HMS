using System.Globalization;
using System.Text;
using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Inpatient;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Inpatient;

// ============================== DTOs ==============================

public sealed record NursingTaskDto(
    int Id, int AdmissionId, string Title, NursingTaskCategory Category, DateTime DueAt, int? RepeatEveryHours, string? Details,
    NursingTaskStatus Status, bool Overdue, DateTime? CompletedAt, string? CompletedByName, string? CompletionNote, string? CreatedByName);

public sealed record NursingHandoverDto(
    int Id, int AdmissionId, DateOnly ShiftDate, ShiftKind Shift, string Situation, string? Background, string? Assessment,
    string? Recommendation, DateTime WrittenAt, string? AuthorName, DateTime? AcknowledgedAt, string? AcknowledgedByName, bool Mine);

/// <param name="MedsDue">Scheduled doses in the shift not yet recorded and due by now (±1 h) or overdue.</param>
/// <param name="MedsOverdue">Of those, more than an hour late.</param>
/// <param name="MedsNotGiven">Recorded as refused, held or missed in this shift.</param>
public sealed record ShiftPatientDto(
    int AdmissionId, int PatientId, string PatientName, string MedicalRecordNumber, int? Age,
    string WardName, string BedCode, int DayOfStay, string? Diagnosis,
    int? News2Score, News2Risk? News2Risk, DateTime? VitalsAt, int ActiveAllergies,
    int MedsScheduled, int MedsGiven, int MedsDue, int MedsOverdue, int MedsNotGiven,
    IReadOnlyList<NursingTaskDto> Tasks,
    NursingHandoverDto? IncomingHandover, NursingHandoverDto? OutgoingHandover);

public sealed record ShiftBoardDto(
    DateOnly ShiftDate, ShiftKind Shift, DateTime StartsAt, DateTime EndsAt, bool IsCurrent,
    IReadOnlyList<ShiftPatientDto> Patients);

public sealed record HandoverDraftDto(string Situation, string Background, string Assessment, string Recommendation);

internal static class NursingShiftHelpers
{
    public static (DateTime StartUtc, DateTime EndUtc) UtcWindow(DateOnly date, ShiftKind shift, TimeZoneInfo tz)
    {
        var (s, e) = NursingShifts.LocalWindow(date, shift);
        return (TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(s, DateTimeKind.Unspecified), tz),
                TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(e, DateTimeKind.Unspecified), tz));
    }

    public static (DateOnly Date, ShiftKind Shift) Current(IDateTime clock) =>
        NursingShifts.Of(TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow, clock.LocalTimeZone));

    public static NursingTaskDto ToDto(NursingTask t, DateTime nowUtc) => new(
        t.Id, t.AdmissionId, t.Title, t.Category, t.DueAt, t.RepeatEveryHours, t.Details, t.Status,
        t.Status == NursingTaskStatus.Open && t.DueAt < nowUtc.AddMinutes(-MarSchedule.DueWindowMinutes),
        t.CompletedAt, t.CompletedByName, t.CompletionNote, t.CreatedByName);

    public static NursingHandoverDto ToDto(NursingHandover h, int? userId) => new(
        h.Id, h.AdmissionId, h.ShiftDate, h.Shift, h.Situation, h.Background, h.Assessment, h.Recommendation,
        h.WrittenAt, h.AuthorName, h.AcknowledgedAt, h.AcknowledgedByName, userId is not null && h.AuthorUserId == userId);

    public static int? AgeOn(DateTime? birth, DateTime localToday)
    {
        if (birth is not DateTime b) return null;
        var age = localToday.Year - b.Year;
        if (b.Date > localToday.AddYears(-age)) age--;
        return age < 0 ? null : age;
    }

    /// <summary>Scheduled dose slots of the orders inside [from, to), with their administration record (if any).</summary>
    public static IEnumerable<(MedicationOrder Order, DateTime SlotUtc, MedicationAdministration? Record)> Slots(
        IEnumerable<MedicationOrder> orders, DateTime fromUtc, DateTime toUtc, TimeZoneInfo tz)
    {
        var firstDay = TimeZoneInfo.ConvertTimeFromUtc(fromUtc, tz).Date;
        var lastDay = TimeZoneInfo.ConvertTimeFromUtc(toUtc, tz).Date;
        foreach (var o in orders)
            for (var d = firstDay; d <= lastDay; d = d.AddDays(1))
                foreach (var slot in MarSchedule.SlotsOn(o, d, tz))
                    if (slot >= fromUtc && slot < toUtc)
                        yield return (o, slot, o.Administrations.FirstOrDefault(a => a.ScheduledFor == slot));
    }
}

// ============================== Shift board ==============================

/// <param name="ShiftDate">Clinic-local date the shift belongs to (the night shift belongs to the evening it starts). Default: now.</param>
public sealed record GetShiftBoardQuery(int? WardId = null, DateOnly? ShiftDate = null, ShiftKind? Shift = null) : IRequest<ShiftBoardDto>;

public sealed class GetShiftBoardQueryHandler : IRequestHandler<GetShiftBoardQuery, ShiftBoardDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public GetShiftBoardQueryHandler(IHrmsDbContext db, IFacilityContextService facility, ICurrentUserService user, IDateTime clock)
    { _db = db; _facility = facility; _user = user; _clock = clock; }

    public async Task<ShiftBoardDto> Handle(GetShiftBoardQuery r, CancellationToken ct)
    {
        var tz = _clock.LocalTimeZone;
        var now = _clock.UtcNow;
        var current = NursingShiftHelpers.Current(_clock);
        var date = r.ShiftDate ?? current.Date;
        var shift = r.Shift ?? (r.ShiftDate is null ? current.Shift : ShiftKind.Morning);
        var (start, end) = NursingShiftHelpers.UtcWindow(date, shift, tz);
        var isCurrent = date == current.Date && shift == current.Shift;
        var localToday = TimeZoneInfo.ConvertTimeFromUtc(now, tz).Date;

        var q = _db.Admissions.AsNoTracking().Where(a => a.Status == AdmissionStatus.Admitted);
        if (_facility.ActiveFacilityId is int f) q = q.Where(a => a.FacilityId == f);
        if (r.WardId is int wid) q = q.Where(a => a.WardId == wid);

        var admissions = await q
            .Select(a => new
            {
                a.Id, a.PatientId, a.Patient.FullName, a.Patient.MedicalRecordNumber, a.Patient.DateOfBirth, a.AdmittedAt,
                Diagnosis = a.AdmittingDiagnosis,
                Ward = _db.Wards.Where(w => w.Id == a.WardId).Select(w => w.Name).FirstOrDefault() ?? "",
                Bed = _db.Beds.Where(b => b.Id == a.BedId).Select(b => b.Code).FirstOrDefault() ?? "",
                Vitals = _db.VitalSigns.Where(v => v.PatientId == a.PatientId && v.RecordedAt >= a.AdmittedAt)
                    .OrderByDescending(v => v.RecordedAt).Select(v => new { v.News2Score, v.News2Risk, v.RecordedAt }).FirstOrDefault(),
                Allergies = _db.PatientAllergies.Count(x => x.PatientId == a.PatientId && x.IsActive),
            })
            .ToListAsync(ct);
        var ids = admissions.Select(a => a.Id).ToList();

        var orders = await _db.MedicationOrders.AsNoTracking()
            .Include(o => o.Administrations.Where(x => x.ScheduledFor >= start && x.ScheduledFor < end))
            .Where(o => ids.Contains(o.AdmissionId) && !o.IsPrn && o.StartAt < end && (o.StoppedAt == null || o.StoppedAt > start))
            .ToListAsync(ct);

        var tasks = await _db.NursingTasks.AsNoTracking()
            .Where(t => ids.Contains(t.AdmissionId) &&
                        ((t.Status == NursingTaskStatus.Open && t.DueAt < end) ||
                         (t.Status != NursingTaskStatus.Open && t.Status != NursingTaskStatus.Cancelled && t.CompletedAt >= start && t.CompletedAt < end)))
            .OrderBy(t => t.Status).ThenBy(t => t.DueAt)
            .ToListAsync(ct);

        var prev = PreviousShift(date, shift);
        var handovers = await _db.NursingHandovers.AsNoTracking()
            .Where(h => ids.Contains(h.AdmissionId) &&
                        ((h.ShiftDate == date && h.Shift == shift) || (h.ShiftDate == prev.Date && h.Shift == prev.Shift)))
            .OrderByDescending(h => h.WrittenAt)
            .ToListAsync(ct);

        var patients = admissions
            .OrderBy(a => a.Ward).ThenBy(a => a.Bed.Length).ThenBy(a => a.Bed)
            .Select(a =>
            {
                var slots = NursingShiftHelpers.Slots(orders.Where(o => o.AdmissionId == a.Id), start, end, tz).ToList();
                var pending = slots.Where(s => s.Record is null && s.SlotUtc <= now.AddMinutes(MarSchedule.DueWindowMinutes)).ToList();
                return new ShiftPatientDto(
                    a.Id, a.PatientId, a.FullName, a.MedicalRecordNumber, NursingShiftHelpers.AgeOn(a.DateOfBirth, localToday),
                    a.Ward, a.Bed, (int)(localToday - TimeZoneInfo.ConvertTimeFromUtc(a.AdmittedAt, tz).Date).TotalDays + 1, a.Diagnosis,
                    a.Vitals?.News2Score, a.Vitals?.News2Risk, a.Vitals?.RecordedAt, a.Allergies,
                    slots.Count,
                    slots.Count(s => s.Record?.Status == AdministrationStatus.Given),
                    pending.Count,
                    pending.Count(s => s.SlotUtc < now.AddMinutes(-MarSchedule.DueWindowMinutes)),
                    slots.Count(s => s.Record is not null && s.Record.Status != AdministrationStatus.Given),
                    tasks.Where(t => t.AdmissionId == a.Id).Select(t => NursingShiftHelpers.ToDto(t, now)).ToList(),
                    handovers.Where(h => h.AdmissionId == a.Id && h.ShiftDate == prev.Date && h.Shift == prev.Shift)
                        .Select(h => NursingShiftHelpers.ToDto(h, _user.UserId)).FirstOrDefault(),
                    handovers.Where(h => h.AdmissionId == a.Id && h.ShiftDate == date && h.Shift == shift)
                        .Select(h => NursingShiftHelpers.ToDto(h, _user.UserId)).FirstOrDefault());
            })
            .ToList();

        return new ShiftBoardDto(date, shift, start, end, isCurrent, patients);
    }

    private static (DateOnly Date, ShiftKind Shift) PreviousShift(DateOnly date, ShiftKind shift) => shift switch
    {
        ShiftKind.Morning => (date.AddDays(-1), ShiftKind.Night),
        ShiftKind.Evening => (date, ShiftKind.Morning),
        _ => (date, ShiftKind.Evening),
    };
}

// ============================== Tasks ==============================

public sealed record GetNursingTasksQuery(int AdmissionId, bool OpenOnly = false) : IRequest<IReadOnlyList<NursingTaskDto>>;

public sealed class GetNursingTasksQueryHandler : IRequestHandler<GetNursingTasksQuery, IReadOnlyList<NursingTaskDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public GetNursingTasksQueryHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<IReadOnlyList<NursingTaskDto>> Handle(GetNursingTasksQuery r, CancellationToken ct)
    {
        if (!await _db.Admissions.AnyAsync(a => a.Id == r.AdmissionId, ct)) throw new NotFoundException("Admission not found.");
        var q = _db.NursingTasks.AsNoTracking().Where(t => t.AdmissionId == r.AdmissionId && t.Status != NursingTaskStatus.Cancelled);
        if (r.OpenOnly) q = q.Where(t => t.Status == NursingTaskStatus.Open);
        var rows = await q.OrderBy(t => t.Status).ThenBy(t => t.DueAt).Take(300).ToListAsync(ct);
        return rows.Select(t => NursingShiftHelpers.ToDto(t, _clock.UtcNow)).ToList();
    }
}

public sealed record CreateNursingTaskCommand(
    int AdmissionId, string Title, NursingTaskCategory Category, DateTime DueAt, int? RepeatEveryHours = null, string? Details = null)
    : IRequest<NursingTaskDto>;

public sealed class CreateNursingTaskCommandValidator : AbstractValidator<CreateNursingTaskCommand>
{
    public CreateNursingTaskCommandValidator()
    {
        RuleFor(x => x.AdmissionId).GreaterThan(0);
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.DueAt).NotEmpty();
        RuleFor(x => x.RepeatEveryHours).InclusiveBetween(1, 72).When(x => x.RepeatEveryHours.HasValue)
            .WithMessage("A task can repeat every 1 to 72 hours.");
        RuleFor(x => x.Details).MaximumLength(1000);
    }
}

public sealed class CreateNursingTaskCommandHandler : IRequestHandler<CreateNursingTaskCommand, NursingTaskDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public CreateNursingTaskCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<NursingTaskDto> Handle(CreateNursingTaskCommand r, CancellationToken ct)
    {
        var admission = await CareHelpers.ActiveAdmissionAsync(_db, r.AdmissionId, ct);
        var due = r.DueAt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(r.DueAt, DateTimeKind.Utc) : r.DueAt.ToUniversalTime();
        var now = _clock.UtcNow;
        if (due < now.AddDays(-1) || due > now.AddDays(14))
            throw new InvalidOperationException("The due time must be between yesterday and two weeks from now.");

        var task = new NursingTask
        {
            AdmissionId = admission.Id,
            Title = r.Title.Trim(),
            Category = r.Category,
            DueAt = due,
            RepeatEveryHours = r.RepeatEveryHours,
            Details = string.IsNullOrWhiteSpace(r.Details) ? null : r.Details.Trim(),
            CreatedByName = _user.UserName,
        };
        _db.NursingTasks.Add(task);
        await _db.SaveChangesAsync(ct);
        return NursingShiftHelpers.ToDto(task, now);
    }
}

/// <summary>Marks a task done or skipped (skipping needs a reason). A repeating task gets its next occurrence.</summary>
public sealed record CompleteNursingTaskCommand(int TaskId, NursingTaskStatus Status, string? Note = null) : IRequest<NursingTaskDto>;

public sealed class CompleteNursingTaskCommandValidator : AbstractValidator<CompleteNursingTaskCommand>
{
    public CompleteNursingTaskCommandValidator()
    {
        RuleFor(x => x.TaskId).GreaterThan(0);
        RuleFor(x => x.Status).Must(s => s is NursingTaskStatus.Done or NursingTaskStatus.Skipped)
            .WithMessage("A task is either done or skipped.");
        RuleFor(x => x.Note).NotEmpty().When(x => x.Status == NursingTaskStatus.Skipped)
            .WithMessage("Write why the task was skipped.");
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public sealed class CompleteNursingTaskCommandHandler : IRequestHandler<CompleteNursingTaskCommand, NursingTaskDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public CompleteNursingTaskCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<NursingTaskDto> Handle(CompleteNursingTaskCommand r, CancellationToken ct)
    {
        var task = await _db.NursingTasks.FirstOrDefaultAsync(t => t.Id == r.TaskId, ct)
                   ?? throw new NotFoundException("Task not found.");
        if (task.Status != NursingTaskStatus.Open) throw new InvalidOperationException("This task is already closed.");
        await CareHelpers.ActiveAdmissionAsync(_db, task.AdmissionId, ct);

        var now = _clock.UtcNow;
        task.Status = r.Status;
        task.CompletedAt = now;
        task.CompletedByName = _user.UserName;
        task.CompletionNote = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();

        if (task.RepeatEveryHours is int every)
        {
            // Keep the rhythm of the schedule; occurrences already in the past are not created one by one.
            var next = task.DueAt.AddHours(every);
            while (next <= now) next = next.AddHours(every);
            _db.NursingTasks.Add(new NursingTask
            {
                AdmissionId = task.AdmissionId, Title = task.Title, Category = task.Category, DueAt = next,
                RepeatEveryHours = every, Details = task.Details, CreatedByName = task.CreatedByName,
            });
        }
        await _db.SaveChangesAsync(ct);
        return NursingShiftHelpers.ToDto(task, now);
    }
}

/// <summary>Withdraws an open task (written by mistake, or no longer needed); a repeating task stops repeating.</summary>
public sealed record CancelNursingTaskCommand(int TaskId) : IRequest<Unit>;

public sealed class CancelNursingTaskCommandHandler : IRequestHandler<CancelNursingTaskCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public CancelNursingTaskCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<Unit> Handle(CancelNursingTaskCommand r, CancellationToken ct)
    {
        var task = await _db.NursingTasks.FirstOrDefaultAsync(t => t.Id == r.TaskId, ct)
                   ?? throw new NotFoundException("Task not found.");
        if (task.Status != NursingTaskStatus.Open) throw new InvalidOperationException("This task is already closed.");
        task.Status = NursingTaskStatus.Cancelled;
        task.CompletedAt = _clock.UtcNow;
        task.CompletedByName = _user.UserName;
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ============================== Handover (SBAR) ==============================

/// <summary>A draft SBAR built from the record: who the patient is, history and therapy, last vitals and the shift's gaps, what is pending.</summary>
public sealed record GetHandoverDraftQuery(int AdmissionId) : IRequest<HandoverDraftDto>;

public sealed class GetHandoverDraftQueryHandler : IRequestHandler<GetHandoverDraftQuery, HandoverDraftDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public GetHandoverDraftQueryHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<HandoverDraftDto> Handle(GetHandoverDraftQuery r, CancellationToken ct)
    {
        var tz = _clock.LocalTimeZone;
        var now = _clock.UtcNow;
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(now, tz);
        string Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, tz).ToString("HH:mm", CultureInfo.InvariantCulture);

        var a = await _db.Admissions.AsNoTracking()
            .Where(x => x.Id == r.AdmissionId)
            .Select(x => new
            {
                x.Id, x.PatientId, x.Patient.FullName, x.Patient.DateOfBirth, x.Patient.ChronicConditions, x.AdmittedAt, x.Status,
                x.AdmissionReason, x.AdmittingDiagnosis, x.AdmittingDiagnosisCode,
                Ward = _db.Wards.Where(w => w.Id == x.WardId).Select(w => w.Name).FirstOrDefault(),
                Bed = _db.Beds.Where(b => b.Id == x.BedId).Select(b => b.Code).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Admission not found.");

        var (date, shift) = NursingShifts.Of(localNow);
        var (start, end) = NursingShiftHelpers.UtcWindow(date, shift, tz);
        var (nextDate, nextShift) = NursingShifts.Next(date, shift);
        var (nextStart, nextEnd) = NursingShiftHelpers.UtcWindow(nextDate, nextShift, tz);

        // S — situation
        var age = NursingShiftHelpers.AgeOn(a.DateOfBirth, localNow.Date);
        var day = (int)(localNow.Date - TimeZoneInfo.ConvertTimeFromUtc(a.AdmittedAt, tz).Date).TotalDays + 1;
        var situation = new StringBuilder();
        situation.Append(a.FullName);
        if (age is int y) situation.Append(", ").Append(Tr.F("{0} years", y));
        situation.Append(". ").Append(Tr.F("Bed {0} ({1}), day {2} of stay.", a.Bed ?? "-", a.Ward ?? "-", day));
        var dx = string.Join(" ", new[] { a.AdmittingDiagnosisCode, a.AdmittingDiagnosis }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (dx.Length > 0) situation.Append(' ').Append(Tr.F("Diagnosis: {0}.", dx));

        // B — background
        var allergies = await _db.PatientAllergies.AsNoTracking().Where(x => x.PatientId == a.PatientId && x.IsActive)
            .OrderByDescending(x => x.Severity).Select(x => x.Substance).ToListAsync(ct);
        var orders = await _db.MedicationOrders.AsNoTracking()
            .Include(o => o.Administrations.Where(x => x.ScheduledFor >= start && x.ScheduledFor < nextEnd))
            .Where(o => o.AdmissionId == a.Id && o.Status == MedicationOrderStatus.Active)
            .OrderBy(o => o.DrugName).ToListAsync(ct);
        var background = new List<string>();
        if (!string.IsNullOrWhiteSpace(a.AdmissionReason)) background.Add(Tr.F("Reason for admission: {0}.", a.AdmissionReason.Trim()));
        if (!string.IsNullOrWhiteSpace(a.ChronicConditions)) background.Add(Tr.F("Chronic conditions: {0}.", a.ChronicConditions.Trim()));
        background.Add(allergies.Count > 0 ? Tr.F("Allergies: {0}.", string.Join(", ", allergies)) : Tr.T("No recorded allergies."));
        background.Add(orders.Count > 0
            ? Tr.F("Current therapy: {0}.", string.Join("; ", orders.Select(o =>
                $"{o.DrugName} {o.Dose} {Tr.T(o.Route)}{(o.IsPrn ? " " + Tr.T("as needed") : string.IsNullOrWhiteSpace(o.ScheduleTimes) ? "" : " " + o.ScheduleTimes)}")))
            : Tr.T("No active medication orders."));

        // A — assessment
        var vitals = await _db.VitalSigns.AsNoTracking().Where(v => v.PatientId == a.PatientId && v.RecordedAt >= a.AdmittedAt)
            .OrderByDescending(v => v.RecordedAt).FirstOrDefaultAsync(ct);
        var assessment = new List<string>();
        if (vitals is not null)
        {
            var parts = new List<string>();
            if (vitals.SystolicBp is int sys) parts.Add($"TA {sys}/{vitals.DiastolicBp?.ToString() ?? "-"}");
            if (vitals.HeartRate is int hr) parts.Add($"FZ {hr}");
            if (vitals.RespiratoryRate is int rr) parts.Add($"FR {rr}");
            if (vitals.SpO2 is int spo2) parts.Add($"SpO2 {spo2}%{(vitals.OnSupplementalOxygen ? " O2" : "")}");
            if (vitals.Temperature is decimal temp) parts.Add($"T {temp.ToString("0.0", CultureInfo.InvariantCulture)}°C");
            if (vitals.PainScore is int pain) parts.Add(Tr.F("pain {0}/10", pain));
            var news = vitals.News2Score is int n ? $"; NEWS2 {n} ({Tr.T(vitals.News2Risk ?? News2Risk.Low)})" : "";
            assessment.Add(Tr.F("Last vitals ({0}): {1}{2}.", Local(vitals.RecordedAt), string.Join(", ", parts), news));
        }
        else assessment.Add(Tr.T("No vitals recorded during this admission."));

        var slotsNow = NursingShiftHelpers.Slots(orders, start, end, tz).ToList();
        var notGiven = slotsNow.Where(s => s.Record is not null && s.Record.Status != AdministrationStatus.Given)
            .Select(s => $"{s.Order.DrugName} {Local(s.SlotUtc)} ({Tr.T(s.Record!.Status)})").ToList();
        var missing = slotsNow.Where(s => s.Record is null && s.SlotUtc < now.AddMinutes(-MarSchedule.DueWindowMinutes))
            .Select(s => $"{s.Order.DrugName} {Local(s.SlotUtc)}").ToList();
        if (notGiven.Count > 0) assessment.Add(Tr.F("Doses not given this shift: {0}.", string.Join(", ", notGiven)));
        if (missing.Count > 0) assessment.Add(Tr.F("Doses not recorded: {0}.", string.Join(", ", missing)));
        var lastNote = await _db.NursingNotes.AsNoTracking().Where(x => x.AdmissionId == a.Id && x.WrittenAt >= start)
            .OrderByDescending(x => x.WrittenAt).Select(x => x.Text).FirstOrDefaultAsync(ct);
        if (lastNote is not null) assessment.Add(Tr.F("Latest note: {0}", lastNote.Length > 300 ? lastNote[..299] + "…" : lastNote));

        // R — recommendation
        var open = await _db.NursingTasks.AsNoTracking()
            .Where(t => t.AdmissionId == a.Id && t.Status == NursingTaskStatus.Open && t.DueAt < nextEnd)
            .OrderBy(t => t.DueAt).ToListAsync(ct);
        var recommendation = new List<string>();
        var overdue = open.Where(t => t.DueAt < now).Select(t => $"{t.Title} ({Local(t.DueAt)})").ToList();
        var upcoming = open.Where(t => t.DueAt >= now).Select(t => $"{t.Title} ({Local(t.DueAt)})").ToList();
        if (overdue.Count > 0) recommendation.Add(Tr.F("Overdue tasks: {0}.", string.Join(", ", overdue)));
        if (upcoming.Count > 0) recommendation.Add(Tr.F("Tasks for the next shift: {0}.", string.Join(", ", upcoming)));
        var nextDoses = NursingShiftHelpers.Slots(orders, nextStart, nextEnd, tz).Where(s => s.Record is null)
            .OrderBy(s => s.SlotUtc).Select(s => $"{s.Order.DrugName} {Local(s.SlotUtc)}").ToList();
        if (nextDoses.Count > 0) recommendation.Add(Tr.F("Doses due next shift: {0}.", string.Join(", ", nextDoses)));
        if (vitals?.News2Risk is News2Risk.Medium or News2Risk.High)
            recommendation.Add(Tr.T("NEWS2 is raised: repeat vitals more often and inform the doctor of any worsening."));

        return new HandoverDraftDto(situation.ToString(), string.Join("\n", background), string.Join("\n", assessment), string.Join("\n", recommendation));
    }
}

/// <summary>Saves the current shift's handover. The author can correct it until the next nurse confirms it.</summary>
public sealed record SaveHandoverCommand(int AdmissionId, string Situation, string? Background, string? Assessment, string? Recommendation)
    : IRequest<NursingHandoverDto>;

public sealed class SaveHandoverCommandValidator : AbstractValidator<SaveHandoverCommand>
{
    public SaveHandoverCommandValidator()
    {
        RuleFor(x => x.AdmissionId).GreaterThan(0);
        RuleFor(x => x.Situation).NotEmpty().WithMessage("Describe the patient's situation.").MaximumLength(2000);
        RuleFor(x => x.Background).MaximumLength(4000);
        RuleFor(x => x.Assessment).MaximumLength(4000);
        RuleFor(x => x.Recommendation).MaximumLength(4000);
    }
}

public sealed class SaveHandoverCommandHandler : IRequestHandler<SaveHandoverCommand, NursingHandoverDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public SaveHandoverCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task<NursingHandoverDto> Handle(SaveHandoverCommand r, CancellationToken ct)
    {
        var admission = await CareHelpers.ActiveAdmissionAsync(_db, r.AdmissionId, ct);
        var (date, shift) = NursingShiftHelpers.Current(_clock);

        var h = await _db.NursingHandovers
            .Where(x => x.AdmissionId == admission.Id && x.ShiftDate == date && x.Shift == shift && x.AuthorUserId == _user.UserId)
            .OrderByDescending(x => x.WrittenAt).FirstOrDefaultAsync(ct);
        if (h is not null && h.AcknowledgedAt is not null)
            throw new InvalidOperationException("The next nurse already confirmed this handover; add a nursing note instead.");
        if (h is null)
        {
            h = new NursingHandover { AdmissionId = admission.Id, ShiftDate = date, Shift = shift, AuthorUserId = _user.UserId };
            _db.NursingHandovers.Add(h);
        }
        h.Situation = r.Situation.Trim();
        h.Background = Clean(r.Background);
        h.Assessment = Clean(r.Assessment);
        h.Recommendation = Clean(r.Recommendation);
        h.WrittenAt = _clock.UtcNow;
        h.AuthorName = _user.UserName;
        await _db.SaveChangesAsync(ct);
        return NursingShiftHelpers.ToDto(h, _user.UserId);
    }
}

/// <summary>The nurse taking over confirms they read the handover. One cannot confirm one's own handover.</summary>
public sealed record AcknowledgeHandoverCommand(int HandoverId) : IRequest<NursingHandoverDto>;

public sealed class AcknowledgeHandoverCommandHandler : IRequestHandler<AcknowledgeHandoverCommand, NursingHandoverDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public AcknowledgeHandoverCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<NursingHandoverDto> Handle(AcknowledgeHandoverCommand r, CancellationToken ct)
    {
        var h = await _db.NursingHandovers.FirstOrDefaultAsync(x => x.Id == r.HandoverId, ct)
                ?? throw new NotFoundException("Handover not found.");
        if (h.AcknowledgedAt is not null) throw new InvalidOperationException("This handover was already confirmed.");
        if (h.AuthorUserId is not null && h.AuthorUserId == _user.UserId)
            throw new InvalidOperationException("The nurse taking over confirms the handover, not its author.");
        h.AcknowledgedAt = _clock.UtcNow;
        h.AcknowledgedByUserId = _user.UserId;
        h.AcknowledgedByName = _user.UserName;
        await _db.SaveChangesAsync(ct);
        return NursingShiftHelpers.ToDto(h, _user.UserId);
    }
}

public sealed record GetHandoversQuery(int AdmissionId) : IRequest<IReadOnlyList<NursingHandoverDto>>;

public sealed class GetHandoversQueryHandler : IRequestHandler<GetHandoversQuery, IReadOnlyList<NursingHandoverDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetHandoversQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<IReadOnlyList<NursingHandoverDto>> Handle(GetHandoversQuery r, CancellationToken ct)
    {
        if (!await _db.Admissions.AnyAsync(a => a.Id == r.AdmissionId, ct)) throw new NotFoundException("Admission not found.");
        var rows = await _db.NursingHandovers.AsNoTracking().Where(h => h.AdmissionId == r.AdmissionId)
            .OrderByDescending(h => h.WrittenAt).Take(60).ToListAsync(ct);
        return rows.Select(h => NursingShiftHelpers.ToDto(h, _user.UserId)).ToList();
    }
}
