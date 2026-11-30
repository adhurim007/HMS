using HrmsH.Domain.Common;
using HrmsH.Domain.Patients;

namespace HrmsH.Domain.Inpatient;

/// <summary>A hospital ward (e.g. "Internal medicine – 2nd floor") inside a facility.</summary>
public class Ward : BaseEntity
{
    public int FacilityId { get; set; }
    public int? DepartmentId { get; set; }
    public string Name { get; set; } = default!;
    public string? Code { get; set; }
    public string? Floor { get; set; }
    /// <summary>Price per night used for the stay invoice on discharge (0 = not billed).</summary>
    public decimal DailyRate { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<Bed> Beds { get; set; } = new List<Bed>();
}

public class Bed : BaseEntity
{
    public int WardId { get; set; }
    public Ward Ward { get; set; } = default!;
    public string Code { get; set; } = default!;
    public BedStatus Status { get; set; } = BedStatus.Available;
    public bool IsActive { get; set; } = true;

    public byte[]? RowVersion { get; set; }
}

public enum BedStatus
{
    Available = 0,
    Occupied = 1,
    Cleaning = 2,
    OutOfService = 3
}

/// <summary>An inpatient stay, from admission to discharge.</summary>
public class Admission : BaseEntity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;

    public int FacilityId { get; set; }
    public int WardId { get; set; }
    public int BedId { get; set; }
    public int? AttendingDoctorId { get; set; } // StaffMemberId

    public DateTime AdmittedAt { get; set; }
    public string? AdmissionReason { get; set; }
    public string? AdmittingDiagnosis { get; set; }
    /// <summary>ICD-10 code of the admitting diagnosis.</summary>
    public string? AdmittingDiagnosisCode { get; set; }
    /// <summary>Final (discharge) diagnosis, text and ICD-10 code.</summary>
    public string? DischargeDiagnosis { get; set; }
    public string? DischargeDiagnosisCode { get; set; }
    /// <summary>Follow-up advice printed on the discharge letter.</summary>
    public string? FollowUpInstructions { get; set; }

    public AdmissionStatus Status { get; set; } = AdmissionStatus.Admitted;
    public DateTime? DischargedAt { get; set; }
    public DischargeDisposition? Disposition { get; set; }
    public string? DischargeSummary { get; set; }
    public int? StayInvoiceId { get; set; }

    public byte[]? RowVersion { get; set; }

    public ICollection<BedMovement> Movements { get; set; } = new List<BedMovement>();
}

public enum AdmissionStatus
{
    Admitted = 0,
    Discharged = 1
}

public enum DischargeDisposition
{
    Home = 0,
    TransferredToOtherHospital = 1,
    AgainstMedicalAdvice = 2,
    Deceased = 3
}

/// <summary>Audit trail of bed changes during an admission (admit, transfers).</summary>
public class BedMovement : BaseEntity
{
    public int AdmissionId { get; set; }
    public Admission Admission { get; set; } = default!;
    public int? FromBedId { get; set; }
    public int ToBedId { get; set; }
    public DateTime MovedAt { get; set; }
    public string? Reason { get; set; }
}
