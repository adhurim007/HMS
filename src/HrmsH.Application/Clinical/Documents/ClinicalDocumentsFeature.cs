using System.Security.Cryptography;
using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Common.Security;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Staff;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Clinical.Documents;

// ───────────────────────────── DTOs ─────────────────────────────

public sealed record MedicalCertificateDto(
    int Id, string Number, int PatientId, int? VisitId, int DoctorId, string? DoctorName, MedicalCertificateType Type,
    DateTime IssuedAt, DateTime ValidFrom, DateTime? ValidTo, int? Days, string? DiagnosisCode, string? Diagnosis, bool ShowDiagnosis,
    string? Recommendation, ClinicalDocumentStatus Status, string? CancelReason, string VerificationCode);

public sealed record ReferralDto(
    int Id, string Number, int PatientId, int? VisitId, int DoctorId, string? DoctorName, string ToSpecialty, string? ToInstitution,
    string? ToDoctor, ReferralUrgency Urgency, string Reason, string? ClinicalSummary, string? DiagnosisCode, string? Diagnosis,
    DateTime IssuedAt, ReferralStatus Status, DateTime? StatusChangedAt, string? StatusNote, string VerificationCode);

public sealed record PatientClinicalDocumentsDto(IReadOnlyList<MedicalCertificateDto> Certificates, IReadOnlyList<ReferralDto> Referrals);

/// <summary>What the public verification page shows: enough to trust the paper, no medical details.</summary>
public sealed record DocumentVerificationDto(
    string Kind, string Number, bool IsValid, string StatusText, DateTime IssuedAt, DateTime? ValidFrom, DateTime? ValidTo,
    string PatientInitials, int? PatientBirthYear, string? DoctorName, string? HospitalName);

public enum ClinicalDocumentKind { Certificate, Referral }

