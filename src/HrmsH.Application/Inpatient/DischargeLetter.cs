using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Inpatient;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Inpatient;

public sealed record DischargeMedicationLine(string Drug, string Dose, string Route, string Schedule, string Period, string Status);

public sealed record DischargeLabLine(DateTime At, string Test, string Value, string? Unit, string? ReferenceRange, LaboratoryResultFlag Flag);

public sealed record DischargeLetterModel(
    DocumentHeader Header,
    DocumentPatient Patient,
    string? Gender,
    int AdmissionId,
    string Ward,
    string? AttendingDoctor,
    DateTime AdmittedAt,
    DateTime? DischargedAt,
    int LengthOfStayDays,
    string? AdmissionReason,
    string? AdmittingDiagnosis,
    string? AdmittingDiagnosisCode,
    string? DischargeDiagnosis,
    string? DischargeDiagnosisCode,
    string? ClinicalCourse,
    string? Disposition,
    string? FollowUp,
    string? Allergies,
    string? LastVitals,
    IReadOnlyList<DischargeMedicationLine> Medications,
    IReadOnlyList<DischargeLabLine> AbnormalLabs,
    bool IsDraft,
    DateTime PrintedAt,
    string? PrintedBy);

public interface IDischargeLetterRenderer
{
    byte[] RenderDischargeLetter(DischargeLetterModel model);
}

public sealed record GetDischargeLetterPdfQuery(int AdmissionId) : IRequest<PdfDocumentResult>;

/// <summary>
/// Discharge letter (epikriza): diagnoses with ICD-10 codes, clinical course, medication during the stay,
/// abnormal laboratory results, last vital signs and follow-up advice. Printed as DRAFT before discharge.
/// </summary>
public sealed class GetDischargeLetterPdfQueryHandler : IRequestHandler<GetDischargeLetterPdfQuery, PdfDocumentResult>
{
    private readonly IHrmsDbContext _db;
    private readonly IDischargeLetterRenderer _renderer;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public GetDischargeLetterPdfQueryHandler(IHrmsDbContext db, IDischargeLetterRenderer renderer, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _renderer = renderer;
        _user = user;
        _clock = clock;
    }

