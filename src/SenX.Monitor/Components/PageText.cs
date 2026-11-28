using System.Globalization;

namespace SenX.Monitor.Components;

/// <summary>
/// Lengths and numbers the way every page writes them, so the same thing reads the same everywhere. Times of day are
/// <see cref="SenX.Monitor.Services.ReaderClock"/>'s, because they depend on the reader's zone.
/// </summary>
public static class PageText
{
    /// <summary>How long, such as "45 s", "12 min" or "17 h 41 min".</summary>
    public static string Lasted(TimeSpan length) => SenX.Monitor.Services.MonitorWebhooks.Minutes(length);

    /// <summary>A number with a dot for decimals, whatever the reader's language.</summary>
    public static string Num(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>A count, such as "1,204".</summary>
    public static string Count(double value) => Math.Round(value, MidpointRounding.ToEven).ToString("N0", CultureInfo.InvariantCulture);
}
