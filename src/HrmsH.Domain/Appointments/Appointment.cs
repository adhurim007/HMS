using HrmsH.Domain.Common;

namespace HrmsH.Domain.Appointments;

public class Appointment : BaseEntity
{
    public int? FacilityId { get; set; }
    public int PatientId { get; set; }
    public int? DoctorId { get; set; } // StaffMemberId
    public int? DepartmentId { get; set; }

    public DateTime ScheduledStart { get; set; }
    public DateTime? ScheduledEnd { get; set; }

    public AppointmentStatus Status { get; set; } = AppointmentStatus.Pending;
    public string? Reason { get; set; }
    /// <summary>The planned service: sets the default length and is put on the visit when it starts.</summary>
    public int? ServiceItemId { get; set; }
    /// <summary>Why it was cancelled (or marked as a no-show).</summary>
    public string? StatusReason { get; set; }
}

