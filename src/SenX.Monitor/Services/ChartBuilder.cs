#nullable enable
using System.Globalization;
using SenX.Monitor.Components.Charts;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// One line or band. Its colour is a CSS class, so it comes from the host's palette. An overlay is drawn
/// as a plain line over a stacked chart, and must come after the bands. <see cref="Unit"/> replaces the
/// chart's unit, and <see cref="SecondScale"/> reads against the 0 to 1 scale on the right.
/// </summary>
public sealed record ChartLine(string Name, string Color, double?[] Values)
{
    public bool Overlay { get; init; }

    public bool Dashed { get; init; }

    /// <summary>A dotted line, for a line that would otherwise look the same as another.</summary>
    public bool Dotted { get; init; }

    public bool SecondScale { get; init; }

    public string? Unit { get; init; }
}

/// <summary>One chart's data. All lines share the same times, and a missing value breaks a line.</summary>
public sealed record ChartData(string Id, string Unit, bool Stacked, double? Maximum, double MinimumToShow, double[] Times, IReadOnlyList<ChartLine> Lines)
{
    /// <summary>Makes this a timeline: one row per name, drawn wherever that row has a value.</summary>
    public List<string>? Rows { get; init; }

    /// <summary>
    /// Lines only, with no shading under them. For lines that each stand alone: shading under each one overlaps, which
    /// looks like a stack of parts adding up when they don't.
    /// </summary>
    public bool Plain { get; init; }

    /// <summary>What the values are, written along the left axis.</summary>
    public string? AxisLabel { get; init; }

    /// <summary>Counts, such as players or blocks, which read as whole numbers on the axis and in the legend.</summary>
    public bool Whole { get; init; }

    /// <summary>
    /// For a stacked chart: the first band is drawn at the top and the last at the bottom, so the legend reads down the
    /// stack. Otherwise the first band is at the bottom.
    /// </summary>
    public bool TopFirst { get; init; }
}

/// <summary>A dashed line across a server's charts. <see cref="Kind"/> names it in the chart's key, and <see cref="Text"/> shows on hover.</summary>
public sealed record ChartMarker(double Time, string Color, string Text)
{
    public string Kind { get; init; } = string.Empty;
}

public sealed record ChartsResponse(IReadOnlyList<ChartData> Charts)
{
    public IReadOnlyList<ChartMarker> Markers { get; init; } = [];
}

/// <summary>The parts of a frame, each counted once, for the main thread charts.</summary>
public static class FrameParts
{
    /// <summary>A frame's budget. Past this, the server can't keep 60 frames a second, so sim speed falls.</summary>
    public const double BudgetMs = FrameSplit.BudgetMs;

    public const string IdleName = FrameSplit.IdleName;

    public static readonly (string Name, string Color)[] All =
    [
        ("Physics", ChartColors.Physics),
        ("Entities", ChartColors.Entities),
        ("Session components", ChartColors.Session),
        ("Network", ChartColors.Network),
        ("Replication", ChartColors.Replication),
        ("Callbacks", "monitor-c-2"),
        ("GPS", "monitor-c-0"),
        ("Plugins", "monitor-c-7"),
        ("Monitor", "monitor-c-5"),
        ("Other", ChartColors.Other),
        (IdleName, ChartColors.Idle),
    ];

    /// <summary>The time the game spent updating in an average frame.</summary>
    public static double Update(HistoryPoint point) =>
        HistoryScopes.Update < point.Scopes.Length ? point.Scopes[HistoryScopes.Update] : 0d;

    /// <summary>The game thread's busy time in an average frame.</summary>
    public static double Busy(HistoryPoint point) => HistoryScopes.Frame < point.Scopes.Length ? point.Scopes[HistoryScopes.Frame] : 0d;

    /// <summary>The time left in an average frame.</summary>
    public static double Available(HistoryPoint point) =>
        Math.Max(0d, BudgetMs - (HistoryScopes.Frame < point.Scopes.Length ? point.Scopes[HistoryScopes.Frame] : 0d));

    /// <summary>The time left in the worst 1% of frames, which is the room there really is when things get busy.</summary>
    public static double AvailableAtWorst(HistoryPoint point) => Math.Max(0d, BudgetMs - point.FrameP99);

    /// <summary>A frame's time in the order of <see cref="All"/>. Children come out of their parents, so nothing counts twice.</summary>
    public static double[] Split(HistoryPoint point)
    {
        var parts = new double[All.Length];
        FrameSplit.Of(point.Scopes, parts);
        return parts;
    }

    /// <summary>The same, written into an array that is <see cref="All"/>.Length long, for a caller that splits many points.</summary>
    public static void Split(HistoryPoint point, double[] parts) => FrameSplit.Of(point.Scopes, parts);

    /// <summary>The part that took most of one frame from just before a trip, with its time in ms.</summary>
    public static (string Name, double Ms) Biggest(IncidentFrame frame)
    {
        double[] parts = Split(new HistoryPoint { Scopes = frame.ScopeUnits.Select(units => units / 10000f).ToArray() });
        int biggest = 0;

        // Idle is last, and it's not something a frame spent time on.
        for (int part = 1; part < parts.Length - 1; part++)
        {
            if (parts[part] > parts[biggest])
                biggest = part;
        }

        return (All[biggest].Name, parts[biggest]);
    }
}

/// <summary>
/// Turns stored history into data for the browser to draw. The charts come over plain HTTP, not the
/// page's live connection, the same way Quasar's own charts do, so a busy chart can't slow the page.
/// </summary>
public sealed class ChartBuilder(IHistoryReads store, IMonitorServers servers)
{
    private const int MaxPoints = 1200;
    /// <summary>How many lines a chart of a list shows: its costliest rows.</summary>
    public const int LinesPerList = 6;
    private const int TimelineRows = 30;
    private const int PlayerLines = 8;
    private const double GapBefore = 0.5d;