internal static class ClinicalDocs
{
    /// <summary>10 characters without look-alikes; printed as XXXXX-XXXXX.</summary>
    public static string NewVerificationCode()
    {
        const string alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        Span<char> c = stackalloc char[10];
        for (var i = 0; i < c.Length; i++) c[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        return $"{new string(c[..5])}-{new string(c[5..])}";
    }

    public static string Normalize(string code) =>
        new string((code ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray()) is { Length: 10 } s ? $"{s[..5]}-{s[5..]}" : "";

    public static int? Days(DateTime from, DateTime? to) => to is DateTime t ? (int)(t.Date - from.Date).TotalDays + 1 : null;

    /// <summary>Only doctors issue clinical documents; the issuing doctor is the signed-in one.</summary>
    public static async Task<int> RequireDoctorAsync(IHrmsDbContext db, ICurrentClinician clinician, CancellationToken ct)
    {
        var me = await clinician.GetAsync(ct) ?? throw new ForbiddenAccessException(Tr.T("Only doctors can issue medical documents."));
        if (!await db.StaffMembers.AnyAsync(s => s.Id == me.StaffMemberId && s.StaffType == StaffType.Doctor && s.IsActive, ct))
            throw new ForbiddenAccessException(Tr.T("Only doctors can issue medical documents."));
        return me.StaffMemberId;
    }

    public static async Task<(string? Code, string? Title)> DiagnosisAsync(IHrmsDbContext db, string? code, string? text, CancellationToken ct)
    {
        var normalized = await Icd10.ValidateAsync(db, code, ct);
        if (normalized is null) return (null, string.IsNullOrWhiteSpace(text) ? null : text.Trim());
        var title = string.IsNullOrWhiteSpace(text)
            ? await db.Icd10Codes.AsNoTracking().Where(i => i.Code == normalized).Select(i => i.LocalTitle ?? i.Title).FirstOrDefaultAsync(ct)
            : text.Trim();
        return (normalized, title);
    }

    public static async Task CheckPatientAndVisitAsync(IHrmsDbContext db, int patientId, int? visitId, CancellationToken ct)
    {
        if (!await db.Patients.AnyAsync(p => p.Id == patientId, ct)) throw new NotFoundException(Tr.T("Patient not found."));
        if (visitId is int v && !await db.Visits.AnyAsync(x => x.Id == v && x.PatientId == patientId, ct))
            throw new InvalidOperationException(Tr.T("The visit does not belong to this patient."));
    }

    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

// ───────────────────────────── list ─────────────────────────────

public sealed record GetPatientClinicalDocumentsQuery(int PatientId) : IRequest<PatientClinicalDocumentsDto>;

public sealed class GetPatientClinicalDocumentsQueryHandler : IRequestHandler<GetPatientClinicalDocumentsQuery, PatientClinicalDocumentsDto>
{
    private readonly IHrmsDbContext _db;
    public GetPatientClinicalDocumentsQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<PatientClinicalDocumentsDto> Handle(GetPatientClinicalDocumentsQuery r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException(Tr.T("Patient not found."));
        var certs = await _db.MedicalCertificates.AsNoTracking().Where(c => c.PatientId == r.PatientId)
            .OrderByDescending(c => c.IssuedAt)
            .Select(c => new { c, Doctor = _db.StaffMembers.Where(s => s.Id == c.DoctorId).Select(s => s.FullName).FirstOrDefault() })
            .ToListAsync(ct);
        var refs = await _db.Referrals.AsNoTracking().Where(x => x.PatientId == r.PatientId)
            .OrderByDescending(x => x.IssuedAt)
            .Select(x => new { x, Doctor = _db.StaffMembers.Where(s => s.Id == x.DoctorId).Select(s => s.FullName).FirstOrDefault() })
            .ToListAsync(ct);
        return new PatientClinicalDocumentsDto(
            certs.Select(x => Map.Certificate(x.c, x.Doctor)).ToList(),
            refs.Select(x => Map.Referral(x.x, x.Doctor)).ToList());
    }
}

internal static class Map
{
    public static MedicalCertificateDto Certificate(MedicalCertificate c, string? doctor) => new(
        c.Id, c.Number, c.PatientId, c.VisitId, c.DoctorId, doctor, c.Type, c.IssuedAt, c.ValidFrom, c.ValidTo, ClinicalDocs.Days(c.ValidFrom, c.ValidTo),
        c.DiagnosisCode, c.Diagnosis, c.ShowDiagnosis, c.Recommendation, c.Status, c.CancelReason, c.VerificationCode);

    public static ReferralDto Referral(Referral r, string? doctor) => new(
        r.Id, r.Number, r.PatientId, r.VisitId, r.DoctorId, doctor, r.ToSpecialty, r.ToInstitution, r.ToDoctor, r.Urgency, r.Reason,
        r.ClinicalSummary, r.DiagnosisCode, r.Diagnosis, r.IssuedAt, r.Status, r.StatusChangedAt, r.StatusNote, r.VerificationCode);
}

// ───────────────────────────── medical certificate ─────────────────────────────

public sealed record IssueMedicalCertificateCommand(
    int PatientId, int? VisitId, MedicalCertificateType Type, DateOnly ValidFrom, DateOnly? ValidTo,
    string? DiagnosisCode, string? Diagnosis, bool ShowDiagnosis, string? Recommendation) : IRequest<MedicalCertificateDto>;

public sealed class IssueMedicalCertificateCommandValidator : AbstractValidator<IssueMedicalCertificateCommand>
{
    /// <summary>Longest sick leave one certificate may cover; longer absences need a commission.</summary>
    public const int MaxSickLeaveDays = 30;

    public IssueMedicalCertificateCommandValidator()
    {
        RuleFor(x => x.PatientId).GreaterThan(0);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.ValidTo).NotNull().When(x => x.Type is MedicalCertificateType.SickLeave or MedicalCertificateType.SchoolExcuse)
            .WithMessage(_ => Tr.T("Sick leave and school excuses need an end date."));
        RuleFor(x => x).Must(x => x.ValidTo is null || x.ValidTo >= x.ValidFrom)
            .WithMessage(_ => Tr.T("The end date cannot be before the start date.")).WithName("ValidTo");
        RuleFor(x => x).Must(x => x.Type != MedicalCertificateType.SickLeave || x.ValidTo is null ||
                                  x.ValidTo.Value.DayNumber - x.ValidFrom.DayNumber + 1 <= MaxSickLeaveDays)
            .WithMessage(_ => Tr.F("A sick leave certificate can cover at most {0} days.", MaxSickLeaveDays)).WithName("ValidTo");
        RuleFor(x => x.DiagnosisCode).MaximumLength(10);
        RuleFor(x => x.Diagnosis).MaximumLength(500);
        RuleFor(x => x.Recommendation).MaximumLength(1000);
    }
}

public sealed class IssueMedicalCertificateCommandHandler : IRequestHandler<IssueMedicalCertificateCommand, MedicalCertificateDto>
{
    /// <summary>How far back a certificate may start (a patient seen after the first sick day).</summary>
    public const int MaxBackdatedDays = 3;

    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IDateTime _clock;

    public IssueMedicalCertificateCommandHandler(IHrmsDbContext db, ICurrentClinician clinician, IDateTime clock)
    {
        _db = db;
        _clinician = clinician;
        _clock = clock;
    }

    public async Task<MedicalCertificateDto> Handle(IssueMedicalCertificateCommand r, CancellationToken ct)
    {
        var doctorId = await ClinicalDocs.RequireDoctorAsync(_db, _clinician, ct);
        await ClinicalDocs.CheckPatientAndVisitAsync(_db, r.PatientId, r.VisitId, ct);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _clock.LocalTimeZone));
        if (r.ValidFrom < today.AddDays(-MaxBackdatedDays))
            throw new InvalidOperationException(Tr.F("A certificate can start at most {0} days in the past.", MaxBackdatedDays));
        if (r.ShowDiagnosis && string.IsNullOrWhiteSpace(r.DiagnosisCode) && string.IsNullOrWhiteSpace(r.Diagnosis))
            throw new InvalidOperationException(Tr.T("Enter the diagnosis, or do not print it on the certificate."));

        var (code, title) = await ClinicalDocs.DiagnosisAsync(_db, r.DiagnosisCode, r.Diagnosis, ct);
        var c = new MedicalCertificate
        {
            Number = "RM-PENDING",
            PatientId = r.PatientId,
            VisitId = r.VisitId,
            DoctorId = doctorId,
            Type = r.Type,
            IssuedAt = _clock.UtcNow,
            ValidFrom = r.ValidFrom.ToDateTime(TimeOnly.MinValue),
            ValidTo = r.ValidTo?.ToDateTime(TimeOnly.MinValue),
            DiagnosisCode = code,
            Diagnosis = title,
            ShowDiagnosis = r.ShowDiagnosis,
            Recommendation = ClinicalDocs.Clean(r.Recommendation),
            VerificationCode = ClinicalDocs.NewVerificationCode()
        };
        _db.MedicalCertificates.Add(c);
        await _db.SaveChangesAsync(ct);
        c.Number = $"RM-{today.Year}-{c.Id:D5}";
        await _db.SaveChangesAsync(ct);

        var doctor = await _db.StaffMembers.AsNoTracking().Where(s => s.Id == doctorId).Select(s => s.FullName).FirstOrDefaultAsync(ct);
        return Map.Certificate(c, doctor);
    }
}

