using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Models;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Pharmacy.Products.Queries;

public sealed class GetProductsQueryHandler : IRequestHandler<GetProductsQuery, PagedResult<ProductListDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly HrmsH.Application.Common.Interfaces.IFacilityContextService _facility;

    public GetProductsQueryHandler(IHrmsDbContext db, HrmsH.Application.Common.Interfaces.IFacilityContextService facility)
    {
        _db = db;
        _facility = facility;
    }

    public async Task<PagedResult<ProductListDto>> Handle(GetProductsQuery request, CancellationToken cancellationToken)
    {
        var today = DateTime.UtcNow.Date;
        var fid = _facility.ActiveFacilityId;
        var query = _db.Products.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
            query = query.Where(x =>
                x.Code.Contains(request.Search) ||
                x.Barcode == request.Search ||
                x.Name.Contains(request.Search) ||
                (x.GenericName != null && x.GenericName.Contains(request.Search)));
        if (request.IsActive.HasValue)
            query = query.Where(x => x.IsActive == request.IsActive.Value);

        query = (request.SortBy?.ToLowerInvariant()) switch
        {
            "code" => request.SortDescending ? query.OrderByDescending(x => x.Code) : query.OrderBy(x => x.Code),
            "price" => request.SortDescending ? query.OrderByDescending(x => x.DefaultSalePrice) : query.OrderBy(x => x.DefaultSalePrice),
            _ => request.SortDescending ? query.OrderByDescending(x => x.Name) : query.OrderBy(x => x.Name)
        };

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(x => new ProductListDto
            {
                Id = x.Id,
                Code = x.Code,
                Name = x.Name,
                GenericName = x.GenericName,
                Barcode = x.Barcode,
                Unit = x.Unit,
                DefaultSalePrice = x.DefaultSalePrice,
                IsActive = x.IsActive,
                ReorderLevel = x.ReorderLevel,
                OnHand = x.Batches
                    .Where(b => b.ExpiryDate == null || b.ExpiryDate >= today)
                    .Where(b => fid == null || b.FacilityId == null || b.FacilityId == fid)
                    .Sum(b => (int?)b.QuantityOnHand) ?? 0
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<ProductListDto> { Items = items, TotalCount = total };
    }
}
