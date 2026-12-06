using HrmsH.Domain.Common;

namespace HrmsH.Domain.Pharmacy;

public class Product : BaseEntity
{
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    /// <summary>The package barcode (EAN-13, GTIN, …) read by a scanner or the phone camera.</summary>
    public string? Barcode { get; set; }
    public string? GenericName { get; set; }
    public string? Strength { get; set; }
    public string? Unit { get; set; }
    public decimal? DefaultSalePrice { get; set; }

    /// <summary>Alert when non-expired stock on hand falls to or below this quantity (null = no alert).</summary>
    public int? ReorderLevel { get; set; }

    public bool IsActive { get; set; } = true;
    public ICollection<StockBatch> Batches { get; set; } = new List<StockBatch>();
}

