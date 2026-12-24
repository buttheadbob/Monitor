using System.Globalization;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Components;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>How all the servers are doing, and what Quasar's own Entities page asks about one server's grids.</summary>
public sealed class MonitorFleetReads(
    IMonitorServers servers,
    HistoryStore store,
    MonitorIncidents incidents,
    MonitorCollector collector,
    MonitorRunReads runs)
{
    /// <summary>Up to this many servers are pulled each second while they're on show. More would multiply pulls for one page.</summary>
    public const int MostKeptFresh = 5;

    private const int MostProfileSeconds = 60;
    private const int GridsShown = 25;
    private const int LagShown = 10;
    internal const string CountStopped = "Its count of grids and players has stopped. The server's log says why.";

    private static readonly TimeSpan s_recent = TimeSpan.FromSeconds(30);

    /// <summary>Every connected server, by name. Asking keeps a few servers as fresh as each one's own page does.</summary>
    public FleetView Fleet()
    {
        List<MonitorServer> connected = servers.Connected().OrderBy(server => server.Name, StringComparer.Ordinal).ToList();
        bool fresh = connected.Count <= MostKeptFresh;

        if (fresh)
        {
            foreach (MonitorServer server in connected)
                collector.Watch(server.HistoryId);
        }

        DateTime now = DateTime.UtcNow;
        return new FleetView(fresh, MostKeptFresh, connected.ConvertAll(server => ToFleet(server, now)));
    }

    /// <summary>One cluster's nodes together, or null when none of its nodes is connected.</summary>
    public UniverseView? Universe(UniverseRequest request)
    {
        IReadOnlyList<MonitorServer> connected = servers.Connected();

        if (!ServerChoice.IsUniverse(request.Universe, connected))
            return null;

        List<MonitorServer> nodes = connected.Where(server => server.UniverseId == request.Universe).OrderBy(server => server.Name, StringComparer.Ordinal).ToList();

        if (nodes.Count <= MostKeptFresh)
        {
            foreach (MonitorServer node in nodes)
                collector.Watch(node.HistoryId);
        }

        DateTime now = DateTime.UtcNow;
        List<FleetServer> rows = nodes.ConvertAll(node => ToFleet(node, now));
        List<string> waiting = rows.Where(row => !row.OwnOnly).Select(row => row.Name).ToList();
        bool whole = waiting.Count == 0;

        return new UniverseView(NameOf(nodes[0]), rows)
        {
            // A node that can't tell who is elsewhere says no number of players, and only this total goes without.
            Players = whole && rows.TrueForAll(row => row.Players != null) ? rows.Sum(row => row.Players ?? 0L) : null,
            Grids = whole ? rows.Sum(row => row.Grids ?? 0L) : null,
            Blocks = whole ? rows.Sum(row => row.Blocks ?? 0L) : null,
            Pcu = whole ? rows.Sum(row => row.Pcu ?? 0L) : null,
            Waiting = waiting,
            Costliest = nodes.Zip(rows, CostliestOn).SelectMany(grids => grids).OrderByDescending(grid => grid.GameMs + grid.WorkerMs).Take(GridsShown).ToList(),
            Online = nodes.Zip(rows, OnlineOn).SelectMany(players => players).OrderBy(player => player.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            Lag = nodes.Zip(rows, LagOn).SelectMany(lags => lags).OrderByDescending(lag => lag.Opened).Take(LagShown).ToList(),
        };
    }

    /// <summary>What a cluster goes by, which is its id when Quasar has no name for it.</summary>
    internal static string NameOf(MonitorServer node) => string.IsNullOrWhiteSpace(node.Cluster) ? node.ClusterId : node.Cluster;

    // A node that has lost its grids sends no newer total, so its last one would list them beside the node that has them now.
    private List<StoredGroup> GridsNow(MonitorServer server) =>
        collector.OutOfDate(server) ? [] : store.CurrentGroups(server.HistoryId, HistoryDimension.Grids);

    private IEnumerable<UniverseGrid> CostliestOn(MonitorServer node, FleetServer row) =>
        GridsNow(node)
            .Select(grid => new UniverseGrid(
                node.HistoryId + " " + grid.Identity,
                grid.Name,
                row.Name,
                row.Id,
                RunViews.Number(grid.MainMs),
                RunViews.Number(grid.WorkerMs),
                grid.Blocks));

    // The names can come a pull after the count they go with, so a count of nobody, or none, hides the ones before.
    private IEnumerable<UniversePlayer> OnlineOn(MonitorServer node, FleetServer row) =>
        row.Players is null or 0L ? [] : store.World(node.HistoryId).Online
            .Where(player => player.Time >= store.StartedUtc(node.HistoryId))
            .Select(player => new UniversePlayer(player.Name, player.Faction, row.Name, row.Id, player.PingMs, RunViews.Number(player.SentBytesPerSecond / 1024d)));

    private IEnumerable<UniverseLag> LagOn(MonitorServer node, FleetServer row) =>
        incidents.List(node.HistoryId).Select(incident => new UniverseLag(incident.Id, row.Name, row.Id, incident.Opened, incident.Closed, incident.Reason));

    // An older worker, and history read back from disk, don't say what a node is.
    private static string? PartOf(MonitorServer server, HistoryCensus? census, bool stopped)
    {
        if (server.ClusterId.Length == 0)
            return null;

        if (stopped)
            return "Count stopped";

        return census?.Ownership switch
        {
            HistoryOwnership.WorldAuthority => "World Authority",
            HistoryOwnership.Known when census.NothingToRun => "Idle",
            HistoryOwnership.Known when census.Partitions is { } parts and > 0U => "Running " + PageText.Count(parts) + (parts == 1U ? " part" : " parts"),
            HistoryOwnership.Known when census.Partitions == 0U || census.Grids > 0U || census.KnownPlayers > 0U => "Running",
            _ => "Not known yet",
        };
    }

    /// <summary>What the costliest grids of a server cost in the latest background total, or null when no server has that agent.</summary>
    public List<GridCost>? GridCosts(GridCostsRequest request) =>
        ByAgent(request.Agent) is { } server
            ? GridsNow(server)
                .Where(row => row.Key != 0L)
                .Select(row => new GridCost(row.Key.ToString(CultureInfo.InvariantCulture), RunViews.Number(row.MainMs + row.WorkerMs)))
                .ToList()
            : null;

    /// <summary>Measures one grid for a few seconds, in the name of <paramref name="reader"/>.</summary>
    public async Task<ProfileStarted?> ProfileAsync(ProfileRequest request, string reader, CancellationToken cancellationToken)
    {
        if (ByAgent(request.Agent) is not { } server)
            return null;

        int seconds = Math.Clamp(request.Seconds, 1, MostProfileSeconds);

        // Without a grid's id this would measure everything.
        if (!long.TryParse(request.Grid, NumberStyles.Integer, CultureInfo.InvariantCulture, out long grid) || grid == 0L)
            return new ProfileStarted("That isn't a grid's id, so the run didn't start.", server.HistoryId);

        RunStarted? started = await runs.StartAsync(new RunStart(server.HistoryId, seconds, false) { Grid = request.Grid }, reader, cancellationToken).ConfigureAwait(false);

        return started == null ? null : new ProfileStarted(started.Note ?? "Measuring this grid for " + PageText.Count(seconds) + " seconds.", server.HistoryId);
    }

    private MonitorServer? ByAgent(string agent) =>
        string.IsNullOrEmpty(agent) ? null : servers.Connected().FirstOrDefault(row => string.Equals(row.AgentId, agent, StringComparison.Ordinal));

    private FleetServer ToFleet(MonitorServer server, DateTime now)
    {
        bool gone = collector.OutOfDate(server);
        bool idle = !gone && store.Idle(server.HistoryId);
        DateTime started = store.StartedUtc(server.HistoryId);
        List<HistoryPoint> last = idle || gone ? [] : store.Points(server.HistoryId, now - s_recent, now, 60).FindAll(point => point.Time >= started);
        HistoryPoint? latest = gone ? null : store.CurrentPoint(server.HistoryId);

        // Without a count, a cluster's totals wait for this node, as adding up an old one could count its grids twice.
        HistoryCensus? census = gone ? null : store.CurrentCensus(server.HistoryId);
        bool stopped = !gone && store.CensusStopped(server.HistoryId);

        return new FleetServer(server.HistoryId, string.IsNullOrWhiteSpace(server.Name) ? server.HistoryId : server.Name, server.Cluster)
        {
            RecentSim = last.Count == 0 ? null : RunViews.Number(last.Average(point => point.SimSpeed)),
            FreeAtWorstMs = last.Count == 0 ? null : RunViews.Number(last.Min(FrameParts.AvailableAtWorst)),
            Idle = idle,
            Lag = incidents.OpenSince(server.HistoryId) != null,
            Problem = collector.Problem(server.HistoryId) ?? (stopped ? CountStopped : null),
            SimSpeed = latest == null ? null : RunViews.Number(latest.SimSpeed),
            AvailableMs = latest == null ? null : RunViews.Number(FrameParts.Available(latest)),
            FrameP99Ms = latest == null ? null : RunViews.Number(latest.FrameP99),
            Players = census?.KnownPlayers,
            PingMs = census is { OnlinePlayers: > 0U } ? RunViews.Number(census.PingMean) : null,
            Grids = census?.Grids,
            Blocks = census?.Blocks,
            Pcu = census?.Pcu,
            Part = PartOf(server, census, stopped),
            OwnOnly = server.ClusterId.Length == 0 || census?.Ownership is HistoryOwnership.Known or HistoryOwnership.WorldAuthority,
            CopiedGrids = census?.Ownership == HistoryOwnership.Known ? census.CopiedGrids : null,
        };
    }
}
