namespace SenX.Monitor.Browser.Data;

/// <summary>
/// One row of a run's list. <paramref name="Thread"/> is the word for which threads its time went on, or empty where that
/// means nothing, and <paramref name="MainPercent"/> is the game thread's share of it.
/// </summary>
public sealed record CostRow(string Name, double MainMs, double WorkerMs, double PeakMs, string Thread, double MainPercent)
{
    /// <summary>KB allocated per frame, or null when that wasn't measured.</summary>
    public double? AllocKb { get; init; }

    /// <summary>A line to paste into the game, for a row that has a place.</summary>
    public string? Gps { get; init; }

    /// <summary>What a cluster holds.</summary>
    public IReadOnlyList<string> Members { get; init; } = [];

    /// <summary>For a list of traffic.</summary>
    public double KbPerSecond { get; init; }

    public double CallsPerFrame { get; init; }
}

/// <summary>What a run's list shows, which decides its columns.</summary>
public enum RunListKind
{
    Cost,

    /// <summary>Physics clusters, timed one at a time.</summary>
    Clusters,

    /// <summary>What the server sent, which has traffic and no time.</summary>
    Sent,
}

/// <summary>One of a run's lists. Lists with the same <paramref name="Group"/> stay together on the page.</summary>
public sealed record RunList(string Title, RunListKind Kind, string? Group, IReadOnlyList<CostRow> Rows);

public sealed record SlowCall(string Name, string Kind, bool MainThread, double Ms);

/// <summary>A run's results.</summary>
public sealed record RunView
{
    /// <summary>When it began, or null when the run doesn't say.</summary>
    public DateTime? Started { get; init; }

    public string StartedBy { get; init; } = string.Empty;

    public double Seconds { get; init; }

    public long Frames { get; init; }

    public double SimSpeed { get; init; }

    public double AverageFrameMs { get; init; }

    public double WorstFrameMs { get; init; }

    public double TimingMs { get; init; }

    public double MainWaitMs { get; init; }

    public double ParallelMs { get; init; }

    /// <summary>Null when it wasn't measured.</summary>
    public double? NotRunningMs { get; init; }

    public double CoveragePercent { get; init; }

    /// <summary>What a reader has to know before trusting the figures, such as a run that stopped early.</summary>
    public IReadOnlyList<string> Notices { get; init; } = [];

    public IReadOnlyList<RunList> Lists { get; init; } = [];

    public IReadOnlyList<SlowCall> SlowCalls { get; init; } = [];

    /// <summary>The whole report as text, for the clipboard.</summary>
    public string CopyText { get; init; } = string.Empty;
}
