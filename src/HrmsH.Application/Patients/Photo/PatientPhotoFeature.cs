using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Photo;

// ───────────────────────────── photo ─────────────────────────────

public sealed record PatientPhotoFile(byte[] Content, string ContentType);

public sealed record GetPatientPhotoQuery(int PatientId) : IRequest<PatientPhotoFile?>;

public sealed class GetPatientPhotoQueryHandler : IRequestHandler<GetPatientPhotoQuery, PatientPhotoFile?>
{
    private readonly IHrmsDbContext _db;
    public GetPatientPhotoQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<PatientPhotoFile?> Handle(GetPatientPhotoQuery r, CancellationToken ct)
    {
        // The patient query filter keeps other hospitals' patients (and their photos) out of reach.
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException(Tr.T("Patient not found."));
        return await _db.PatientPhotos.AsNoTracking().Where(x => x.PatientId == r.PatientId)
            .Select(x => new PatientPhotoFile(x.Content, x.ContentType)).FirstOrDefaultAsync(ct);
    }
}

public sealed record UploadPatientPhotoCommand(int PatientId, byte[] Content, string ContentType) : IRequest;

public sealed class UploadPatientPhotoCommandValidator : AbstractValidator<UploadPatientPhotoCommand>
{
    public const int MaxBytes = 1024 * 1024;
    public static readonly IReadOnlyList<string> AllowedTypes = ["image/png", "image/jpeg", "image/webp"];

    public UploadPatientPhotoCommandValidator()
    {
        RuleFor(x => x.Content).NotEmpty().WithMessage("Choose an image file.")
            .Must(c => c is null || c.Length <= MaxBytes).WithMessage("The photo must be 1 MB or smaller.")
            .Must(c => c is null || c.Length == 0 || LooksLikeImage(c)).WithMessage("The file is not a PNG, JPEG or WebP image.");
        RuleFor(x => x.ContentType).Must(t => AllowedTypes.Contains(t)).WithMessage("The photo must be a PNG, JPEG or WebP image.");
    }

    /// <summary>Checks the file signature, so a renamed file of another type is refused.</summary>
    public static bool LooksLikeImage(byte[] c) =>
        c.Length > 12 && (
            (c[0] == 0x89 && c[1] == 0x50 && c[2] == 0x4E && c[3] == 0x47) ||
            (c[0] == 0xFF && c[1] == 0xD8 && c[2] == 0xFF) ||
            (c[0] == 0x52 && c[1] == 0x49 && c[2] == 0x46 && c[3] == 0x46 && c[8] == 0x57 && c[9] == 0x45 && c[10] == 0x42 && c[11] == 0x50));
}

public sealed class UploadPatientPhotoCommandHandler : IRequestHandler<UploadPatientPhotoCommand>
{
    private readonly IHrmsDbContext _db;
    public UploadPatientPhotoCommandHandler(IHrmsDbContext db) => _db = db;

    public async Task Handle(UploadPatientPhotoCommand r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException(Tr.T("Patient not found."));
        var photo = await _db.PatientPhotos.FirstOrDefaultAsync(x => x.PatientId == r.PatientId, ct);
        if (photo is null)
        {
            photo = new PatientPhoto { PatientId = r.PatientId };
            _db.PatientPhotos.Add(photo);
        }
        photo.Content = r.Content;
        photo.ContentType = r.ContentType;
        await _db.SaveChangesAsync(ct);
    }
}

public sealed record DeletePatientPhotoCommand(int PatientId) : IRequest;

public sealed class DeletePatientPhotoCommandHandler : IRequestHandler<DeletePatientPhotoCommand>
{
    private readonly IHrmsDbContext _db;
    public DeletePatientPhotoCommandHandler(IHrmsDbContext db) => _db = db;

    public async Task Handle(DeletePatientPhotoCommand r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException(Tr.T("Patient not found."));
        var photo = await _db.PatientPhotos.FirstOrDefaultAsync(x => x.PatientId == r.PatientId, ct);
        if (photo is null) return;
        _db.PatientPhotos.Remove(photo);
        await _db.SaveChangesAsync(ct);
    }
}

// ───────────────────────────── card ─────────────────────────────

/// <summary>Credit-card sized patient card. The QR code carries only the medical record number, no other personal data.</summary>
public sealed record PatientCardModel(DocumentHeader Header, string FullName, string MedicalRecordNumber, DateTime? DateOfBirth, string? BloodGroup,
    byte[]? Photo, string QrPayload, DateTime IssuedAt);

public interface IPatientCardRenderer
{
    byte[] RenderPatientCard(PatientCardModel model);
}

public sealed record GetPatientCardPdfQuery(int PatientId) : IRequest<PdfDocumentResult>;

public sealed class GetPatientCardPdfQueryHandler : IRequestHandler<GetPatientCardPdfQuery, PdfDocumentResult>
{
    private readonly IHrmsDbContext _db;
    private readonly IPatientCardRenderer _renderer;
    private readonly IDateTime _clock;
    private readonly ICurrentUserService _user;

    public GetPatientCardPdfQueryHandler(IHrmsDbContext db, IPatientCardRenderer renderer, IDateTime clock, ICurrentUserService user)
    {
        _db = db; _renderer = renderer; _clock = clock; _user = user;
    }

    public async Task<PdfDocumentResult> Handle(GetPatientCardPdfQuery r, CancellationToken ct)
    {
        var p = await _db.Patients.AsNoTracking().Where(x => x.Id == r.PatientId)
            .Select(x => new { x.FullName, x.MedicalRecordNumber, x.DateOfBirth, x.BloodGroup, x.HospitalId })
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException(Tr.T("Patient not found."));
        var photo = await _db.PatientPhotos.AsNoTracking().Where(x => x.PatientId == r.PatientId).Select(x => x.Content).FirstOrDefaultAsync(ct);
        var header = await DocumentBranding.LoadAsync(_db, p.HospitalId ?? _user.HospitalId, null, ct);
        var issued = TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _clock.LocalTimeZone);
        var pdf = _renderer.RenderPatientCard(new PatientCardModel(header, p.FullName, p.MedicalRecordNumber, p.DateOfBirth,
            string.IsNullOrWhiteSpace(p.BloodGroup) ? null : p.BloodGroup, photo, p.MedicalRecordNumber, issued));
        return new PdfDocumentResult($"karta-{p.MedicalRecordNumber}.pdf", pdf);
    }
}
