using HrmsH.Domain.Common;

namespace HrmsH.Domain.Billing;

/// <summary>
/// A cashier shift: opened with a cash float, collects payments, and is closed with a physical
/// cash count. The difference between counted and expected cash is recorded on close.
/// </summary>
public class CashRegisterSession : BaseEntity
{
    public int? FacilityId { get; set; }

    public int OpenedByUserId { get; set; }
    public string OpenedByName { get; set; } = default!;
    public DateTime OpenedAt { get; set; }
    public decimal OpeningBalance { get; set; }
    public string? OpeningNotes { get; set; }

    public int? ClosedByUserId { get; set; }
    public string? ClosedByName { get; set; }
    public DateTime? ClosedAt { get; set; }

    /// <summary>Opening balance + cash payments, computed when the shift is closed.</summary>
    public decimal? ExpectedCash { get; set; }
    /// <summary>Cash physically counted by the cashier at close.</summary>
    public decimal? CountedCash { get; set; }
    /// <summary>CountedCash - ExpectedCash (negative = shortage).</summary>
    public decimal? Difference { get; set; }
    public decimal? TotalCollected { get; set; }
    public string? ClosingNotes { get; set; }

    public CashRegisterSessionStatus Status { get; set; } = CashRegisterSessionStatus.Open;

    public byte[]? RowVersion { get; set; }

    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
}

public enum CashRegisterSessionStatus
{
    Open = 0,
    Closed = 1
}