    // Chart values are sent to this many decimals, which is as many as anyone can tell apart on a chart.
    private const int ValueDecimals = 3;

    // Half of MaxPoints, so a step always holds a row. The shortest steps fit one-second rows and census passes.
    private const double CompareSteps = 600d;
    private const double ShortestStep = 5d;
    private const double ShortestCensusStep = 60d;

    // Past this, saves are so close together that lines for them would hide the chart.
    private const int SaveMarkerMinutes = 360;

    public ChartsResponse Build(string view, string serverId, int minutes, HistoryDimension list, string? mod = null)
    {
        DateTime to = DateTime.UtcNow;
        return Build(view, serverId, to.AddMinutes(-minutes), to, list, mod);
    }

    /// <summary>The same charts over a fixed stretch of the past, such as around an incident.</summary>
    public ChartsResponse Build(string view, string serverId, DateTime from, DateTime to, HistoryDimension list, string? mod = null)
    {
        return view switch
        {
            "overview" => WithMarkers(Overview(serverId, from, to), serverId, from, to),
            "costs" => WithMarkers(Costs(serverId, list, from, to), serverId, from, to),
            "mods" => WithMarkers(Costs(serverId, HistoryDimension.Mods, from, to, "mods"), serverId, from, to),
            "modparts" => WithMarkers(ModParts(serverId, mod ?? string.Empty, from, to), serverId, from, to),
            "world" => WithMarkers(World(serverId, from, to), serverId, from, to),

            // Views of their own, because they read more history than the board's views should for every panel.
            "blocktypes" => WithMarkers([BlockTypesChart(serverId, from, to)], serverId, from, to),
            "costtypes" => WithMarkers([AllTypesChart(serverId, from, to)], serverId, from, to),
            "network" => WithMarkers(Network(serverId, from, to), serverId, from, to),
            "servers" => new ChartsResponse(Compare(from, to)),
            "all" => new ChartsResponse(AllServers(serverId, from, to)),
            _ => new ChartsResponse([]),
        };
    }

    /// <summary>The chart of what one list costs, without the markers the charts around it get. A board that has its own wants only this.</summary>
    public ChartData CostChartOf(string serverId, HistoryDimension list, DateTime from, DateTime to) =>
        Costs(serverId, list, from, to)[0];

    private ChartsResponse WithMarkers(List<ChartData> charts, string serverId, DateTime from, DateTime to)
    {
        bool saves = (to - from).TotalMinutes <= SaveMarkerMinutes;

        return new ChartsResponse(charts)
        {
            Markers = store.Markers(serverId, from, to)
                .Where(marker => saves || marker.Kind is not (StoredMarkerKind.Save or StoredMarkerKind.Measuring))
                .Select(marker => new ChartMarker(Seconds(marker.Time), ColorOf(marker.Kind), marker.Text) { Kind = KindName(marker.Kind) })
                .ToList(),
        };
    }

    /// <summary>The words for a kind of marker in a chart's key.</summary>
    public static string KindName(StoredMarkerKind kind) => kind switch
    {
        StoredMarkerKind.Save => "Save",
        StoredMarkerKind.Restart => "Restart",
        StoredMarkerKind.Change => "Plugin or mod change",
        StoredMarkerKind.Lag => "Lag",
        StoredMarkerKind.Measuring => "Run or detail change",
        StoredMarkerKind.JoinHitch => "Join hitch",
        StoredMarkerKind.ThreadJump => "Thread jump",
        _ => "Event",
    };

    private static string ColorOf(StoredMarkerKind kind) => kind switch
    {
        StoredMarkerKind.Lag => ChartColors.Bad,
        StoredMarkerKind.Restart => ChartColors.Session,
        StoredMarkerKind.Change => ChartColors.Network,
        StoredMarkerKind.Measuring => ChartColors.Good,
        StoredMarkerKind.JoinHitch => ChartColors.Join,
        StoredMarkerKind.ThreadJump => ChartColors.ThreadJump,
        _ => ChartColors.Other,
    };

