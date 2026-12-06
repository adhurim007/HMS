using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Security;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Clinical.Favorites;

// ───────────────────────────── favourites ─────────────────────────────

/// <param name="Id">Null for a suggestion (used often, not pinned).</param>
/// <param name="Uses">How many times the clinician used it in the last <see cref="ClinicalFavorites.SuggestionDays"/> days.</param>
public sealed record FavoriteDto(
    int? Id, FavoriteKind Kind, string? Code, string Label, int? ProductId,
    string? Dosage, string? Frequency, string? Duration, int? Quantity, string? Instructions,
    bool Pinned, int Uses);

public sealed record MyFavoritesDto(IReadOnlyList<FavoriteDto> Diagnoses, IReadOnlyList<FavoriteDto> Medicines);

public static class ClinicalFavorites
{
    public const int SuggestionDays = 180;
    public const int MaxSuggestions = 8;
    public const int MaxPinnedPerKind = 50;

    public static int RequireUser(ICurrentUserService user) =>
        user.UserId ?? throw new ForbiddenAccessException("Sign in to use favourites and templates.");

    public static bool ManagesShared(ICurrentUserService user) =>
        user.IsSuperAdmin || user.IsInRole(SystemRoles.HospitalAdmin) || user.IsInRole(SystemRoles.Manager);
}

public sealed record GetMyFavoritesQuery : IRequest<MyFavoritesDto>;

public sealed class GetMyFavoritesQueryHandler : IRequestHandler<GetMyFavoritesQuery, MyFavoritesDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly ICurrentClinician _clinician;
    private readonly IDateTime _clock;

    public GetMyFavoritesQueryHandler(IHrmsDbContext db, ICurrentUserService user, ICurrentClinician clinician, IDateTime clock)
    { _db = db; _user = user; _clinician = clinician; _clock = clock; }

    public async Task<MyFavoritesDto> Handle(GetMyFavoritesQuery r, CancellationToken ct)
    {
        var userId = ClinicalFavorites.RequireUser(_user);
        var pinned = await _db.ClinicalFavorites.AsNoTracking()
            .Where(f => f.UserId == userId)
            .OrderBy(f => f.DisplayOrder).ThenBy(f => f.Label)
            .ToListAsync(ct);

        var since = _clock.UtcNow.AddDays(-ClinicalFavorites.SuggestionDays);
        var me = await _clinician.GetAsync(ct);

        // Diagnoses: ICD-10 codes of the clinician's own visits.
        var diagnosisUses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var medicineUses = new Dictionary<int, int>();
        var suggestedDiagnoses = new List<FavoriteDto>();
        var suggestedMedicines = new List<FavoriteDto>();
        if (me is not null)
        {
            var codes = await _db.Visits.AsNoTracking()
                .Where(v => v.DoctorId == me.StaffMemberId && v.VisitDate >= since && v.DiagnosisCode != null && v.DiagnosisCode != "")
                .GroupBy(v => v.DiagnosisCode!)
                .Select(g => new { Code = g.Key, Uses = g.Count() })
                .OrderByDescending(x => x.Uses)
                .Take(40)
                .ToListAsync(ct);
            foreach (var c in codes) diagnosisUses[c.Code] = c.Uses;

            var topCodes = codes.Select(c => c.Code).ToList();
            var titles = await _db.Icd10Codes.AsNoTracking().Where(i => topCodes.Contains(i.Code))
                .Select(i => new { i.Code, Title = i.LocalTitle ?? i.Title }).ToListAsync(ct);
            var pinnedCodes = pinned.Where(p => p.Kind == FavoriteKind.Diagnosis && p.Code != null).Select(p => p.Code!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            suggestedDiagnoses = codes.Where(c => !pinnedCodes.Contains(c.Code)).Take(ClinicalFavorites.MaxSuggestions)
                .Select(c => new FavoriteDto(null, FavoriteKind.Diagnosis, c.Code,
                    titles.FirstOrDefault(t => string.Equals(t.Code, c.Code, StringComparison.OrdinalIgnoreCase))?.Title ?? c.Code,
                    null, null, null, null, null, null, false, c.Uses))
                .ToList();

            // Medicines: the clinician's own prescription lines, with the dosing written most often.
            var lines = await _db.PrescriptionItems.AsNoTracking()
                .Where(i => i.Prescription.DoctorId == me.StaffMemberId && i.Prescription.CreatedAt >= since && i.Product.IsActive)
                .OrderByDescending(i => i.Id)
                .Take(3000)
                .Select(i => new { i.ProductId, Name = i.Product.Name, i.Dosage, i.Frequency, i.Duration, i.Quantity, i.Instructions })
                .ToListAsync(ct);
            var pinnedProducts = pinned.Where(p => p.Kind == FavoriteKind.Medicine && p.ProductId != null).Select(p => p.ProductId!.Value).ToHashSet();
            foreach (var g in lines.GroupBy(l => l.ProductId)) medicineUses[g.Key] = g.Count();
            suggestedMedicines = lines.GroupBy(l => l.ProductId)
                .Where(g => !pinnedProducts.Contains(g.Key))
                .OrderByDescending(g => g.Count()).ThenBy(g => g.First().Name)
                .Take(ClinicalFavorites.MaxSuggestions)
                .Select(g =>
                {
                    var usual = g.GroupBy(l => (l.Dosage, l.Frequency, l.Duration, l.Quantity, l.Instructions))
                        .OrderByDescending(x => x.Count()).First().Key;
                    return new FavoriteDto(null, FavoriteKind.Medicine, null, g.First().Name, g.Key,
                        usual.Dosage, usual.Frequency, usual.Duration, usual.Quantity, usual.Instructions, false, g.Count());
                })
                .ToList();
        }

        FavoriteDto ToDto(ClinicalFavorite f) => new(f.Id, f.Kind, f.Code, f.Label, f.ProductId,
            f.Dosage, f.Frequency, f.Duration, f.Quantity, f.Instructions, true,
            f.Kind == FavoriteKind.Diagnosis
                ? (f.Code is not null && diagnosisUses.TryGetValue(f.Code, out var d) ? d : 0)
                : (f.ProductId is int pid && medicineUses.TryGetValue(pid, out var m) ? m : 0));

        return new MyFavoritesDto(
            pinned.Where(p => p.Kind == FavoriteKind.Diagnosis).Select(ToDto).Concat(suggestedDiagnoses).ToList(),
            pinned.Where(p => p.Kind == FavoriteKind.Medicine).Select(ToDto).Concat(suggestedMedicines).ToList());
    }
}

