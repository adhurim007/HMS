using HrmsH.Application.Abstractions;
using HrmsH.Application.Clinical.Allergies;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Inpatient;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Summary;

// Everything a clinician needs at a glance on one page: who the patient is, what they are allergic to,
// what they are treated for, what they take now, and the latest visits, results and vital signs.

public sealed record SummaryAllergyDto(int Id, string Substance, AllergyCategory Category, AllergySeverity Severity, string? Reaction);

/// <summary>A diagnosis seen in the last 12 months (visits and stays), with how often and when last.</summary>
public sealed record SummaryDiagnosisDto(string? Code, string Text, DateTime LastSeenAt, int Times, string Source);

/// <summary>A medicine the patient takes now: from a prescription of the last 30 days, or an active ward order.</summary>
public sealed record SummaryMedicationDto(string Medicine, string? Dose, string? Frequency, string? Duration, DateTime Since,
    string? PrescribedBy, string Source, string? Status);

public sealed record SummaryVisitDto(int Id, DateTime At, string? Doctor, string? ChiefComplaint, string? DiagnosisCode, string? Diagnosis);

public sealed record SummaryLabResultDto(int OrderId, DateTime At, string Test, string Value, string? Unit, string? ReferenceRange,
    LaboratoryResultFlag Flag, bool Validated);

public sealed record SummaryVitalsDto(DateTime RecordedAt, int? SystolicBp, int? DiastolicBp, int? HeartRate, int? RespiratoryRate, int? SpO2,
    decimal? Temperature, decimal? WeightKg, decimal? HeightCm, decimal? BloodGlucose, int? PainScore, int? News2Score, News2Risk? News2Risk);

public sealed record SummaryAppointmentDto(int Id, DateTime Start, string? Doctor, AppointmentStatus Status, string? Reason);

public sealed record SummaryAdmissionDto(int Id, DateTime AdmittedAt, string? Ward, string? Bed, string? Diagnosis, string? AttendingDoctor);

public sealed class PatientSummaryDto
{
    public int PatientId { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string MedicalRecordNumber { get; init; } = string.Empty;
    public DateTime? DateOfBirth { get; init; }
    public int? AgeYears { get; init; }
    public Gender Gender { get; init; }
    public string? BloodGroup { get; init; }
    public string? ChronicConditions { get; init; }
    /// <summary>Old free-text allergies, shown until they are moved to the structured list.</summary>
    public string? LegacyAllergies { get; init; }

    public IReadOnlyList<SummaryAllergyDto> Allergies { get; init; } = [];
    public IReadOnlyList<SummaryDiagnosisDto> Diagnoses { get; init; } = [];
    public IReadOnlyList<SummaryMedicationDto> Medications { get; init; } = [];
    public IReadOnlyList<SummaryVisitDto> RecentVisits { get; init; } = [];
    public IReadOnlyList<SummaryLabResultDto> RecentResults { get; init; } = [];
    public SummaryVitalsDto? LatestVitals { get; init; }
    public SummaryVitalsDto? PreviousVitals { get; init; }
    public IReadOnlyList<SummaryAppointmentDto> UpcomingAppointments { get; init; } = [];
    public SummaryAdmissionDto? ActiveAdmission { get; init; }
    public int OpenCriticalValues { get; init; }
}

public sealed record GetPatientSummaryQuery(int PatientId) : IRequest<PatientSummaryDto>;

public sealed class GetPatientSummaryQueryHandler : IRequestHandler<GetPatientSummaryQuery, PatientSummaryDto>
{
    public const int DiagnosisMonths = 12;
    public const int RecentVisitCount = 5;
    public const int RecentResultCount = 12;

    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public GetPatientSummaryQueryHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<PatientSummaryDto> Handle(GetPatientSummaryQuery r, CancellationToken ct)
    {
        var p = await _db.Patients.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.PatientId, ct)
                ?? throw new NotFoundException("Patient not found.");
        var now = _clock.UtcNow;
        var staff = _db.StaffMembers.AsNoTracking();

        var allergies = await _db.PatientAllergies.AsNoTracking()
            .Where(a => a.PatientId == p.Id && a.IsActive)
            .OrderByDescending(a => a.Severity).ThenBy(a => a.Substance)
            .Select(a => new SummaryAllergyDto(a.Id, a.Substance, a.Category, a.Severity, a.Reaction))
            .ToListAsync(ct);

