namespace SenX.Monitor.Browser.Data;

public sealed record RunRequest(string Server, string Id);

public sealed record RunCompareRequest(string Server, string Before, string After);

/// <summary>Asks for a run. The limits are left empty to measure everything.</summary>
public sealed record RunStart(string Server, int Seconds, bool Clusters)
{
    /// <summary>One grid's id, as text: a browser's numbers can't hold all of one.</summary>
    public string? Grid { get; init; }

    public string? Player { get; init; }

    public string? Faction { get; init; }

    public string? BlockType { get; init; }
}

/// <summary>A saved run in the list. <paramref name="Mine"/> is true when whoever is reading started it.</summary>
public sealed record SavedRun(string Id, DateTime Time, string StartedBy, double Seconds, double SimSpeed, double AverageFrameMs, bool Mine);

/// <summary>A server's saved runs, and the one going now.</summary>
public sealed record RunsView
{
    /// <summary>False when the server isn't connected, so nothing can start.</summary>
    public bool Online { get; init; }

    /// <summary>True while a run started from Quasar goes on, until its result is in.</summary>
    public bool Running { get; init; }

    /// <summary>True when that run is the reader's own.</summary>
    public bool RunningMine { get; init; }

    /// <summary>When the run going now stops measuring, or null when none is.</summary>
    public DateTime? Ends { get; init; }

    /// <summary>Who started it, or empty when that isn't known.</summary>
    public string RunningBy { get; init; } = string.Empty;

    /// <summary>Why the last run has no result, or null.</summary>
    public string? Problem { get; init; }

    /// <summary>False until the saved runs have been read from disk after Quasar started.</summary>
    public bool Indexed { get; init; }

    public IReadOnlyList<SavedRun> Rows { get; init; } = [];
}

/// <summary>What came of asking for a run. <paramref name="Note"/> is for the reader, or null when there's nothing to say.</summary>
public sealed record RunStarted(string? Note, RunsView Now);

/// <summary>A figure from two runs or two stretches of history, with how it changed if that's worth saying.</summary>
public sealed record ComparedFigure(string Label, string Value, string? Change = null);

/// <summary>One row of both. No value means it wasn't in that one's top rows, which isn't zero.</summary>
public sealed record ComparedCost(string Name, double? Before, double? After, double? Change);

/// <summary>Lists with the same <paramref name="Group"/> stay together on the page.</summary>
public sealed record ComparedList(string Title, string? Group, IReadOnlyList<ComparedCost> Rows);

public sealed record ComparedView
{
    /// <summary>Why there is nothing to compare, or null.</summary>
    public string? Problem { get; init; }

    public IReadOnlyList<ComparedFigure> Figures { get; init; } = [];

    public IReadOnlyList<ComparedList> Lists { get; init; } = [];
}

/// <summary>Something that happened on a server, to compare before and after.</summary>
public sealed record CompareEvent(DateTime Time, string Text);

/// <summary>Two stretches of history, in UTC.</summary>
public sealed record CompareRequest(string Server, DateTime BeforeFrom, DateTime BeforeTo, DateTime AfterFrom, DateTime AfterTo);