/// <summary>Pins a diagnosis (by ICD-10 code) or a medicine (with its usual dosing). Pinning again updates the dosing.</summary>
public sealed record PinFavoriteCommand(
    FavoriteKind Kind, string? Code, int? ProductId,
    string? Dosage = null, string? Frequency = null, string? Duration = null, int? Quantity = null, string? Instructions = null)
    : IRequest<FavoriteDto>;

public sealed class PinFavoriteCommandValidator : AbstractValidator<PinFavoriteCommand>
{
    public PinFavoriteCommandValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        When(x => x.Kind == FavoriteKind.Diagnosis, () =>
            RuleFor(x => x.Code).NotEmpty().WithMessage("Choose an ICD-10 code.").MaximumLength(10));
        When(x => x.Kind == FavoriteKind.Medicine, () =>
            RuleFor(x => x.ProductId).NotNull().WithMessage("Choose a medicine.").GreaterThan(0));
        RuleFor(x => x.Dosage).MaximumLength(100);
        RuleFor(x => x.Frequency).MaximumLength(100);
        RuleFor(x => x.Duration).MaximumLength(100);
        RuleFor(x => x.Quantity).InclusiveBetween(1, 10_000).When(x => x.Quantity.HasValue);
        RuleFor(x => x.Instructions).MaximumLength(500);
    }
}

