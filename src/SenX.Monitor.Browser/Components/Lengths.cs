#nullable enable
using System;
using System.Globalization;

namespace SenX.Monitor.Components;

/// <summary>Lengths of time in words, for the pages, the alerts and Torch's build alike.</summary>
public static class Lengths
{
    /// <summary>How long, such as "45 s", "12 min" or "17 h 41 min".</summary>
    public static string Text(TimeSpan length)
    {
        if (length.TotalSeconds < 60d)
            return Math.Max(0d, length.TotalSeconds).ToString("0", CultureInfo.InvariantCulture) + " s";

        if (length.TotalMinutes < 60d)
            return Math.Floor(length.TotalMinutes).ToString("0", CultureInfo.InvariantCulture) + " min";

        int hours = (int)length.TotalHours;
        int minutes = length.Minutes;

        return hours.ToString(CultureInfo.InvariantCulture) + " h" + (minutes > 0 ? " " + minutes.ToString(CultureInfo.InvariantCulture) + " min" : string.Empty);
    }
}