// ───────────────────────────── referral ─────────────────────────────

public sealed record IssueReferralCommand(
    int PatientId, int? VisitId, string ToSpecialty, string? ToInstitution, string? ToDoctor, ReferralUrgency Urgency,
    string Reason, string? ClinicalSummary, string? DiagnosisCode, string? Diagnosis) : IRequest<ReferralDto>;

public sealed class IssueReferralCommandValidator : AbstractValidator<IssueReferralCommand>
{
    public IssueReferralCommandValidator()
    {
        RuleFor(x => x.PatientId).GreaterThan(0);
        RuleFor(x => x.ToSpecialty).NotEmpty().WithMessage(_ => Tr.T("Choose the specialty the patient is referred to.")).MaximumLength(200);
        RuleFor(x => x.ToInstitution).MaximumLength(300);
        RuleFor(x => x.ToDoctor).MaximumLength(200);
        RuleFor(x => x.Urgency).IsInEnum();
        RuleFor(x => x.Reason).NotEmpty().WithMessage(_ => Tr.T("Write the reason for the referral.")).MaximumLength(2000);
        RuleFor(x => x.ClinicalSummary).MaximumLength(4000);
        RuleFor(x => x.DiagnosisCode).MaximumLength(10);
        RuleFor(x => x.Diagnosis).MaximumLength(500);
    }
}

