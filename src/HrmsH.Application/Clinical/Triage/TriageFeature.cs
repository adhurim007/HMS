using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Queue;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Clinical.Triage;

public sealed record TriageFindingDto(TriageLevel Level, string Reason);

public sealed record TriageSuggestionDto(TriageLevel Level, int TargetMinutes, int? News2Score, IReadOnlyList<TriageFindingDto> Findings);

public sealed record TriageAssessmentDto(
    int Id, int PatientId, int? QueueTicketId, int? VitalSignsId, DateTime AssessedAt, string? AssessedByName,
    string ChiefComplaint, IReadOnlyList<TriageSign> Signs, TriageLevel SuggestedLevel, TriageLevel Level, int TargetMinutes,
    string? OverrideReason, string? Notes);

/// <summary>What the triage nurse measured and ticked (shared by the live suggestion and the saved assessment).</summary>
public sealed record TriageInput(
    int? RespiratoryRate, int? SpO2, bool OnSupplementalOxygen, decimal? Temperature, int? SystolicBp, int? DiastolicBp,
    int? HeartRate, Consciousness Consciousness, int? PainScore, decimal? BloodGlucose, IReadOnlyList<TriageSign>? Signs);

public static class TriageMapping
{
    /// <summary>Danger-sign labels in English (translated with Tr.T).</summary>
    private static readonly Dictionary<TriageSign, string> SignLabels = new()
    {
        [TriageSign.AirwayCompromise] = "Airway compromise",
        [TriageSign.NotBreathing] = "Not breathing adequately",
        [TriageSign.Shock] = "Signs of shock",
        [TriageSign.ActiveSeizure] = "Active seizure",
        [TriageSign.MajorHaemorrhage] = "Uncontrolled major bleeding",
        [TriageSign.ChestPain] = "Chest pain",
        [TriageSign.StrokeSigns] = "Signs of stroke (face, arm, speech)",
        [TriageSign.SevereBreathingDifficulty] = "Severe shortness of breath",
        [TriageSign.AlteredConsciousness] = "Altered consciousness",
        [TriageSign.PoisoningOrOverdose] = "Poisoning or overdose",
        [TriageSign.SevereAllergicReaction] = "Severe allergic reaction",
        [TriageSign.PregnancyWithBleeding] = "Pregnancy with bleeding or pain",
        [TriageSign.ModerateBreathingDifficulty] = "Moderate shortness of breath",
        [TriageSign.PersistentVomiting] = "Persistent vomiting",
        [TriageSign.DehydrationSigns] = "Signs of dehydration",
        [TriageSign.HeadInjury] = "Head injury",
        [TriageSign.MinorInjury] = "Minor injury",
        [TriageSign.MinorIllness] = "Minor illness",
        [TriageSign.AdministrativeOrRepeatPrescription] = "Administrative visit or repeat prescription",
    };

    public static string Label(TriageSign s) => Tr.T(SignLabels.GetValueOrDefault(s, s.ToString()));

    public static TriageSuggestionDto ToDto(TriageSuggestion s) => new(
        s.Level, TriageRules.TargetMinutes(s.Level), s.News2Score,
        s.Findings.Select(f => new TriageFindingDto(f.Level,
            Enum.TryParse<TriageSign>(f.Reason, out var sign) ? Label(sign) : Tr.T(f.Reason))).ToList());

    public static TriageObservations Observations(TriageInput i, int? ageInMonths) => new(
        i.RespiratoryRate, i.SpO2, i.OnSupplementalOxygen, i.Temperature, i.SystolicBp, i.HeartRate, i.Consciousness,
        i.PainScore, i.BloodGlucose, ageInMonths);

    public static int? AgeInMonths(DateTime? birthDate, DateTime todayUtc) =>
        birthDate is { } b ? (todayUtc.Year - b.Year) * 12 + todayUtc.Month - b.Month - (todayUtc.Day < b.Day ? 1 : 0) : null;

    public static IReadOnlyList<TriageSign> ParseSigns(string? csv) =>
        string.IsNullOrWhiteSpace(csv) ? [] :
        csv.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => Enum.TryParse<TriageSign>(x.Trim(), out var s) ? (TriageSign?)s : null)
            .Where(s => s.HasValue).Select(s => s!.Value).ToList();

    public static TriageAssessmentDto ToDto(TriageAssessment a) => new(
        a.Id, a.PatientId, a.QueueTicketId, a.VitalSignsId, a.AssessedAt, a.AssessedByName, a.ChiefComplaint, ParseSigns(a.Signs),
        a.SuggestedLevel, a.Level, TriageRules.TargetMinutes(a.Level), a.OverrideReason, a.Notes);
}

