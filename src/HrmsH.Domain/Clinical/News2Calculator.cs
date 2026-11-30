namespace HrmsH.Domain.Clinical;

/// <summary>
/// National Early Warning Score 2 (Royal College of Physicians, 2017), SpO2 scale 1.
/// Seven parameters each score 0–3; the total and any single "red" score (3) give the clinical risk:
/// 0–4 low (3 in one parameter = low-medium), 5–6 medium, 7+ high.
/// </summary>
public static class News2Calculator
{
    public sealed record Result(int Score, News2Risk Risk, IReadOnlyDictionary<string, int> Parts);

    /// <summary>Returns null if any of the six measured parameters is missing.</summary>
    public static Result? Calculate(
        int? respiratoryRate, int? spO2, bool onOxygen, decimal? temperature,
        int? systolicBp, int? heartRate, Consciousness consciousness)
    {
        if (respiratoryRate is null || spO2 is null || temperature is null || systolicBp is null || heartRate is null)
            return null;

        var parts = new Dictionary<string, int>
        {
            ["RespiratoryRate"] = respiratoryRate.Value switch
            {
                <= 8 => 3,
                <= 11 => 1,
                <= 20 => 0,
                <= 24 => 2,
                _ => 3
            },
            ["SpO2"] = spO2.Value switch
            {
                <= 91 => 3,
                <= 93 => 2,
                <= 95 => 1,
                _ => 0
            },
            ["SupplementalOxygen"] = onOxygen ? 2 : 0,
            ["Temperature"] = temperature.Value switch
            {
                <= 35.0m => 3,
                <= 36.0m => 1,
                <= 38.0m => 0,
                <= 39.0m => 1,
                _ => 2
            },
            ["SystolicBp"] = systolicBp.Value switch
            {
                <= 90 => 3,
                <= 100 => 2,
                <= 110 => 1,
                <= 219 => 0,
                _ => 3
            },
            ["HeartRate"] = heartRate.Value switch
            {
                <= 40 => 3,
                <= 50 => 1,
                <= 90 => 0,
                <= 110 => 1,
                <= 130 => 2,
                _ => 3
            },
            ["Consciousness"] = consciousness == Consciousness.Alert ? 0 : 3,
        };

        var score = parts.Values.Sum();
        var risk = score switch
        {
            >= 7 => News2Risk.High,
            >= 5 => News2Risk.Medium,
            _ when parts.Values.Any(v => v == 3) => News2Risk.LowMedium,
            _ => News2Risk.Low
        };

        return new Result(score, risk, parts);
    }
}
