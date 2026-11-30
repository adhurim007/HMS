using HrmsH.Domain.Common;

namespace HrmsH.Domain.Pharmacy;

/// <summary>A medicine / consumables supplier (shared across hospitals when HospitalId is null).</summary>
public class Supplier : BaseEntity
{
    public int? HospitalId { get; set; }
    public string Name { get; set; } = default!;
    public string? Code { get; set; }
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    /// <summary>Usual days between ordering and delivery (used for the expected date).</summary>
    public int LeadTimeDays { get; set; } = 3;
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Order sent to a supplier. Draft → Ordered → PartiallyReceived → Received (or Cancelled).
/// Goods are received against it through pharmacy purchase invoices, which create the stock batches.
/// </summary>
public class PurchaseOrder : BaseEntity
{
    public string OrderNumber { get; set; } = default!;
    public int FacilityId { get; set; }
    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = default!;

    public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;
    public DateTime? OrderedAt { get; set; }
    public DateTime? ExpectedAt { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public string? Notes { get; set; }
    public string? CreatedByName { get; set; }
    public decimal TotalAmount { get; set; }

    public byte[]? RowVersion { get; set; }

    public ICollection<PurchaseOrderLine> Lines { get; set; } = new List<PurchaseOrderLine>();
}

public class PurchaseOrderLine : BaseEntity
{
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = default!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = default!;
    public int QuantityOrdered { get; set; }
    public int QuantityReceived { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }

    public int QuantityOutstanding => Math.Max(0, QuantityOrdered - QuantityReceived);
}

public enum PurchaseOrderStatus
{
    Draft = 0,
    Ordered = 1,
    PartiallyReceived = 2,
    Received = 3,
    Cancelled = 4
}