public sealed class IssueReferralCommandHandler : IRequestHandler<IssueReferralCommand, ReferralDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IDateTime _clock;

    public IssueReferralCommandHandler(IHrmsDbContext db, ICurrentClinician clinician, IDateTime clock)
    {
        _db = db;
        _clinician = clinician;
        _clock = clock;
    }

    public async Task<ReferralDto> Handle(IssueReferralCommand r, CancellationToken ct)
    {
        var doctorId = await ClinicalDocs.RequireDoctorAsync(_db, _clinician, ct);
        await ClinicalDocs.CheckPatientAndVisitAsync(_db, r.PatientId, r.VisitId, ct);
        var (code, title) = await ClinicalDocs.DiagnosisAsync(_db, r.DiagnosisCode, r.Diagnosis, ct);

        var referral = new Referral
        {
            Number = "REF-PENDING",
            PatientId = r.PatientId,
            VisitId = r.VisitId,
            DoctorId = doctorId,
            ToSpecialty = r.ToSpecialty.Trim(),
            ToInstitution = ClinicalDocs.Clean(r.ToInstitution),
            ToDoctor = ClinicalDocs.Clean(r.ToDoctor),
            Urgency = r.Urgency,
            Reason = r.Reason.Trim(),
            ClinicalSummary = ClinicalDocs.Clean(r.ClinicalSummary),
            DiagnosisCode = code,
            Diagnosis = title,
            IssuedAt = _clock.UtcNow,
            VerificationCode = ClinicalDocs.NewVerificationCode()
        };
        _db.Referrals.Add(referral);
        await _db.SaveChangesAsync(ct);
        referral.Number = $"REF-{TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _clock.LocalTimeZone).Year}-{referral.Id:D5}";
        await _db.SaveChangesAsync(ct);

        var doctor = await _db.StaffMembers.AsNoTracking().Where(s => s.Id == doctorId).Select(s => s.FullName).FirstOrDefaultAsync(ct);
        return Map.Referral(referral, doctor);
    }
}

/// <summary>Follows a referral: the other side gave an appointment, sent its findings, or the referral was withdrawn.</summary>
public sealed record UpdateReferralStatusCommand(int ReferralId, ReferralStatus Status, string? Note) : IRequest<ReferralDto>;

public sealed class UpdateReferralStatusCommandHandler : IRequestHandler<UpdateReferralStatusCommand, ReferralDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IDateTime _clock;

    public UpdateReferralStatusCommandHandler(IHrmsDbContext db, ICurrentClinician clinician, IDateTime clock)
    {
        _db = db;
        _clinician = clinician;
        _clock = clock;
    }

    public async Task<ReferralDto> Handle(UpdateReferralStatusCommand r, CancellationToken ct)
    {
        var referral = await _db.Referrals.FirstOrDefaultAsync(x => x.Id == r.ReferralId, ct) ?? throw new NotFoundException(Tr.T("Referral not found."));
        await _clinician.EnsureOwnsAsync(referral.DoctorId, "referral", ct);
        if (!Enum.IsDefined(r.Status) || r.Status == ReferralStatus.Issued) throw new InvalidOperationException(Tr.T("Choose the new status."));
        if (referral.Status is ReferralStatus.Completed or ReferralStatus.Cancelled)
            throw new InvalidOperationException(Tr.T("This referral is closed and can no longer change."));
        if (r.Status == ReferralStatus.Cancelled && string.IsNullOrWhiteSpace(r.Note))
            throw new InvalidOperationException(Tr.T("Write why the referral is withdrawn."));

        referral.Status = r.Status;
        referral.StatusChangedAt = _clock.UtcNow;
        referral.StatusNote = ClinicalDocs.Clean(r.Note) ?? referral.StatusNote;
        await _db.SaveChangesAsync(ct);
        var doctor = await _db.StaffMembers.AsNoTracking().Where(s => s.Id == referral.DoctorId).Select(s => s.FullName).FirstOrDefaultAsync(ct);
        return Map.Referral(referral, doctor);
    }
}