    private List<ChartData> Overview(string serverId, DateTime from, DateTime to)
    {
        List<HistoryPoint> points = store.Points(serverId, from, to, MaxPoints);
        double[] times = PointTimes(points);

        // Worked out once per point, because a page asks for this every second. Each is written straight into its band's
        // values, so nothing is kept per point.
        double?[]?[] bandValues = FrameBands(points);

        var charts = new List<ChartData>
        {
            new("sim", string.Empty, false, 1.05d, 0d, times, [new ChartLine("Sim speed", ChartColors.Good, Values(points, point => point.SimSpeed))]),
            new("headroom", " ms", false, FrameParts.BudgetMs, 0d, times,
            [
                new ChartLine("Average frame", ChartColors.Good, Values(points, FrameParts.Available)),
                new ChartLine("Worst 1% of frames", ChartColors.Network, Values(points, FrameParts.AvailableAtWorst)),
            ]),
            new("gameLoop", " ms/f", false, null, 0d, times,
            [
                new ChartLine("Update", ChartColors.Session, Values(points, FrameParts.Update)),
                new ChartLine("Idle", ChartColors.Idle, Values(points, FrameParts.Available)),
            ]),
            new("frames", " ms", false, null, 0d, times,
            [
                new ChartLine("p99", ChartColors.Physics, Values(points, point => point.FrameP99)),
                new ChartLine("p95", ChartColors.Network, Values(points, point => point.FrameP95)),
                new ChartLine("p50", "monitor-c-1", Values(points, point => point.FrameP50)),
            ]),
        };

        var bands = new List<ChartLine>(FrameParts.All.Length);

        for (int part = 0; part < FrameParts.All.Length; part++)
        {
            // Idle is what's left, not something using the frame, and it would hide the budget line.
            if (FrameParts.All[part].Name == FrameParts.IdleName)
                continue;

            bands.Add(new ChartLine(FrameParts.All[part].Name, FrameParts.All[part].Color, bandValues[part]!));
        }

        // When the bands reach the budget line, sim speed falls, and the band that grew is the cause. The bands keep
        // one order, so the legend matches the stack and stays put as the parts change size.
        List<ChartLine> lines = bands;
        lines.Add(new ChartLine("Frame budget", ChartColors.Bad, Values(points, _ => FrameParts.BudgetMs)) { Overlay = true, Dashed = true });
        lines.Add(new ChartLine("Sim speed", ChartColors.Good, Values(points, point => point.SimSpeed)) { Overlay = true, SecondScale = true, Unit = string.Empty });

        charts.Add(new ChartData("cause", " ms/f", true, null, 0.1d, times, lines));

        // Advanced. It overlaps the parts above, so it has its own chart and is never stacked with them.
        charts.Add(new ChartData("notRunning", " ms/f", false, null, 0d, times,
        [
            new ChartLine("Not running", ChartColors.Bad, Values(points, point => ScopeOrGap(point, HistoryScopes.NotRunning))),
            new ChartLine("Waiting for a core", ChartColors.Network, Values(points, point => ScopeOrGap(point, HistoryScopes.WaitingForCore))),
        ]));
        charts.Add(new ChartData("gc", string.Empty, false, null, 0d, times,
        [
            new ChartLine("Gen 0", "monitor-c-1", Values(points, point => PerSecond(point, point.Gen0))),
            new ChartLine("Gen 1", ChartColors.Network, Values(points, point => PerSecond(point, point.Gen1))),
            new ChartLine("Gen 2", ChartColors.Bad, Values(points, point => PerSecond(point, point.Gen2))),
        ]));
        charts.Add(new ChartData("allocated", " MB", false, null, 0d, times,
            [new ChartLine("Main thread allocated", ChartColors.Other, Values(points, point => PerSecond(point, point.AllocatedKb) / 1024d))]));

        List<StoredCensus> census = store.Census(serverId, from, to);
        double[] censusTimes = census.Select(row => Seconds(row.Time)).ToArray();
        charts.Add(new ChartData("memory", " MB", false, null, 0d, censusTimes,
        [
            new ChartLine("Working set", ChartColors.Session, census.Select(row => (double?)row.Row.WorkingSetMb).ToArray()),
            new ChartLine("Managed", ChartColors.Good, census.Select(row => (double?)row.Row.ManagedMb).ToArray()),
        ]));

        return charts;
    }

    private List<ChartData> Network(string serverId, DateTime from, DateTime to)
    {
        List<HistoryPoint> points = store.Points(serverId, from, to, MaxPoints);
        double[] times = PointTimes(points);
        List<StoredPlayer> players = store.Players(serverId, from, to);

        // Other is what's left, so the bands always add up to what was sent. One order, matching the stack.
        List<ChartLine> kinds =
        [
            new ChartLine("State sync", ChartColors.Network, Values(points, point => point.StateSyncKb)),
            new ChartLine("Events", ChartColors.Session, Values(points, point => point.EventsKb)),
            new ChartLine("Replication", ChartColors.Replication, Values(points, point => point.ReplicationKb)),
            new ChartLine("Other", ChartColors.Other, Values(points, point => Math.Max(0f, point.SentKb - point.StateSyncKb - point.EventsKb - point.ReplicationKb))),
        ];

        return
        [
            new ChartData("traffic", " KB/s", false, null, 0d, times,
            [
                new ChartLine("Sent", ChartColors.Network, Values(points, point => point.SentKb)),
                new ChartLine("Received", ChartColors.Good, Values(points, point => point.ReceivedKb)),
            ]),
            new ChartData("trafficKinds", " KB/s", true, null, 0d, times, kinds),
            new ChartData("rpcRate", " /s", false, null, 0d, times, [new ChartLine("RPCs from clients", ChartColors.Session, Values(points, point => point.RpcsIn))]),
            PlayerChart("playerTraffic", " KB/s", players, row => row.SentBytesPerSecond / 1024d),
            PlayerChart("playerQueue", " KB", players, row => row.QueuedBytes / 1024d),
            .. Costs(serverId, HistoryDimension.Rpcs, from, to, "rpcs"),
            SentChart(serverId, from, to),
        ];
    }

    private ChartData SentChart(string serverId, DateTime from, DateTime to)
    {
        List<StoredGroup> rows = store.Groups(serverId, HistoryDimension.RpcsSent, from, to);
        List<StoredGroup> latest = store.LatestGroups(serverId, HistoryDimension.RpcsSent);
        HashSet<GroupIdentity> top = Top(latest, rows, row => row.BytesPerSecond);

        return CostChart("rpcsSent", rows.Where(row => top.Contains(new GroupIdentity(row))).ToList(), latest, " KB/s", row => row.BytesPerSecond / 1024d);
    }

    private List<ChartData> Costs(string serverId, HistoryDimension list, DateTime from, DateTime to, string id = "costs")
    {
        List<StoredGroup> rows = store.Groups(serverId, list, from, to);
        List<StoredGroup> latest = store.LatestGroups(serverId, list);
        HashSet<GroupIdentity> top = Top(latest, rows, row => row.MainMs + row.WorkerMs);

        return [CostChart(id, rows.Where(row => top.Contains(new GroupIdentity(row))).ToList(), latest, " ms/f", row => row.MainMs + row.WorkerMs)];
    }

    // What's costliest now. A quiet list can have nothing in the latest total, and the range may still have plenty to show.
    // Something renamed is still the same thing, so its rows from before are found by its id.
    private static HashSet<GroupIdentity> Top(List<StoredGroup> latest, List<StoredGroup> rows, Func<StoredGroup, double> value)
    {
        IEnumerable<GroupIdentity> costliest = latest.Count > 0
            ? latest.Select(row => new GroupIdentity(row))
            : rows.GroupBy(row => new GroupIdentity(row)).OrderByDescending(group => group.Max(value)).Select(group => group.Key);

        return costliest.Take(LinesPerList).ToHashSet();
    }

