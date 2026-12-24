#nullable enable
using System.Globalization;
using System.Text;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// Turns a result into plain text to paste somewhere, such as a support ticket or a chat. It holds what the page shows,
/// and <see cref="Fenced"/> puts it in a code block, so names pasted into Discord can't ping anyone.
/// </summary>
public static class ReportText
{
    private const int RowsPerList = 5;
    private const int SlowCallRows = 5;
    private const int FrameRows = 5;

    /// <summary>Every list a run can hold, in the order the page shows them.</summary>
    public static readonly (string Title, string List)[] Lists =
    [
        ("Physics clusters", RunLists.Clusters),
        ("Grids", RunLists.Grids),
        ("Block types", RunLists.BlockTypes),
        ("Block definitions", RunLists.Definitions),
        ("Players", RunLists.Players),
        ("Factions", RunLists.Factions),
        ("Scripts", RunLists.Scripts),
        ("Session components", RunLists.Session),
        ("Game logic", RunLists.Logic),
        ("Callbacks", RunLists.Callbacks),
        ("RPCs received", RunLists.Rpcs),
        ("RPCs sent", RunLists.RpcsSent),
        ("Mods and plugins", RunLists.Mods),
        ("Entity types", RunLists.Entities),
    ];

    /// <summary>What M, W and M+W mean in front of a row. Said once per text.</summary>
    public const string TagKey = "M is the game thread, W is worker threads, and M+W is both.";

    /// <summary>The text in a code block, so it pastes into Discord as it is, and a name can't ping people.</summary>
    public static string Fenced(string text) => "```text\n" + text.Replace("```", "'''", StringComparison.Ordinal) + "\n```";

    /// <summary>A time in copied text, such as "2026-11-15 03:12 UTC".</summary>
    public static string When(DateTime time) => time.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";

    /// <summary>How long, in copied text, such as "45 s", "12 min" or "17 h 41 min".</summary>
    public static string Length(TimeSpan length) => MonitorWebhooks.Minutes(length);