public sealed record CancelMedicalCertificateCommand(int CertificateId, string Reason) : IRequest<Unit>;

public sealed class CancelMedicalCertificateCommandHandler : IRequestHandler<CancelMedicalCertificateCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;

    public CancelMedicalCertificateCommandHandler(IHrmsDbContext db, ICurrentClinician clinician)
    {
        _db = db;
        _clinician = clinician;
    }

    public async Task<Unit> Handle(CancelMedicalCertificateCommand r, CancellationToken ct)
    {
        var c = await _db.MedicalCertificates.FirstOrDefaultAsync(x => x.Id == r.CertificateId, ct) ?? throw new NotFoundException(Tr.T("Certificate not found."));
        await _clinician.EnsureOwnsAsync(c.DoctorId, "certificate", ct);
        if (c.Status == ClinicalDocumentStatus.Cancelled) throw new InvalidOperationException(Tr.T("The certificate is already cancelled."));
        if (string.IsNullOrWhiteSpace(r.Reason)) throw new InvalidOperationException(Tr.T("Write why the certificate is cancelled."));
        c.Status = ClinicalDocumentStatus.Cancelled;
        c.CancelReason = r.Reason.Trim();
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ───────────────────────────── PDF ─────────────────────────────

public sealed record ClinicalDocumentPrintModel(
    DocumentHeader Header,
    DocumentPatient Patient,
    string? Gender,
    ClinicalDocumentKind Kind,
    MedicalCertificateDto? Certificate,
    ReferralDto? Referral,
    string? DoctorSpecialty,
    string? DoctorLicense,
    string VerificationUrl,
    DateTime IssuedAtLocal,
    DateTime PrintedAt,
    string? PrintedBy);

public interface IClinicalDocumentRenderer
{
    byte[] Render(ClinicalDocumentPrintModel model);
}

public sealed record GetClinicalDocumentPdfQuery(ClinicalDocumentKind Kind, int Id) : IRequest<PdfDocumentResult>;

public sealed class GetClinicalDocumentPdfQueryHandler : IRequestHandler<GetClinicalDocumentPdfQuery, PdfDocumentResult>
{
    private readonly IHrmsDbContext _db;
    private readonly IClinicalDocumentRenderer _renderer;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    private readonly IPublicLinks _links;

    public GetClinicalDocumentPdfQueryHandler(IHrmsDbContext db, IClinicalDocumentRenderer renderer, ICurrentUserService user, IDateTime clock, IPublicLinks links)
    {
        _db = db;
        _renderer = renderer;
        _user = user;
        _clock = clock;
        _links = links;
    }

    public async Task<PdfDocumentResult> Handle(GetClinicalDocumentPdfQuery r, CancellationToken ct)
    {
        MedicalCertificateDto? cert = null;
        ReferralDto? referral = null;
        int patientId, doctorId;
        DateTime issuedAt;
        string number, code;
        if (r.Kind == ClinicalDocumentKind.Certificate)
        {
            var c = await _db.MedicalCertificates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException(Tr.T("Certificate not found."));
            cert = Map.Certificate(c, await DoctorName(c.DoctorId, ct));
            (patientId, doctorId, issuedAt, number, code) = (c.PatientId, c.DoctorId, c.IssuedAt, c.Number, c.VerificationCode);
        }
        else
        {
            var x = await _db.Referrals.AsNoTracking().FirstOrDefaultAsync(y => y.Id == r.Id, ct) ?? throw new NotFoundException(Tr.T("Referral not found."));
            referral = Map.Referral(x, await DoctorName(x.DoctorId, ct));
            (patientId, doctorId, issuedAt, number, code) = (x.PatientId, x.DoctorId, x.IssuedAt, x.Number, x.VerificationCode);
        }

        var p = await _db.Patients.AsNoTracking().Where(x => x.Id == patientId)
            .Select(x => new { x.FullName, x.MedicalRecordNumber, x.Phone, x.DateOfBirth, x.Gender, x.HospitalId }).FirstAsync(ct);
        var profile = await _db.DoctorProfiles.AsNoTracking().Where(d => d.StaffMemberId == doctorId)
            .Select(d => new { d.Specialty, d.LicenseNumber }).FirstOrDefaultAsync(ct);
        var hospital = p.HospitalId is int hid
            ? await _db.Hospitals.AsNoTracking().Where(h => h.Id == hid).Select(h => new { h.Name, h.Address }).FirstOrDefaultAsync(ct)
            : null;
        var tz = _clock.LocalTimeZone;

        var model = new ClinicalDocumentPrintModel(
            new DocumentHeader(hospital?.Name ?? "Hospital", hospital?.Address, null),
            new DocumentPatient(p.FullName, p.MedicalRecordNumber, p.Phone, p.DateOfBirth),
            Tr.T(p.Gender), r.Kind, cert, referral, profile?.Specialty, profile?.LicenseNumber,
            _links.Verification(code),
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(issuedAt, DateTimeKind.Utc), tz),
            TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, tz), _user.UserName);
        return new PdfDocumentResult($"{number}.pdf", _renderer.Render(model));
    }

    private Task<string?> DoctorName(int id, CancellationToken ct) =>
        _db.StaffMembers.AsNoTracking().Where(s => s.Id == id).Select(s => s.FullName).FirstOrDefaultAsync(ct);
}

