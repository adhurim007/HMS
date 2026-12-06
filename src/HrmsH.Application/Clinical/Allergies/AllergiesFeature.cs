using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Clinical;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Clinical.Allergies;

public sealed record PatientAllergyDto(
    int Id, int PatientId, string Substance, AllergyCategory Category, AllergySeverity Severity, string? Reaction, string? Notes,
    bool IsActive, DateTime RecordedAt, string? RecordedByName);

/// <summary>One allergy warning, worded for the screen ("Amoxicillin 500mg – allergy to Penicilinë (anaphylaxis), same drug class").</summary>
public sealed record AllergyConflictDto(
    int AllergyId, string Substance, AllergySeverity Severity, string? Reaction, int ProductId, string Medicine, AllergyMatchKind Kind, string Message);

/// <summary>
/// Thrown when medicines conflict with the patient's allergies or interact dangerously and no reason was given
/// (prescribing, dispensing or selling). Returned as 409 with the individual findings.
/// </summary>
public sealed class AllergyConflictException : InvalidOperationException
{
    public AllergyConflictException(IReadOnlyList<AllergyConflictDto> conflicts, IReadOnlyList<DrugInteractionDto>? interactions = null)
        : base(conflicts.Count > 0
            ? Tr.T("This prescription conflicts with the patient's allergies. Confirm with a reason to continue.")
            : Tr.T("These medicines interact with each other or with the patient's current therapy. Confirm with a reason to continue."))
    {
        Conflicts = conflicts;
        Interactions = interactions ?? [];
    }

    public IReadOnlyList<AllergyConflictDto> Conflicts { get; }
    public IReadOnlyList<DrugInteractionDto> Interactions { get; }
}

public static class AllergyCheck
{
    /// <summary>Active medication (and unspecified) allergies of the patient matched against the given medicines.</summary>
    public static async Task<IReadOnlyList<AllergyConflictDto>> ForProductsAsync(IHrmsDbContext db, int patientId, IReadOnlyCollection<int> productIds, CancellationToken ct)
    {
        if (productIds.Count == 0) return [];
        var allergies = await db.PatientAllergies.AsNoTracking()
            .Where(a => a.PatientId == patientId && a.IsActive && (a.Category == AllergyCategory.Medication || a.Category == AllergyCategory.Other))
            .Select(a => new { a.Id, a.Substance, a.Severity, a.Reaction })
            .ToListAsync(ct);
        if (allergies.Count == 0) return [];
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.GenericName }).ToListAsync(ct);

        return AllergyRules.Check(
                allergies.Select(a => (a.Id, a.Substance, a.Severity, a.Reaction)),
                products.Select(p => (p.Id, p.Name, p.GenericName)))
            .Select(c => new AllergyConflictDto(c.AllergyId, c.Substance, c.Severity, c.Reaction, c.ProductId, c.Medicine, c.Kind, Describe(c)))
            .OrderByDescending(c => c.Severity).ThenBy(c => c.Kind)
            .ToList();
    }

    public static string Describe(AllergyConflict c)
    {
        var kind = c.Kind switch
        {
            AllergyMatchKind.SameSubstance => Tr.T("same substance"),
            AllergyMatchKind.SameClass => Tr.T("same drug class"),
            _ => Tr.T("possible cross-reactivity")
        };
        var reaction = string.IsNullOrWhiteSpace(c.Reaction) ? Tr.T(c.Severity) : $"{Tr.T(c.Severity)}: {c.Reaction}";
        return Tr.F("{0} – allergy to {1} ({2}), {3}", c.Medicine, c.Substance, reaction, kind);
    }
}

// ───────────────────────────── queries ─────────────────────────────

public sealed record GetPatientAllergiesQuery(int PatientId) : IRequest<IReadOnlyList<PatientAllergyDto>>;

public sealed class GetPatientAllergiesQueryHandler : IRequestHandler<GetPatientAllergiesQuery, IReadOnlyList<PatientAllergyDto>>
{
    private readonly IHrmsDbContext _db;
    public GetPatientAllergiesQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<PatientAllergyDto>> Handle(GetPatientAllergiesQuery r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException(Tr.T("Patient not found."));
        return await _db.PatientAllergies.AsNoTracking().Where(a => a.PatientId == r.PatientId)
            .OrderByDescending(a => a.IsActive).ThenByDescending(a => a.Severity).ThenBy(a => a.Substance)
            .Select(a => new PatientAllergyDto(a.Id, a.PatientId, a.Substance, a.Category, a.Severity, a.Reaction, a.Notes, a.IsActive, a.RecordedAt, a.RecordedByName))
            .ToListAsync(ct);
    }
}

