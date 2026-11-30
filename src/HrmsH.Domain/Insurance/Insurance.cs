using HrmsH.Domain.Common;
using HrmsH.Domain.Patients;

namespace HrmsH.Domain.Insurance;

/// <summary>A health insurance company (third-party payer).</summary>
public class Insurer : BaseEntity
{
    public int? HospitalId { get; set; }
    public string Name { get; set; } = default!;
    public string? Code { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    /// <summary>Days the insurer has to pay an approved claim (used for overdue alerts).</summary>
    public int PaymentTermsDays { get; set; } = 30;
    public bool IsActive { get; set; } = true;

    public ICollection<InsurancePlan> Plans { get; set; } = new List<InsurancePlan>();
}

/// <summary>
/// A product of an insurer with the share it covers per kind of charge
/// (consultations & procedures, laboratory, pharmacy) and an optional fixed co-payment per invoice.
/// </summary>
public class InsurancePlan : BaseEntity
{
    public int InsurerId { get; set; }
    public Insurer Insurer { get; set; } = default!;
    public string Name { get; set; } = default!;

    public decimal ServicesCoveragePercent { get; set; } = 80;
    public decimal LaboratoryCoveragePercent { get; set; } = 80;
    public decimal PharmacyCoveragePercent { get; set; }
    /// <summary>Fixed amount the patient always pays per invoice before coverage applies.</summary>
    public decimal CopayPerInvoice { get; set; }
    /// <summary>Maximum the insurer pays per calendar year per policy (null = unlimited).</summary>
    public decimal? AnnualLimit { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>A patient's policy with a plan.</summary>
public class PatientInsurance : BaseEntity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;
    public int InsurancePlanId { get; set; }
    public InsurancePlan InsurancePlan { get; set; } = default!;

    public string PolicyNumber { get; set; } = default!;
    public string? HolderName { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
    public bool IsPrimary { get; set; } = true;
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// The insurer's share of one invoice, sent to the insurer for payment.
/// Draft → Submitted → Approved / PartiallyApproved / Rejected → Paid.
/// </summary>
public class InsuranceClaim : BaseEntity
{
    public string ClaimNumber { get; set; } = default!;
    public int InvoiceId { get; set; }
    public Billing.Invoice Invoice { get; set; } = default!;
    public int PatientId { get; set; }
    public int PatientInsuranceId { get; set; }
    public int InsurerId { get; set; }

    public decimal ClaimedAmount { get; set; }
    public decimal? ApprovedAmount { get; set; }
    public decimal PaidAmount { get; set; }

    public ClaimStatus Status { get; set; } = ClaimStatus.Draft;
    public DateTime? SubmittedAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? DecisionNote { get; set; }

    public byte[]? RowVersion { get; set; }
}

public enum ClaimStatus
{
    Draft = 0,
    Submitted = 1,
    Approved = 2,
    PartiallyApproved = 3,
    Rejected = 4,
    Paid = 5,
    Cancelled = 6
}
