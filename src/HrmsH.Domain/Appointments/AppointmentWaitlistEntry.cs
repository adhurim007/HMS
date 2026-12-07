using HrmsH.Domain.Common;
using HrmsH.Domain.Patients;

namespace HrmsH.Domain.Appointments;

public enum WaitlistStatus
{
    Waiting = 0,
    Booked = 1,
    Removed = 2
}

/// <summary>A patient who wants an appointment when a place becomes free.</summary>
public class AppointmentWaitlistEntry : BaseEntity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;
    /// <summary>Null = any doctor.</summary>
    public int? DoctorId { get; set; }
    public DateOnly? PreferredFrom { get; set; }
    public DateOnly? PreferredTo { get; set; }
    public string? Notes { get; set; }
    public bool IsUrgent { get; set; }
    public WaitlistStatus Status { get; set; } = WaitlistStatus.Waiting;
    /// <summary>The appointment that ended the wait.</summary>
    public int? AppointmentId { get; set; }
}
