using HrmsH.Domain.Common;

namespace HrmsH.Domain.Clinical;

public enum FavoriteKind
{
    Diagnosis = 0,
    Medicine = 1
}

/// <summary>
/// A diagnosis or medicine a clinician pinned for quick use. Medicines keep the dosing the clinician usually writes,
/// so one click fills the prescription line. Personal: only its owner sees it.
/// </summary>
public class ClinicalFavorite : BaseEntity
{
    public int? HospitalId { get; set; }
    public int UserId { get; set; }
    public FavoriteKind Kind { get; set; }

    /// <summary>ICD-10 code (diagnosis).</summary>
    public string? Code { get; set; }
    /// <summary>Diagnosis title or medicine name, as shown on the chip.</summary>
    public string Label { get; set; } = default!;

    public int? ProductId { get; set; }
    public string? Dosage { get; set; }
    public string? Frequency { get; set; }
    public string? Duration { get; set; }
    public int? Quantity { get; set; }
    public string? Instructions { get; set; }

    public int DisplayOrder { get; set; }
}

/// <summary>
/// Ready text for a visit: complaint, history and examination notes, diagnosis. Personal (<see cref="OwnerUserId"/> set)
/// or shared with the hospital, optionally only with one department. Shared templates are managed by administrators.
/// </summary>
public class ClinicalTemplate : BaseEntity
{
    public int? HospitalId { get; set; }
    /// <summary>Null = shared template.</summary>
    public int? OwnerUserId { get; set; }
    /// <summary>For shared templates: limit to one department (null = whole hospital).</summary>
    public int? DepartmentId { get; set; }

    public string Name { get; set; } = default!;
    public string? ChiefComplaint { get; set; }
    public string? Notes { get; set; }
    public string? Diagnosis { get; set; }
    public string? DiagnosisCode { get; set; }
    public bool IsActive { get; set; } = true;
}