/// <summary>Absolute links printed on documents (configured public address of the frontend).</summary>
public interface IPublicLinks
{
    string Verification(string code);
}

// ───────────────────────────── public verification ─────────────────────────────

public sealed record VerifyClinicalDocumentQuery(string Code) : IRequest<DocumentVerificationDto>;

/// <summary>
/// Anonymous check of a printed certificate or referral by its code. Shows validity, dates, the issuing doctor and the
/// patient's initials and birth year only (enough to match the paper to the person, nothing medical).
/// </summary>
public sealed class VerifyClinicalDocumentQueryHandler : IRequestHandler<VerifyClinicalDocumentQuery, DocumentVerificationDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public VerifyClinicalDocumentQueryHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<DocumentVerificationDto> Handle(VerifyClinicalDocumentQuery r, CancellationToken ct)
    {
        var code = ClinicalDocs.Normalize(r.Code);
        if (code.Length == 0) throw new NotFoundException(Tr.T("No document with this code."));
        var today = TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _clock.LocalTimeZone).Date;

        var c = await _db.MedicalCertificates.AsNoTracking().FirstOrDefaultAsync(x => x.VerificationCode == code, ct);
        if (c is not null)
        {
            var valid = c.Status == ClinicalDocumentStatus.Issued;
            var status = !valid ? Tr.T("Cancelled") : c.ValidTo is DateTime to && to < today ? Tr.T("Issued (period ended)") : Tr.T("Valid");
            return await Build(Tr.T(c.Type), c.Number, valid, status, c.IssuedAt, c.ValidFrom, c.ValidTo, c.PatientId, c.DoctorId, ct);
        }
        var x = await _db.Referrals.AsNoTracking().FirstOrDefaultAsync(y => y.VerificationCode == code, ct)
                ?? throw new NotFoundException(Tr.T("No document with this code."));
        return await Build(Tr.T("Referral"), x.Number, x.Status != ReferralStatus.Cancelled, Tr.T(x.Status), x.IssuedAt, null, null, x.PatientId, x.DoctorId, ct);
    }

    private async Task<DocumentVerificationDto> Build(string kind, string number, bool valid, string status, DateTime issuedAt, DateTime? from, DateTime? to,
        int patientId, int doctorId, CancellationToken ct)
    {
        var p = await _db.Patients.AsNoTracking().Where(x => x.Id == patientId).Select(x => new { x.FullName, x.DateOfBirth, x.HospitalId }).FirstAsync(ct);
        var doctor = await _db.StaffMembers.AsNoTracking().Where(s => s.Id == doctorId).Select(s => s.FullName).FirstOrDefaultAsync(ct);
        var hospital = await _db.Hospitals.AsNoTracking().Where(h => h.Id == p.HospitalId).Select(h => h.Name).FirstOrDefaultAsync(ct);
        var initials = string.Concat(p.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + "."));
        return new DocumentVerificationDto(kind, number, valid, status, issuedAt, from, to, initials, p.DateOfBirth?.Year, doctor, hospital);
    }
}
