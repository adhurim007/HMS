using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Clinical;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Clinical;

public sealed class VitalSignsDto
{
    public int Id { get; init; }
    public int PatientId { get; init; }
    public int? VisitId { get; init; }
    public int? AdmissionId { get; init; }
    public DateTime RecordedAt { get; init; }
    public string? RecordedByName { get; init; }
    public int? RespiratoryRate { get; init; }
    public int? SpO2 { get; init; }
    public bool OnSupplementalOxygen { get; init; }
    public decimal? Temperature { get; init; }
    public int? SystolicBp { get; init; }
    public int? DiastolicBp { get; init; }
    public int? HeartRate { get; init; }
    public Consciousness Consciousness { get; init; }
    public decimal? WeightKg { get; init; }
    public decimal? HeightCm { get; init; }
    public decimal? Bmi { get; init; }
    public int? PainScore { get; init; }
    public decimal? BloodGlucose { get; init; }
    public string? Notes { get; init; }
    public int? News2Score { get; init; }
    public News2Risk? News2Risk { get; init; }

    internal static VitalSignsDto From(VitalSigns v) => new()
    {
        Id = v.Id, PatientId = v.PatientId, VisitId = v.VisitId, AdmissionId = v.AdmissionId,
        RecordedAt = v.RecordedAt, RecordedByName = v.RecordedByName,
        RespiratoryRate = v.RespiratoryRate, SpO2 = v.SpO2, OnSupplementalOxygen = v.OnSupplementalOxygen,
        Temperature = v.Temperature, SystolicBp = v.SystolicBp, DiastolicBp = v.DiastolicBp, HeartRate = v.HeartRate,
        Consciousness = v.Consciousness, WeightKg = v.WeightKg, HeightCm = v.HeightCm,
        Bmi = v.WeightKg is decimal w && v.HeightCm is decimal h && h > 0 ? Math.Round(w / (h / 100m * (h / 100m)), 1) : null,
        PainScore = v.PainScore, BloodGlucose = v.BloodGlucose, Notes = v.Notes,
        News2Score = v.News2Score, News2Risk = v.News2Risk
    };
}

public sealed record RecordVitalSignsCommand(
    int PatientId,
    int? VisitId,
    int? AdmissionId,
    DateTime? RecordedAt,
    int? RespiratoryRate,
    int? SpO2,
    bool OnSupplementalOxygen,
    decimal? Temperature,
    int? SystolicBp,
    int? DiastolicBp,
    int? HeartRate,
    Consciousness Consciousness,
    decimal? WeightKg,
    decimal? HeightCm,
    int? PainScore,
    decimal? BloodGlucose,
    string? Notes) : IRequest<VitalSignsDto>;

/// <summary>Physiologically plausible ranges: catches typos (e.g. 370 instead of 37.0) before they reach the chart.</summary>
public sealed class RecordVitalSignsCommandValidator : AbstractValidator<RecordVitalSignsCommand>
{
    public RecordVitalSignsCommandValidator()
    {
        RuleFor(x => x.PatientId).GreaterThan(0);
        RuleFor(x => x.RespiratoryRate).InclusiveBetween(1, 80).When(x => x.RespiratoryRate.HasValue);
        RuleFor(x => x.SpO2).InclusiveBetween(40, 100).When(x => x.SpO2.HasValue);
        RuleFor(x => x.Temperature).InclusiveBetween(25m, 45m).When(x => x.Temperature.HasValue)
            .WithMessage("Temperature must be between 25 and 45 °C.");
        RuleFor(x => x.SystolicBp).InclusiveBetween(40, 300).When(x => x.SystolicBp.HasValue);
        RuleFor(x => x.DiastolicBp).InclusiveBetween(20, 200).When(x => x.DiastolicBp.HasValue);
        RuleFor(x => x).Must(x => x.SystolicBp is null || x.DiastolicBp is null || x.SystolicBp > x.DiastolicBp)
            .WithMessage("Systolic pressure must be higher than diastolic.");
        RuleFor(x => x.HeartRate).InclusiveBetween(20, 250).When(x => x.HeartRate.HasValue);
        RuleFor(x => x.WeightKg).InclusiveBetween(0.3m, 400m).When(x => x.WeightKg.HasValue);
        RuleFor(x => x.HeightCm).InclusiveBetween(20m, 250m).When(x => x.HeightCm.HasValue);
        RuleFor(x => x.PainScore).InclusiveBetween(0, 10).When(x => x.PainScore.HasValue);
        RuleFor(x => x.BloodGlucose).InclusiveBetween(0.5m, 50m).When(x => x.BloodGlucose.HasValue);
        RuleFor(x => x.Consciousness).IsInEnum();
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x).Must(x =>
                x.RespiratoryRate.HasValue || x.SpO2.HasValue || x.Temperature.HasValue || x.SystolicBp.HasValue ||
                x.HeartRate.HasValue || x.WeightKg.HasValue || x.HeightCm.HasValue || x.PainScore.HasValue || x.BloodGlucose.HasValue)
            .WithMessage("Enter at least one measurement.");
    }
}

