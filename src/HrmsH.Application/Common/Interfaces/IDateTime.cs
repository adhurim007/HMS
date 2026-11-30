namespace HrmsH.Application.Common.Interfaces;

public interface IDateTime
{
    DateTime UtcNow { get; }

    /// <summary>Time zone the clinic operates in (configuration "App:TimeZone", default Europe/Belgrade).</summary>
    TimeZoneInfo LocalTimeZone { get; }

    /// <summary>Start and end (exclusive) of the clinic's current local day, expressed in UTC.</summary>
    (DateTime StartUtc, DateTime EndUtc) TodayUtcRange()
    {
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(UtcNow, LocalTimeZone);
        var localStart = DateTime.SpecifyKind(localNow.Date, DateTimeKind.Unspecified);
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, LocalTimeZone);
        var endUtc = TimeZoneInfo.ConvertTimeToUtc(localStart.AddDays(1), LocalTimeZone);
        return (startUtc, endUtc);
    }
}