internal static class TriageInputRules
{
    /// <summary>Same plausible ranges as the vital-signs chart.</summary>
    public static void Apply<T>(AbstractValidator<T> v, Func<T, TriageInput> input)
    {
        v.RuleFor(x => input(x).RespiratoryRate).InclusiveBetween(1, 80).When(x => input(x).RespiratoryRate.HasValue).OverridePropertyName("RespiratoryRate");
        v.RuleFor(x => input(x).SpO2).InclusiveBetween(40, 100).When(x => input(x).SpO2.HasValue).OverridePropertyName("SpO2");
        v.RuleFor(x => input(x).Temperature).InclusiveBetween(25m, 45m).When(x => input(x).Temperature.HasValue).OverridePropertyName("Temperature");
        v.RuleFor(x => input(x).SystolicBp).InclusiveBetween(40, 300).When(x => input(x).SystolicBp.HasValue).OverridePropertyName("SystolicBp");
        v.RuleFor(x => input(x).DiastolicBp).InclusiveBetween(20, 200).When(x => input(x).DiastolicBp.HasValue).OverridePropertyName("DiastolicBp");
        v.RuleFor(x => input(x).HeartRate).InclusiveBetween(20, 250).When(x => input(x).HeartRate.HasValue).OverridePropertyName("HeartRate");
        v.RuleFor(x => input(x).PainScore).InclusiveBetween(0, 10).When(x => input(x).PainScore.HasValue).OverridePropertyName("PainScore");
        v.RuleFor(x => input(x).BloodGlucose).InclusiveBetween(0.5m, 50m).When(x => input(x).BloodGlucose.HasValue).OverridePropertyName("BloodGlucose");
        v.RuleFor(x => input(x).Consciousness).IsInEnum().OverridePropertyName("Consciousness");
        v.RuleForEach(x => input(x).Signs ?? Array.Empty<TriageSign>()).IsInEnum().OverridePropertyName("Signs");
    }
}

// ───────────────────────────── queries ─────────────────────────────

/// <summary>Live suggestion while the triage form is filled in (nothing is saved).</summary>
public sealed record SuggestTriageQuery(int? PatientId, TriageInput Input) : IRequest<TriageSuggestionDto>;

public sealed class SuggestTriageQueryValidator : AbstractValidator<SuggestTriageQuery>
{
    public SuggestTriageQueryValidator() => TriageInputRules.Apply(this, x => x.Input);
}

public sealed class SuggestTriageQueryHandler : IRequestHandler<SuggestTriageQuery, TriageSuggestionDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public SuggestTriageQueryHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<TriageSuggestionDto> Handle(SuggestTriageQuery r, CancellationToken ct)
    {
        DateTime? dob = r.PatientId is int id ? await _db.Patients.Where(p => p.Id == id).Select(p => p.DateOfBirth).FirstOrDefaultAsync(ct) : null;
        var suggestion = TriageRules.Suggest(TriageMapping.Observations(r.Input, TriageMapping.AgeInMonths(dob, _clock.UtcNow)), r.Input.Signs ?? []);
        return TriageMapping.ToDto(suggestion);
    }
}

/// <summary>The patient's latest triage assessments, newest first.</summary>
public sealed record GetPatientTriageQuery(int PatientId, int Take = 10) : IRequest<IReadOnlyList<TriageAssessmentDto>>;

public sealed class GetPatientTriageQueryHandler : IRequestHandler<GetPatientTriageQuery, IReadOnlyList<TriageAssessmentDto>>
{
    private readonly IHrmsDbContext _db;
    public GetPatientTriageQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<TriageAssessmentDto>> Handle(GetPatientTriageQuery r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException(Tr.T("Patient not found."));
        var rows = await _db.TriageAssessments.AsNoTracking().Where(a => a.PatientId == r.PatientId)
            .OrderByDescending(a => a.AssessedAt).Take(Math.Clamp(r.Take, 1, 100)).ToListAsync(ct);
        return rows.Select(TriageMapping.ToDto).ToList();
    }
}

// ───────────────────────────── command ─────────────────────────────

/// <summary>
/// Triage of a patient waiting in the queue: records the observations on the vital-signs chart, saves the assessment and
/// moves the ticket to its colour band. A level less urgent than the suggested one needs a reason.
/// </summary>
public sealed record TriageQueueTicketCommand(
    int TicketId, string ChiefComplaint, TriageInput Input, TriageLevel? Level, string? OverrideReason, string? Notes)
    : IRequest<TriageAssessmentDto>;

