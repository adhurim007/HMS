using System.Text.Json.Serialization;
using HrmsH.Domain.Common;
using HrmsH.Domain.Patients;

namespace HrmsH.Domain.Clinical;

/// <summary>Five-level colour triage (lower = more urgent), each with a maximum time to be seen by a clinician.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TriageLevel
{
    /// <summary>Red – seen immediately.</summary>
    Immediate = 1,
    /// <summary>Orange – within 10 minutes.</summary>
    VeryUrgent = 2,
    /// <summary>Yellow – within 60 minutes.</summary>
    Urgent = 3,
    /// <summary>Green – within 120 minutes.</summary>
    Standard = 4,
    /// <summary>Blue – within 240 minutes.</summary>
    NonUrgent = 5
}

/// <summary>Danger signs ticked by the triage nurse; each one sets at least the level noted.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TriageSign
{
    // Red
    AirwayCompromise = 1,
    NotBreathing = 2,
    Shock = 3,
    ActiveSeizure = 4,
    MajorHaemorrhage = 5,
    // Orange
    ChestPain = 10,
    StrokeSigns = 11,
    SevereBreathingDifficulty = 12,
    AlteredConsciousness = 13,
    PoisoningOrOverdose = 14,
    SevereAllergicReaction = 15,
    PregnancyWithBleeding = 16,
    // Yellow
    ModerateBreathingDifficulty = 20,
    PersistentVomiting = 21,
    DehydrationSigns = 22,
    HeadInjury = 23,
    // Green
    MinorInjury = 30,
    MinorIllness = 31,
    // Blue
    AdministrativeOrRepeatPrescription = 40
}

/// <summary>Observations the triage rules look at (any may be missing).</summary>
public sealed record TriageObservations(
    int? RespiratoryRate = null, int? SpO2 = null, bool OnSupplementalOxygen = false, decimal? Temperature = null,
    int? SystolicBp = null, int? HeartRate = null, Consciousness Consciousness = Consciousness.Alert,
    int? PainScore = null, decimal? BloodGlucose = null, int? AgeInMonths = null);

/// <summary>Suggested level with the findings that set it, most urgent first. Reasons are English text keys for translation.</summary>
public sealed record TriageSuggestion(TriageLevel Level, IReadOnlyList<(TriageLevel Level, string Reason)> Findings, int? News2Score);

public static class TriageRules
{
    public static int TargetMinutes(TriageLevel level) => level switch
    {
        TriageLevel.Immediate => 0,
        TriageLevel.VeryUrgent => 10,
        TriageLevel.Urgent => 60,
        TriageLevel.Standard => 120,
        _ => 240
    };

    public static TriageLevel LevelOf(TriageSign sign) => (int)sign switch
    {
        < 10 => TriageLevel.Immediate,
        < 20 => TriageLevel.VeryUrgent,
        < 30 => TriageLevel.Urgent,
        < 40 => TriageLevel.Standard,
        _ => TriageLevel.NonUrgent
    };