public sealed class PinFavoriteCommandHandler : IRequestHandler<PinFavoriteCommand, FavoriteDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public PinFavoriteCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task<FavoriteDto> Handle(PinFavoriteCommand r, CancellationToken ct)
    {
        var userId = ClinicalFavorites.RequireUser(_user);
        ClinicalFavorite? fav;
        string label;
        string? code = null;

        if (r.Kind == FavoriteKind.Diagnosis)
        {
            code = r.Code!.Trim().ToUpperInvariant();
            var c = code;
            label = await _db.Icd10Codes.AsNoTracking().Where(i => i.Code == c).Select(i => i.LocalTitle ?? i.Title).FirstOrDefaultAsync(ct)
                    ?? throw new NotFoundException("ICD-10 code not found.");
            fav = await _db.ClinicalFavorites.FirstOrDefaultAsync(f => f.UserId == userId && f.Kind == FavoriteKind.Diagnosis && f.Code == c, ct);
        }
        else
        {
            label = await _db.Products.AsNoTracking().Where(p => p.Id == r.ProductId).Select(p => p.Name).FirstOrDefaultAsync(ct)
                    ?? throw new NotFoundException("Product not found.");
            fav = await _db.ClinicalFavorites.FirstOrDefaultAsync(f => f.UserId == userId && f.Kind == FavoriteKind.Medicine && f.ProductId == r.ProductId, ct);
        }

        if (fav is null)
        {
            var count = await _db.ClinicalFavorites.CountAsync(f => f.UserId == userId && f.Kind == r.Kind, ct);
            if (count >= ClinicalFavorites.MaxPinnedPerKind)
                throw new InvalidOperationException($"You can pin at most {ClinicalFavorites.MaxPinnedPerKind} favourites of each kind. Remove one first.");
            fav = new ClinicalFavorite { UserId = userId, HospitalId = _user.HospitalId, Kind = r.Kind, DisplayOrder = count };
            _db.ClinicalFavorites.Add(fav);
        }

        fav.Code = code;
        fav.Label = label;
        fav.ProductId = r.Kind == FavoriteKind.Medicine ? r.ProductId : null;
        if (r.Kind == FavoriteKind.Medicine)
        {
            fav.Dosage = Clean(r.Dosage);
            fav.Frequency = Clean(r.Frequency);
            fav.Duration = Clean(r.Duration);
            fav.Quantity = r.Quantity;
            fav.Instructions = Clean(r.Instructions);
        }
        await _db.SaveChangesAsync(ct);

        return new FavoriteDto(fav.Id, fav.Kind, fav.Code, fav.Label, fav.ProductId, fav.Dosage, fav.Frequency, fav.Duration,
            fav.Quantity, fav.Instructions, true, 0);
    }
}

public sealed record UnpinFavoriteCommand(int Id) : IRequest<Unit>;

public sealed class UnpinFavoriteCommandHandler : IRequestHandler<UnpinFavoriteCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public UnpinFavoriteCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<Unit> Handle(UnpinFavoriteCommand r, CancellationToken ct)
    {
        var userId = ClinicalFavorites.RequireUser(_user);
        // Someone else's favourite is reported as missing, not forbidden: favourites are private.
        var fav = await _db.ClinicalFavorites.FirstOrDefaultAsync(f => f.Id == r.Id && f.UserId == userId, ct)
                  ?? throw new NotFoundException("Favourite not found.");
        fav.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ───────────────────────────── templates ─────────────────────────────

public sealed record ClinicalTemplateDto(
    int Id, string Name, bool Shared, int? DepartmentId, string? DepartmentName,
    string? ChiefComplaint, string? Notes, string? Diagnosis, string? DiagnosisCode, bool IsActive, bool CanEdit);

/// <param name="ForPicker">True on the visit form: only active templates the user may apply (own, and shared ones for the whole hospital or their department).
/// False on the management page: own templates and every shared one (administrators edit them).</param>
public sealed record GetClinicalTemplatesQuery(bool ForPicker = true) : IRequest<IReadOnlyList<ClinicalTemplateDto>>;

public sealed class GetClinicalTemplatesQueryHandler : IRequestHandler<GetClinicalTemplatesQuery, IReadOnlyList<ClinicalTemplateDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly ICurrentClinician _clinician;

    public GetClinicalTemplatesQueryHandler(IHrmsDbContext db, ICurrentUserService user, ICurrentClinician clinician)
    { _db = db; _user = user; _clinician = clinician; }

    public async Task<IReadOnlyList<ClinicalTemplateDto>> Handle(GetClinicalTemplatesQuery r, CancellationToken ct)
    {
        var userId = ClinicalFavorites.RequireUser(_user);
        var manages = ClinicalFavorites.ManagesShared(_user);
        var deptId = (await _clinician.GetAsync(ct))?.DepartmentId;

        var q = _db.ClinicalTemplates.AsNoTracking().Where(t => t.OwnerUserId == userId || t.OwnerUserId == null);
        if (r.ForPicker)
            q = q.Where(t => t.IsActive && (t.OwnerUserId == userId || t.DepartmentId == null || t.DepartmentId == deptId));

        var rows = await q
            .OrderBy(t => t.OwnerUserId == null).ThenBy(t => t.Name)
            .Select(t => new
            {
                t.Id, t.Name, t.OwnerUserId, t.DepartmentId,
                DepartmentName = _db.Departments.Where(d => d.Id == t.DepartmentId).Select(d => d.Name).FirstOrDefault(),
                t.ChiefComplaint, t.Notes, t.Diagnosis, t.DiagnosisCode, t.IsActive
            })
            .ToListAsync(ct);

        return rows.Select(t => new ClinicalTemplateDto(t.Id, t.Name, t.OwnerUserId == null, t.DepartmentId, t.DepartmentName,
                t.ChiefComplaint, t.Notes, t.Diagnosis, t.DiagnosisCode, t.IsActive,
                CanEdit: t.OwnerUserId == userId || (t.OwnerUserId == null && manages)))
            .ToList();
    }
}

