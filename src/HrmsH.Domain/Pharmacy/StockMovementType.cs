namespace HrmsH.Domain.Pharmacy;

public enum StockMovementType
{
    Purchase = 1,
    Adjustment = 2,
    Sale = 3,
    Return = 4,
    /// <summary>Quantity leaving a facility for another one.</summary>
    TransferOut = 5,
    /// <summary>Quantity arriving from another facility.</summary>
    TransferIn = 6,
    /// <summary>Quantity sent back to the supplier.</summary>
    SupplierReturn = 7,
    /// <summary>Quantity written off (expired, damaged…).</summary>
    WriteOff = 8
}

