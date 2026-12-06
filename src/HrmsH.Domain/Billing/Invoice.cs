using HrmsH.Domain.Common;

namespace HrmsH.Domain.Billing;

public class Invoice : BaseEntity
{
    public string InvoiceNumber { get; set; } = default!;
    public int? FacilityId { get; set; }
    public int PatientId { get; set; }
    public DateTime InvoiceDate { get; set; } = DateTime.UtcNow;

    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    /// <summary>Sum of credit notes; already subtracted from <see cref="TotalAmount"/> (original amount = total + credited).</summary>
    public decimal CreditedAmount { get; set; }
    /// <summary>Sum of approved discounts; already subtracted from <see cref="TotalAmount"/>.</summary>
    public decimal DiscountAmount { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Unpaid;

    /// <summary>Policy applied to this invoice (null = the patient pays everything).</summary>
    public int? PatientInsuranceId { get; set; }
    /// <summary>Part of <see cref="TotalAmount"/> claimed from the insurer.</summary>
    public decimal InsurerAmount { get; set; }

    /// <summary>What the patient owes: total minus the insurer's share.</summary>
    public decimal PatientAmount => TotalAmount - InsurerAmount;

    /// <summary>Optimistic concurrency token (SQL Server rowversion).</summary>
    public byte[]? RowVersion { get; set; }

    public ICollection<InvoiceItem> Items { get; set; } = new List<InvoiceItem>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
    public ICollection<InstallmentPlan> InstallmentPlans { get; set; } = new List<InstallmentPlan>();
    public ICollection<CreditNote> CreditNotes { get; set; } = new List<CreditNote>();
    public ICollection<InvoiceDiscount> Discounts { get; set; } = new List<InvoiceDiscount>();
}

