using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Search;

public sealed record GlobalSearchQuery(string Term) : IRequest<IReadOnlyList<GlobalSearchResultDto>>;

public sealed class GlobalSearchResultDto
{
    /// <summary>patient | invoice</summary>
    public required string Type { get; init; }
    public int Id { get; init; }
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    /// <summary>Frontend route to open the result.</summary>
    public required string Route { get; init; }
}

/// <summary>
/// Quick search used by the Ctrl+K palette: patients by name / MRN / phone (prefix match, index friendly)
/// and invoices by number.
/// </summary>
public sealed class GlobalSearchQueryHandler : IRequestHandler<GlobalSearchQuery, IReadOnlyList<GlobalSearchResultDto>>
{
    private const int PatientLimit = 8;
    private const int InvoiceLimit = 5;

    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;

    public GlobalSearchQueryHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility)
    {
        _db = db;
        _user = user;
        _facility = facility;
    }

    public async Task<IReadOnlyList<GlobalSearchResultDto>> Handle(GlobalSearchQuery request, CancellationToken ct)
    {
        var term = request.Term?.Trim() ?? string.Empty;
        if (term.Length < 2)
            return [];

        var digits = new string(term.Where(char.IsLetterOrDigit).ToArray());
        var results = new List<GlobalSearchResultDto>();

        var patients = await _db.Patients
            .AsNoTracking()
            .Where(p =>
                p.FullName.StartsWith(term) ||
                p.FullName.Contains(" " + term) ||
                p.MedicalRecordNumber.StartsWith(term) ||
                (digits.Length >= 3 && p.MedicalRecordNumber.StartsWith(digits)) ||
                (p.Phone != null && p.Phone.StartsWith(term)))
            .OrderBy(p => p.FullName)
            .Take(PatientLimit)
            .Select(p => new { p.Id, p.FullName, p.MedicalRecordNumber, p.Phone, p.DateOfBirth })
            .ToListAsync(ct);

        results.AddRange(patients.Select(p => new GlobalSearchResultDto
        {
            Type = "patient",
            Id = p.Id,
            Title = p.FullName,
            Subtitle = string.Join(" · ", new[]
            {
                "MRN " + p.MedicalRecordNumber,
                p.DateOfBirth?.ToString("dd.MM.yyyy"),
                p.Phone
            }.Where(x => !string.IsNullOrWhiteSpace(x))),
            Route = $"/patients/{p.Id}/card"
        }));

        var canSeeInvoices = new[]
        {
            SystemRoles.SuperAdmin, SystemRoles.HospitalAdmin, SystemRoles.Manager,
            SystemRoles.Finance, SystemRoles.Reception
        }.Any(_user.IsInRole);

        if (canSeeInvoices && term.Length >= 3)
        {
            var invoiceTerm = term.StartsWith("INV", StringComparison.OrdinalIgnoreCase) ? term : "INV-" + term.PadLeft(6, '0');
            var invoices = _db.Invoices.AsNoTracking().Where(i => i.InvoiceNumber.StartsWith(invoiceTerm));
            if (_facility.ActiveFacilityId is int fid)
                invoices = invoices.Where(i => i.FacilityId == fid);

            var found = await invoices
                .OrderByDescending(i => i.InvoiceDate)
                .Take(InvoiceLimit)
                .Select(i => new
                {
                    i.Id,
                    i.InvoiceNumber,
                    i.PatientId,
                    i.TotalAmount,
                    i.PaidAmount,
                    PatientName = _db.Patients.Where(p => p.Id == i.PatientId).Select(p => p.FullName).FirstOrDefault()
                })
                .ToListAsync(ct);

            results.AddRange(found.Select(i => new GlobalSearchResultDto
            {
                Type = "invoice",
                Id = i.Id,
                Title = i.InvoiceNumber,
                Subtitle = $"{i.PatientName} · {i.TotalAmount:0.00} € (paid {i.PaidAmount:0.00} €)",
                Route = $"/patients/{i.PatientId}/billing"
            }));
        }

        return results;
    }
}
