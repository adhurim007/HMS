using System.Text.RegularExpressions;
using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Domain.Clinical;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Clinical;

public sealed record Icd10CodeDto(string Code, string Title, string? LocalTitle);

/// <summary>Shared ICD-10 helpers: code normalisation and existence check.</summary>
public static partial class Icd10
{
    [GeneratedRegex(@"^[A-Z][0-9]{2}(\.[0-9A-Z]{1,4})?$")]
    private static partial Regex CodeRegex();

    /// <summary>" j18.9 " → "J18.9"; empty → null.</summary>
    public static string? Normalize(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

    public static bool IsWellFormed(string? code) => code is null || CodeRegex().IsMatch(code);

    /// <summary>Normalises the code and verifies it exists in the active catalogue.</summary>
    public static async Task<string?> ValidateAsync(IHrmsDbContext db, string? code, CancellationToken ct)
    {
        var normalized = Normalize(code);
        if (normalized is null)
            return null;
        if (!IsWellFormed(normalized) || !await db.Icd10Codes.AnyAsync(c => c.Code == normalized && c.IsActive, ct))
            throw new InvalidOperationException($"Unknown ICD-10 code '{normalized}'.");
        return normalized;
    }
}

// ---------- Search ----------

public sealed record SearchIcd10Query(string? Term, int Take = 20) : IRequest<IReadOnlyList<Icd10CodeDto>>;

public sealed class SearchIcd10QueryHandler : IRequestHandler<SearchIcd10Query, IReadOnlyList<Icd10CodeDto>>
{
    private readonly IHrmsDbContext _db;

    public SearchIcd10QueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<Icd10CodeDto>> Handle(SearchIcd10Query request, CancellationToken ct)
    {
        var term = request.Term?.Trim() ?? string.Empty;
        var take = Math.Clamp(request.Take, 1, 50);
        var q = _db.Icd10Codes.AsNoTracking().Where(c => c.IsActive);

        if (term.Length > 0)
        {
            var upper = term.ToUpperInvariant();
            q = q.Where(c => c.Code.StartsWith(upper) || c.Title.Contains(term) || (c.LocalTitle != null && c.LocalTitle.Contains(term)));
            // Code matches first, then shorter (more general) codes.
            q = q.OrderBy(c => c.Code.StartsWith(upper) ? 0 : 1).ThenBy(c => c.Code.Length).ThenBy(c => c.Code);
        }
        else
        {
            q = q.OrderBy(c => c.Code);
        }

        return await q.Take(take).Select(c => new Icd10CodeDto(c.Code, c.Title, c.LocalTitle)).ToListAsync(ct);
    }
}

// ---------- Import ----------

/// <summary>
/// Imports / updates codes from CSV text: one code per line, "CODE;Title[;Local title]"
/// (comma or tab also accepted as separator; a header line is skipped).
/// </summary>
public sealed record ImportIcd10Command(string Csv) : IRequest<Icd10ImportResult>;

public sealed record Icd10ImportResult(int Added, int Updated, int Skipped);

public sealed class ImportIcd10CommandValidator : AbstractValidator<ImportIcd10Command>
{
    public ImportIcd10CommandValidator()
    {
        RuleFor(x => x.Csv).NotEmpty().MaximumLength(5_000_000);
    }
}

public sealed class ImportIcd10CommandHandler : IRequestHandler<ImportIcd10Command, Icd10ImportResult>
{
    private readonly IHrmsDbContext _db;

    public ImportIcd10CommandHandler(IHrmsDbContext db) => _db = db;

    public async Task<Icd10ImportResult> Handle(ImportIcd10Command request, CancellationToken ct)
    {
        var parsed = new Dictionary<string, (string Title, string? Local)>(StringComparer.OrdinalIgnoreCase);
        var skipped = 0;

        foreach (var raw in request.Csv.Split('\n'))
        {
            var line = raw.Trim().TrimEnd('\r');
            if (line.Length == 0)
                continue;
            var sep = line.Contains(';') ? ';' : line.Contains('\t') ? '\t' : ',';
            var parts = line.Split(sep, 3);
            var code = Icd10.Normalize(parts[0].Trim('"'));
            var title = parts.Length > 1 ? parts[1].Trim().Trim('"') : string.Empty;
            if (code is null || !Icd10.IsWellFormed(code) || title.Length == 0 || title.Length > 300)
            {
                skipped++; // includes the header row
                continue;
            }
            var local = parts.Length > 2 ? parts[2].Trim().Trim('"') : null;
            parsed[code] = (title, string.IsNullOrWhiteSpace(local) ? null : local[..Math.Min(local.Length, 300)]);
        }

        var codes = parsed.Keys.ToList();
        var existing = await _db.Icd10Codes.Where(c => codes.Contains(c.Code)).ToDictionaryAsync(c => c.Code, ct);
        int added = 0, updated = 0;
        foreach (var (code, value) in parsed)
        {
            if (existing.TryGetValue(code, out var entity))
            {
                entity.Title = value.Title;
                entity.LocalTitle = value.Local ?? entity.LocalTitle;
                entity.IsActive = true;
                updated++;
            }
            else
            {
                _db.Icd10Codes.Add(new Icd10Code { Code = code, Title = value.Title, LocalTitle = value.Local });
                added++;
            }
        }

        await _db.SaveChangesAsync(ct);
        return new Icd10ImportResult(added, updated, skipped);
    }
}
