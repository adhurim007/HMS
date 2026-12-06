using HrmsH.Domain.Common;

namespace HrmsH.Domain.Inpatient;

/// <summary>The three nursing shifts, in clinic-local time: 07–15, 15–23, 23–07 (the night shift belongs to the day it starts).</summary>
public enum ShiftKind
{
    Morning = 0,
    Evening = 1,
    Night = 2
}

public static class NursingShifts
{
    public static readonly TimeSpan MorningStart = TimeSpan.FromHours(7);
    public static readonly TimeSpan EveningStart = TimeSpan.FromHours(15);
    public static readonly TimeSpan NightStart = TimeSpan.FromHours(23);

    /// <summary>The shift a clinic-local moment falls in, and the local date that shift belongs to.</summary>
    public static (DateOnly Date, ShiftKind Shift) Of(DateTime local)
    {
        var t = local.TimeOfDay;
        if (t < MorningStart) return (DateOnly.FromDateTime(local.Date.AddDays(-1)), ShiftKind.Night);
        if (t < EveningStart) return (DateOnly.FromDateTime(local.Date), ShiftKind.Morning);
        if (t < NightStart) return (DateOnly.FromDateTime(local.Date), ShiftKind.Evening);
        return (DateOnly.FromDateTime(local.Date), ShiftKind.Night);
    }

    /// <summary>Clinic-local start and end of a shift.</summary>
    public static (DateTime Start, DateTime End) LocalWindow(DateOnly date, ShiftKind shift)
    {
        var day = date.ToDateTime(TimeOnly.MinValue);
        return shift switch
        {
            ShiftKind.Morning => (day + MorningStart, day + EveningStart),
            ShiftKind.Evening => (day + EveningStart, day + NightStart),
            _ => (day + NightStart, day.AddDays(1) + MorningStart),
        };
    }

    public static (DateOnly Date, ShiftKind Shift) Next(DateOnly date, ShiftKind shift) => shift switch
    {
        ShiftKind.Morning => (date, ShiftKind.Evening),
        ShiftKind.Evening => (date, ShiftKind.Night),
        _ => (date.AddDays(1), ShiftKind.Morning),
    };
}

public enum NursingTaskCategory
{
    Vitals = 0,
    Care = 1,
    Procedure = 2,
    Observation = 3,
    Other = 4
}

public enum NursingTaskStatus
{
    Open = 0,
    Done = 1,
    Skipped = 2,
    Cancelled = 3
}

/// <summary>
/// A nursing task for an admitted patient (vitals, wound care, positioning, drain check…). Medicines are not tasks:
/// they come from the MAR. A repeating task creates its next occurrence when it is done or skipped.
/// </summary>
public class NursingTask : BaseEntity
{
    public int AdmissionId { get; set; }
    public Admission Admission { get; set; } = default!;

    public string Title { get; set; } = default!;
    public NursingTaskCategory Category { get; set; }
    public DateTime DueAt { get; set; }
    /// <summary>Repeat every N hours (null = once).</summary>
    public int? RepeatEveryHours { get; set; }
    public string? Details { get; set; }

    public NursingTaskStatus Status { get; set; } = NursingTaskStatus.Open;
    public DateTime? CompletedAt { get; set; }
    public string? CompletedByName { get; set; }
    public string? CompletionNote { get; set; }
    public string? CreatedByName { get; set; }
}

/// <summary>Shift handover of one patient in SBAR form, confirmed by the nurse who takes over.</summary>
public class NursingHandover : BaseEntity
{
    public int AdmissionId { get; set; }
    public Admission Admission { get; set; } = default!;

    public DateOnly ShiftDate { get; set; }
    public ShiftKind Shift { get; set; }

    public string Situation { get; set; } = default!;
    public string? Background { get; set; }
    public string? Assessment { get; set; }
    public string? Recommendation { get; set; }

    public DateTime WrittenAt { get; set; }
    public int? AuthorUserId { get; set; }
    public string? AuthorName { get; set; }

    public DateTime? AcknowledgedAt { get; set; }
    public int? AcknowledgedByUserId { get; set; }
    public string? AcknowledgedByName { get; set; }
}