public sealed class TriageQueueTicketCommandValidator : AbstractValidator<TriageQueueTicketCommand>
{
    public TriageQueueTicketCommandValidator()
    {
        RuleFor(x => x.TicketId).GreaterThan(0);
        RuleFor(x => x.ChiefComplaint).NotEmpty().WithMessage(Tr.T("Write the main complaint.")).MaximumLength(500);
        RuleFor(x => x.Level).IsInEnum().When(x => x.Level.HasValue);
        RuleFor(x => x.OverrideReason).MaximumLength(500);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x).Must(x => x.Input.SystolicBp is null || x.Input.DiastolicBp is null || x.Input.SystolicBp > x.Input.DiastolicBp)
            .WithMessage(Tr.T("Systolic pressure must be higher than diastolic."));
        TriageInputRules.Apply(this, x => x.Input);
    }
}

public sealed class TriageQueueTicketCommandHandler : IRequestHandler<TriageQueueTicketCommand, TriageAssessmentDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public TriageQueueTicketCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _db = db; _user = user; _clock = clock;
    }

    public async Task<TriageAssessmentDto> Handle(TriageQueueTicketCommand r, CancellationToken ct)
    {
        var ticket = await _db.QueueTickets.FirstOrDefaultAsync(t => t.Id == r.TicketId, ct)
            ?? throw new NotFoundException(Tr.T("Queue ticket not found."));
        if (ticket.Status is QueueTicketStatus.Completed or QueueTicketStatus.Cancelled or QueueTicketStatus.NoShow)
            throw new InvalidOperationException(Tr.T("This ticket is closed and can no longer be triaged."));

        var dob = await _db.Patients.Where(p => p.Id == ticket.PatientId).Select(p => p.DateOfBirth).FirstOrDefaultAsync(ct);
        var i = r.Input;
        var signs = (i.Signs ?? []).Distinct().ToList();
        var suggestion = TriageRules.Suggest(TriageMapping.Observations(i, TriageMapping.AgeInMonths(dob, _clock.UtcNow)), signs);

        var level = r.Level ?? suggestion.Level;
        var reason = string.IsNullOrWhiteSpace(r.OverrideReason) ? null : r.OverrideReason.Trim();
        if (level > suggestion.Level && reason is null)
            throw new InvalidOperationException(Tr.F("The findings suggest {0}. Write a reason to choose a less urgent level.", Tr.T(suggestion.Level)));
        if (level == suggestion.Level) reason = null;

        VitalSigns? vitals = null;
        if (i.RespiratoryRate.HasValue || i.SpO2.HasValue || i.Temperature.HasValue || i.SystolicBp.HasValue || i.HeartRate.HasValue ||
            i.PainScore.HasValue || i.BloodGlucose.HasValue)
        {
            var news2 = News2Calculator.Calculate(i.RespiratoryRate, i.SpO2, i.OnSupplementalOxygen, i.Temperature, i.SystolicBp, i.HeartRate, i.Consciousness);
            vitals = new VitalSigns
            {
                PatientId = ticket.PatientId, RecordedAt = _clock.UtcNow, RecordedByName = _user.UserName,
                RespiratoryRate = i.RespiratoryRate, SpO2 = i.SpO2, OnSupplementalOxygen = i.OnSupplementalOxygen, Temperature = i.Temperature,
                SystolicBp = i.SystolicBp, DiastolicBp = i.DiastolicBp, HeartRate = i.HeartRate, Consciousness = i.Consciousness,
                PainScore = i.PainScore, BloodGlucose = i.BloodGlucose, Notes = Tr.T("Triage"),
                News2Score = news2?.Score, News2Risk = news2?.Risk
            };
            _db.VitalSigns.Add(vitals);
            await _db.SaveChangesAsync(ct);
        }

        var assessment = new TriageAssessment
        {
            PatientId = ticket.PatientId, QueueTicketId = ticket.Id, VitalSignsId = vitals?.Id,
            AssessedAt = _clock.UtcNow, AssessedByName = _user.UserName,
            ChiefComplaint = r.ChiefComplaint.Trim(), Signs = signs.Count == 0 ? null : string.Join(',', signs),
            SuggestedLevel = suggestion.Level, Level = level, OverrideReason = reason, Notes = r.Notes?.Trim()
        };
        _db.TriageAssessments.Add(assessment);
        ticket.TriageLevel = level;
        ticket.TriagedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(ct);
        return TriageMapping.ToDto(assessment);
    }
}
