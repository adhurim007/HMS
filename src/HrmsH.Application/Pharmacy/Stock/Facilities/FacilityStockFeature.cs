using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Pharmacy;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Pharmacy.Stock.Facilities;

public sealed record StockFacilityDto(int Id, string Name);

/// <summary>Usable (not expired) quantity of one product in every facility; Unassigned is legacy stock without a facility.</summary>
public sealed record FacilityStockRowDto(
    int ProductId, string Code, string Name, string? Unit, int? ReorderLevel, int Total, int Unassigned, IReadOnlyDictionary<int, int> ByFacility);

public sealed record FacilityStockDto(IReadOnlyList<StockFacilityDto> Facilities, bool HasUnassigned, IReadOnlyList<FacilityStockRowDto> Rows);

internal static class HospitalFacilities
{
    public static IQueryable<Domain.Organization.Facility> Of(IHrmsDbContext db, ICurrentUserService user) =>
        db.Facilities.AsNoTracking().Where(f => (user.IsSuperAdmin && user.HospitalId == null) || f.HospitalId == user.HospitalId);
}

/// <summary>Stock of every product side by side per facility, to see where medicines are and what to move.</summary>
public sealed record GetFacilityStockQuery(string? Search) : IRequest<FacilityStockDto>;

public sealed class GetFacilityStockQueryHandler : IRequestHandler<GetFacilityStockQuery, FacilityStockDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public GetFacilityStockQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<FacilityStockDto> Handle(GetFacilityStockQuery r, CancellationToken ct)
    {
        var today = _clock.UtcNow.Date;
        var facilities = await HospitalFacilities.Of(_db, _user).OrderBy(f => f.Name).Select(f => new StockFacilityDto(f.Id, f.Name)).ToListAsync(ct);

        var batches = _db.StockBatches.AsNoTracking().Where(b => b.QuantityOnHand > 0 && (b.ExpiryDate == null || b.ExpiryDate >= today));
        if (!string.IsNullOrWhiteSpace(r.Search))
        {
            var s = r.Search.Trim();
            batches = batches.Where(b => b.Product.Name.Contains(s) || b.Product.Code.Contains(s) || (b.Product.GenericName != null && b.Product.GenericName.Contains(s)));
        }
        var sums = await batches.GroupBy(b => new { b.ProductId, b.FacilityId })
            .Select(g => new { g.Key.ProductId, g.Key.FacilityId, Qty = g.Sum(b => b.QuantityOnHand) })
            .ToListAsync(ct);

        var productIds = sums.Select(x => x.ProductId).Distinct().ToList();
        var products = await _db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Code, p.Name, p.Unit, p.ReorderLevel }).ToListAsync(ct);

        var rows = products.OrderBy(p => p.Name).Take(1000).Select(p =>
        {
            var mine = sums.Where(x => x.ProductId == p.Id).ToList();
            var by = mine.Where(x => x.FacilityId != null).ToDictionary(x => x.FacilityId!.Value, x => x.Qty);
            return new FacilityStockRowDto(p.Id, p.Code, p.Name, p.Unit, p.ReorderLevel, mine.Sum(x => x.Qty),
                mine.Where(x => x.FacilityId == null).Sum(x => x.Qty), by);
        }).ToList();

        return new FacilityStockDto(facilities, rows.Any(x => x.Unassigned > 0), rows);
    }
}

/// <summary>
/// Moves part (or all) of a batch to another facility of the same hospital; the expiry, batch number and cost go with it.
/// Also how legacy batches without a facility are assigned to one.
/// </summary>
public sealed record TransferStockCommand(int StockBatchId, int ToFacilityId, int Quantity, string? Note) : IRequest<TransferStockResultDto>;

public sealed record TransferStockResultDto(int FromBatchId, int ToBatchId, int Quantity, int RemainingInSource);

public sealed class TransferStockCommandValidator : AbstractValidator<TransferStockCommand>
{
    public TransferStockCommandValidator()
    {
        RuleFor(x => x.StockBatchId).GreaterThan(0);
        RuleFor(x => x.ToFacilityId).GreaterThan(0);
        RuleFor(x => x.Quantity).GreaterThan(0).WithMessage(Tr.T("Enter a quantity greater than zero."));
        RuleFor(x => x.Note).MaximumLength(300);
    }
}

public sealed class TransferStockCommandHandler : IRequestHandler<TransferStockCommand, TransferStockResultDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public TransferStockCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<TransferStockResultDto> Handle(TransferStockCommand r, CancellationToken ct)
    {
        var source = await _db.StockBatches.FirstOrDefaultAsync(b => b.Id == r.StockBatchId, ct)
            ?? throw new NotFoundException(Tr.T("Stock batch not found."));
        var target = await HospitalFacilities.Of(_db, _user).Where(f => f.Id == r.ToFacilityId).Select(f => new { f.Id, f.Name }).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException(Tr.T("The chosen facility does not belong to this hospital."));
        if (source.FacilityId == target.Id)
            throw new InvalidOperationException(Tr.T("The batch is already in this facility."));
        if (r.Quantity > source.QuantityOnHand)
            throw new InvalidOperationException(Tr.F("Only {0} in this batch.", source.QuantityOnHand));

        var fromName = source.FacilityId is int fromId
            ? await _db.Facilities.AsNoTracking().Where(f => f.Id == fromId).Select(f => f.Name).FirstOrDefaultAsync(ct)
            : Tr.T("unassigned stock");
        var now = _clock.UtcNow;
        var note = string.IsNullOrWhiteSpace(r.Note) ? "" : " – " + r.Note.Trim();

        StockBatch destination;
        if (source.FacilityId == null && r.Quantity == source.QuantityOnHand)
        {
            // Assigning a whole legacy batch: no split needed.
            source.FacilityId = target.Id;
            destination = source;
        }
        else
        {
            destination = await _db.StockBatches.FirstOrDefaultAsync(b =>
                b.FacilityId == target.Id && b.ProductId == source.ProductId && b.BatchNumber == source.BatchNumber &&
                b.ExpiryDate == source.ExpiryDate && b.UnitCost == source.UnitCost, ct)
                ?? new StockBatch
                {
                    FacilityId = target.Id, ProductId = source.ProductId, BatchNumber = source.BatchNumber,
                    ExpiryDate = source.ExpiryDate, UnitCost = source.UnitCost, QuantityOnHand = 0
                };
            if (destination.Id == 0) _db.StockBatches.Add(destination);
            source.QuantityOnHand -= r.Quantity;
            destination.QuantityOnHand += r.Quantity;
        }
        await _db.SaveChangesAsync(ct);

        _db.StockMovements.AddRange(
            new StockMovement
            {
                FacilityId = source.FacilityId == target.Id ? null : source.FacilityId, ProductId = source.ProductId, StockBatchId = source.Id,
                Type = StockMovementType.TransferOut, Quantity = r.Quantity, MovementDate = now,
                Reason = Tr.F("Transfer to {0}", target.Name) + note
            },
            new StockMovement
            {
                FacilityId = target.Id, ProductId = source.ProductId, StockBatchId = destination.Id,
                Type = StockMovementType.TransferIn, Quantity = r.Quantity, MovementDate = now,
                Reason = Tr.F("Transfer from {0}", fromName ?? "") + note
            });
        await _db.SaveChangesAsync(ct);

        return new TransferStockResultDto(source.Id, destination.Id, r.Quantity, source.Id == destination.Id ? 0 : source.QuantityOnHand);
    }
}