    /// <summary>
    /// The most urgent level any danger sign or observation calls for. Blue only when the nurse marks the visit as
    /// administrative and nothing else is abnormal; otherwise green is the floor.
    /// </summary>
    public static TriageSuggestion Suggest(TriageObservations o, IReadOnlyCollection<TriageSign> signs)
    {
        var findings = new List<(TriageLevel, string)>();
        void Add(bool when, TriageLevel level, string reason) { if (when) findings.Add((level, reason)); }

        foreach (var s in signs.Distinct()) if (LevelOf(s) <= TriageLevel.Urgent) findings.Add((LevelOf(s), s.ToString()));

        Add(o.Consciousness is Consciousness.Pain or Consciousness.Unresponsive, TriageLevel.Immediate, "Responds only to pain or unresponsive");
        Add(o.Consciousness is Consciousness.Voice or Consciousness.NewConfusion, TriageLevel.VeryUrgent, "New confusion or responds only to voice");

        if (o.SpO2 is int sat)
        {
            Add(sat < 85, TriageLevel.Immediate, "SpO2 below 85%");
            Add(sat is >= 85 and <= 91, TriageLevel.VeryUrgent, "SpO2 85–91%");
            Add(sat is >= 92 and <= 94, TriageLevel.Urgent, "SpO2 92–94%");
        }
        if (o.RespiratoryRate is int rr)
        {
            Add(rr < 8 || rr > 35, TriageLevel.Immediate, "Respiratory rate critical");
            Add(rr is >= 8 and <= 9 || rr is >= 30 and <= 35, TriageLevel.VeryUrgent, "Respiratory rate very abnormal");
            Add(rr is >= 25 and < 30, TriageLevel.Urgent, "Respiratory rate raised");
        }
        if (o.SystolicBp is int sbp)
        {
            Add(sbp < 80, TriageLevel.Immediate, "Systolic pressure below 80");
            Add(sbp is >= 80 and < 90, TriageLevel.VeryUrgent, "Systolic pressure below 90");
            Add(sbp >= 200, TriageLevel.Urgent, "Systolic pressure 200 or more");
        }
        if (o.HeartRate is int hr)
        {
            Add(hr < 40 || hr > 150, TriageLevel.Immediate, "Heart rate critical");
            Add(hr is >= 130 and <= 150, TriageLevel.VeryUrgent, "Heart rate 130 or more");
            Add(hr is > 110 and < 130, TriageLevel.Urgent, "Heart rate above 110");
        }
        if (o.Temperature is decimal t)
        {
            Add(t >= 40m || t < 35m, TriageLevel.VeryUrgent, "Temperature 40 °C or more, or below 35 °C");
            Add(t is >= 38.5m and < 40m, TriageLevel.Urgent, "Temperature 38.5 °C or more");
            Add(t >= 38m && o.AgeInMonths is < 3, TriageLevel.VeryUrgent, "Fever in an infant under 3 months");
        }
        if (o.PainScore is int pain)
        {
            Add(pain >= 8, TriageLevel.VeryUrgent, "Severe pain (8–10)");
            Add(pain is >= 5 and <= 7, TriageLevel.Urgent, "Moderate pain (5–7)");
        }
        if (o.BloodGlucose is decimal g)
        {
            Add(g < 3m || g > 20m, TriageLevel.VeryUrgent, "Blood glucose below 3 or above 20 mmol/L");
        }

        var news2 = News2Calculator.Calculate(o.RespiratoryRate, o.SpO2, o.OnSupplementalOxygen, o.Temperature, o.SystolicBp, o.HeartRate, o.Consciousness);
        if (news2 is not null)
        {
            Add(news2.Risk == News2Risk.High, TriageLevel.VeryUrgent, "NEWS2 7 or more");
            Add(news2.Risk is News2Risk.Medium or News2Risk.LowMedium, TriageLevel.Urgent, "NEWS2 5–6 or a single parameter scoring 3");
        }

        var level = findings.Count == 0
            ? signs.Count > 0 && signs.All(s => LevelOf(s) == TriageLevel.NonUrgent) ? TriageLevel.NonUrgent : TriageLevel.Standard
            : findings.Min(f => f.Item1);

        return new TriageSuggestion(level, findings.OrderBy(f => f.Item1).ToList(), news2?.Score);
    }
}

/// <summary>A triage assessment: complaint, danger signs, observations, the suggested level and the level the nurse chose.</summary>
public class TriageAssessment : BaseEntity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;
    public int? QueueTicketId { get; set; }
    public int? VitalSignsId { get; set; }

    public DateTime AssessedAt { get; set; }
    public string? AssessedByName { get; set; }

    public string ChiefComplaint { get; set; } = default!;
    /// <summary>Ticked danger signs, comma separated enum names.</summary>
    public string? Signs { get; set; }

    public TriageLevel SuggestedLevel { get; set; }
    public TriageLevel Level { get; set; }
    /// <summary>Required when the chosen level is less urgent than the suggested one.</summary>
    public string? OverrideReason { get; set; }
    public string? Notes { get; set; }
}
