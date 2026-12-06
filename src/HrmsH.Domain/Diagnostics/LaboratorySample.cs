using HrmsH.Domain.Common;

namespace HrmsH.Domain.Diagnostics;

public class LaboratorySample : BaseEntity
{
    public int LaboratoryOrderId { get; set; }
    public LaboratoryOrder LaboratoryOrder { get; set; } = default!;

    public string SampleType { get; set; } = default!; // Blood, Urine, etc.
    public DateTime CollectedAt { get; set; }
    public int CollectedById { get; set; } // StaffMemberId
    public string SampleBarcode { get; set; } = default!;

    /// <summary>When the laboratory scanned the tube at reception.</summary>
    public DateTime? ReceivedAt { get; set; }
    public string? ReceivedByName { get; set; }
    /// <summary>Set when the tube is unusable (haemolysed, clotted, wrong tube, unlabelled…); a new sample is needed.</summary>
    public DateTime? RejectedAt { get; set; }
    public string? RejectionReason { get; set; }

    public ICollection<LaboratoryResult> Results { get; set; } = new List<LaboratoryResult>();
}