public sealed record UpsertClinicalTemplateCommand(
    int? Id, string Name, bool Shared, int? DepartmentId,
    string? ChiefComplaint, string? Notes, string? Diagnosis, string? DiagnosisCode, bool IsActive = true)
    : IRequest<int>;

public sealed class UpsertClinicalTemplateCommandValidator : AbstractValidator<UpsertClinicalTemplateCommand>
{
    public UpsertClinicalTemplateCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).When(x => x.Id.HasValue);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.DepartmentId).GreaterThan(0).When(x => x.DepartmentId.HasValue);
        RuleFor(x => x.DepartmentId).Null().When(x => !x.Shared).WithMessage("Only shared templates can be limited to a department.");
        RuleFor(x => x.ChiefComplaint).MaximumLength(2000);
        RuleFor(x => x.Notes).MaximumLength(4000);
        RuleFor(x => x.Diagnosis).MaximumLength(2000);
        RuleFor(x => x.DiagnosisCode).MaximumLength(10);
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.ChiefComplaint) || !string.IsNullOrWhiteSpace(x.Notes)
                                  || !string.IsNullOrWhiteSpace(x.Diagnosis))
            .WithMessage("A template needs a complaint, notes or a diagnosis.");
    }
}

public sealed class UpsertClinicalTemplateCommandHandler : IRequestHandler<UpsertClinicalTemplateCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public UpsertClinicalTemplateCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task<int> Handle(UpsertClinicalTemplateCommand r, CancellationToken ct)
    {
        var userId = ClinicalFavorites.RequireUser(_user);
        var manages = ClinicalFavorites.ManagesShared(_user);
        if (r.Shared && !manages) throw new ForbiddenAccessException("Only administrators manage shared templates.");

        if (r.DepartmentId is int dep && !await _db.Departments.AnyAsync(d => d.Id == dep, ct))
            throw new NotFoundException("Department not found.");

        var code = Clean(r.DiagnosisCode)?.ToUpperInvariant();
        if (code is not null && !await _db.Icd10Codes.AnyAsync(i => i.Code == code, ct))
            throw new NotFoundException("ICD-10 code not found.");

        ClinicalTemplate t;
        if (r.Id is int id)
        {
            t = await _db.ClinicalTemplates.FirstOrDefaultAsync(x => x.Id == id && (x.OwnerUserId == userId || x.OwnerUserId == null), ct)
                ?? throw new NotFoundException("Template not found.");
            if (t.OwnerUserId is null && !manages) throw new ForbiddenAccessException("Only administrators manage shared templates.");
        }
        else
        {
            t = new ClinicalTemplate { HospitalId = _user.HospitalId };
            _db.ClinicalTemplates.Add(t);
        }

        t.OwnerUserId = r.Shared ? null : userId;
        t.DepartmentId = r.Shared ? r.DepartmentId : null;
        t.Name = r.Name.Trim();
        t.ChiefComplaint = Clean(r.ChiefComplaint);
        t.Notes = Clean(r.Notes);
        t.Diagnosis = Clean(r.Diagnosis);
        t.DiagnosisCode = code;
        t.IsActive = r.IsActive;
        await _db.SaveChangesAsync(ct);
        return t.Id;
    }
}

public sealed record DeleteClinicalTemplateCommand(int Id) : IRequest<Unit>;

public sealed class DeleteClinicalTemplateCommandHandler : IRequestHandler<DeleteClinicalTemplateCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public DeleteClinicalTemplateCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<Unit> Handle(DeleteClinicalTemplateCommand r, CancellationToken ct)
    {
        var userId = ClinicalFavorites.RequireUser(_user);
        var t = await _db.ClinicalTemplates.FirstOrDefaultAsync(x => x.Id == r.Id && (x.OwnerUserId == userId || x.OwnerUserId == null), ct)
                ?? throw new NotFoundException("Template not found.");
        if (t.OwnerUserId is null && !ClinicalFavorites.ManagesShared(_user))
            throw new ForbiddenAccessException("Only administrators manage shared templates.");
        t.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
