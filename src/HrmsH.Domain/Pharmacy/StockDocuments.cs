using HrmsH.Domain.Common;

namespace HrmsH.Domain.Pharmacy;

public enum StockTransferStatus
{
    /// <summary>The receiving facility asked for the stock.</summary>
    Requested = 0,
    /// <summary>The sending facility picked the batches (FEFO) and took them off its shelves.</summary>
    Shipped = 1,
    /// <summary>The receiving facility confirmed the arrival: the batches are on its shelves.</summary>
    Received = 2,
    Cancelled = 3
}

/// <summary>
/// A transfer between two facilities of a hospital: request → shipment → receipt. Between shipment and receipt the
/// quantity is "in transit": it is on neither facility's shelves, but every batch is tracked in <see cref="StockTransferPick"/>.
/// </summary>
public class StockTransfer : BaseEntity
{
    public int HospitalId { get; set; }
    public string Number { get; set; } = default!;
    public int FromFacilityId { get; set; }
    public int ToFacilityId { get; set; }
    public StockTransferStatus Status { get; set; } = StockTransferStatus.Requested;
    public DateTime RequestedAt { get; set; }
    public string? RequestedByName { get; set; }
    public string? RequestNote { get; set; }
    public DateTime? ShippedAt { get; set; }
    public string? ShippedByName { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public string? ReceivedByName { get; set; }
    public string? ReceiveNote { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelledByName { get; set; }
    public string? CancelReason { get; set; }
    public ICollection<StockTransferLine> Lines { get; set; } = new List<StockTransferLine>();
}

public class StockTransferLine : BaseEntity
{
    public int StockTransferId { get; set; }
    public StockTransfer StockTransfer { get; set; } = default!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = default!;
    public int QuantityRequested { get; set; }
    /// <summary>What the sender actually had and shipped (at most the requested quantity).</summary>
    public int QuantityShipped { get; set; }
    public ICollection<StockTransferPick> Picks { get; set; } = new List<StockTransferPick>();
}

/// <summary>One source batch of a shipped line, with its number, expiry and cost so the receiver gets the same batch.</summary>
public class StockTransferPick : BaseEntity
{
    public int StockTransferLineId { get; set; }
    public StockTransferLine Line { get; set; } = default!;
    public int SourceBatchId { get; set; }
    public int? DestinationBatchId { get; set; }
    public string? BatchNumber { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public decimal? UnitCost { get; set; }
    public int Quantity { get; set; }
}

public enum StockWriteOffKind
{
    /// <summary>Goods sent back to the supplier (wrong, damaged on delivery, recalled, close to expiry).</summary>
    SupplierReturn = 0,
    Expired = 1,
    Damaged = 2,
    Other = 3
}

/// <summary>
/// Stock that leaves the shelves without a sale: a return to the supplier or a write-off (expired, damaged…).
/// Posted at once; its value at cost is a loss (or, for a supplier return, a credit expected from the supplier).
/// </summary>
public class StockWriteOff : BaseEntity
{
    public int HospitalId { get; set; }
    public int? FacilityId { get; set; }
    public string Number { get; set; } = default!;
    public StockWriteOffKind Kind { get; set; }
    public int? SupplierId { get; set; }
    public string? SupplierName { get; set; }
    /// <summary>The supplier's document (credit note / return authorisation), for returns.</summary>
    public string? SupplierReference { get; set; }
    public string Reason { get; set; } = default!;
    public DateTime PostedAt { get; set; }
    public string? PostedByName { get; set; }
    public decimal TotalValue { get; set; }
    public ICollection<StockWriteOffLine> Lines { get; set; } = new List<StockWriteOffLine>();
}

public class StockWriteOffLine : BaseEntity
{
    public int StockWriteOffId { get; set; }
    public StockWriteOff StockWriteOff { get; set; } = default!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = default!;
    public int StockBatchId { get; set; }
    public string? BatchNumber { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal Value { get; set; }
}