    public async Task<PdfDocumentResult> Handle(GetDischargeLetterPdfQuery r, CancellationToken ct)
    {
        var a = await _db.Admissions.AsNoTracking()
            .Where(x => x.Id == r.AdmissionId)
            .Select(x => new
            {
                x.Id, x.PatientId, x.FacilityId, x.AdmittedAt, x.DischargedAt, x.Status, x.Disposition,
                x.AdmissionReason, x.AdmittingDiagnosis, x.AdmittingDiagnosisCode,
                x.DischargeDiagnosis, x.DischargeDiagnosisCode, x.DischargeSummary, x.FollowUpInstructions,
                Ward = _db.Wards.Where(w => w.Id == x.WardId).Select(w => w.Name).FirstOrDefault(),
                Bed = _db.Beds.Where(b => b.Id == x.BedId).Select(b => b.Code).FirstOrDefault(),
                Doctor = _db.StaffMembers.Where(s => s.Id == x.AttendingDoctorId).Select(s => s.FullName).FirstOrDefault(),
                x.Patient.FullName, x.Patient.MedicalRecordNumber, x.Patient.Phone, x.Patient.DateOfBirth,
                x.Patient.Gender, x.Patient.Allergies, x.Patient.HospitalId
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Admission not found.");

        var tz = _clock.LocalTimeZone;
        DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz);
        var end = a.DischargedAt ?? _clock.UtcNow;

        var codes = new[] { a.AdmittingDiagnosisCode, a.DischargeDiagnosisCode }.Where(c => c != null).ToList();
        var titles = await _db.Icd10Codes.AsNoTracking().Where(c => codes.Contains(c.Code)).ToDictionaryAsync(c => c.Code, c => c.Title, ct);
        string? WithTitle(string? text, string? code) =>
            text ?? (code is not null && titles.TryGetValue(code, out var t) ? t : null);

        var orders = await _db.MedicationOrders.AsNoTracking()
            .Where(o => o.AdmissionId == a.Id)
            .OrderBy(o => o.StartAt)
            .ToListAsync(ct);
        var meds = orders.Select(o => new DischargeMedicationLine(
            o.DrugName, o.Dose, o.Route.ToString(), o.IsPrn ? "as needed" : (o.ScheduleTimes ?? ""),
            $"{Local(o.StartAt):dd.MM} – {(o.StoppedAt is DateTime s ? Local(s).ToString("dd.MM") : "ongoing")}",
            o.Status.ToString())).ToList();

        var labs = await _db.LaboratoryResults.AsNoTracking()
            .Where(x => x.LaboratoryOrderItem.LaboratoryOrder.PatientId == a.PatientId &&
                        x.EnteredAt >= a.AdmittedAt && x.EnteredAt <= end &&
                        x.Flag != LaboratoryResultFlag.Normal)
            .OrderBy(x => x.EnteredAt)
            .Select(x => new DischargeLabLine(x.EnteredAt, x.LaboratoryOrderItem.DiagnosticTest.Name, x.Value, x.Unit, x.ReferenceRange, x.Flag))
            .Take(40)
            .ToListAsync(ct);
        labs = labs.Select(l => l with { At = Local(l.At) }).ToList();

        var vitals = await _db.VitalSigns.AsNoTracking()
            .Where(v => v.PatientId == a.PatientId && v.RecordedAt >= a.AdmittedAt && v.RecordedAt <= end)
            .OrderByDescending(v => v.RecordedAt)
            .FirstOrDefaultAsync(ct);
        string? lastVitals = vitals is null ? null : string.Join(" · ", new[]
        {
            vitals.SystolicBp is int s1 ? $"BP {s1}/{vitals.DiastolicBp?.ToString() ?? "?"} mmHg" : null,
            vitals.HeartRate is int hr ? $"HR {hr}/min" : null,
            vitals.Temperature is decimal t ? $"T {t:0.0} °C" : null,
            vitals.SpO2 is int sp ? $"SpO₂ {sp}%" : null,
            vitals.RespiratoryRate is int rr ? $"RR {rr}/min" : null,
            vitals.News2Score is int n ? $"NEWS2 {n}" : null,
        }.Where(x => x != null)) + $" ({Local(vitals.RecordedAt):dd.MM.yyyy HH:mm})";

        string? facilityName = null;
        var hospitalId = a.HospitalId;
        var facility = await _db.Facilities.AsNoTracking().Where(f => f.Id == a.FacilityId).Select(f => new { f.Name, f.HospitalId }).FirstOrDefaultAsync(ct);
        facilityName = facility?.Name;
        hospitalId ??= facility?.HospitalId;
        var hospital = hospitalId is int hid
            ? await _db.Hospitals.AsNoTracking().Where(h => h.Id == hid).Select(h => new { h.Name, h.Address }).FirstOrDefaultAsync(ct)
            : null;

        var model = new DischargeLetterModel(
            new DocumentHeader(hospital?.Name ?? "Hospital", hospital?.Address, facilityName),
            new DocumentPatient(a.FullName, a.MedicalRecordNumber, a.Phone, a.DateOfBirth),
            a.Gender.ToString(),
            a.Id,
            $"{a.Ward} · bed {a.Bed}",
            a.Doctor,
            Local(a.AdmittedAt),
            a.DischargedAt is DateTime d ? Local(d) : null,
            InpatientHelpers.Nights(a.AdmittedAt, end, tz),
            a.AdmissionReason,
            WithTitle(a.AdmittingDiagnosis, a.AdmittingDiagnosisCode),
            a.AdmittingDiagnosisCode,
            WithTitle(a.DischargeDiagnosis, a.DischargeDiagnosisCode),
            a.DischargeDiagnosisCode,
            a.DischargeSummary,
            a.Disposition switch
            {
                DischargeDisposition.Home => "Discharged home",
                DischargeDisposition.TransferredToOtherHospital => "Transferred to another hospital",
                DischargeDisposition.AgainstMedicalAdvice => "Left against medical advice",
                DischargeDisposition.Deceased => "Deceased",
                _ => null
            },
            a.FollowUpInstructions,
            a.Allergies,
            lastVitals,
            meds,
            labs,
            IsDraft: a.Status != AdmissionStatus.Discharged,
            Local(_clock.UtcNow),
            _user.UserName);

        return new PdfDocumentResult($"Discharge-{a.Id:D6}.pdf", _renderer.RenderDischargeLetter(model));
    }
}
