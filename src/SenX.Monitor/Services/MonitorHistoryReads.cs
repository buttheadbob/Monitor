using System.Globalization;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// What the tabs over history show: Tree, Costs, Mods, Network and World. Read on the worker side for the browser. A
/// server Monitor doesn't know gets null.
/// </summary>
public sealed class MonitorHistoryReads(
    IMonitorServers servers,
    HistoryStore store,
    HistoryWindows windows,
    MonitorCollector collector,
    MonitorSettings settings)
{
    private const int MaxPoints = 1200;

    // Too small to read, and hiding these keeps the tree to what matters.
    private const double SmallestShownMs = 0.005d;

    public TreeView? Tree(RangeRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        DateTime now = DateTime.UtcNow;
        DateTime from = now.AddMinutes(-Minutes(request.Minutes));
        List<HistoryPoint> points = BoardRequest.Limited(from, now, () => store.Points(server, from, now, MaxPoints)) ?? throw new MonitorBusyException();
        (double[] totals, double[] frameOf) = TreeAverages.Average(points);
        var parts = new List<TreePart>();

        if (totals.Length > TreeShape.Frame && totals[TreeShape.Frame] > 0d)
        {
            foreach (TreeNode top in TreeShape.ChildrenOf(0))
                AddPart(parts, top, 0, totals, frameOf);
        }

        return new TreeView(parts);
    }

    /// <summary>One of the lists the Costs tab offers, or null when the server or the list isn't one Monitor knows.</summary>
    public CostsView? Costs(CostsRequest request)
    {
        if (Known(request.Server) is not { } server
            || !CostLists.All.Any(list => list.Id == request.List)
            || !Enum.TryParse(request.List, out HistoryDimension dimension))
            return null;

        List<StoredGroup> rows = store.LatestGroups(server, dimension);

        return new CostsView
        {
            Time = TimeOf(rows),
            Rows = rows.ConvertAll(ToCost),
            Allocations = rows.Exists(row => row.AllocKb.HasValue) || (rows.Count > 0 && settings.Triggers.Allocations && collector.AllocationsUnavailable(server)),
        };
    }

    public ModsView? Mods(ModsRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        List<StoredGroup> mods = store.LatestGroups(server, HistoryDimension.Mods);

        List<StoredGroup> parts = string.IsNullOrEmpty(request.Mod)
            ? []
            : store.LatestGroups(server, HistoryDimension.ModParts).Where(part => part.Name.StartsWith(ModNames.PartsOf(request.Mod), StringComparison.Ordinal)).ToList();

        return new ModsView
        {
            Time = TimeOf(mods),
            Mods = mods.ConvertAll(ToCost),
            Mod = request.Mod,
            Parts = parts.ConvertAll(part => ToCost(part) with { Name = ModNames.PartName(part.Name) }),
        };
    }

    public NetworkView? Network(ServerRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        HistoryPoint? latest = store.Latest(server);
        List<StoredGroup> sent = store.LatestGroups(server, HistoryDimension.RpcsSent);
        List<StoredGroup> received = store.LatestGroups(server, HistoryDimension.Rpcs);

        return new NetworkView
        {
            SentKb = latest == null ? null : RunViews.Number(latest.SentKb),
            ReceivedKb = latest == null ? null : RunViews.Number(latest.ReceivedKb),
            RpcsIn = latest == null ? null : RunViews.Number(latest.RpcsIn),
            Players = store.World(server).Players
                .OrderByDescending(player => player.SentBytesPerSecond)
                .Select(player => new NetworkPlayer(
                    NameOf(server, HistoryDimension.Owners, player.IdentityId),
                    player.SentBytesPerSecond / 1024d,
                    player.ReceivedBytesPerSecond / 1024d,
                    player.RpcsPerSecond,
                    player.QueuedBytes / 1024d,
                    player.FailedSends,
                    player.PingMs))
                .ToList(),
            SentTime = TimeOf(sent),
            Sent = sent.ConvertAll(ToCost),
            ReceivedTime = TimeOf(received),
            Received = received.ConvertAll(ToCost),
        };
    }

    public WorldView? World(RangeRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        WorldNow world = store.World(server);
        List<WorldPlayer> players = world.Players
            .OrderByDescending(player => player.PingMs)
            .Select(player => new WorldPlayer(NameOf(server, HistoryDimension.Owners, player.IdentityId), NameOf(server, HistoryDimension.Factions, player.FactionId), player.PingMs))
            .ToList();

        // Both lists get their names from the same lookup, so a name is enough to match them.
        HashSet<string> online = players.Select(player => player.Name).ToHashSet(StringComparer.Ordinal);
        List<StoredGroup> offline = store.LatestGroups(server, HistoryDimension.Owners).Where(owner => !online.Contains(owner.Name)).ToList();
        List<StoredBlockType> types = store.LatestBlockTypes(server);

        return new WorldView
        {
            Players = players,
            Factions = world.Factions
                .OrderByDescending(faction => faction.Blocks)
                .Select(faction => new WorldFaction(NameOf(server, HistoryDimension.Factions, faction.FactionId), faction.OnlineMembers, faction.Grids, faction.Blocks, faction.Pcu))
                .ToList(),
            OfflineTime = TimeOf(offline),
            Offline = offline.ConvertAll(ToCost),
            BlockTypesTime = types.Count > 0 ? types[0].Time : null,
        };
    }

    public List<BlockTypeCount>? BlockTypes(RangeRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        DateTime now = DateTime.UtcNow;
        DateTime from = now.AddMinutes(-Minutes(request.Minutes));
        List<StoredBlockType> first = BoardRequest.Limited(from, now, () => store.FirstBlockTypes(server, from, now)) ?? throw new MonitorBusyException();

        return HistoryWindows.BlockTypeChanges(first, store.LatestBlockTypes(server))
            .ConvertAll(type => new BlockTypeCount(type.Name, type.Now, type.Change));
    }

    /// <summary>It reads all the history kept, so it's limited the same way as the charts' long ranges.</summary>
    public CapacityView? Capacity(ServerRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        DateTime to = DateTime.UtcNow;
        DateTime from = to - settings.Retention;

        return BoardRequest.Limited(from, to, () => windows.Capacity(server, from, to)) is { } report
            ? new CapacityView
            {
                Steps = report.Rows.Select(row => new CapacityStep(row.PlayersFrom, row.PlayersTo, RunViews.Number(row.FrameMs), RunViews.Number(row.WorstMs), row.Moments)).ToList(),
                PlayersAtBudget = report.PlayersAtBudget,
            }
            : new CapacityView { Busy = true };
    }

    /// <summary>A stored row as the browser gets it.</summary>
    internal static CostRow ToCost(StoredGroup row) => new(
        row.Name,
        RunViews.Number(row.MainMs),
        RunViews.Number(row.WorkerMs),
        RunViews.Number(row.PeakMs),
        row.Thread,
        RunViews.Number(row.MainPercent))
    {
        AllocKb = row.AllocKb is { } kb && double.IsFinite(kb) ? kb : null,
        KbPerSecond = RunViews.Number(row.BytesPerSecond / 1024d),
        CallsPerFrame = RunViews.Number(row.CallsPerFrame),
    };

    private static void AddPart(List<TreePart> parts, TreeNode node, int depth, double[] totals, double[] frameOf)
    {
        double total = totals[node.Id];
        bool advanced = TreeShape.IsAdvanced(node.Id);

        // Never measured in this range: the Advanced setting was off. A part under a measured one shows n/a instead.
        if (double.IsNaN(total))
        {
            if (node.Parent != 0 && !double.IsNaN(totals[node.Parent]))
                parts.Add(new TreePart(node.Id, depth, node.Name, null, null, null, false, advanced, TreeShape.ThreadOf(node.Id)));

            return;
        }

        if (total < SmallestShownMs && !advanced)
            return;

        List<TreeNode> children = TreeShape.ChildrenOf(node.Id).ToList();
        double self = Math.Max(0d, total - children.Where(child => !double.IsNaN(totals[child.Id])).Sum(child => totals[child.Id]));
        int at = parts.Count;

        foreach (TreeNode child in children.OrderByDescending(child => totals[child.Id]))
            AddPart(parts, child, depth + 1, totals, frameOf);

        // Only a part with others on show under it can be opened and closed.
        parts.Insert(at, new TreePart(node.Id, depth, node.Name, total, self, RunViews.Number(TreeAverages.Share(total, frameOf[node.Id])), parts.Count > at, advanced, TreeShape.ThreadOf(node.Id)));
    }

    private static DateTime? TimeOf(List<StoredGroup> rows) => rows.Count > 0 ? rows[0].Time : null;

    private int Minutes(int asked) => Math.Clamp(asked, 1, settings.RetentionDays * 24 * 60);

    private string? Known(string? server) => ServerChoice.Known(server, servers.Connected(), store.KnownServers());

    private string NameOf(string server, HistoryDimension kind, long key) => collector.NameOf(server, kind, key) ?? key.ToString(CultureInfo.InvariantCulture);
}