public sealed class RecordVitalSignsCommandHandler : IRequestHandler<RecordVitalSignsCommand, VitalSignsDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public RecordVitalSignsCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<VitalSignsDto> Handle(RecordVitalSignsCommand r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct))
            throw new NotFoundException("Patient not found.");

        // Link to the current admission automatically when none is given.
        var admissionId = r.AdmissionId ?? await _db.Admissions
            .Where(a => a.PatientId == r.PatientId && a.Status == Domain.Inpatient.AdmissionStatus.Admitted)
            .Select(a => (int?)a.Id)
            .FirstOrDefaultAsync(ct);

        var recordedAt = r.RecordedAt ?? _clock.UtcNow;
        if (recordedAt > _clock.UtcNow.AddMinutes(5))
            throw new InvalidOperationException("Observations cannot be recorded in the future.");

        var news2 = News2Calculator.Calculate(r.RespiratoryRate, r.SpO2, r.OnSupplementalOxygen, r.Temperature,
            r.SystolicBp, r.HeartRate, r.Consciousness);

        var vitals = new VitalSigns
        {
            PatientId = r.PatientId,
            VisitId = r.VisitId,
            AdmissionId = admissionId,
            RecordedAt = recordedAt,
            RecordedByName = _user.UserName,
            RespiratoryRate = r.RespiratoryRate,
            SpO2 = r.SpO2,
            OnSupplementalOxygen = r.OnSupplementalOxygen,
            Temperature = r.Temperature,
            SystolicBp = r.SystolicBp,
            DiastolicBp = r.DiastolicBp,
            HeartRate = r.HeartRate,
            Consciousness = r.Consciousness,
            WeightKg = r.WeightKg,
            HeightCm = r.HeightCm,
            PainScore = r.PainScore,
            BloodGlucose = r.BloodGlucose,
            Notes = r.Notes?.Trim(),
            News2Score = news2?.Score,
            News2Risk = news2?.Risk
        };

        _db.VitalSigns.Add(vitals);
        await _db.SaveChangesAsync(ct);
        return VitalSignsDto.From(vitals);
    }
}

public sealed record GetVitalSignsQuery(int PatientId, int Take = 50) : IRequest<IReadOnlyList<VitalSignsDto>>;

public sealed class GetVitalSignsQueryHandler : IRequestHandler<GetVitalSignsQuery, IReadOnlyList<VitalSignsDto>>
{
    private readonly IHrmsDbContext _db;

    public GetVitalSignsQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<VitalSignsDto>> Handle(GetVitalSignsQuery r, CancellationToken ct)
    {
        // VitalSigns are hospital-scoped through the patient by the global query filter.
        var rows = await _db.VitalSigns.AsNoTracking()
            .Where(v => v.PatientId == r.PatientId)
            .OrderByDescending(v => v.RecordedAt)
            .Take(Math.Clamp(r.Take, 1, 500))
            .ToListAsync(ct);
        return rows.Select(VitalSignsDto.From).ToList();
    }
}
