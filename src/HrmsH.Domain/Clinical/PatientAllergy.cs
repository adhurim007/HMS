using System.Text.Json.Serialization;
using HrmsH.Domain.Common;
using HrmsH.Domain.Patients;

namespace HrmsH.Domain.Clinical;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AllergyCategory
{
    Medication = 1,
    Food = 2,
    Environmental = 3,
    Other = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AllergySeverity
{
    Mild = 1,
    Moderate = 2,
    Severe = 3,
    /// <summary>Anaphylaxis or other life-threatening reaction.</summary>
    LifeThreatening = 4
}

/// <summary>A recorded allergy or intolerance. Medication allergies are checked whenever a medicine is prescribed.</summary>
public class PatientAllergy : BaseEntity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;

    /// <summary>Substance as written by staff, e.g. "Penicilinë", "Ibuprofen", "Arra".</summary>
    public string Substance { get; set; } = default!;
    public AllergyCategory Category { get; set; } = AllergyCategory.Medication;
    public AllergySeverity Severity { get; set; } = AllergySeverity.Moderate;
    /// <summary>What happened, e.g. "Urtikarie", "Edemë e glotisit".</summary>
    public string? Reaction { get; set; }
    public string? Notes { get; set; }

    /// <summary>Inactive once ruled out (e.g. after testing); kept for the record.</summary>
    public bool IsActive { get; set; } = true;
    public DateTime RecordedAt { get; set; }
    public string? RecordedByName { get; set; }
}