    // The costliest parts of one mod, with their lines named without the mod in front.
    private List<ChartData> ModParts(string serverId, string mod, DateTime from, DateTime to)
    {
        string prefix = ModNames.PartsOf(mod);

        List<StoredGroup> latest = store.LatestGroups(serverId, HistoryDimension.ModParts)
            .Where(row => row.Name.StartsWith(prefix, StringComparison.Ordinal))
            .Take(LinesPerList)
            .ToList();

        HashSet<string> top = latest.Select(row => row.Name).ToHashSet(StringComparer.Ordinal);

        List<StoredGroup> rows = store.Groups(serverId, HistoryDimension.ModParts, from, to)
            .Where(row => top.Contains(row.Name))
            .Select(Named)
            .ToList();

        static StoredGroup Named(StoredGroup row) => row with { Name = ModNames.PartName(row.Name) };

        return [CostChart("modParts", rows, latest.ConvertAll(Named), " ms/f", row => row.MainMs + row.WorkerMs)];
    }

    /// <summary>The names more than one of these groups has, so those get their ids as well.</summary>
    internal static HashSet<string> SharedNames(List<List<StoredGroup>> groups)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var shared = new HashSet<string>(StringComparer.Ordinal);

        foreach (List<StoredGroup> group in groups)
        {
            string name = NameOf(group);

            if (!seen.Add(name))
                shared.Add(name);
        }

