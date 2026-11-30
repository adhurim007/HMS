using HrmsH.Domain.Common;

namespace HrmsH.Domain.Patients;

public class Patient : BaseEntity
{
    /// <summary>
    /// Hospital (tenant) the patient record belongs to. Every query is filtered to the signed-in
    /// user's hospital by a global query filter; only SuperAdmin sees all hospitals.
    /// </summary>
    public int? HospitalId { get; set; }

    public string MedicalRecordNumber { get; set; } = default!;
    public string FullName { get; set; } = default!;

    public DateTime? DateOfBirth { get; set; }
    public Gender Gender { get; set; }

    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }

    public string? BloodGroup { get; set; }
    public string? ChronicConditions { get; set; }
    public string? Allergies { get; set; }

    public string? ParentGuardianName { get; set; }
    public decimal? PediatricMtl { get; set; }
    public decimal? PediatricGjtl { get; set; }
    public decimal? PediatricPkl { get; set; }
    public bool? PriorLiveBirth { get; set; }
    public bool? PriorAbortion { get; set; }

    public ICollection<Visit> Visits { get; set; } = new List<Visit>();
}
