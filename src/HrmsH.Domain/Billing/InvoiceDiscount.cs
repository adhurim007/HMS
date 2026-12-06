using HrmsH.Domain.Common;

namespace HrmsH.Domain.Billing;

public enum DiscountKind
{
    Percent = 0,
    Amount = 1
}

public enum DiscountStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

/// <summary>
/// A discount on an invoice. Within the requester's role limit it is approved at once; above it, a manager approves or
/// rejects it. Only an approved discount changes the invoice: it is subtracted from the total (see <see cref="Invoice.DiscountAmount"/>).
/// </summary>
public class InvoiceDiscount : BaseEntity
{
    public int InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = default!;

    public DiscountKind Kind { get; set; }
    /// <summary>The percentage or the amount as entered.</summary>
    public decimal Value { get; set; }
    /// <summary>The money it takes off the invoice.</summary>
    public decimal Amount { get; set; }
    /// <summary>Share of the invoice total before the discount, in percent.</summary>
    public decimal Percent { get; set; }
    public string Reason { get; set; } = default!;

    public DiscountStatus Status { get; set; } = DiscountStatus.Pending;
    public DateTime RequestedAt { get; set; }
    public int? RequestedByUserId { get; set; }
    public string? RequestedByName { get; set; }
    public DateTime? DecidedAt { get; set; }
    public int? DecidedByUserId { get; set; }
    public string? DecidedByName { get; set; }
    public string? DecisionNote { get; set; }
}
