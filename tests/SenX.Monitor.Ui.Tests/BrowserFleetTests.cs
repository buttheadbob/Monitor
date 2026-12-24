using System.Globalization;
using System.Text.Json;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What the worker side reads for several servers together: all of them, one cluster's, and Quasar's Entities page.</summary>
public sealed class BrowserFleetTests : IDisposable
{
    private const string Universe = "*universe/c1";

    private static readonly JsonSerializerOptions s_wire = new(JsonSerializerDefaults.Web);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime _started = DateTime.UtcNow.AddMinutes(-1);
    private readonly ScriptedServers _servers = new();
    private readonly HistoryStore _store;
    private readonly MonitorCollector _collector;
    private readonly MonitorFleetReads _reads;
    private readonly MonitorPageReads _page;

    public BrowserFleetTests()
    {
        var settings = new MonitorSettings(_directory);
        _store = new HistoryStore(_directory, settings, NoLog.Instance);
        var baselines = new MonitorBaselines(_store, settings, NoLog.Instance);
        var runs = new MonitorRuns(_servers, _directory, settings, new NoLifetime(), NoLog.Instance);
        var incidents = new MonitorIncidents(_servers, _directory, settings, baselines, NoLog.Instance);
        _collector = new MonitorCollector(_servers, _store, incidents, runs, settings, NoLog.Instance);
        _reads = new MonitorFleetReads(_servers, _store, incidents, _collector, new MonitorRunReads(_servers, _store, runs));
        _page = new MonitorPageReads(_servers, _store, _collector, incidents, settings, baselines);
    }

    public void Dispose()
    {
        _collector.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static MonitorServer Node(string slot) =>
        new("server-" + slot, "Node " + slot, "c1/" + slot, "The Cluster") { ClusterId = "c1", AgentId = "agent-" + slot };

    private void Connect(params MonitorServer[] servers)
    {
        foreach (MonitorServer server in servers)
        {
            _servers.Servers.Add(server);
            _store.NoteServer(server);
        }
    }

    private void Add(string server, HistoryCensus? census = null, HistoryGroup[]? grids = null, string[]? players = null)
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks, HasDetail = players != null };

        if (census != null)
            batch.Census.Add(census);

        batch.Groups.AddRange(grids ?? []);

        foreach (string player in players ?? [])
            batch.Players.Add(new HistoryPlayer { IdentityId = long.Parse(player, CultureInfo.InvariantCulture), PingMs = 30U, SentBytesPerSecond = 2048U });

