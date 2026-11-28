#nullable enable
using System.Globalization;
using SenX.Monitor.Core;

namespace SenX.Monitor.Magnetar.Reporting;

/// <summary>The words every command uses about runs, so the same thing reads the same way everywhere. On demand only.</summary>
internal static class RunWords
{
    public const string Closed = "Monitor has shut itself down, so it can't measure. The server log says why. A restart starts it again.";

    public const string Stopped = "Stopped the run. Nothing was reported.";

    public const string NothingRunning = "Nothing is running.";

    public const string Paused = "The server is paused, so there's nothing to measure.";

    public const string WarmingUp = "Detail starts 30 seconds after the game is ready. Try again shortly.";

    /// <summary>Added to a start reply for a run this long or longer, because it holds up everyone else.</summary>
    public const string LongRunNote = "Nothing else can measure until it ends. !monitor stop ends it.";

    /// <summary>A run longer than this gets <see cref="LongRunNote"/>.</summary>
    public const int LongRunSeconds = 120;

    /// <summary>What a lag run is called, as <see cref="Capture.RunLabel"/>.</summary>
    public const string LagLabel = "lag";

    /// <summary>Who's running what, and for how much longer, for an admin who has to wait.</summary>
    public static string Busy() => Busy(Capture.RunLabel, Capture.RunRequester, Capture.SecondsLeft);

    /// <summary>The same for a player, who never sees another player's name.</summary>
    public static string BusyForPlayer() =>
        Capture.SecondsLeft <= 0 ? "A run is finishing. Try again in a few seconds." : "Another run is going, about " + Wait(Capture.SecondsLeft) + " left. Try again after it.";

    internal static string Busy(string? label, string? requester, int secondsLeft)
    {
        if (secondsLeft <= 0)
            return "A run is finishing. Try again in a few seconds.";

        string left = "about " + Wait(secondsLeft) + " left.";

        if (string.IsNullOrEmpty(requester))
            return "Monitor's own " + (string.IsNullOrEmpty(label) ? LagLabel : label) + " run is going, " + left + " Its result goes to the Incidents tab.";

        return requester + "'s " + (string.IsNullOrEmpty(label) ? string.Empty : label + " ") + "run is going, " + left + " Try again after it.";
    }

    /// <summary>The reply to a run that didn't start, for a chat command.</summary>
    public static string Refused(CaptureStart started)
    {
        switch (started)
        {
            case CaptureStart.Busy:
                return Busy();
            case CaptureStart.Paused:
                return Paused;
            case CaptureStart.Closed:
                return Closed;
            default:
                return WarmingUp;
        }
    }

    /// <summary>Why a run didn't start, to follow "because", such as "another run was going".</summary>
    public static string Why(CaptureStart started)
    {
        switch (started)
        {
            case CaptureStart.Busy:
                return "another run was going";
            case CaptureStart.NotReady:
                return "Monitor was still starting";
            case CaptureStart.Paused:
                return "the server was paused";
            case CaptureStart.Closed:
                return "Monitor has shut itself down";
            default:
                return "it started";
        }
    }

    /// <summary>A wait, such as "25 s", or "9 min 43 s" once it's over two minutes.</summary>
    public static string Wait(long seconds)
    {
        if (seconds <= 120L)
            return seconds.ToString(CultureInfo.InvariantCulture) + " s";

        long rest = seconds % 60L;
        string minutes = (seconds / 60L).ToString(CultureInfo.InvariantCulture) + " min";

        return rest == 0L ? minutes : minutes + " " + rest.ToString(CultureInfo.InvariantCulture) + " s";
    }

    /// <summary>How long ago, such as "25 s", or "3 min" once it's two minutes or more.</summary>
    public static string Ago(long seconds) =>
        seconds < 120L
            ? seconds.ToString(CultureInfo.InvariantCulture) + " s"
            : (seconds / 60L).ToString(CultureInfo.InvariantCulture) + " min";
}
