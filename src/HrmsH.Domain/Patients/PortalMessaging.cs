using HrmsH.Domain.Common;

namespace HrmsH.Domain.Patients;

public enum PortalThreadCategory
{
    General = 0,
    Appointment = 1,
    Results = 2,
    Prescription = 3,
    Billing = 4
}

public enum PortalThreadStatus
{
    Open = 0,
    Closed = 1
}

/// <summary>
/// A secure conversation between a patient (in the portal) and the clinic, optionally addressed to one doctor.
/// Messages stay inside the system; e-mail only says that a new message is waiting.
/// </summary>
public class PortalThread : BaseEntity
{
    public int HospitalId { get; set; }
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;
    /// <summary>Staff member (doctor) the patient wrote to; null = the clinic in general.</summary>
    public int? DoctorId { get; set; }
    public PortalThreadCategory Category { get; set; }
    public string Subject { get; set; } = default!;
    public PortalThreadStatus Status { get; set; } = PortalThreadStatus.Open;
    public DateTime LastMessageAt { get; set; }
    /// <summary>The patient has not read the clinic's last answer.</summary>
    public bool UnreadByPatient { get; set; }
    /// <summary>The clinic has not read the patient's last message.</summary>
    public bool UnreadByStaff { get; set; }
    public ICollection<PortalMessage> Messages { get; set; } = new List<PortalMessage>();
}

public class PortalMessage : BaseEntity
{
    public int ThreadId { get; set; }
    public PortalThread Thread { get; set; } = default!;
    public bool FromPatient { get; set; }
    public int? AuthorUserId { get; set; }
    public string AuthorName { get; set; } = default!;
    public string Body { get; set; } = default!;
    public DateTime SentAt { get; set; }
}

/// <summary>
/// Lets one patient's portal account (a parent, a guardian, a carer) open another patient's record.
/// Set up by the reception desk; ending it (RevokedAt) removes the access at once.
/// </summary>
public class PortalFamilyLink : BaseEntity
{
    public int HospitalId { get; set; }
    public int GuardianPatientId { get; set; }
    public int DependentPatientId { get; set; }
    public string Relationship { get; set; } = default!;
    public DateTime? RevokedAt { get; set; }
}
