using HrmsH.Domain.Common;

namespace HrmsH.Domain.Patients;

public class Visit : BaseEntity
{
    public int? FacilityId { get; set; }
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;

    public int? DoctorId { get; set; }
    public DateTime VisitDate { get; set; } = DateTime.UtcNow;

    public string? ChiefComplaint { get; set; }
    public string? Notes { get; set; }
    public string? Diagnosis { get; set; }
    /// <summary>ICD-10 code for the diagnosis (optional).</summary>
    public string? DiagnosisCode { get; set; }

    public string VisitFormTemplate { get; set; } = VisitFormTemplates.General;
    public string? ClinicalDataJson { get; set; }

    public VisitStatus Status { get; set; } = VisitStatus.Open;
    public DateTime? CompletedAt { get; set; }
    /// <summary>The appointment and waiting-room ticket the visit was started from.</summary>
    public int? AppointmentId { get; set; }
    public int? QueueTicketId { get; set; }

    public ICollection<VisitService> VisitServices { get; set; } = new List<VisitService>();
}

public enum VisitStatus
{
    /// <summary>Being written; saved automatically.</summary>
    Open = 0,
    /// <summary>Finished; must be reopened before it can be changed.</summary>
    Completed = 1
}
