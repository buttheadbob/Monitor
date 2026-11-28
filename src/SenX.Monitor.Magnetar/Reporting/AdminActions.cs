#nullable enable
using System;
using System.Globalization;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Native;

namespace SenX.Monitor.Magnetar.Reporting;

/// <summary>What the admin commands do, once each host has worked out who asked.</summary>
internal static class AdminActions
{
    public const string HowToText =
        "Players: !monitor mine shows what your grids cost, and !monitor test times one. Admins: !monitor diagnose finds what's causing lag. " +
        "Times are per frame. Main is the game thread, which is what holds a frame up. Work is worker threads, added up, so it can pass the frame. " +
        "Peak is the slowest single call. A frame has 16.67 ms before sim speed falls. " +
        "Commands that time everything cost the server while they run, and each one says what timing added.";

    private const string WarmingUp = RunWords.WarmingUp;

    // How long a change made from chat lasts. On Magnetar the lag settings are Quasar's: a change lasts until the server
    // restarts or Quasar sends its settings again. Torch has no Quasar, and its command saves the change in Monitor's own
    // settings, so it lasts.
#if TORCH
    private const string WatchOffReply = "Watching for lag is off, and that's saved: no alerts, incidents or automatic runs until it's turned on again.";

    public const string DebugOnReply = "Debug logs are on, and that's saved in Monitor's settings.";

    private const string NotRunningOnLead = "Not running is on, and that's saved.";

    private const string AllocsOnLead = "Who allocates is on, and that's saved.";

    // The same replies when the Torch command couldn't save the change, because Monitor's services didn't start. The
    // command adds why, and how long the change lasts.
    private const string WatchOffUnsavedReply = "Watching for lag is off: no alerts, incidents or automatic runs until it's turned on again.";

    private const string DebugOnUnsavedReply = "Debug logs are on.";

    private const string NotRunningOnUnsavedLead = "Not running is on.";

    private const string AllocsOnUnsavedLead = "Who allocates is on.";
#else
    private const string WatchOffReply = "Watching for lag is off: no alerts, incidents or automatic runs until the server restarts, or until Quasar sends its settings again.";

    public const string DebugOnReply = "Debug logs are on until the server restarts, or until Quasar sends its settings again.";

    private const string NotRunningOnLead = "Not running is on until the server restarts, or until Quasar sends its settings again.";

    private const string AllocsOnLead = "Who allocates is on until the server restarts, or until Quasar sends its settings again.";
#endif

    private static DetailMode s_beforeEverything = DetailMode.Grouped;

    public static ChatReport Top(string list)
    {
        if (string.Equals(list, "allocs", StringComparison.OrdinalIgnoreCase))
            return LagReport.BackgroundAllocators();

        GroupDimension dimension = GroupDimensions.Named(list);

        return dimension == GroupDimension.None
            ? "No list is called '" + list + "'. Use grids, blocktypes, blocks, players, factions, entities, session, logic, callbacks, rpcs, rpcssent, scripts, mods or allocs."
            : LagReport.Background(dimension);
    }

    public static string CleanGps(long identityId)
    {
        if (identityId == 0L)
            return "Only a player has GPS markers.";

        int removed = GpsMarkers.Clean(identityId);
        return removed == 1 ? "Removed 1 marker." : "Removed " + removed.ToString(CultureInfo.InvariantCulture) + " markers.";
    }

    public static string Everything(bool on)
    {
        if (!DetailController.Ready)
            return WarmingUp;

        DetailMode mode = DetailController.Mode;

        if (on)
        {
            if (mode != DetailMode.Everything)
                s_beforeEverything = mode;

            DetailController.SetMode(DetailMode.Everything);
            return "Everything is on. Every call is timed until you turn it off.";
        }

        // Only everything has an earlier mode to go back to. Anything else stays as an admin set it.
        if (mode != DetailMode.Everything)
            return "Everything was already off. Detail is " + ModeName(mode) + ".";

        DetailController.SetMode(s_beforeEverything);
        return "Everything is off. Detail is back to " + ModeName(s_beforeEverything) + ".";
    }

