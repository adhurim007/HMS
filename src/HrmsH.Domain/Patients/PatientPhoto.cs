using HrmsH.Domain.Common;

namespace HrmsH.Domain.Patients;

/// <summary>The patient's photo, kept apart from the patient row so lists do not load it.</summary>
public class PatientPhoto : BaseEntity
{
    public int PatientId { get; set; }
    public byte[] Content { get; set; } = default!;
    public string ContentType { get; set; } = default!;
}
