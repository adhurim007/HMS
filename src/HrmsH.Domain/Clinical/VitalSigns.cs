using HrmsH.Domain.Common;
using HrmsH.Domain.Patients;

namespace HrmsH.Domain.Clinical;

/// <summary>One set of observations (vital signs) for a patient, with its NEWS2 early-warning score.</summary>
public class VitalSigns : BaseEntity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;
    public int? VisitId { get; set; }
    public int? AdmissionId { get; set; }

    public DateTime RecordedAt { get; set; }
    public string? RecordedByName { get; set; }

    public int? RespiratoryRate { get; set; }       // breaths / min
    public int? SpO2 { get; set; }                  // %
    public bool OnSupplementalOxygen { get; set; }
    public decimal? Temperature { get; set; }       // °C
    public int? SystolicBp { get; set; }            // mmHg
    public int? DiastolicBp { get; set; }           // mmHg
    public int? HeartRate { get; set; }             // beats / min
    public Consciousness Consciousness { get; set; } = Consciousness.Alert;
    public decimal? WeightKg { get; set; }
    public decimal? HeightCm { get; set; }
    public int? PainScore { get; set; }             // 0-10
    public decimal? BloodGlucose { get; set; }      // mmol/L
    public string? Notes { get; set; }

    /// <summary>NEWS2 aggregate score; null when a parameter needed for scoring is missing.</summary>
    public int? News2Score { get; set; }
    public News2Risk? News2Risk { get; set; }
}

/// <summary>ACVPU scale: anything other than Alert scores 3 in NEWS2.</summary>
public enum Consciousness
{
    Alert = 0,
    NewConfusion = 1,
    Voice = 2,
    Pain = 3,
    Unresponsive = 4
}

public enum News2Risk
{
    Low = 0,
    /// <summary>Aggregate 1–4 but a single parameter scored 3.</summary>
    LowMedium = 1,
    Medium = 2,
    High = 3
}