    private static string ModeName(DetailMode mode) => mode.ToString().ToLowerInvariant();

    /// <summary>Turns watching for lag on or off. The same command is called watch and trigger.</summary>
    public static string Watch(bool on) => Watch(on, WatchOffReply);

    private static string Watch(bool on, string offReply)
    {
        IncidentService.SetEnabled(on);

        return on
            ? "Watching for lag is on. Monitor posts alerts and gathers evidence when it notices lag."
            : offReply;
    }

    public const string DebugOffReply = "Debug logs are off. Monitor writes only errors and the notes an admin must always see.";

    /// <summary>Writes Monitor's info and warning lines to the log, or only its errors.</summary>
    public static string Debug(bool on) => Debug(on, DebugOnReply);

    private static string Debug(bool on, string onReply)
    {
        IncidentService.SetDebugLogs(on);
        return on ? onReply : DebugOffReply;
    }

    /// <summary>Ends the run that's going without reporting it. Game thread only.</summary>
    public static string Stop() => Capture.Stop() ? RunWords.Stopped : RunWords.NothingRunning;

    private const string AdvancedUsage = "Use !monitor advanced notrunning on or off, or !monitor advanced allocs on or off.";

    /// <summary>
    /// Turns an Advanced measurement on or off: on Magnetar until the next restart or until Quasar's settings arrive again,
    /// and on Torch saved in Monitor's settings by the Torch command.
    /// </summary>
    public static string Advanced(string[] words) => Advanced(words, NotRunningOnLead, AllocsOnLead);

#if TORCH
    // For the Torch command, which saves what chat changes in Monitor's settings. When it can't, because Monitor's
    // services didn't start, it passes saved: false, gets the same reply without "and that's saved", and adds its own
    // sentence saying why and how long the change lasts. Magnetar never saves from chat, so it has none of these.

    /// <summary>Watch, with the reply saying the change is saved or not.</summary>
    public static string Watch(bool on, bool saved) => Watch(on, saved ? WatchOffReply : WatchOffUnsavedReply);

    /// <summary>Debug, with the reply saying the change is saved or not.</summary>
    public static string Debug(bool on, bool saved) => Debug(on, saved ? DebugOnReply : DebugOnUnsavedReply);

    /// <summary>Advanced, with the reply saying the change is saved or not.</summary>
    public static string Advanced(string[] words, bool saved) =>
        saved ? Advanced(words) : Advanced(words, NotRunningOnUnsavedLead, AllocsOnUnsavedLead);
#endif

    private static string Advanced(string[] words, string notRunningOnLead, string allocsOnLead)
    {
        if (words.Length == 0)
            return "Not running: " + NotRunningState() + ". Who allocates: " + AllocsState() + ". " + AdvancedUsage;

        if (words.Length != 2)
            return AdvancedUsage;

        bool notRunning = string.Equals(words[0], "notrunning", StringComparison.OrdinalIgnoreCase);
        if (!notRunning && !string.Equals(words[0], "allocs", StringComparison.OrdinalIgnoreCase))
            return AdvancedUsage;

        bool on;
        switch (words[1].ToLowerInvariant())
        {
            case "on":
            case "true":
            case "yes":
                on = true;
                break;
            case "off":
            case "false":
            case "no":
                on = false;
                break;
            default:
                return AdvancedUsage;
        }

        // Through the saved settings, so turning watching on or off later doesn't put these back.
        if (notRunning)
        {
            // Without a reader of the game thread's CPU time, runs would never show it.
            if (on && !ThreadCpuHost.Available)
                return NotRunningUnavailable;

            IncidentService.SetNotRunning(on);
            return on ? NotRunningOnReplyWith(notRunningOnLead) : "Not running is off.";
        }

        // Without the runtime's count of each thread's bytes, every call would read as allocating nothing.
        if (on && !GcProbe.CanReadThreadAllocation)
            return AllocsUnavailable;

        bool wasOn = Allocations.Enabled;
        IncidentService.SetAllocations(on);

        if (!on)
            return "Who allocates is off.";

        // Its memory failed last time. Turning it on from off tries again on a pool thread, which may not have finished;
        // turning it on while on doesn't, so --alloc would still be refused.
        if (Allocations.Fault != null)
            return wasOn ? AllocsNoMemory : allocsOnLead + " " + AllocsRetrying;

        return allocsOnLead + " See it with !monitor top allocs, or add --alloc to a run.";
    }