    public static string ForRun(RunResultResponse run, string? server = null)
    {
        var text = new StringBuilder();
        text.AppendLine(RunHeading(run, server));
        AppendRun(text, run, tagKey: true);
        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// When a run started, from when it ended and how long it took, or null when it has no end time or the one the
    /// server sent can't be a time, so a bad value leaves the time out rather than failing the page.
    /// </summary>
    public static DateTime? StartedUtc(RunResultResponse run)
    {
        if (run.EndedUtcTicks <= 0L || run.EndedUtcTicks > DateTime.MaxValue.Ticks || double.IsNaN(run.Seconds) || double.IsInfinity(run.Seconds))
            return null;

        var ended = new DateTime(run.EndedUtcTicks, DateTimeKind.Utc);

        // A second short of either end, since a runtime may round the seconds it adds.
        if (run.Seconds > (ended - DateTime.MinValue).TotalSeconds - 1d || -run.Seconds > (DateTime.MaxValue - ended).TotalSeconds - 1d)
            return null;

        return ended.AddSeconds(-run.Seconds);
    }

    /// <summary>A run's heading, such as "Run of 2026-11-15 03:12 UTC on Main · 10 s · started by Sam".</summary>
    public static string RunHeading(RunResultResponse run, string? server)
    {
        string when = StartedUtc(run) is { } started ? " of " + When(started) : string.Empty;

        string seconds = Invariant($" · {run.Seconds:0} s");
        string startedBy = run.RequestedBy.Length > 0 ? " · started by " + StartedBy(run.RequestedBy) : string.Empty;

        return "Run" + when + (string.IsNullOrEmpty(server) ? string.Empty : " on " + server) + seconds + startedBy;
    }

    /// <summary>Who started a run, in words: Monitor's own runs say "Monitor, because of lag".</summary>
    public static string StartedBy(string requestedBy) => requestedBy.Length == 0 ? "someone" : requestedBy;

    private static void AppendRun(StringBuilder text, RunResultResponse run, bool tagKey)
    {
        text.AppendLine(Invariant($"Measured {run.Seconds:0.0} s, {run.Frames} frames, sim {run.SimSpeed:0.00}. Frame {run.AverageFrameMs:0.0} ms average, {run.WorstFrameMs:0.0} ms worst."));
        text.AppendLine(Invariant($"Timing added {run.TimingMsPerFrame:0.00} ms/f. Coverage {run.Coverage * 100d:0.0}%."));

        if (run.EndedEarly)
            text.AppendLine("The server paused, so the run stopped early.");

        if (run.ClusterProblem != null)
            text.Append("Physics clusters weren't timed, because ").Append(run.ClusterProblem).AppendLine(".");

        if (run.LostSites != null)
            text.Append(run.LostSites).AppendLine(".");

        text.AppendLine(Invariant($"Game thread waiting for workers {run.MainWaitMsPerFrame:0.00} ms/f, parallel work {run.ParallelWorkerMsPerFrame:0.00} ms/f across workers."));

        if (run.NotRunningMsPerFrame is { } notRunning)
            text.AppendLine(Invariant($"Game thread not running {notRunning:0.00} ms/f."));

        if (tagKey && run.Rows.Exists(row => row.List is not (RunLists.RpcsSent or RunLists.Clusters)))
            text.AppendLine(TagKey);

        foreach ((string title, string list) in Lists)
        {
            List<RunRow> rows = run.Rows.Where(row => row.List == list).Take(RowsPerList).ToList();
            if (rows.Count == 0)
                continue;

            text.AppendLine();
            text.AppendLine(title);

            foreach (RunRow row in rows)
                text.Append("  ").AppendLine(Row(list, row));
        }

        AppendSlowCalls(text, run.SlowCalls);
    }

    /// <summary>One row, such as "M Big Ship: Main 3.20 ms/f, workers 1.10 ms/f, peak 9.04 ms".</summary>
    public static string Row(string list, RunRow row) => list switch
    {
        RunLists.RpcsSent => Invariant($"{row.Name}: {row.BytesPerSecond / 1024d:0.0} KB/s, {row.CallsPerFrame:0.##} events/f"),
        RunLists.Clusters => Invariant($"{row.Name}: {row.MainMsPerFrame:0.00} ms alone, peak {row.PeakMs:0.00} ms"),
        _ => string.Concat(
            Invariant($"{ThreadTags.Tag(row.MainMsPerFrame, row.WorkerMsPerFrame)} {row.Name}: Main {row.MainMsPerFrame:0.00} ms/f, workers {row.WorkerMsPerFrame:0.00} ms/f, peak {row.PeakMs:0.00} ms"),
            row.AllocKbPerFrame is { } kb ? Invariant($", alloc {kb:0.0} KB/f") : string.Empty),
    };

    private static void AppendSlowCalls(StringBuilder text, List<SlowCallRow> calls)
    {
        if (calls.Count == 0)
            return;

        text.AppendLine();
        text.AppendLine("Slowest single calls");

        foreach (SlowCallRow call in calls.Take(SlowCallRows))
            text.AppendLine(Invariant($"  {call.Name} ({call.Where}, {(call.MainThread ? "main thread" : "worker")}): {call.Ms:0.0} ms"));
    }

    public static string ForIncident(StoredIncident incident, string? server = null)
    {
        var text = new StringBuilder();
        if (string.IsNullOrEmpty(server))
            text.Append("Lag");
        else
            text.Append("Lag on ").Append(server);

        text.Append(": ").AppendLine(MonitorIncidents.ReasonOf(incident));
        text.Append("Started ").Append(When(incident.Opened)).Append(". ").AppendLine(HowItEnded(incident));
        text.AppendLine(Invariant($"Lowest sim {incident.LowestSim:0.00}, worst frame {incident.WorstFrameMs:0.0} ms."));

        if (incident.Unusual.Count > 0)
        {
            text.Append("Unusual for this server when it began: ");

            for (int index = 0; index < incident.Unusual.Count; index++)
                text.Append(index == 0 ? string.Empty : "; ").Append(incident.Unusual[index]);

            text.AppendLine(".");
        }

        bool tagKey = true;

        for (int index = 0; index < incident.Evidence.Count; index++)
        {
            IncidentEvidence evidence = incident.Evidence[index];

            text.AppendLine();
            text.AppendLine(Invariant($"== Check {index + 1} of {incident.Evidence.Count}, at {When(evidence.Time)} =="));

            if (evidence.Report is not { } report)
            {
                text.AppendLine(evidence.Lost ?? "Still gathering the evidence.");
                continue;
            }

            if (report.State == RunState.Failed)
            {
                text.AppendLine("Monitor could not gather the evidence for this lag. The error is in the server log.");
                continue;
            }

            text.Append(MonitorIncidents.ReasonOf(incident, report)).AppendLine(".");

            if (report.NoRun != null)
                text.Append("No run for this one, because ").Append(report.NoRun).AppendLine(".");

            if (report.Frames.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("Worst frames just before");

                foreach (IncidentFrame frame in report.Frames.Take(FrameRows))
                {
                    (string part, double ms) = FrameParts.Biggest(frame);
                    string collection = frame.Collection < 0 ? string.Empty : ", GC gen " + frame.Collection.ToString(CultureInfo.InvariantCulture);
                    text.AppendLine(Invariant($"  {frame.Ms:0.0} ms, most in {part} ({ms:0.0} ms){collection}"));
                }
            }

            if (report.Run is { } run)
            {
                text.AppendLine();
                text.AppendLine(RunHeading(run, server));
                AppendRun(text, run, tagKey);
                tagKey = false;
            }
            else
            {
                AppendSlowCalls(text, report.SlowCalls);
            }
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>How an incident ended, such as "Recovered after 4 min." or "Ended by a server restart after 5 min."</summary>
    public static string HowItEnded(StoredIncident incident)
    {
        if (incident.Closed is not { } closed)
            return "Still going.";

        string length = Length(closed - incident.Opened);

        return incident.ClosedBy switch
        {
            MonitorIncidents.Recovered => "Recovered after " + length + ".",
            MonitorIncidents.EndedByRestart => "Ended by a server restart after " + length + ".",
            MonitorIncidents.EndedIdle => "Ended after " + length + ", when the node went idle.",
            MonitorIncidents.EndNotSeen => MonitorIncidents.EndNotSeen + ".",
            _ => incident.ClosedBy + " after " + length + ".",
        };
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