/// <summary>Live check while a prescription is being written (before saving).</summary>
public sealed record CheckAllergiesQuery(int PatientId, IReadOnlyList<int> ProductIds) : IRequest<IReadOnlyList<AllergyConflictDto>>;

public sealed class CheckAllergiesQueryHandler : IRequestHandler<CheckAllergiesQuery, IReadOnlyList<AllergyConflictDto>>
{
    private readonly IHrmsDbContext _db;
    public CheckAllergiesQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<AllergyConflictDto>> Handle(CheckAllergiesQuery r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException(Tr.T("Patient not found."));
        return await AllergyCheck.ForProductsAsync(_db, r.PatientId, (r.ProductIds ?? []).Distinct().ToList(), ct);
    }
}

// ───────────────────────────── commands ─────────────────────────────

public sealed record SavePatientAllergyCommand(
    int? Id, int PatientId, string Substance, AllergyCategory Category, AllergySeverity Severity, string? Reaction, string? Notes, bool IsActive = true)
    : IRequest<PatientAllergyDto>;

public sealed class SavePatientAllergyCommandValidator : AbstractValidator<SavePatientAllergyCommand>
{
    public SavePatientAllergyCommandValidator()
    {
        RuleFor(x => x.PatientId).GreaterThan(0);
        RuleFor(x => x.Substance).NotEmpty().WithMessage(_ => Tr.T("Write the substance the patient is allergic to.")).MaximumLength(200);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Severity).IsInEnum();
        RuleFor(x => x.Reaction).MaximumLength(500);
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}

public sealed class SavePatientAllergyCommandHandler : IRequestHandler<SavePatientAllergyCommand, PatientAllergyDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public SavePatientAllergyCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<PatientAllergyDto> Handle(SavePatientAllergyCommand r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException(Tr.T("Patient not found."));
        var substance = r.Substance.Trim();

        PatientAllergy a;
        if (r.Id is int id)
        {
            a = await _db.PatientAllergies.FirstOrDefaultAsync(x => x.Id == id && x.PatientId == r.PatientId, ct)
                ?? throw new NotFoundException(Tr.T("Allergy not found."));
        }
        else
        {
            var normalized = AllergyRules.Normalize(substance);
            var existing = await _db.PatientAllergies.Where(x => x.PatientId == r.PatientId && x.IsActive).Select(x => x.Substance).ToListAsync(ct);
            if (existing.Any(s => AllergyRules.Normalize(s) == normalized))
                throw new InvalidOperationException(Tr.F("{0} is already on the allergy list.", substance));
            a = new PatientAllergy { PatientId = r.PatientId, RecordedAt = _clock.UtcNow, RecordedByName = _user.UserName };
            _db.PatientAllergies.Add(a);
        }
        a.Substance = substance;
        a.Category = r.Category;
        a.Severity = r.Severity;
        a.Reaction = string.IsNullOrWhiteSpace(r.Reaction) ? null : r.Reaction.Trim();
        a.Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim();
        a.IsActive = r.IsActive;
        await _db.SaveChangesAsync(ct);
        return new PatientAllergyDto(a.Id, a.PatientId, a.Substance, a.Category, a.Severity, a.Reaction, a.Notes, a.IsActive, a.RecordedAt, a.RecordedByName);
    }
}

/// <summary>Removes an allergy entered by mistake (soft delete). Ruled-out allergies should be marked inactive instead.</summary>
public sealed record DeletePatientAllergyCommand(int PatientId, int Id) : IRequest<Unit>;

public sealed class DeletePatientAllergyCommandHandler : IRequestHandler<DeletePatientAllergyCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    public DeletePatientAllergyCommandHandler(IHrmsDbContext db) => _db = db;

    public async Task<Unit> Handle(DeletePatientAllergyCommand r, CancellationToken ct)
    {
        var a = await _db.PatientAllergies.FirstOrDefaultAsync(x => x.Id == r.Id && x.PatientId == r.PatientId, ct)
                ?? throw new NotFoundException(Tr.T("Allergy not found."));
        a.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
