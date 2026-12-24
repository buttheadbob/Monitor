using SenX.Monitor.Browser.Data;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>A run's results as the browser gets them, with every word already chosen, so the page only has to draw them.</summary>
public static class RunViews
{
    internal const string ModsAndEntities = "mods-entities";
    private const int MostSlowCalls = 20;

    public static RunView Of(RunResultResponse run, string server) => new()
    {
        Started = ReportText.StartedUtc(run),
        StartedBy = run.RequestedBy,
        Seconds = Number(run.Seconds),
        Frames = run.Frames,
        SimSpeed = Number(run.SimSpeed),
        AverageFrameMs = Number(run.AverageFrameMs),
        WorstFrameMs = Number(run.WorstFrameMs),
        TimingMs = Number(run.TimingMsPerFrame),
        MainWaitMs = Number(run.MainWaitMsPerFrame),
        ParallelMs = Number(run.ParallelWorkerMsPerFrame),
        NotRunningMs = run.NotRunningMsPerFrame is { } notRunning && double.IsFinite(notRunning) ? notRunning : null,
        CoveragePercent = Number(run.Coverage * 100d),
        Notices = Notices(run),
        Lists = Lists(run),
        SlowCalls = SlowCalls(run.SlowCalls),
        CopyText = ReportText.Fenced(ReportText.ForRun(run, server)),
    };

    public static List<SlowCall> SlowCalls(IEnumerable<SlowCallRow> calls) =>
        calls.Take(MostSlowCalls).Select(call => new SlowCall(call.Name, call.Where, call.MainThread, Number(call.Ms))).ToList();

    /// <summary>The number, or 0 for one JSON has no way to write, which would fail the whole answer.</summary>
    public static double Number(double value) => double.IsFinite(value) ? value : 0d;

    private static List<string> Notices(RunResultResponse run)
    {
        var notices = new List<string>();

        if (run.EndedEarly)
            notices.Add("The server paused, so the run stopped early.");

        if (run.LostSites != null)
            notices.Add(run.LostSites + ".");

        if (run.ClusterProblem != null)
            notices.Add("Physics clusters weren't timed, because " + run.ClusterProblem + ".");

        return notices;
    }

    /// <summary>Which lists stay together: mods sit above entity types, in the same stack.</summary>
    internal static string? GroupOf(string list) => list is RunLists.Mods or RunLists.Entities ? ModsAndEntities : null;

    // Every list the run holds, in the order they're shown.
    private static List<RunList> Lists(RunResultResponse run)
    {
        var lists = new List<RunList>();

        foreach ((string title, string list) in ReportText.Lists)
        {
            List<CostRow> rows = run.Rows.Where(row => row.List == list).Select(Row).ToList();

            if (rows.Count == 0)
                continue;

            lists.Add(new RunList(
                title,
                list switch
                {
                    RunLists.Clusters => RunListKind.Clusters,
                    RunLists.RpcsSent => RunListKind.Sent,
                    _ => RunListKind.Cost,
                },
                GroupOf(list),
                rows));
        }

        return lists;
    }

    private static CostRow Row(RunRow row) => new(
        row.Name,
        Number(row.MainMsPerFrame),
        Number(row.WorkerMsPerFrame),
        Number(row.PeakMs),
        // A cluster is timed on its own, so which thread that was says nothing about the frame.
        row.List == RunLists.Clusters ? string.Empty : ThreadTags.Name(Api.MonitorThreads.Of(row.MainMsPerFrame, row.WorkerMsPerFrame)),
        Number(ThreadTags.MainPercent(row.MainMsPerFrame, row.WorkerMsPerFrame)))
    {
        AllocKb = row.AllocKbPerFrame is { } kb && double.IsFinite(kb) ? kb : null,
        Gps = row.Gps,
        Members = row.Members ?? [],
        KbPerSecond = Number(row.BytesPerSecond / 1024d),
        CallsPerFrame = Number(row.CallsPerFrame),
    };
}
