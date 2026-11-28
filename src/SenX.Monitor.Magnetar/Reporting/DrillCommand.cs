#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PluginSdk.Commands;
using SenX.Monitor.Contracts;
using SenX.Monitor.Magnetar.Patching;

namespace SenX.Monitor.Magnetar.Reporting;

/// <summary>
/// Chat's way into a drill-down. Each caller has their own last rows and matches, so one admin's drill N
/// can't pick from another's result. Game thread, on demand only.
/// </summary>
internal static class DrillCommand
{
    private const int DefaultSeconds = 10;
    private const int MatchesShown = 10;
    private const string Takes = "--secs=N";

    private static readonly Dictionary<ulong, Last> s_last = new();

    private sealed class Last
    {
        public List<DrillRow> Rows = new();
        public List<DrillRoot> Matches = new();
    }

    public static ChatReport Run(CommandContext context, string[] words)
    {
        int seconds = DefaultSeconds;
        var name = new List<string>();

        for (int at = 0; at < words.Length; at++)
        {
            string word = words[at];

            if (word.StartsWith("--secs=", StringComparison.OrdinalIgnoreCase))
            {
                if (!int.TryParse(word.Remove(0, "--secs=".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds))
                    return "--secs needs a number.";
            }
            else if (string.Equals(word, "--secs", StringComparison.OrdinalIgnoreCase) && at + 1 < words.Length && !words[at + 1].StartsWith("--", StringComparison.Ordinal))
            {
                return "Write --secs=" + words[at + 1] + ", with = and no space.";
            }
            else if (word.StartsWith("--", StringComparison.Ordinal))
            {
                return "Unknown option '" + word + "'. This command takes " + Takes + ".";
            }
            else
            {
                name.Add(word);
            }
        }

        if (name.Count == 0)
            return "Give part of a method's name, such as !monitor drill MyPlugin.Update, or a row number from the last result.";

#if NETCOREAPP
        string text = string.Join(' ', name);
#else
        string text = string.Join(" ", name);
#endif
        ulong caller = ChatReply.CallerKey(context);

        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int row))
            return FromNumber(context, caller, row, seconds);

        List<DrillRoot> matches = DrillDown.Roots(text);

        if (matches.Count == 0)
            return "Nothing matches '" + text + "'. Plugin updates, session components, patched methods and whatever timing has seen can be searched.";

        if (matches.Count == 1)
            return Start(context, matches[0].Id, matches[0].Name, seconds);

        s_last[caller] = new Last { Matches = matches };

        var report = new ChatReport().Text(MatchesText(matches.Count, MatchesShown));

        foreach ((DrillRoot match, int index) in matches.Take(MatchesShown).Select((match, index) => (match, index)))
            report.Item("[" + index.ToString(CultureInfo.InvariantCulture) + "] " + match.Name + " (" + match.Owner + ")");

        return report;
    }

    /// <summary>The line above a list of matches.</summary>
    internal static string MatchesText(int count, int shown) =>
        count > shown
            ? count.ToString(CultureInfo.InvariantCulture) + " matches, first " + shown.ToString(CultureInfo.InvariantCulture) + " shown. Type more of the name, or pick one with !monitor drill N:"
            : count.ToString(CultureInfo.InvariantCulture) + " matches. Pick one with !monitor drill N:";

    private static string FromNumber(CommandContext context, ulong caller, int row, int seconds)
    {
        s_last.TryGetValue(caller, out Last? last);

        if (last != null && row >= 0 && row < last.Rows.Count)
        {
            DrillRow call = last.Rows[row];

            return call.Id.Length == 0
                ? call.Name + " has no code of its own to look inside, such as an interface or a delegate."
                : Start(context, call.Id, call.Name, seconds);
        }

        return last != null && row >= 0 && row < last.Matches.Count
            ? Start(context, last.Matches[row].Id, last.Matches[row].Name, seconds)
            : "There's no row " + row.ToString(CultureInfo.InvariantCulture) + " in the last result. Search with !monitor drill NAME first.";
    }

    private static string Start(CommandContext context, string id, string name, int seconds)
    {
        // Said here in chat's own words. Quasar's Inside tab gets the worker's.
        if (Worker.Closed)
            return RunWords.Closed;

        if (DrillDown.Running)
            return "A drill-down is already going, about " + RunWords.Wait(Math.Max(DrillDown.SecondsLeft, 1)) + " left.";

        if (!DrillDown.Knows(id))
            return "That method isn't known any more. Search again with !monitor drill NAME.";

        ulong caller = ChatReply.CallerKey(context);
        DrillStartResponse started = DrillDown.Start(new DrillStartRequest { Id = id, Seconds = seconds }, result => Report(context, caller, result));

        return started.Started
            ? "Timing what " + name + " calls, for " + seconds.ToString(CultureInfo.InvariantCulture) + " s. Results follow when it's done."
            : started.Message ?? "The drill-down didn't start.";
    }

    private static void Report(CommandContext context, ulong caller, DrillResultResponse result)
    {
        s_last[caller] = new Last { Rows = result.Rows };

        try
        {
            ChatReply.Send(context, LagReport.Drill(result));
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor could not report a drill-down.", exception);
        }
    }
}
