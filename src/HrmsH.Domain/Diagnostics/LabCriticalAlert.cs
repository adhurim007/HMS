using HrmsH.Domain.Common;

namespace HrmsH.Domain.Diagnostics;

/// <summary>
/// A critical laboratory value that must reach the ordering doctor. Raised when the result is entered,
/// open until someone records that the doctor knows (in the app, or by phone with the name of who was told).
/// </summary>
public class LabCriticalAlert : BaseEntity
{
    public int PatientId { get; set; }
    public int LaboratoryOrderId { get; set; }
    public int LaboratoryResultId { get; set; }
    public LaboratoryResult LaboratoryResult { get; set; } = default!;

    /// <summary>Ordering doctor (StaffMemberId); null when the order names none, so the laboratory must phone.</summary>
    public int? DoctorId { get; set; }

    public string TestName { get; set; } = default!;
    public string Value { get; set; } = default!;
    public string? Unit { get; set; }
    public string? ReferenceRange { get; set; }
    public DateTime RaisedAt { get; set; }

    public DateTime? AcknowledgedAt { get; set; }
    public int? AcknowledgedByUserId { get; set; }
    public string? AcknowledgedByName { get; set; }
    public CriticalAlertChannel? Channel { get; set; }
    /// <summary>For a phone call: who was told (read back).</summary>
    public string? CommunicatedTo { get; set; }
    public string? Note { get; set; }
}

public enum CriticalAlertChannel
{
    InApp = 0,
    Phone = 1,
    InPerson = 2
}
