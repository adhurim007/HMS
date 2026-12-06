using HrmsH.Domain.Common;

namespace HrmsH.Domain.Billing;

/// <summary>
/// Correction of an issued invoice (wrong service, discount, cancelled visit). It lowers the invoice amount; when the patient had
/// already paid more than the new amount, the difference is refunded as a negative payment in the cashier's shift.
/// </summary>
public class CreditNote : BaseEntity
{
    /// <summary>NK-yyyy-00001</summary>
    public string Number { get; set; } = default!;
    public int InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = default!;
    public int PatientId { get; set; }
    public int? FacilityId { get; set; }

    public DateTime IssuedAt { get; set; }
    public string? IssuedByName { get; set; }
    public string Reason { get; set; } = default!;

    public decimal Amount { get; set; }
    /// <summary>Money given back to the patient (0 when the credit only reduced what was still owed).</summary>
    public decimal RefundAmount { get; set; }
    public string? RefundMethod { get; set; }
    /// <summary>The negative payment recording the refund.</summary>
    public int? RefundPaymentId { get; set; }

    public ICollection<CreditNoteLine> Lines { get; set; } = new List<CreditNoteLine>();
}

public class CreditNoteLine : BaseEntity
{
    public int CreditNoteId { get; set; }
    public CreditNote CreditNote { get; set; } = default!;
    /// <summary>Invoice line being credited; null for a free-amount line such as a discount.</summary>
    public int? InvoiceItemId { get; set; }
    public string Description { get; set; } = default!;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}
