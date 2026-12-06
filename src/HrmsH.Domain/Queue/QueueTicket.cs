using HrmsH.Domain.Common;
using HrmsH.Domain.Patients;

namespace HrmsH.Domain.Queue;

/// <summary>
/// A waiting-room ticket: issued at check-in, called to a room, served and completed.
/// Numbers restart every day per facility and prefix (e.g. "P-012" for Pediatrics).
/// </summary>
public class QueueTicket : BaseEntity
{
    public int? FacilityId { get; set; }

    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;

    public int? DepartmentId { get; set; }
    public int? DoctorId { get; set; } // StaffMemberId
    public int? AppointmentId { get; set; }

    /// <summary>Clinic-local calendar day the ticket belongs to.</summary>
    public DateTime ServiceDate { get; set; }
    public string Prefix { get; set; } = "A";
    public int Number { get; set; }

    public QueuePriority Priority { get; set; } = QueuePriority.Normal;
    /// <summary>Colour level from the latest triage; orders the queue before priority and arrival time.</summary>
    public HrmsH.Domain.Clinical.TriageLevel? TriageLevel { get; set; }
    public DateTime? TriagedAt { get; set; }
    public QueueTicketStatus Status { get; set; } = QueueTicketStatus.Waiting;

    public DateTime CheckedInAt { get; set; }
    public DateTime? CalledAt { get; set; }
    public DateTime? ServiceStartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int CallCount { get; set; }

    public string? Room { get; set; }
    public string? CalledByName { get; set; }
    public string? Notes { get; set; }

    public byte[]? RowVersion { get; set; }

    public string DisplayCode => $"{Prefix}-{Number:D3}";
}

public enum QueueTicketStatus
{
    Waiting = 0,
    Called = 1,
    InService = 2,
    Completed = 3,
    NoShow = 4,
    Cancelled = 5
}

public enum QueuePriority
{
    Normal = 0,
    Elderly = 1,
    Urgent = 2
}
