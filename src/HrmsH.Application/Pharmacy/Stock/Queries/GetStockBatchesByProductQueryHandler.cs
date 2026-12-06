using HrmsH.Application.Abstractions;
using HrmsH.Application.Pharmacy.Stock.Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;
using HrmsH.Application.Pharmacy.Stock;

namespace HrmsH.Application.Pharmacy.Stock.Queries;

public sealed class GetStockBatchesByProductQueryHandler : IRequestHandler<GetStockBatchesByProductQuery, IReadOnlyList<StockBatchDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly HrmsH.Application.Common.Interfaces.IFacilityContextService _facility;

    public GetStockBatchesByProductQueryHandler(IHrmsDbContext db, HrmsH.Application.Common.Interfaces.IFacilityContextService facility)
    {
        _db = db;
        _facility = facility;
    }

    public async Task<IReadOnlyList<StockBatchDto>> Handle(GetStockBatchesByProductQuery request, CancellationToken cancellationToken)
    {
        return await _db.StockBatches
            .AsNoTracking()
            .ForFacility(_facility.ActiveFacilityId)
            .Where(x => x.ProductId == request.ProductId)
            .OrderBy(x => x.ExpiryDate)
            .Select(x => new StockBatchDto
            {
                Id = x.Id,
                ProductId = x.ProductId,
                BatchNumber = x.BatchNumber,
                ExpiryDate = x.ExpiryDate,
                UnitCost = x.UnitCost,
                QuantityOnHand = x.QuantityOnHand,
                FacilityId = x.FacilityId,
                FacilityName = _db.Facilities.Where(f => f.Id == x.FacilityId).Select(f => f.Name).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);
    }
}
