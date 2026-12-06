using HrmsH.Domain.Common;

namespace HrmsH.Domain.Pharmacy;

public class StockBatch : BaseEntity
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = default!;

    /// <summary>
    /// Facility whose shelves hold this batch. Each facility sells and counts only its own stock.
    /// Null only for hospitals without facilities (or legacy rows): such a batch is usable everywhere.
    /// </summary>
    public int? FacilityId { get; set; }

    public string? BatchNumber { get; set; }
    public DateTime? ExpiryDate { get; set; }

    // Unit cost used for COGS calculations when selling/consuming this batch.
    // May be null for legacy batches; COGS must block in that case.
    public decimal? UnitCost { get; set; }

    public int QuantityOnHand { get; set; }

    /// <summary>Optimistic concurrency token (SQL Server rowversion).</summary>
    public byte[]? RowVersion { get; set; }
}