        return shared;
    }

    /// <summary>What one thing's rows are called: its newest name, because it may have been renamed since the first.</summary>
    internal static string NameOf(List<StoredGroup> group) => group[group.Count - 1].Name;

    /// <summary>
    /// The rows with the same <see cref="StoredGroup.Identity"/> together, in the order each first turns up and keeping
    /// each one's rows in order. It tells them apart without building the identity of every row.
    /// </summary>
    internal static List<List<StoredGroup>> ByIdentity(List<StoredGroup> rows)
    {
        var groups = new List<List<StoredGroup>>();
        var found = new Dictionary<GroupIdentity, List<StoredGroup>>();

        foreach (StoredGroup row in rows)
        {
            var identity = new GroupIdentity(row);

            if (!found.TryGetValue(identity, out List<StoredGroup>? group))
            {
                group = [];
                found[identity] = group;
                groups.Add(group);
            }

            group.Add(row);
        }

        return groups;
    }

    private static ChartData CostChart(string id, List<StoredGroup> rows, List<StoredGroup> latest, string unit, Func<StoredGroup, double> value)
    {
        double[] times = TimesOf(rows, static row => row.Time);

        // Two grids can share a name, so anything with an id gets its own line, and the id tells those lines apart.
        List<List<StoredGroup>> series = ByIdentity(rows);
        HashSet<string> shared = SharedNames(series);

        var lines = new List<(ChartLine Line, string Name, int Rank)>(series.Count);

        // The donut beside this chart colours the whole latest total, by plain name. Taking the colours from the same total
        // gives a name one colour on both. What isn't in it comes after.
        var ranks = new Dictionary<GroupIdentity, int>();

        for (int at = latest.Count - 1; at >= 0; at--)
            ranks[new GroupIdentity(latest[at])] = at;

        foreach (List<StoredGroup> group in series)
        {
            var values = new double?[times.Length];

            foreach (StoredGroup row in group)
            {
                int at = Array.BinarySearch(times, Seconds(row.Time));
                values[at] = (values[at] ?? 0d) + value(row);
            }

            for (int at = 0; at < values.Length; at++)
            {
                if (values[at] is { } sum)
                    values[at] = Rounded(sum);
            }

            string name = NameOf(group);
            string label = shared.Contains(name) ? name + " " + group[0].Identity : name;

            lines.Add((new ChartLine(label, string.Empty, values), name, ranks.TryGetValue(new GroupIdentity(group[0]), out int rank) ? rank : int.MaxValue));
        }

        List<(ChartLine Line, string Name, int Rank)> shown = lines.OrderByDescending(line => LastOf(line.Line)).ToList();
        List<string> colors = ChartColors.Apart(latest.Select(row => row.Name).Concat(shown.Where(line => line.Rank == int.MaxValue).Select(line => line.Name)));
        int next = latest.Count;
        List<ChartLine> colored = shown.ConvertAll(line => line.Line with { Color = colors[line.Rank == int.MaxValue ? next++ : line.Rank] });

        return new ChartData(id, unit, false, null, 0.1d, times, colored) { Plain = true, AxisLabel = AxisLabelOf(unit) };
    }

    private static string? AxisLabelOf(string unit) => unit.Trim() switch
    {
        "ms/f" => "ms per frame",
        "" => null,
        string other => other,
    };

    private List<ChartData> World(string serverId, DateTime from, DateTime to)
    {
        List<StoredCensus> rows = store.Census(serverId, from, to);
        double[] times = rows.Select(row => Seconds(row.Time)).ToArray();

        double?[] Column(Func<HistoryCensus, double> value)
        {
            var values = new double?[rows.Count];

            for (int at = 0; at < values.Length; at++)
                values[at] = Rounded(value(rows[at].Row));

            return values;
        }

        List<StoredPlayer> players = store.Players(serverId, from, to);

        return
        [
            Timeline(players),
            FactionsOnline(players),
            FactionBlocks(store.Factions(serverId, from, to)),
            PlayerChart("playerPing", " ms", players, row => row.PingMs),
            new ChartData("players", string.Empty, false, null, 0d, times, [new ChartLine("Online", ChartColors.Session, Column(Players))]) { Whole = true },
            new ChartData("blocks", string.Empty, false, null, 0d, times, [new ChartLine("Blocks", ChartColors.Other, Column(row => row.Blocks))]) { Whole = true },
            new ChartData("blocksConceal", string.Empty, false, null, 0d, times,
            [
                new ChartLine("Active", ChartColors.Good, Column(row => (double)row.Blocks - row.ConcealedBlocks)),
                new ChartLine("Concealed", "monitor-c-5", Column(row => row.ConcealedBlocks)),
            ]) { Whole = true },
            new ChartData("pcu", string.Empty, false, null, 0d, times, [new ChartLine("PCU", "monitor-c-1", Column(row => row.Pcu))]) { Whole = true },
            new ChartData("ping", " ms", false, null, 0d, times,
            [
                new ChartLine("Worst", ChartColors.Network, Column(row => row.PingWorst)),
                new ChartLine("Mean", ChartColors.Good, Column(row => row.PingMean)),
            ]),
            new ChartData("objects", string.Empty, false, null, 0d, times,
            [
                new ChartLine("Grids", "monitor-c-0", Column(row => row.Grids)),
                new ChartLine("Characters", "monitor-c-2", Column(row => row.Characters)),
                new ChartLine("Floating objects", "monitor-c-3", Column(row => row.FloatingObjects)),
            ]) { Whole = true },

            // Stations can't move, and everything else can. Concealed grids are in both bands too, so they're a line over them.
            new ChartData("gridKinds", string.Empty, true, null, 0d, times,
            [
                new ChartLine("Stations", ChartColors.Session, Column(row => row.StaticGrids)),
                new ChartLine("Ships and other moving grids", ChartColors.Good, Column(row => (double)row.Grids - row.StaticGrids)),
                new ChartLine("Concealed", "monitor-c-5", Column(row => row.ConcealedGrids)) { Overlay = true },
            ]) { Whole = true, AxisLabel = "grids" },
        ];
    }

    /// <summary>How many lines the blocks by type chart has for types of their own. The rest share one.</summary>
    public const int BlockTypeLines = 10;

    // The biggest types now and the rest added together. Armor isn't drawn: it's usually many times every other type,
    // so its line would flatten the rest to the floor. The table under the chart has it.
    private ChartData BlockTypesChart(string serverId, DateTime from, DateTime to)
    {
        List<StoredBlockType> rows = store.BlockTypes(serverId, from, to);
        double[] times = rows.Select(row => Seconds(row.Time)).Distinct().Order().ToArray();


        static bool Shared(string name) => name is BlockTypeNames.SimpleBlocks or BlockTypeNames.OtherTypes;

        DateTime latest = rows.Count == 0 ? default : rows.Max(row => row.Time);
        HashSet<string> top = rows
            .Where(row => row.Time == latest && !Shared(row.Name))
            .OrderByDescending(row => row.Blocks)
            .ThenBy(row => row.Name, StringComparer.Ordinal)
            .Take(BlockTypeLines)
            .Select(row => row.Name)
            .ToHashSet(StringComparer.Ordinal);

        // Every time is a pass, and a type missing from one had none then.
        double?[] Zeros()
        {
            var values = new double?[times.Length];
            Array.Fill(values, 0d);
            return values;
        }

        var named = top.ToDictionary(name => name, _ => Zeros(), StringComparer.Ordinal);
        double?[] others = Zeros();

        foreach (StoredBlockType row in rows)
        {
            int at = Array.BinarySearch(times, Seconds(row.Time));

            if (named.TryGetValue(row.Name, out double?[]? values))
                values[at] += row.Blocks;
            else if (row.Name != BlockTypeNames.SimpleBlocks)
                others[at] += row.Blocks;
        }

        List<ChartLine> lines = named.Select(entry => new ChartLine(entry.Key, string.Empty, entry.Value)).ToList();
        lines.Add(new ChartLine(BlockTypeNames.OtherTypes, string.Empty, others));

        // Colours by rank, so no two lines share one.
        List<ChartLine> ranked = Biggest(lines).Select((line, rank) => line with { Color = ChartColors.Rank(rank) }).ToList();

        return new ChartData("blockTypes", string.Empty, false, null, 0d, times, rows.Count == 0 ? [] : ranked) { Plain = true, Whole = true, AxisLabel = "blocks" };
    }

    /// <summary>What the band for the rest of the block types is called.</summary>
    public const string AllOtherTypes = "All other types";

    // Every block type in history as a band, and the rest of each total as one more, so the top of the stack is all the
    // time blocks took. Main and worker time together, biggest at the top.
    private ChartData AllTypesChart(string serverId, DateTime from, DateTime to)
    {
        List<StoredGroup> rows = store.Groups(serverId, HistoryDimension.BlockTypes, from, to);
        List<StoredGroup> rest = store.Remainders(serverId, HistoryDimension.BlockTypes, from, to);

        double[] times = rows.Concat(rest).Select(row => Seconds(row.Time)).Distinct().Order().ToArray();

        double?[] Values(IEnumerable<StoredGroup> group)
        {
            var values = new double?[times.Length];
            Array.Fill(values, 0d);

            foreach (StoredGroup row in group)
                values[Array.BinarySearch(times, Seconds(row.Time))] += row.MainMs + row.WorkerMs;

            return values;
        }

        List<ChartLine> lines = ByIdentity(rows)
            .Select(group => (Name: group[group.Count - 1].Name, Values: Values(group)))
            .OrderByDescending(type => type.Values.Sum(value => value ?? 0d))
            .ThenBy(type => type.Name, StringComparer.Ordinal)
            .Select((type, rank) => new ChartLine(type.Name, ChartColors.Rank(rank), type.Values))
            .ToList();

        if (rest.Count > 0)
            lines.Add(new ChartLine(AllOtherTypes, ChartColors.Rank(lines.Count), Values(rest)));

        return new ChartData("costTypes", " ms/f", true, null, 0d, times, lines) { AxisLabel = AxisLabelOf(" ms/f"), TopFirst = true };
    }

    // Servers don't tick together, so their rows go in shared steps of time, and a line breaks only where
    // a server really has no data. Colours go by position, because two servers sharing one defeats this view.
    private List<ChartData> Compare(DateTime from, DateTime to)
    {
        List<MonitorServer> connected = servers.Connected().OrderBy(server => server.Name, StringComparer.Ordinal).ToList();
        double span = (to - from).TotalSeconds;

        List<List<HistoryPoint>> points = connected.ConvertAll(server => store.Points(server.HistoryId, from, to, MaxPoints));
        double step = Math.Max(ShortestStep, span / CompareSteps);
        double[] times = StepTimes(points.SelectMany(rows => rows).Select(point => point.Time), step);

        List<ChartLine> Lines(Func<HistoryPoint, double> value, Func<double, double, double> keep) =>
            Aligned(connected, points, times, step, point => point.Time, value, keep);

        List<List<StoredCensus>> census = connected.ConvertAll(server => store.Census(server.HistoryId, from, to));
        double censusStep = Math.Max(ShortestCensusStep, span / CompareSteps);
        double[] censusTimes = StepTimes(census.SelectMany(rows => rows).Select(row => row.Time), censusStep);

        return
        [
            new ChartData("serversSim", string.Empty, false, 1.05d, 0d, times, Lines(point => point.SimSpeed, Math.Min)),
            new ChartData("serversAvailable", " ms", false, FrameParts.BudgetMs, 0d, times, Lines(FrameParts.Available, Math.Min)),
            new ChartData("serversFrames", " ms", false, null, 0d, times, Lines(point => point.FrameP99, Math.Max)),
            new ChartData("serversPlayers", string.Empty, false, null, 0d, censusTimes,
                Aligned(connected, census, censusTimes, censusStep, row => row.Time, row => Players(row.Row), (_, latest) => latest)) { Whole = true },
        ];
    }

    /// <summary>The charts the All servers view shows, in its order.</summary>
    public static readonly string[] AllServersCharts =
        ["allSim", "allAvailable", "allFrames", "allBusy", "allWorker", "allPlayers", "allPing", "allMemory", "allGc", "allSent", "allRpcs", "allPcu"];

    // Every connected server on each chart, one line each. It reads only Quasar's own history, which the collector
    // fills anyway, so it asks no server for anything. Colours repeat after eight, so lines after that are dashed, then dotted.
    // With a universe's id, only that cluster's nodes.
    private List<ChartData> AllServers(string universe, DateTime from, DateTime to)
    {
        List<MonitorServer> connected = servers.Connected().Where(server => universe.Length == 0 || server.UniverseId == universe).OrderBy(server => server.Name, StringComparer.Ordinal).ToList();
        double span = (to - from).TotalSeconds;

        List<List<HistoryPoint>> points = connected.ConvertAll(server => store.Points(server.HistoryId, from, to, MaxPoints));
        double step = Math.Max(ShortestStep, span / CompareSteps);
        double[] times = StepTimes(points.SelectMany(rows => rows).Select(point => point.Time), step);

        List<ChartLine> Lines(Func<HistoryPoint, double> value, Func<double, double, double> keep) =>
            Styled(Aligned(connected, points, times, step, point => point.Time, value, keep));

        List<List<StoredCensus>> census = connected.ConvertAll(server => store.Census(server.HistoryId, from, to));
        double censusStep = Math.Max(ShortestCensusStep, span / CompareSteps);
        double[] censusTimes = StepTimes(census.SelectMany(rows => rows).Select(row => row.Time), censusStep);

        List<ChartLine> CensusLines(Func<HistoryCensus, double> value) =>
            Styled(Aligned(connected, census, censusTimes, censusStep, row => row.Time, row => value(row.Row), (_, latest) => latest));

        // Background totals keep each total's top grids, so their worker time added up is an estimate of the server's.
        List<List<(DateTime Time, double WorkerMs)>> totals = connected
            .ConvertAll(server => store.Groups(server.HistoryId, HistoryDimension.Grids, from, to)
                .GroupBy(row => row.Time)
                .Select(total => (total.Key, (double)total.Sum(row => row.WorkerMs)))
                .ToList());
        double[] totalTimes = StepTimes(totals.SelectMany(rows => rows).Select(row => row.Time), censusStep);

        return
        [
            new ChartData("allSim", string.Empty, false, 1.05d, 0d, times, Lines(point => point.SimSpeed, Math.Min)),
            new ChartData("allAvailable", " ms", false, FrameParts.BudgetMs, 0d, times, Lines(FrameParts.AvailableAtWorst, Math.Min)),
            new ChartData("allFrames", " ms", false, null, 0d, times, Lines(point => point.FrameP99, Math.Max)),
            new ChartData("allBusy", " ms", false, null, 0d, times, Lines(FrameParts.Busy, Math.Max)),
            new ChartData("allWorker", " ms", false, null, 0d, totalTimes,
                Styled(Aligned(connected, totals, totalTimes, censusStep, row => row.Time, row => row.WorkerMs, (_, latest) => latest))),
            new ChartData("allPlayers", string.Empty, false, null, 0d, censusTimes, CensusLines(Players)) { Whole = true },
            new ChartData("allPing", " ms", false, null, 0d, censusTimes, CensusLines(row => row.PingMean)),
            new ChartData("allMemory", " MB", false, null, 0d, censusTimes, CensusLines(row => row.WorkingSetMb)),
            new ChartData("allGc", string.Empty, false, null, 0d, times, Lines(point => point.Gen2, (held, current) => held + current)),
            new ChartData("allSent", " KB/s", false, null, 0d, times, Lines(point => point.SentKb, Math.Max)),
            new ChartData("allRpcs", " /s", false, null, 0d, times, Lines(point => point.RpcsIn, Math.Max)),
            new ChartData("allPcu", string.Empty, false, null, 0d, censusTimes, CensusLines(row => row.Pcu)) { Whole = true },
        ];
    }

    // The palette has eight colours. Lines 9 to 16 reuse them dashed, and 17 to 24 dotted, so no two lines look the same.
    // Lines aren't filled, because many filled areas on one chart hide each other.
    private static List<ChartLine> Styled(List<ChartLine> lines) =>
        lines.Select((line, index) => (index / ChartColors.Count % 3) switch
        {
            1 => line with { Dashed = true, Overlay = true },
            2 => line with { Dotted = true, Overlay = true },
            _ => line with { Overlay = true },
        }).ToList();

    private static double StepOf(DateTime time, double step) => Math.Floor(Seconds(time) / step) * step;

    private static double[] StepTimes(IEnumerable<DateTime> times, double step) =>
        times.Select(time => StepOf(time, step)).Distinct().Order().ToArray();

    private static List<ChartLine> Aligned<T>(
        List<MonitorServer> connected,
        List<List<T>> rows,
        double[] times,
        double step,
        Func<T, DateTime> timeOf,
        Func<T, double> value,
        Func<double, double, double> keep)
    {

        var lines = new List<ChartLine>(connected.Count);

        for (int server = 0; server < connected.Count; server++)
        {
            var values = new double?[times.Length];

            foreach (T row in rows[server])
            {
                int index = Array.BinarySearch(times, StepOf(timeOf(row), step));
                double current = value(row);

                // Not known then, which is a gap in the line.
                if (double.IsNaN(current))
                    continue;

                values[index] = values[index] is { } held ? keep(held, current) : current;
            }

            lines.Add(new ChartLine(connected[server].Name, ChartColors.At(server), values));
        }

        return lines;
    }

    // Who was on, a row per player. Most time online goes at the top, and colour follows the faction.
    private static ChartData Timeline(List<StoredPlayer> players)
    {
        double[] times = players.Select(row => Seconds(row.Time)).Distinct().Order().ToArray();


        List<IGrouping<(long?, string), StoredPlayer>> named = players
            .Where(row => row.Name.Length > 0)
            .GroupBy(row => Who(row.IdentityId, row.Name))
            .OrderByDescending(group => group.Count())
            .Take(TimelineRows)
            .ToList();

        List<string> labels = Labels(named.ConvertAll(player => (player.Last().IdentityId, player.Last().Name)));
        var lines = new List<ChartLine>(named.Count);

        // Someone who left before their faction got a new tag still has its colour.
        Dictionary<(long?, string), string> tags = NewestTags(players);
        List<string> factions = named.Select(player => TagOf(player.Last())).Distinct(StringComparer.Ordinal).ToList();
        List<string> colors = ChartColors.Apart(factions);

        string TagOf(StoredPlayer row) => tags[Who(row.FactionId, row.Faction)];

        foreach (IGrouping<(long?, string), StoredPlayer> player in named)
        {
            var values = new double?[times.Length];

            foreach (StoredPlayer row in player)
                values[Array.BinarySearch(times, Seconds(row.Time))] = lines.Count;

            lines.Add(new ChartLine(labels[lines.Count], colors[factions.IndexOf(TagOf(player.Last()))], values));
        }

        return new ChartData("online", string.Empty, false, null, 0d, times, lines) { Rows = labels };
    }

    // A renamed player or faction is still the same one. A row from before ids were kept only has its name.
    private static (long? Id, string Name) Who(long? id, string name) => id.HasValue ? (id, string.Empty) : (null, name);

    // Two can have the same name, and then the id tells their lines apart, as it does for grids.
    private static List<string> Labels(List<(long? Id, string Name)> things)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var shared = new HashSet<string>(things.Where(thing => !seen.Add(thing.Name)).Select(thing => thing.Name), StringComparer.Ordinal);

        return things.ConvertAll(thing => thing.Id is { } id && shared.Contains(thing.Name) ? thing.Name + " " + id.ToString(CultureInfo.InvariantCulture) : thing.Name);
    }

    private static List<ChartLine> Labelled(List<(long? Id, ChartLine Line)> lines)
    {
        List<string> labels = Labels(lines.ConvertAll(entry => (entry.Id, entry.Line.Name)));

        return lines.Select((entry, at) => entry.Line with { Name = labels[at] }).ToList();
    }

    private static Dictionary<(long?, string), string> NewestTags(List<StoredPlayer> players)
    {
        var tags = new Dictionary<(long?, string), string>();

        foreach (StoredPlayer row in players)
            tags[Who(row.FactionId, row.Faction)] = row.Faction;

        return tags;
    }

    private static ChartData FactionsOnline(List<StoredPlayer> players)
    {
        double[] times = players.Select(row => Seconds(row.Time)).Distinct().Order().ToArray();


        List<ChartLine> lines = Labelled(players
            .Where(row => row.Name.Length > 0)
            .GroupBy(row => Who(row.FactionId, row.Faction))
            .Select(faction =>
            {
                var values = new double?[times.Length];
                Array.Fill(values, 0d);

                foreach (StoredPlayer row in faction)
                    values[Array.BinarySearch(times, Seconds(row.Time))] += 1d;

                return (faction.Last().FactionId, new ChartLine(faction.Last().Faction, string.Empty, values));
            })
            .ToList());

        // Stacked, so one order, by name, keeps the legend matching the stack.
        return new ChartData("factionsOnline", string.Empty, true, null, 0d, times, Colored(lines.OrderBy(line => line.Name, StringComparer.Ordinal).ToList())) { Whole = true };
    }

    // The biggest factions now, as a chart of everyone would be a tangle.
    private static ChartData FactionBlocks(List<StoredFaction> factions)
    {
        double[] times = factions.Select(row => Seconds(row.Time)).Distinct().Order().ToArray();


        List<ChartLine> lines = Labelled(factions
            .GroupBy(row => Who(row.FactionId, row.Name))
            .OrderByDescending(faction => faction.Last().Blocks)
            .Take(LinesPerList)
            .Select(faction =>
            {
                var values = new double?[times.Length];

                foreach (StoredFaction row in faction)
                    values[Array.BinarySearch(times, Seconds(row.Time))] = row.Blocks;

                return (faction.Last().FactionId, new ChartLine(faction.Last().Name, string.Empty, values));
            })
            .ToList());

        return new ChartData("blocksByFaction", string.Empty, false, null, 0d, times, Colored(Biggest(lines))) { Whole = true };
    }

    // The worst players are the ones worth a line, and this keeps a full server's chart readable.
    private static ChartData PlayerChart(string id, string unit, List<StoredPlayer> players, Func<StoredPlayer, double> value)
    {
        double[] times = players.Select(row => Seconds(row.Time)).Distinct().Order().ToArray();


        List<ChartLine> lines = Labelled(players
            .Where(row => row.Name.Length > 0)
            .GroupBy(row => Who(row.IdentityId, row.Name))
            .OrderByDescending(player => player.Average(value))
            .Take(PlayerLines)
            .Select(player =>
            {
                var values = new double?[times.Length];

                foreach (StoredPlayer row in player)
                    values[Array.BinarySearch(times, Seconds(row.Time))] = value(row);

                return (player.Last().IdentityId, new ChartLine(player.Last().Name, string.Empty, values));
            })
            .ToList());

        return new ChartData(id, unit, false, null, 0d, times, Colored(Biggest(lines)));
    }

    private static double Seconds(DateTime time) => new DateTimeOffset(time).ToUnixTimeMilliseconds() / 1000d;

    // The times rows have, each once and in order. Rows come in time order, so a run of rows at one time costs one step,
    // and rows out of order are sorted, so none is ever missed.
    private static double[] TimesOf<T>(List<T> rows, Func<T, DateTime> timeOf)
    {
        var times = new List<double>();
        bool ordered = true;
        long lastTicks = long.MinValue;

        foreach (T row in rows)
        {
            DateTime time = timeOf(row);

            if (time.Ticks == lastTicks)
                continue;

            double seconds = Seconds(time);

            if (times.Count > 0 && seconds <= times[times.Count - 1])
                ordered = false;

            times.Add(seconds);
            lastTicks = time.Ticks;
        }

        if (ordered)
            return times.ToArray();

        times.Sort();
        int kept = 0;

        for (int at = 0; at < times.Count; at++)
        {
            if (at == 0 || BitConverter.DoubleToInt64Bits(times[at]) != BitConverter.DoubleToInt64Bits(times[at - 1]))
                times[kept++] = times[at];
        }

        times.RemoveRange(kept, times.Count - kept);
        return times.ToArray();
    }

    // A paused server has no data. An extra empty moment before the row after it breaks the line there.
    private static double[] PointTimes(List<HistoryPoint> points)
    {
        var times = new double[ValueCount(points)];
        int at = 0;

        foreach (HistoryPoint point in points)
        {
            if (point.AfterGap)
                times[at++] = Seconds(point.Time) - GapBefore;

            times[at++] = Seconds(point.Time);
        }

        return times;
    }

    // A point has a place of its own on a chart, and one that follows a gap has an empty place before it.
    private static int ValueCount(List<HistoryPoint> points)
    {
        int count = points.Count;

        foreach (HistoryPoint point in points)
        {
            if (point.AfterGap)
                count++;
        }

        return count;
    }

    private static double ScopeOrGap(HistoryPoint point, int scope) => scope < point.Scopes.Length ? point.Scopes[scope] : double.NaN;

    // What a chart sends is cut to the 3 decimals a reader can tell apart, because a float widened to a double would
    // otherwise go out as 0.9879999756813049. NaN is a value that wasn't measured, drawn as a gap. JSON can't carry it either.
    // A node that couldn't tell who is on other nodes has a gap, not a number that may be too high.
    private static double Players(HistoryCensus census) => census.KnownPlayers ?? double.NaN;

    private static double? Rounded(double value) => double.IsNaN(value) ? null : Math.Round(value, ValueDecimals, MidpointRounding.ToEven);

    // Minutes add up each second's collections and allocation, so a point that covers more than a second is a rate again here.
    private static double PerSecond(HistoryPoint point, double total) => point.Seconds > 1f ? total / point.Seconds : total;

    private static double?[] Values(List<HistoryPoint> points, Func<HistoryPoint, double> value)
    {
        var values = new double?[ValueCount(points)];
        int at = 0;

        foreach (HistoryPoint point in points)
        {
            // A gap is left empty, so the line breaks there.
            if (point.AfterGap)
                at++;

            values[at++] = Rounded(value(point));
        }

        return values;
    }

    // Every part of the frame but idle, a line each, from one split per point written into all of them at once.
    private static double?[]?[] FrameBands(List<HistoryPoint> points)
    {
        int length = ValueCount(points);
        var bands = new double?[]?[FrameParts.All.Length];

        for (int part = 0; part < bands.Length; part++)
        {
            // Idle is what's left, not something using the frame, and it would hide the budget line.
            if (FrameParts.All[part].Name != FrameParts.IdleName)
                bands[part] = new double?[length];
        }

        var split = new double[FrameParts.All.Length];
        int at = 0;

        foreach (HistoryPoint point in points)
        {
            if (point.AfterGap)
                at++;

            FrameParts.Split(point, split);

            for (int part = 0; part < bands.Length; part++)
            {
                if (bands[part] is { } band)
                    band[at] = Rounded(split[part]);
            }

            at++;
        }

        return bands;
    }

    // Biggest first, because legends sort by current value.
    private static List<ChartLine> Biggest(List<ChartLine> lines) => lines.OrderByDescending(LastOf).ToList();

    private static double LastOf(ChartLine line) => Array.FindLast(line.Values, value => value.HasValue) ?? 0d;

    // Colours for lines in the order they're shown, with none shared while there are free ones.
    private static List<ChartLine> Colored(List<ChartLine> lines)
    {
        List<string> colors = ChartColors.Apart(lines.Select(line => line.Name));
        return lines.Select((line, index) => line with { Color = colors[index] }).ToList();
    }
}
