namespace SenX.Monitor.Browser.Data;

/// <summary>Asks how every connected server is doing.</summary>
public sealed record FleetRequest;

/// <summary>How one server is doing now. A figure is null when there's none yet.</summary>
public sealed record FleetServer(string Id, string Name, string Cluster)
{
    /// <summary>Sim speed over the last 30 seconds.</summary>
    public double? RecentSim { get; init; }

    /// <summary>The frame time left at the worst moment of the last 30 seconds.</summary>
    public double? FreeAtWorstMs { get; init; }

    /// <summary>True for a cluster node with no part of the world to run now. It has no figures then, and that's no fault.</summary>
    public bool Idle { get; init; }

    /// <summary>True while lag goes on.</summary>
    public bool Lag { get; init; }

    /// <summary>Why there are no figures, or null.</summary>
    public string? Problem { get; init; }

    public double? SimSpeed { get; init; }

    public double? AvailableMs { get; init; }

    public double? FrameP99Ms { get; init; }

    public long? Players { get; init; }

    public double? PingMs { get; init; }

    public long? Grids { get; init; }

    public long? Blocks { get; init; }

    public long? Pcu { get; init; }

    /// <summary>What this node is to its cluster, or null for a server on its own.</summary>
    public string? Part { get; init; }

    /// <summary>True when its grids, blocks and PCU leave out copies of other nodes', so they can be added up.</summary>
    public bool OwnOnly { get; init; }

    /// <summary>Copies it holds of other nodes' grids, which aren't in <see cref="Grids"/>.</summary>
    public long? CopiedGrids { get; init; }
}

/// <summary>Every connected server. <paramref name="Fresh"/> is false when there are too many to keep each up to the second.</summary>
public sealed record FleetView(bool Fresh, int MostKeptFresh, IReadOnlyList<FleetServer> Servers);

/// <summary>Asks about one cluster's nodes together. <paramref name="Universe"/> is its id in the page's list.</summary>
public sealed record UniverseRequest(string Universe);

/// <summary>A grid, the node its cost was measured on, and what it cost there per frame.</summary>
public sealed record UniverseGrid(string Id, string Name, string Node, string NodeId, double GameMs, double WorkerMs, long Blocks);

/// <summary>A player online, and the node they're on.</summary>
public sealed record UniversePlayer(string Name, string Faction, string Node, string NodeId, long PingMs, double SentKb);

/// <summary>Lag one node had.</summary>
public sealed record UniverseLag(string Incident, string Node, string NodeId, DateTime Opened, DateTime? Closed, string Reason);

/// <summary>
/// One world that several servers run together. A total is null until every node has told its own things from copies,
/// because adding up anything else would count some twice; <see cref="Waiting"/> names the nodes that haven't.
/// </summary>
public sealed record UniverseView(string Name, IReadOnlyList<FleetServer> Nodes)
{
    public long? Players { get; init; }

    public long? Grids { get; init; }

    public long? Blocks { get; init; }

    public long? Pcu { get; init; }

    public IReadOnlyList<string> Waiting { get; init; } = [];

    public IReadOnlyList<UniverseGrid> Costliest { get; init; } = [];

    public IReadOnlyList<UniversePlayer> Online { get; init; } = [];

    public IReadOnlyList<UniverseLag> Lag { get; init; } = [];
}

/// <summary>Asks what a server's grids cost, by the agent Quasar's Entities page knows it by.</summary>
public sealed record GridCostsRequest(string Agent);

/// <summary>A grid's cost per frame. Its id is text, because a browser's numbers can't hold all of one.</summary>
public sealed record GridCost(string Grid, double Ms);

public sealed record ProfileRequest(string Agent, string Grid, int Seconds);

/// <summary>What came of asking to measure one grid, and the server whose Runs tab has the result.</summary>
public sealed record ProfileStarted(string Note, string Server);
