using HrmsH.Application.Abstractions;
using HrmsH.Domain.Pharmacy;
using Microsoft.EntityFrameworkCore;
using HrmsH.Application.Pharmacy.Stock;

namespace HrmsH.Application.Pharmacy.Stock.StockAllocation;

public sealed record FefoAllocationChunk(int StockBatchId, int ProductId, int Quantity, decimal UnitCost);

public sealed class FefoAllocationResult
{
    public required IReadOnlyList<FefoAllocationChunk> Chunks { get; init; }
    public required int AllocatedQuantity { get; init; }
    public required decimal TotalCost { get; init; }
}

/// <summary>
/// FEFO allocator: split required quantity across multiple batches ordered by expiry (oldest first).
/// </summary>
public sealed class FefoStockAllocator
{
    private readonly IHrmsDbContext _db;
    private readonly int? _facilityId;

    /// <param name="facilityId">Active facility: only its batches are used (all of the hospital's when null).</param>
    public FefoStockAllocator(IHrmsDbContext db, int? facilityId = null)
    {
        _db = db;
        _facilityId = facilityId;
    }

    public async Task<FefoAllocationResult> AllocateForSale(
        int productId,
        int requiredQuantity,
        CancellationToken cancellationToken)
    {
        if (requiredQuantity <= 0)
            throw new InvalidOperationException("Required quantity must be greater than 0.");

        var productName = await _db.Products
            .AsNoTracking()
            .Where(p => p.Id == productId)
            .Select(p => p.Name)
            .FirstOrDefaultAsync(cancellationToken);

        var thresholdDate = DateTime.UtcNow;
        var today = thresholdDate.Date;

        var batches = await _db.StockBatches
            .AsNoTracking()
            .ForFacility(_facilityId)
            .Where(b => b.ProductId == productId && b.QuantityOnHand > 0)
            // Never dispense expired stock (a batch is usable through its expiry date).
            .Where(b => b.ExpiryDate == null || b.ExpiryDate >= today)
            .OrderBy(b => b.ExpiryDate ?? DateTime.MaxValue)
            .ThenBy(b => b.Id)
            .Select(b => new
            {
                b.Id,
                b.QuantityOnHand,
                b.UnitCost,
            })
            .ToListAsync(cancellationToken);

        var remaining = requiredQuantity;
        var chunks = new List<FefoAllocationChunk>();
        decimal totalCost = 0m;

        foreach (var batch in batches)
        {
            if (remaining == 0)
                break;

            if (!batch.UnitCost.HasValue)
                throw new InvalidOperationException(
                    $"Missing UnitCost for batch {batch.Id}. Cannot compute COGS at {thresholdDate:O}.");

            var take = Math.Min(remaining, batch.QuantityOnHand);
            if (take <= 0)
                continue;

            remaining -= take;

            var chunkUnitCost = batch.UnitCost.Value;
            chunks.Add(new FefoAllocationChunk(
                StockBatchId: batch.Id,
                ProductId: productId,
                Quantity: take,
                UnitCost: chunkUnitCost));

            totalCost += chunkUnitCost * take;
        }

        if (remaining > 0)
        {
            var name = !string.IsNullOrWhiteSpace(productName) ? productName : $"Product {productId}";
            throw new InvalidOperationException(
                $"Insufficient non-expired stock for product '{name}'. Requested {requiredQuantity}, available {requiredQuantity - remaining}.");
        }

        return new FefoAllocationResult
        {
            Chunks = chunks,
            AllocatedQuantity = requiredQuantity,
            TotalCost = totalCost
        };
    }
}