        _store.Add(server, batch, (kind, key) => kind + " " + key.ToString(CultureInfo.InvariantCulture));
    }

    private static HistoryCensus Own(uint grids, uint players, uint partitions = 1U, HistoryOwnership ownership = HistoryOwnership.Known) =>
        new() { Grids = grids, Blocks = grids * 100U, Pcu = grids * 10U, OnlinePlayers = players, Ownership = ownership, Partitions = partitions, CopiedGrids = 5U };

    [Fact]
    public void A_universe_adds_up_what_each_node_runs()
    {
        Connect(Node("1"), Node("2"), new MonitorServer("alone", "Alone", "alone"));
        Add("c1/1", Own(3U, 2U));
        Add("c1/2", Own(4U, 1U));
        Add("alone", new HistoryCensus { Grids = 900U, OnlinePlayers = 90U });

        UniverseView view = _reads.Universe(new UniverseRequest(Universe))!;

        Assert.Equal("The Cluster", view.Name);
        Assert.Equal(["Node 1", "Node 2"], view.Nodes.Select(node => node.Name), StringComparer.Ordinal);
        Assert.Equal((3L, 7L, 700L, 70L), (view.Players, view.Grids, view.Blocks, view.Pcu));
        Assert.Equal([5L, 5L], view.Nodes.Select(node => node.CopiedGrids));
        Assert.Empty(view.Waiting);
    }

    [Theory]
    [InlineData(HistoryOwnership.NotSaid)]
    [InlineData(HistoryOwnership.Unknown)]
    public void A_universe_has_no_totals_while_a_node_cant_tell_its_own_from_copies(HistoryOwnership ownership)
    {
        Connect(Node("1"), Node("2"));
        Add("c1/1", Own(3U, 2U));
        Add("c1/2", Own(4U, 1U, ownership: ownership));

        UniverseView view = _reads.Universe(new UniverseRequest(Universe))!;

        Assert.Equal(["Node 2"], view.Waiting);
        Assert.Null(view.Players);
        Assert.Null(view.Grids);
        Assert.Equal("Not known yet", view.Nodes[1].Part);
    }

    [Fact]
    public void A_node_that_cant_tell_its_players_costs_only_the_total_of_players()
    {
        HistoryCensus unsure = Own(4U, 1U);
        unsure.PlayersElsewhere = null;
        Connect(Node("1"), Node("2"));
        Add("c1/1", Own(3U, 2U));
        Add("c1/2", unsure);

        UniverseView view = _reads.Universe(new UniverseRequest(Universe))!;

        Assert.Empty(view.Waiting);
        Assert.Null(view.Players);
        Assert.Null(view.Nodes[1].Players);
        Assert.Equal((7L, 700L, 70L), (view.Grids, view.Blocks, view.Pcu));
    }

    [Fact]
    public void Players_a_node_cant_tell_apart_are_shown_nowhere_as_a_number()
    {
        HistoryCensus unsure = Own(0U, 9U, partitions: 0U);
        unsure.UnitsSinceStart = TimeSpan.FromMinutes(1).Ticks;
        unsure.PlayersElsewhere = null;
        Connect(Node("1"));
        Add("c1/1", unsure);

        // They may all be elsewhere, so they don't keep a node with nothing to run from being idle either.
        Assert.Equal("Idle", _reads.Universe(new UniverseRequest(Universe))!.Nodes[0].Part);
        Assert.Null(_page.Overview(new OverviewRequest("c1/1", 5))!.Players);

        ChartData online = Assert.Single(new ChartBuilder(_store, _servers).Build("world", "c1/1", 90, HistoryDimension.Grids).Charts, chart => chart.Id == "players");
        Assert.All(online.Lines, line => Assert.All(line.Values, value => Assert.Null(value)));
        Assert.True(MonitorApi.ToWorld(_started, unsure).MayHoldCopies);
        Assert.False(MonitorApi.ToWorld(_started, Own(1U, 1U)).MayHoldCopies);
    }

    [Fact]
    public void A_count_from_before_a_restart_isnt_added_to_the_totals()
    {
        Connect(Node("1"), Node("2"));
        Add("c1/1", Own(3U, 2U));
        Add("c1/2", Own(4U, 1U));
        _store.Restart("c1/2", DateTime.UtcNow.Ticks);

        UniverseView view = _reads.Universe(new UniverseRequest(Universe))!;

        Assert.Equal(["Node 2"], view.Waiting);
        Assert.Null(view.Grids);
        Assert.Null(view.Nodes[1].Grids);
        Assert.Equal(3L, view.Nodes[0].Grids);
    }

    [Fact]
    public void A_node_that_went_away_isnt_counted_until_it_reports_again()
    {
        HistoryGroup[] grid = [new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 7L, MainUnits = 10_000U }];
        Connect(Node("1"), Node("2"));
        Add("c1/1", Own(3U, 2U));
        Add("c1/2", Own(4U, 1U), grid);
        _collector.NoteFigures(Node("1"));
        _collector.NoteFigures(Node("2"));
        Assert.Equal(7L, _reads.Universe(new UniverseRequest(Universe))!.Grids);

        // Its grids are other nodes' by now.
        _collector.NoteGone([Node("1")]);
        UniverseView view = _reads.Universe(new UniverseRequest(Universe))!;

        Assert.Equal(["Node 2"], view.Waiting);
        Assert.Null(view.Grids);
        Assert.Null(view.Nodes[1].Grids);
        Assert.Empty(view.Costliest);

        _collector.NoteFigures(Node("2"));
        Assert.Equal(7L, _reads.Universe(new UniverseRequest(Universe))!.Grids);
    }

    [Fact]
    public void An_idle_nodes_last_costs_arent_listed_beside_the_node_that_has_the_grids_now()
    {
        HistoryGroup[] grid = [new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 7L, MainUnits = 10_000U }];
        Connect(Node("1"), Node("2"));
        Add("c1/1", Own(1U, 0U), grid);
        Add("c1/2", Own(0U, 0U, partitions: 0U), grid);

        Assert.Equal("c1/1", Assert.Single(_reads.Universe(new UniverseRequest(Universe))!.Costliest).NodeId);
    }

    [Fact]
    public void Each_node_says_what_it_is_to_its_cluster()
    {
        Connect(Node("1"), Node("2"), Node("3"), new MonitorServer("alone", "Alone", "alone"));
        Add("c1/1", Own(3U, 2U, partitions: 2U));
        Add("c1/2", Own(0U, 0U, partitions: 0U));
        Add("c1/3", Own(0U, 0U, partitions: 0U, ownership: HistoryOwnership.WorldAuthority));

        Assert.Equal(["Running 2 parts", "Idle", "World Authority"], _reads.Universe(new UniverseRequest(Universe))!.Nodes.Select(node => node.Part), StringComparer.Ordinal);
        Assert.Null(_reads.Fleet().Servers.Single(server => server.Id == "alone").Part);
    }

    [Fact]
    public void An_idle_node_has_no_sim_speed_until_it_runs_something_again()
    {
        void Second(double at)
        {
            var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };
            batch.Rollups.Add(new HistoryRollup { UnitsSinceStart = TimeSpan.FromSeconds(at).Ticks, Frames = 4U, SimulatedFrames = 4U, WindowUnits = 10_000_000U });
            _store.Add("c1/1", batch, (kind, key) => string.Empty);
        }

        FleetServer Read() => _reads.Universe(new UniverseRequest(Universe))!.Nodes[0];

        Connect(Node("1"));
        Second(50d);
        HistoryCensus census = Own(0U, 0U, partitions: 0U);
        census.UnitsSinceStart = TimeSpan.FromSeconds(52).Ticks;
        Add("c1/1", census);

        Assert.True(Read().Idle);
        Assert.Null(Read().SimSpeed);
        Assert.Null(Read().RecentSim);
        OverviewView overview = _page.Overview(new OverviewRequest("c1/1", 5))!;
        Assert.True(overview.Idle);
        Assert.Null(overview.SimSpeed);
        Assert.NotNull(overview.Latest);

        Second(54d);
        Assert.False(Read().Idle);
        Assert.NotNull(Read().SimSpeed);
    }

    [Fact]
    public void A_universe_lists_grids_and_players_with_the_node_they_are_on()
    {
        Connect(Node("1"), Node("2"));
        Add("c1/1", Own(1U, 1U), [new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 7L, MainUnits = 10_000U }], ["11"]);
        Add("c1/2", Own(1U, 1U), [new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 7L, MainUnits = 5_000U }, new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 8L, MainUnits = 40_000U }], ["12"]);

        UniverseView view = _reads.Universe(new UniverseRequest(Universe))!;

        // A grid that has just moved is in both nodes' latest totals, and neither hides the other.
        Assert.Equal([("Grids 8", "c1/2"), ("Grids 7", "c1/1"), ("Grids 7", "c1/2")], view.Costliest.Select(grid => (grid.Name, grid.NodeId)));
        Assert.Equal(3, view.Costliest.Select(grid => grid.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal([("Owners 11", "Node 1"), ("Owners 12", "Node 2")], view.Online.Select(player => (player.Name, player.Node)));
    }

    [Fact]
    public void Players_who_left_arent_shown_when_the_node_says_nobody_is_on()
    {
        Connect(Node("1"));
        Add("c1/1", Own(1U, 1U), players: ["11"]);
        var later = Own(1U, 0U);
        later.UnitsSinceStart = 300_000_000L;
        Add("c1/1", later);

        Assert.Empty(_reads.Universe(new UniverseRequest(Universe))!.Online);
    }

    [Theory]
    [InlineData("")]
    [InlineData("c1")]
    [InlineData("*universe/")]
    [InlineData("*universe/other")]
    [InlineData("c1/1")]
    public void Only_a_connected_cluster_is_a_universe(string asked)
    {
        Connect(Node("1"), new MonitorServer("alone", "Alone", "alone"));

        Assert.Null(_reads.Universe(new UniverseRequest(asked)));
    }

    [Fact]
    public void The_page_offers_each_cluster_once_and_shows_it_when_picked()
    {
        Connect(Node("1"), Node("2"), new MonitorServer("alone", "Alone", "alone"));

        PageView page = _page.Page(new PageRequest(Universe));

        Assert.Equal([(Universe, "The Cluster")], page.Universes.Select(universe => (universe.Id, universe.Name)));
        Assert.Equal((Universe, PageShows.Universe), (page.Server, page.Shows));
        Assert.Equal((PageRequest.All, PageShows.AllServers), (_page.Page(new PageRequest(PageRequest.All)).Server, _page.Page(new PageRequest(PageRequest.All)).Shows));
        Assert.Equal(("c1/2", PageShows.Server), (_page.Page(new PageRequest("c1/2")).Server, _page.Page(new PageRequest("c1/2")).Shows));

        // One that's gone falls back to a server, as any other unknown id does.
        Assert.Equal(PageShows.Server, _page.Page(new PageRequest("*universe/gone")).Shows);
    }

    [Fact]
    public void A_universes_charts_have_a_line_for_each_of_its_nodes_only()
    {
        Connect(Node("1"), Node("2"), new MonitorServer("alone", "Alone", "alone"));
        Add("c1/1", Own(1U, 1U));
        Add("c1/2", Own(1U, 1U));
        Add("alone", Own(1U, 1U));
        var charts = new ChartBuilder(_store, _servers);

        string[] Lines(string server) => charts.Build("all", server, 5, HistoryDimension.Grids).Charts.Single(chart => chart.Id == "allPlayers").Lines.Select(line => line.Name).ToArray();

        Assert.Equal(["Node 1", "Node 2"], Lines(Universe));
        Assert.Equal(["Alone", "Node 1", "Node 2"], Lines(string.Empty));
    }

    [Fact]
    public void Grid_costs_come_by_agent_with_ids_as_text()
    {
        const long Grid = 144115188075855873L;
        Connect(Node("1"));
        Add("c1/1", grids: [new HistoryGroup { Dimension = HistoryDimension.Grids, Key = Grid, MainUnits = 10_000U, WorkerUnits = 5_000U }]);

        GridCost cost = Assert.Single(_reads.GridCosts(new GridCostsRequest("agent-1"))!);

        Assert.Equal("144115188075855873", cost.Grid);
        Assert.Equal(1.5d, cost.Ms, 3);
        Assert.Null(_reads.GridCosts(new GridCostsRequest("someone else")));
        Assert.Null(_reads.GridCosts(new GridCostsRequest(string.Empty)));
    }

    [Fact]
    public async Task A_profile_measures_only_the_grid_asked_for()
    {
        Connect(Node("1"));

        ProfileStarted started = (await _reads.ProfileAsync(new ProfileRequest("agent-1", "42", 10), "Someone", CancellationToken.None))!;

        Assert.Equal("c1/1", started.Server);
        Assert.Equal((42L, 10), (Assert.Single(_servers.Started).GridId, _servers.Started[0].Seconds));

        // Zero would measure everything on the server.
        foreach (string bad in new[] { "0", "", "x", "1.5" })
            Assert.Contains("isn't a grid's id", (await _reads.ProfileAsync(new ProfileRequest("agent-1", bad, 10), "Someone", CancellationToken.None))!.Note, StringComparison.Ordinal);

        Assert.Single(_servers.Started);
        Assert.Null(await _reads.ProfileAsync(new ProfileRequest("nobody", "42", 10), "Someone", CancellationToken.None));
    }

    [Fact]
    public void The_views_survive_the_trip_to_the_browser()
    {
        Connect(Node("1"));
        Add("c1/1", Own(3U, 2U), players: ["11"]);

        UniverseView view = _reads.Universe(new UniverseRequest(Universe))!;
        UniverseView arrived = JsonSerializer.Deserialize<UniverseView>(JsonSerializer.Serialize(view, s_wire), s_wire)!;

        Assert.Equal(view.Nodes, arrived.Nodes);
        Assert.Equal(view.Online, arrived.Online);
        Assert.Equal(view.Grids, arrived.Grids);
    }
}
