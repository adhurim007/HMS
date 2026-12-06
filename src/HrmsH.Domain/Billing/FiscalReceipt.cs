using HrmsH.Domain.Common;

namespace HrmsH.Domain.Billing;

/// <summary>How the hospital's payments get a fiscal receipt. New ways are added here together with an IFiscalProvider.</summary>
public enum FiscalMode
{
    /// <summary>Not followed in this system.</summary>
    Off = 0,
    /// <summary>The receipt is printed on the hospital's own fiscal device; staff type its number here.</summary>
    Manual = 1
}

/// <summary>Fiscal receipt of one payment (or of a refund, which points to the receipt it corrects).</summary>
public class FiscalReceipt : BaseEntity
{
    public int HospitalId { get; set; }
    public int PaymentId { get; set; }
    public Payment Payment { get; set; } = default!;
    public FiscalMode Mode { get; set; }
    public string FiscalNumber { get; set; } = default!;
    /// <summary>Negative for a refund.</summary>
    public decimal Amount { get; set; }
    /// <summary>Number of the receipt a refund corrects.</summary>
    public string? CorrectsNumber { get; set; }
    public DateTime IssuedAt { get; set; }
    public string? IssuedByName { get; set; }
}
