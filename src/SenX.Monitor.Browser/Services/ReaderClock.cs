using System.Globalization;

namespace SenX.Monitor.Services;

/// <summary>
/// The time zone of the browser a page is open in, so tables, tiles and headings show the same times as the charts,
/// which the browser draws in its own zone. Quasar's own zone is never used. The page reads the browser's zone once,
/// when it first draws, and until then times are UTC. One per page connection.
/// </summary>
public sealed class ReaderClock
{
    private const int LongestZoneName = 64;
    private const int MostOffsetMinutes = 14 * 60;

    /// <summary>The browser's zone, or UTC until the page has read it.</summary>
    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    /// <summary>
    /// True once the browser has said what its zone is, or didn't answer in time and times stay UTC. The page shows its
    /// tabs only once this is true, so nothing on show has to be drawn again in another zone.
    /// </summary>
    public bool Known { get; private set; }

    /// <summary>True when the browser didn't say its zone in time, so times are UTC for this page and it says so.</summary>
    public bool Unread { get; private set; }

    /// <summary>
    /// Takes the browser's zone: its IANA name, such as "Europe/Berlin", which follows daylight saving for every time
    /// shown, or failing that its offset from UTC now, in minutes east. Both come from the browser, so neither is trusted.
    /// </summary>
    public void Set(string? zoneName, int offsetMinutes)
    {
        Zone = FindZone(zoneName) ?? FixedZone(offsetMinutes);
        Known = true;
        Unread = false;
    }

    /// <summary>The browser didn't say its zone in time, so times stay UTC for as long as the page is open.</summary>
    public void UseUtc()
    {
        Zone = TimeZoneInfo.Utc;
        Known = true;
        Unread = true;
    }

    internal static TimeZoneInfo? FindZone(string? zoneName)
    {
        // A zone's name is a relative one such as "America/Argentina/Buenos_Aires", never a path of its own, which the
        // system could read as a file anywhere.
        if (string.IsNullOrEmpty(zoneName) || zoneName.Length > LongestZoneName || zoneName[0] == '/' || zoneName.Contains("..", StringComparison.Ordinal))
            return null;

        foreach (char c in zoneName)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '/' or '_' or '-' or '+'))
                return null;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(zoneName);
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return null;
        }
    }

    private static TimeZoneInfo FixedZone(int offsetMinutes)
    {
        int minutes = Math.Clamp(offsetMinutes, -MostOffsetMinutes, MostOffsetMinutes);

        return minutes == 0
            ? TimeZoneInfo.Utc
            : TimeZoneInfo.CreateCustomTimeZone("Browser", TimeSpan.FromMinutes(minutes), "Browser", "Browser");
    }

    /// <summary>A UTC time as the reader's clock showed it.</summary>
    public DateTime ToReader(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime() : utc, DateTimeKind.Utc), Zone);

    /// <summary>A time the reader typed, such as in a date box, back in UTC.</summary>
    public DateTime FromReader(DateTime readerTime)
    {
        DateTime unspecified = DateTime.SpecifyKind(readerTime, DateTimeKind.Unspecified);

        // An hour that daylight saving skips doesn't exist on the reader's clock, so it's taken as the hour after.
        if (Zone.IsInvalidTime(unspecified))
            unspecified = unspecified.AddHours(1d);

        return TimeZoneInfo.ConvertTimeToUtc(unspecified, Zone);
    }

    /// <summary>A moment in the reader's zone, such as "2026-11-15 03:12".</summary>
    public string When(DateTime utc) => ToReader(utc).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>A time of day in the reader's zone, such as "03:12".</summary>
    public string Clock(DateTime utc) => ToReader(utc).ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>A time of day with seconds, such as "03:12:09".</summary>
    public string ClockSeconds(DateTime utc) => ToReader(utc).ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>For a time that can be old: with seconds if it's today on the reader's clock, or else with its date.</summary>
    public string ClockOrDate(DateTime utc) => ClockOrDate(utc, DateTime.UtcNow);

    internal string ClockOrDate(DateTime utc, DateTime now) => ToReader(utc).Date == ToReader(now).Date ? ClockSeconds(utc) : When(utc);
}