    /// <summary>What turning "Who allocates" on says when its memory failed before, and this is the next try.</summary>
    internal const string AllocsRetrying = "Its memory couldn't be set up last time, so Monitor is trying again. !monitor advanced shows whether it worked.";

    /// <summary>
    /// What turning "Not running" on says. It's time the game thread spent off its core for any reason, not only a busy
    /// machine, and each sentence stands alone, so a bot that splits lines keeps them true.
    /// </summary>
    public static string NotRunningOnReply => NotRunningOnReplyWith(NotRunningOnLead);

    private static string NotRunningOnReplyWith(string lead) =>
        lead + " " +
        "Runs now show how long the game thread was off its core for any reason: waiting on its own worker threads, locks, disk or garbage collection, or the machine being busy." +
        (OsTrace.IsLinux ? " On Linux, Waiting for a core is the part where the machine was busy." : string.Empty);

    /// <summary>What "Not running" says where nothing can read the game thread's CPU time.</summary>
    public const string NotRunningUnavailable = "Not running isn't available on this server, because Monitor can't read the game thread's CPU time here.";

    /// <summary>What "Who allocates" says on a runtime that can't count the bytes each thread allocates.</summary>
    public const string AllocsUnavailable = "Who allocates isn't available on this server's .NET version.";

    /// <summary>What "Who allocates" says when the memory it needs couldn't be set up, so it measures nothing.</summary>
    public const string AllocsNoMemory = "Who allocates couldn't set up the memory it needs, so it measures nothing. Turning it off and on again tries again. The server log says why.";

    public const string DetailUsage = "Use grouped, everything or off.";

    private static string OnOff(bool on) => on ? "on" : "off";

    private static string AllocsState()
    {
        if (!GcProbe.CanReadThreadAllocation)
            return "not available";

        return Allocations.Enabled && Allocations.Fault != null ? "on, but its memory couldn't be set up" : OnOff(Allocations.Enabled);
    }

    private static string NotRunningState() => ThreadCpuHost.Available ? OnOff(ThreadCpu.Enabled) : "not available";

    /// <summary>Sets detail from the word an admin typed, and refuses anything that isn't grouped, everything or off.</summary>
    public static string Detail(string mode) => DetailModeNamed(mode) is { } parsed ? Detail(parsed) : DetailUsage;

    // Only a mode's own name. Enum parsing would also take numbers and lists such as "off,grouped", which no one meant.
    internal static DetailMode? DetailModeNamed(string? mode)
    {
        string word = mode?.Trim() ?? string.Empty;

        foreach (DetailMode value in (DetailMode[])Enum.GetValues(typeof(DetailMode)))
        {
            if (string.Equals(value.ToString(), word, StringComparison.OrdinalIgnoreCase))
                return value;
        }

        return null;
    }

    public static string Detail(DetailMode mode)
    {
        // A command can pass any number as a mode, and only the named ones mean anything.
        if (!Enum.IsDefined(typeof(DetailMode), mode))
            return DetailUsage;

        if (!DetailController.Ready)
            return WarmingUp;

        DetailController.SetMode(mode);

        switch (mode)
        {
            case DetailMode.Grouped:
                return "Detail is grouped. One related group is measured at a time, so compare groups by share of the frame.";
            case DetailMode.Everything:
                return "Detail is everything. Every call is timed until you change it.";
            default:
                return "Detail is off. Runs still work, but background totals stop, so !monitor top, !monitor mine and the background charts have no new data.";
        }
    }
}
