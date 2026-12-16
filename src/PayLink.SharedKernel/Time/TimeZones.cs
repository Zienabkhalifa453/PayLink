namespace PayLink.SharedKernel.Time;

/// <summary>
/// Finds a time zone by its IANA name ("Africa/Cairo", as configured) on every OS.
/// Linux reads IANA names from tzdata. Windows knows Cairo as "Egypt Standard Time" and can only translate
/// IANA names with ICU, which InvariantGlobalization (Directory.Build.props) turns off, so it gets the Windows name.
/// </summary>
public static class TimeZones
{
    private static readonly Dictionary<string, string> _windowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Africa/Cairo"] = "Egypt Standard Time",
    };

    public static TimeZoneInfo Find(string id)
    {
        if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
        {
            return zone;
        }

        return _windowsNames.TryGetValue(id, out var windowsName) && TimeZoneInfo.TryFindSystemTimeZoneById(windowsName, out zone)
            ? zone
            : throw new TimeZoneNotFoundException($"The time zone '{id}' was not found on this computer.");
    }

    /// <summary>The calendar day in <paramref name="zone"/> that <paramref name="instant"/> falls on.</summary>
    public static DateOnly DayOf(DateTimeOffset instant, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).Date);
    }

    /// <summary>The first instant (UTC) of the calendar day <paramref name="day"/> in <paramref name="zone"/> (D-01).</summary>
    public static DateTimeOffset StartOfDay(DateOnly day, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var localMidnight = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(localMidnight, zone.GetUtcOffset(localMidnight)).ToUniversalTime();
    }
}
