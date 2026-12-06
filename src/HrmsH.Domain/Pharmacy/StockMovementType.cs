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
    TransferIn = 6
}

