namespace SenX.Monitor.Browser.Data;

/// <summary>Asks for one server's history over the latest minutes.</summary>
public sealed record RangeRequest(string Server, int Minutes);

/// <summary>
/// One part of the frame. Parts come in the order they're shown, each followed by the parts inside it, one
/// <paramref name="Depth"/> further in. The figures are null when that part couldn't be measured.
/// </summary>
public sealed record TreePart(int Id, int Depth, string Name, double? TotalMs, double? SelfMs, double? SharePercent, bool HasParts, bool Advanced, string Thread);

/// <summary>Where the frame went over a range. Empty when nothing was collected.</summary>
public sealed record TreeView(IReadOnlyList<TreePart> Parts);

/// <summary>Asks for a list of the latest background total, by one of the names in <see cref="CostLists"/>.</summary>
public sealed record CostsRequest(string Server, string List);

/// <summary>The latest background total of one list.</summary>
public sealed record CostsView
{
    /// <summary>When it was measured, or null when there is none.</summary>
    public DateTime? Time { get; init; }

    public IReadOnlyList<CostRow> Rows { get; init; } = [];

    /// <summary>True when "Who allocates" is on, so its column shows even on a server that can't measure it.</summary>
    public bool Allocations { get; init; }
}

/// <summary>The lists the Costs tab offers. The names are the ones the charts are asked with.</summary>
public static class CostLists
{
    public static readonly IReadOnlyList<(string Id, string Title)> All =
    [
        ("Grids", "Grids"),
        ("BlockTypes", "Block types"),
        ("Definitions", "Block definitions"),
        ("Owners", "Players"),
        ("Factions", "Factions"),
        ("EntityTypes", "Entity types"),
        ("Session", "Session components"),
        ("Logic", "Game logic"),
        ("Callbacks", "Callbacks"),
        ("Rpcs", "RPCs"),
        ("Scripts", "Scripts"),
        ("Mods", "Mods and plugins"),
    ];
}

/// <summary>Asks for the mods in the latest total, and for the parts of <paramref name="Mod"/> when one is open.</summary>
public sealed record ModsRequest(string Server, string? Mod);

public sealed record ModsView
{
    public DateTime? Time { get; init; }

    public IReadOnlyList<CostRow> Mods { get; init; } = [];

    /// <summary>Which mod <see cref="Parts"/> are of, or null.</summary>
    public string? Mod { get; init; }

    public IReadOnlyList<CostRow> Parts { get; init; } = [];
}

public sealed record NetworkPlayer(string Name, double DownKb, double UpKb, double Rpcs, double QueuedKb, double Refused, double PingMs);

public sealed record NetworkView
{
    /// <summary>Null when nothing was collected yet.</summary>
    public double? SentKb { get; init; }

    public double? ReceivedKb { get; init; }

    public double? RpcsIn { get; init; }

    public IReadOnlyList<NetworkPlayer> Players { get; init; } = [];

    public DateTime? SentTime { get; init; }

    public IReadOnlyList<CostRow> Sent { get; init; } = [];

    public DateTime? ReceivedTime { get; init; }

    public IReadOnlyList<CostRow> Received { get; init; } = [];
}

public sealed record WorldPlayer(string Name, string Faction, double PingMs);

public sealed record WorldFaction(string Name, double Online, double Grids, double Blocks, double Pcu);

public sealed record WorldView
{
    public IReadOnlyList<WorldPlayer> Players { get; init; } = [];

    /// <summary>Most blocks first.</summary>
    public IReadOnlyList<WorldFaction> Factions { get; init; } = [];

    /// <summary>When the latest total was measured, for <see cref="Offline"/>.</summary>
    public DateTime? OfflineTime { get; init; }

    /// <summary>Owners in the latest total who aren't online.</summary>
    public IReadOnlyList<CostRow> Offline { get; init; } = [];

    /// <summary>When block types were last counted. The page asks for them again only when this changes.</summary>
    public DateTime? BlockTypesTime { get; init; }
}

/// <summary>A block type now, and how much it changed over the range.</summary>
public sealed record BlockTypeCount(string Name, long Now, long Change);

public sealed record CapacityStep(int PlayersFrom, int PlayersTo, double FrameMs, double WorstMs, int Moments);

/// <summary>How frame time has moved with players, over all the history kept.</summary>
public sealed record CapacityView
{
    /// <summary>True when too many long ranges were being read to work this out now.</summary>
    public bool Busy { get; init; }

    public IReadOnlyList<CapacityStep> Steps { get; init; } = [];

    /// <summary>About how many players use the whole frame, or null when the history doesn't say.</summary>
    public int? PlayersAtBudget { get; init; }
}
