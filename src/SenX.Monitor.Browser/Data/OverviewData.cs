namespace SenX.Monitor.Browser.Data;

public sealed record OverviewRequest(string Server, int Minutes);

/// <summary>Something that happened on the server, such as a save.</summary>
public sealed record OverviewEvent(DateTime Time, string Text);

/// <summary>One part of the frame. <paramref name="Color"/> is one of the chart colours' class names.</summary>
public sealed record OverviewSlice(string Name, string Color, double Value);

/// <summary>The Overview tab's figures. A figure that wasn't measured is null, never zero.</summary>
public sealed record OverviewView
{
    /// <summary>When the newest second was measured, or null when nothing has been collected yet.</summary>
    public DateTime? Latest { get; init; }

    /// <summary>True for a cluster node with no part of the world to run now, so it has no figures for now.</summary>
    public bool Idle { get; init; }

    /// <summary>Average sim speed over the last 30 s, or null when nothing arrived in that time.</summary>
    public double? SimSpeed { get; init; }

    public double? AvailableMs { get; init; }

    public double? AvailableAtWorstMs { get; init; }

    public double? FrameP99Ms { get; init; }

    public double? SentKb { get; init; }

    public double? Players { get; init; }

    public double? PingMs { get; init; }

    public double? Grids { get; init; }

    public double? Blocks { get; init; }

    public double? Pcu { get; init; }

    public double? MemoryMb { get; init; }

    public string GcMode { get; init; } = string.Empty;

    /// <summary>True when the "Game thread not running" measurement is on, so its chart is shown.</summary>
    public bool NotRunning { get; init; }

    public IReadOnlyList<OverviewSlice> MainThread { get; init; } = [];

    public IReadOnlyList<string> Unusual { get; init; } = [];

    public IReadOnlyList<string> NewCosts { get; init; } = [];

    public IReadOnlyList<OverviewEvent> ThreadChanges { get; init; } = [];

    public IReadOnlyList<OverviewEvent> Events { get; init; } = [];
}
