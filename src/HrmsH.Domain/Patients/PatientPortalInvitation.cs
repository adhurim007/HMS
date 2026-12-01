using HrmsH.Domain.Common;

namespace HrmsH.Domain.Patients;

/// <summary>
/// One-time code that lets a patient create their portal account. Only a hash of the code is stored; the code itself
/// is shown once to the staff member who hands it to the patient. A code expires, can be revoked and works once.
/// </summary>
public class PatientPortalInvitation : BaseEntity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;

    /// <summary>SHA-256 of the normalised code (hex).</summary>
    public string CodeHash { get; set; } = default!;

    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    /// <summary>Failed activation attempts with this code; the code is burnt after too many.</summary>
    public int FailedAttempts { get; set; }

    public string? CreatedByName { get; set; }
}
