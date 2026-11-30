using HrmsH.Domain.Common;

namespace HrmsH.Domain.Inpatient;

/// <summary>
/// A doctor's medication order for an admitted patient (e.g. Ceftriaxone 1 g IV at 08:00 and 20:00).
/// Scheduled orders generate administration slots every day at <see cref="ScheduleTimes"/>;
/// PRN ("as needed") orders are given on demand.
/// </summary>
public class MedicationOrder : BaseEntity
{
    public int AdmissionId { get; set; }
    public Admission Admission { get; set; } = default!;

    public int? ProductId { get; set; }
    public string DrugName { get; set; } = default!;
    public string Dose { get; set; } = default!;          // "1 g", "500 mg", "10 IU"
    public MedicationRoute Route { get; set; } = MedicationRoute.Oral;
    /// <summary>Clinic-local times of day, comma separated "08:00,20:00". Empty for PRN.</summary>
    public string? ScheduleTimes { get; set; }
    public bool IsPrn { get; set; }
    public string? Instructions { get; set; }

    public DateTime StartAt { get; set; }
    public DateTime? EndAt { get; set; }
    public MedicationOrderStatus Status { get; set; } = MedicationOrderStatus.Active;

    public int? OrderedByDoctorId { get; set; }
    public string? OrderedByName { get; set; }
    public DateTime? StoppedAt { get; set; }
    public string? StoppedByName { get; set; }
    public string? StopReason { get; set; }

    public ICollection<MedicationAdministration> Administrations { get; set; } = new List<MedicationAdministration>();
}

public enum MedicationRoute
{
    Oral = 0,
    Intravenous = 1,
    Intramuscular = 2,
    Subcutaneous = 3,
    Inhalation = 4,
    Topical = 5,
    Rectal = 6,
    Sublingual = 7,
    Other = 8
}

public enum MedicationOrderStatus
{
    Active = 0,
    Stopped = 1,
    Completed = 2
}

/// <summary>One entry of the medication administration record (MAR).</summary>
public class MedicationAdministration : BaseEntity
{
    public int MedicationOrderId { get; set; }
    public MedicationOrder MedicationOrder { get; set; } = default!;

    /// <summary>The scheduled dose this entry answers (UTC); null for PRN doses.</summary>
    public DateTime? ScheduledFor { get; set; }
    public DateTime RecordedAt { get; set; }
    public AdministrationStatus Status { get; set; }
    public string? RecordedByName { get; set; }
    public string? Notes { get; set; }
}

public enum AdministrationStatus
{
    Given = 0,
    Refused = 1,
    Held = 2,
    Missed = 3
}

/// <summary>Free-text nursing documentation during an admission.</summary>
public class NursingNote : BaseEntity
{
    public int AdmissionId { get; set; }
    public Admission Admission { get; set; } = default!;
    public DateTime WrittenAt { get; set; }
    public string? AuthorName { get; set; }
    public NursingNoteCategory Category { get; set; } = NursingNoteCategory.Observation;
    public string Text { get; set; } = default!;
}

public enum NursingNoteCategory
{
    Observation = 0,
    Care = 1,
    Handover = 2,
    Incident = 3
}
