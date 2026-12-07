using HrmsH.Domain.Common;

namespace HrmsH.Domain.Billing;

public class Payment : BaseEntity
{
    public int? FacilityId { get; set; }
    public int InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = default!;
    public int? InstallmentItemId { get; set; }
    public InstallmentItem? InstallmentItem { get; set; }

    public DateTime PaymentDate { get; set; } = DateTime.UtcNow;
    public decimal Amount { get; set; }
    public string? Method { get; set; } // Cash, Card, Transfer, etc.
    public string? Reference { get; set; }

    /// <summary>Set when the payment came from an insurer for this claim (null = paid by the patient).</summary>
    public int? InsuranceClaimId { get; set; }

    /// <summary>Set on the negative payment that takes back a payment recorded by mistake.</summary>
    public int? ReversesPaymentId { get; set; }
    public string? ReversalReason { get; set; }

    /// <summary>Cash register shift the payment was taken in (null when no shift was open).</summary>
    public int? CashRegisterSessionId { get; set; }
    public CashRegisterSession? CashRegisterSession { get; set; }
}

