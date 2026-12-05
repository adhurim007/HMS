using HrmsH.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Documents;

/// <summary>
/// The hospital's identity for every printed document (Hospital settings → logo, legal numbers, bank, colour, footer).
/// All PDF queries build their header here, so a change in the settings shows on every document at once.
/// </summary>
public static class DocumentBranding
{
    public static async Task<DocumentHeader> LoadAsync(IHrmsDbContext db, int? hospitalId, string? facilityName, CancellationToken ct)
    {
        // A user without a hospital (SuperAdmin) in a single-hospital installation prints with that hospital's brand.
        if (hospitalId is null)
        {
            var ids = await db.Hospitals.AsNoTracking().Select(x => x.Id).Take(2).ToListAsync(ct);
            if (ids.Count == 1) hospitalId = ids[0];
        }

        var h = hospitalId is int id
            ? await db.Hospitals.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new
                {
                    x.Name, x.Address, x.City, x.LegalName, x.Phone, x.Email, x.Website, x.BusinessNumber, x.TaxNumber,
                    x.BankName, x.BankAccount, x.BrandColor, x.DocumentFooter, x.Logo
                })
                .FirstOrDefaultAsync(ct)
            : null;
        if (h is null) return new DocumentHeader("Hospital", null, facilityName);

        var address = string.IsNullOrWhiteSpace(h.Address) ? null : h.Address.Trim();
        if (!string.IsNullOrWhiteSpace(h.City) && (address is null || !address.Contains(h.City, StringComparison.OrdinalIgnoreCase)))
            address = address is null ? h.City.Trim() : $"{address}, {h.City.Trim()}";
        return new DocumentHeader(h.Name, address, facilityName)
        {
            LegalName = h.LegalName,
            Phone = h.Phone,
            Email = h.Email,
            Website = h.Website,
            BusinessNumber = h.BusinessNumber,
            TaxNumber = h.TaxNumber,
            BankName = h.BankName,
            BankAccount = h.BankAccount,
            BrandColor = h.BrandColor,
            Footer = h.DocumentFooter,
            Logo = h.Logo is { Length: > 0 } ? h.Logo : null
        };
    }
}
