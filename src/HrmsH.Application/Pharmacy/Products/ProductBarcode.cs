using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Pharmacy.Products;

/// <summary>Barcodes are unique across the catalogue: one scan must find exactly one product.</summary>
public static class ProductBarcode
{
    public static string? Normalize(string? code) => string.IsNullOrWhiteSpace(code) ? null : code.Trim();

    public static async Task EnsureFreeAsync(IHrmsDbContext db, string? barcode, int? productId, CancellationToken ct)
    {
        if (barcode is null) return;
        var other = await db.Products.AsNoTracking().Where(p => p.Barcode == barcode && p.Id != productId)
            .Select(p => p.Code + " " + p.Name).FirstOrDefaultAsync(ct);
        if (other is not null) throw new InvalidOperationException(Tr.F("The barcode is already used by {0}.", other));
    }
}

/// <param name="InFacility">Non-expired quantity in the active facility (all facilities when none is chosen).</param>
public sealed record ScannedProductDto(int Id, string Code, string Name, string? Barcode, string? Strength, string? Unit,
    decimal? DefaultSalePrice, bool IsActive, int InFacility);

/// <summary>Finds the product of a scanned code: its barcode first, then its product code.</summary>
public sealed record FindProductByCodeQuery(string Code) : IRequest<ScannedProductDto>;

public sealed class FindProductByCodeQueryHandler : IRequestHandler<FindProductByCodeQuery, ScannedProductDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public FindProductByCodeQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock) { _db = db; _facility = facility; _clock = clock; }

    public async Task<ScannedProductDto> Handle(FindProductByCodeQuery r, CancellationToken ct)
    {
        var code = ProductBarcode.Normalize(r.Code) ?? throw new NotFoundException(Tr.T("No product has this code."));
        var today = _clock.UtcNow.Date;
        var fid = _facility.ActiveFacilityId;
        var hit = await _db.Products.AsNoTracking()
            .Where(p => p.Barcode == code || p.Code == code)
            .OrderBy(p => p.Barcode == code ? 0 : 1)
            .Select(p => new ScannedProductDto(p.Id, p.Code, p.Name, p.Barcode, p.Strength, p.Unit, p.DefaultSalePrice, p.IsActive,
                p.Batches.Where(b => b.ExpiryDate == null || b.ExpiryDate >= today)
                    .Where(b => fid == null || b.FacilityId == null || b.FacilityId == fid)
                    .Sum(b => (int?)b.QuantityOnHand) ?? 0))
            .FirstOrDefaultAsync(ct);
        return hit ?? throw new NotFoundException(Tr.F("No product has the code {0}.", code));
    }
}
