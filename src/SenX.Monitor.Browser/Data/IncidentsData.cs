namespace SenX.Monitor.Browser.Data;

/// <summary>Asks about one server, by the id its history is kept under.</summary>
public sealed record ServerRequest(string Server);

public sealed record IncidentRequest(string Server, string Id);

/// <summary>An incident in the list. <paramref name="Seconds"/> is how long it lasted, or null while it's going on.</summary>
public sealed record IncidentRow(string Id, DateTime Opened, string Reason, string Lasted, double? Seconds, double LowestSim, double WorstFrameMs);

/// <summary>The frame part that took most of one slow frame, and whether garbage was collected in it.</summary>
public sealed record SlowFrame(string TookMost, string Collection, double Ms);

/// <summary>One check made while lag went on.</summary>
public sealed record EvidenceView
{
    public DateTime Time { get; init; }

    /// <summary>What it found, for its heading.</summary>
    public string Found { get; init; } = string.Empty;

    /// <summary>True while the server is still gathering it.</summary>
    public bool Waiting { get; init; }

    /// <summary>Why there is nothing to read, or null when there is.</summary>
    public string? Problem { get; init; }

    /// <summary>Why no run was made, or null.</summary>
    public string? NoRun { get; init; }

    public IReadOnlyList<SlowFrame> Frames { get; init; } = [];

    /// <summary>The slowest calls, when there is no run to hold them.</summary>
    public IReadOnlyList<SlowCall> SlowCalls { get; init; } = [];

    public RunView? Run { get; init; }
}

/// <summary>One incident with its evidence.</summary>
public sealed record IncidentView
{
    public string Id { get; init; } = string.Empty;

    public DateTime Opened { get; init; }

    public DateTime? Closed { get; init; }

    public string Reason { get; init; } = string.Empty;

    /// <summary>How it ended and how bad it got, in a sentence or two.</summary>
    public string Outcome { get; init; } = string.Empty;

    public IReadOnlyList<string> Unusual { get; init; } = [];

    public IReadOnlyList<EvidenceView> Evidence { get; init; } = [];

    /// <summary>Which evidence has the slowest frame, so it opens by itself. -1 when there is none.</summary>
    public int Worst { get; init; } = -1;

    /// <summary>The whole incident as text, for the clipboard.</summary>
    public string CopyText { get; init; } = string.Empty;
}