        // Diagnoses of the last year, from visits and from stays (admitting / discharge diagnosis).
        var since = now.AddMonths(-DiagnosisMonths);
        var visitDx = await _db.Visits.AsNoTracking()
            .Where(v => v.PatientId == p.Id && v.VisitDate >= since && (v.Diagnosis != null || v.DiagnosisCode != null))
            .Select(v => new { v.DiagnosisCode, v.Diagnosis, At = v.VisitDate })
            .ToListAsync(ct);
        var stayDx = await _db.Admissions.AsNoTracking()
            .Where(a => a.PatientId == p.Id && a.AdmittedAt >= since)
            .Select(a => new { a.AdmittingDiagnosisCode, a.AdmittingDiagnosis, a.DischargeDiagnosisCode, a.DischargeDiagnosis, a.AdmittedAt, a.DischargedAt })
            .ToListAsync(ct);
        var dxRows = visitDx.Select(v => (Code: v.DiagnosisCode, Text: v.Diagnosis, v.At, Source: "visit"))
            .Concat(stayDx.Select(a => (Code: a.AdmittingDiagnosisCode, Text: a.AdmittingDiagnosis, At: a.AdmittedAt, Source: "admission")))
            .Concat(stayDx.Where(a => a.DischargeDiagnosis != null || a.DischargeDiagnosisCode != null)
                .Select(a => (Code: a.DischargeDiagnosisCode, Text: a.DischargeDiagnosis, At: a.DischargedAt ?? a.AdmittedAt, Source: "admission")))
            .Where(x => !string.IsNullOrWhiteSpace(x.Code) || !string.IsNullOrWhiteSpace(x.Text))
            .ToList();
        var diagnoses = dxRows
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Code) ? "t:" + x.Text!.Trim().ToLowerInvariant() : "c:" + x.Code!.Trim().ToUpperInvariant())
            .Select(g =>
            {
                var last = g.OrderByDescending(x => x.At).First();
                var text = g.OrderByDescending(x => x.At).Select(x => x.Text).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? last.Code!;
                return new SummaryDiagnosisDto(last.Code?.Trim(), text.Trim(), last.At, g.Count(), last.Source);
            })
            .OrderByDescending(d => d.LastSeenAt)
            .Take(15)
            .ToList();

        // Current therapy: the same definition the safety check uses.
        var rxSince = now.AddDays(-MedicationSafety.CurrentTherapyDays);
        var rx = await _db.PrescriptionItems.AsNoTracking()
            .Where(i => i.Prescription.PatientId == p.Id && i.Prescription.Status != PrescriptionStatus.Cancelled && i.Prescription.CreatedAt >= rxSince)
            .Select(i => new
            {
                i.ProductName, i.Dosage, i.Frequency, i.Duration, i.Prescription.CreatedAt, i.Prescription.Status,
                Doctor = staff.Where(s => s.Id == i.Prescription.DoctorId).Select(s => s.FullName).FirstOrDefault()
            })
            .ToListAsync(ct);
        var ward = await _db.MedicationOrders.AsNoTracking()
            .Where(o => o.Admission.PatientId == p.Id && o.Status == MedicationOrderStatus.Active && o.Admission.DischargedAt == null)
            .Select(o => new { o.DrugName, o.Dose, o.ScheduleTimes, o.IsPrn, o.Route, o.StartAt, o.OrderedByName })
            .ToListAsync(ct);
        var medications = ward
            .Select(o => new SummaryMedicationDto(o.DrugName, o.Dose, o.IsPrn ? "PRN" : o.ScheduleTimes, null, o.StartAt, o.OrderedByName, "ward", o.Route.ToString()))
            .Concat(rx.OrderByDescending(x => x.CreatedAt)
                .Select(x => new SummaryMedicationDto(x.ProductName, x.Dosage, x.Frequency, x.Duration, x.CreatedAt, x.Doctor, "prescription", x.Status.ToString())))
            .ToList();

        var visits = await _db.Visits.AsNoTracking()
            .Where(v => v.PatientId == p.Id)
            .OrderByDescending(v => v.VisitDate).Take(RecentVisitCount)
            .Select(v => new SummaryVisitDto(v.Id, v.VisitDate, staff.Where(s => s.Id == v.DoctorId).Select(s => s.FullName).FirstOrDefault(),
                v.ChiefComplaint, v.DiagnosisCode, v.Diagnosis))
            .ToListAsync(ct);

        var results = await _db.LaboratoryResults.AsNoTracking()
            .Where(x => x.LaboratoryOrderItem.LaboratoryOrder.PatientId == p.Id
                        && x.LaboratoryOrderItem.LaboratoryOrder.Status != LaboratoryOrderStatus.Cancelled)
            .OrderByDescending(x => x.EnteredAt).Take(RecentResultCount)
            .Select(x => new SummaryLabResultDto(x.LaboratoryOrderItem.LaboratoryOrderId, x.EnteredAt, x.LaboratoryOrderItem.DiagnosticTest.Name,
                x.Value, x.Unit, x.ReferenceRange, x.Flag, x.LaboratoryOrderItem.LaboratoryOrder.ValidatedAt != null))
            .ToListAsync(ct);

        var vitals = await _db.VitalSigns.AsNoTracking()
            .Where(v => v.PatientId == p.Id)
            .OrderByDescending(v => v.RecordedAt).Take(2)
            .Select(v => new SummaryVitalsDto(v.RecordedAt, v.SystolicBp, v.DiastolicBp, v.HeartRate, v.RespiratoryRate, v.SpO2, v.Temperature,
                v.WeightKg, v.HeightCm, v.BloodGlucose, v.PainScore, v.News2Score, v.News2Risk))
            .ToListAsync(ct);

        var appointments = await _db.Appointments.AsNoTracking()
            .Where(a => a.PatientId == p.Id && a.ScheduledStart >= now
                        && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.NoShow && a.Status != AppointmentStatus.Completed)
            .OrderBy(a => a.ScheduledStart).Take(3)
            .Select(a => new SummaryAppointmentDto(a.Id, a.ScheduledStart, staff.Where(s => s.Id == a.DoctorId).Select(s => s.FullName).FirstOrDefault(),
                a.Status, a.Reason))
            .ToListAsync(ct);

        var admission = await _db.Admissions.AsNoTracking()
            .Where(a => a.PatientId == p.Id && a.Status == AdmissionStatus.Admitted)
            .OrderByDescending(a => a.AdmittedAt)
            .Select(a => new SummaryAdmissionDto(a.Id, a.AdmittedAt,
                _db.Wards.Where(w => w.Id == a.WardId).Select(w => w.Name).FirstOrDefault(),
                _db.Beds.Where(b => b.Id == a.BedId).Select(b => b.Code).FirstOrDefault(),
                a.AdmittingDiagnosis,
                staff.Where(s => s.Id == a.AttendingDoctorId).Select(s => s.FullName).FirstOrDefault()))
            .FirstOrDefaultAsync(ct);

        var openCritical = await _db.LabCriticalAlerts.CountAsync(a => a.PatientId == p.Id && a.AcknowledgedAt == null, ct);

        return new PatientSummaryDto
        {
            PatientId = p.Id,
            FullName = p.FullName,
            MedicalRecordNumber = p.MedicalRecordNumber,
            DateOfBirth = p.DateOfBirth,
            AgeYears = AgeOn(p.DateOfBirth, now),
            Gender = p.Gender,
            BloodGroup = p.BloodGroup,
            ChronicConditions = p.ChronicConditions,
            LegacyAllergies = string.IsNullOrWhiteSpace(p.Allergies) ? null : p.Allergies.Trim(),
            Allergies = allergies,
            Diagnoses = diagnoses,
            Medications = medications,
            RecentVisits = visits,
            RecentResults = results,
            LatestVitals = vitals.ElementAtOrDefault(0),
            PreviousVitals = vitals.ElementAtOrDefault(1),
            UpcomingAppointments = appointments,
            ActiveAdmission = admission,
            OpenCriticalValues = openCritical,
        };
    }

    public static int? AgeOn(DateTime? birth, DateTime on)
    {
        if (birth is not { } b) return null;
        var age = on.Year - b.Year;
        if (on.Date < b.Date.AddYears(age)) age--;
        return Math.Max(0, age);
    }
}
