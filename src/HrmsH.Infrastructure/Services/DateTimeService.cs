using HrmsH.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;

namespace HrmsH.Infrastructure.Services;

public sealed class DateTimeService : IDateTime
{
    public DateTimeService(IConfiguration configuration)
    {
        var id = configuration["App:TimeZone"];
        LocalTimeZone = TryFind(string.IsNullOrWhiteSpace(id) ? "Europe/Belgrade" : id)
            ?? TryFind("Central Europe Standard Time")
            ?? TimeZoneInfo.Utc;
    }

    public DateTime UtcNow => DateTime.UtcNow;

    public TimeZoneInfo LocalTimeZone { get; }

    private static TimeZoneInfo? TryFind(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return null;
        }
    }
}
