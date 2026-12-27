using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using SenX.Monitor.Browser.Components;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;
using CostsTab = SenX.Monitor.Browser.Components.CostsTab;
using ModsTab = SenX.Monitor.Browser.Components.ModsTab;
using NetworkTab = SenX.Monitor.Browser.Components.NetworkTab;
using TreeTab = SenX.Monitor.Browser.Components.TreeTab;
using WorldTab = SenX.Monitor.Browser.Components.WorldTab;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What the worker side reads for the Tree, Costs, Mods, Network and World tabs, and how those tabs take it.</summary>
public sealed class BrowserHistoryTests : IDisposable
{
    private const string Server = "server-1";

    private static readonly JsonSerializerOptions s_wire = new(JsonSerializerDefaults.Web);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime _started = DateTime.UtcNow.AddMinutes(-2);
    private readonly HistoryStore _store;
    private readonly MonitorCollector _collector;
    private readonly MonitorHistoryReads _reads;

    public BrowserHistoryTests()
    {
        var servers = new ScriptedServers();
        var settings = new MonitorSettings(_directory);
        _store = new HistoryStore(_directory, settings, NoLog.Instance);
        var runs = new MonitorRuns(servers, _directory, settings, new NoLifetime(), NoLog.Instance);
        var incidents = new MonitorIncidents(servers, _directory, settings, new MonitorBaselines(_store, settings, NoLog.Instance), NoLog.Instance);
        _collector = new MonitorCollector(servers, _store, incidents, runs, settings, NoLog.Instance);
        _reads = new MonitorHistoryReads(servers, _store, new HistoryWindows(_store), _collector, settings);
        _store.NoteServer(new MonitorServer("node-1", "One", Server));
    }

    public void Dispose()
    {
        _collector.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static string Name(HistoryDimension kind, long key) => kind switch
    {
        HistoryDimension.Mods => "Mod " + key.ToString(CultureInfo.InvariantCulture),
        HistoryDimension.ModParts => ModNames.Part("Mod " + (key / 10L).ToString(CultureInfo.InvariantCulture), "Part " + key.ToString(CultureInfo.InvariantCulture)),
        _ => kind + " " + key.ToString(CultureInfo.InvariantCulture),
    };

    private void Total(params HistoryGroup[] rows)
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };
        batch.Groups.AddRange(rows);

        _store.Add(Server, batch, Name);
    }

    // A second of 60 frames, each 10 ms, with these parts' ms in each.
    private void Second(params (int Part, uint Ms)[] parts)
    {
        var scopes = new uint[HistoryScopes.WaitingForCore + 1];
        scopes[TreeShape.Frame] = 10U * 10_000U * 60U;

        foreach ((int part, uint ms) in parts)
            scopes[part] = ms * 10_000U * 60U;

        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks, RollupHead = 1 };
        batch.Rollups.Add(new HistoryRollup { Frames = 60U, SimulatedFrames = 60U, WindowUnits = 10_000_000U, ScopeUnits = scopes });
        _store.Add(Server, batch, Name);
    }

    [Fact]
    public void Nothing_is_read_for_a_server_monitor_does_not_know()
    {
        Assert.Null(_reads.Tree(new RangeRequest("made up", 5)));
        Assert.Null(_reads.Costs(new CostsRequest("made up", "Grids")));
        Assert.Null(_reads.Mods(new ModsRequest("made up", null)));
        Assert.Null(_reads.Network(new ServerRequest("made up")));
        Assert.Null(_reads.World(new RangeRequest("made up", 5)));
        Assert.Null(_reads.BlockTypes(new RangeRequest("made up", 5)));
        Assert.Null(_reads.Capacity(new ServerRequest("made up")));
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void Any_range_the_browser_sends_is_taken(int minutes)
    {
        Assert.NotNull(_reads.Tree(new RangeRequest(Server, minutes)));
        Assert.NotNull(_reads.World(new RangeRequest(Server, minutes)));
        Assert.NotNull(_reads.BlockTypes(new RangeRequest(Server, minutes)));
    }

    [Fact]
    public void The_tree_lists_each_part_with_what_is_inside_it_costliest_first()
    {
        Second((2, 8U), (4, 2U), (11, 5U));

        IReadOnlyList<TreePart> parts = _reads.Tree(new RangeRequest(Server, 5))!.Parts;

        Assert.Equal([("Frame", 0), ("Update", 1), ("Session", 2), ("Network", 2)], parts.Take(4).Select(part => (part.Name, part.Depth)));

        TreePart update = parts[1];
        Assert.Equal(8d, update.TotalMs!.Value, 3);
        Assert.Equal(1d, update.SelfMs!.Value, 3);
        Assert.Equal(80d, update.SharePercent!.Value, 1);
        Assert.True(update.HasParts);

        // Nothing under it was big enough to show, so there's nothing to open.
        Assert.False(parts[2].HasParts);
    }

    [Fact]
    public void The_tree_is_empty_with_no_history() => Assert.Empty(_reads.Tree(new RangeRequest(Server, 5))!.Parts);

    [Fact]
    public void Costs_are_the_latest_total_of_the_list_asked_for()
    {
        Total(
            new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 1L, MainUnits = 10_000U, WorkerUnits = 5_000U, CallsPerFrame = 2f, AllocBytesPerFrame = 2048U },
            new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 2L, MainUnits = 40_000U },
            new HistoryGroup { Dimension = HistoryDimension.Owners, Key = 3L, MainUnits = 90_000U });

        CostsView view = _reads.Costs(new CostsRequest(Server, "Grids"))!;

        Assert.Equal(["Grids 2", "Grids 1"], view.Rows.Select(row => row.Name), StringComparer.Ordinal);
        Assert.Equal(DateTimeKind.Utc, view.Time!.Value.Kind);
        Assert.True(view.Allocations);
        Assert.Equal(2d, view.Rows[1].AllocKb!.Value, 3);
        Assert.Null(view.Rows[0].AllocKb);
        Assert.Equal(2d, view.Rows[1].CallsPerFrame, 3);
    }

    [Theory]
    [InlineData("ThreadJumps")]
    [InlineData("ModParts")]
    [InlineData("1")]
    [InlineData("grids")]
    [InlineData("")]
    public void Only_the_lists_the_tab_offers_can_be_asked_for(string list) => Assert.Null(_reads.Costs(new CostsRequest(Server, list)));

    [Fact]
    public void Every_list_the_tab_offers_is_one_the_worker_has()
    {
        foreach ((string id, _) in CostLists.All)
            Assert.NotNull(_reads.Costs(new CostsRequest(Server, id)));
    }

    [Fact]
    public void A_mods_parts_are_its_own_and_go_by_their_own_names()
    {
        Total(
            new HistoryGroup { Dimension = HistoryDimension.Mods, Key = 1L, MainUnits = 40_000U },
            new HistoryGroup { Dimension = HistoryDimension.Mods, Key = 2L, MainUnits = 10_000U },
            new HistoryGroup { Dimension = HistoryDimension.ModParts, Key = 11L, MainUnits = 30_000U },
            new HistoryGroup { Dimension = HistoryDimension.ModParts, Key = 21L, MainUnits = 9_000U });

        Assert.Empty(_reads.Mods(new ModsRequest(Server, null))!.Parts);

        ModsView view = _reads.Mods(new ModsRequest(Server, "Mod 1"))!;

        Assert.Equal(["Mod 1", "Mod 2"], view.Mods.Select(row => row.Name), StringComparer.Ordinal);
        Assert.Equal("Part 11", Assert.Single(view.Parts).Name);
        Assert.Equal("Mod 1", view.Mod);
    }

    [Fact]
    public void Someone_online_does_not_hide_an_offline_player_of_the_same_name()
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks, HasDetail = true };
        batch.Players.Add(new HistoryPlayer { IdentityId = 1L, FactionId = 5L });
        batch.Groups.Add(new HistoryGroup { Dimension = HistoryDimension.Owners, Key = 1L, MainUnits = 10_000U });
        batch.Groups.Add(new HistoryGroup { Dimension = HistoryDimension.Owners, Key = 2L, MainUnits = 20_000U });
        _store.Add(Server, batch, (_, _) => "Same");

        Assert.Single(_reads.World(new RangeRequest(Server, 5))!.Offline);
    }

    [Fact]
    public void The_network_and_world_tabs_get_players_and_factions()
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks, HasDetail = true };
        batch.Players.Add(new HistoryPlayer { IdentityId = 1L, FactionId = 5L, PingMs = 20U, SentBytesPerSecond = 1024U });
        batch.Players.Add(new HistoryPlayer { IdentityId = 2L, FactionId = 5L, PingMs = 90U, SentBytesPerSecond = 4096U, QueuedBytes = 512U });
        batch.Factions.Add(new HistoryFaction { FactionId = 5L, Blocks = 10U, OnlineMembers = 2U });
        batch.Factions.Add(new HistoryFaction { FactionId = 6L, Blocks = 90U });
        _store.Add(Server, batch, Name);

        NetworkView network = _reads.Network(new ServerRequest(Server))!;
        WorldView world = _reads.World(new RangeRequest(Server, 5))!;

        // Most sent first on one, and the worst ping first on the other.
        Assert.Equal([4d, 1d], network.Players.Select(player => player.DownKb));
        Assert.Equal(0.5d, network.Players[0].QueuedKb);
        Assert.Null(network.SentKb);
        Assert.Equal([90d, 20d], world.Players.Select(player => player.PingMs));
        Assert.Equal([90d, 10d], world.Factions.Select(faction => faction.Blocks));
    }

    [Fact]
    public void Every_view_survives_the_trip_to_the_browser()
    {
        Second((2, 8U));
        Total(new HistoryGroup { Dimension = HistoryDimension.Mods, Key = 1L, MainUnits = 40_000U });

        Assert.Equal(_reads.Tree(new RangeRequest(Server, 5))!.Parts, Arrived(_reads.Tree(new RangeRequest(Server, 5))!).Parts);
        Assert.Equal("Mod 1", Arrived(_reads.Mods(new ModsRequest(Server, null))!).Mods[0].Name);
        Assert.NotNull(Arrived(_reads.Network(new ServerRequest(Server))!).SentKb);
        Assert.False(Arrived(_reads.Capacity(new ServerRequest(Server))!).Busy);
    }

    [Theory]
    [InlineData(typeof(TreeTab))]
    [InlineData(typeof(CostsTab))]
    [InlineData(typeof(ModsTab))]
    [InlineData(typeof(NetworkTab))]
    [InlineData(typeof(WorldTab))]
    public async Task A_tab_asks_for_its_server_and_says_so_when_nothing_answers(Type tab)
    {
        var js = new FailingJs();

        Assert.Contains("Monitor couldn&#x27;t read this", await DrawAsync(tab, js), StringComparison.Ordinal);
        Assert.Equal(Server, Assert.Single(js.Asked));
    }

    private static T Arrived<T>(T view) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(view, s_wire), s_wire)!;

    private static async Task<string> DrawAsync(Type tab, IJSRuntime js)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(js);
        services.AddSingleton<NavigationManager, FixedNavigation>();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent root = await renderer.RenderComponentAsync(tab, ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [nameof(TreeTab.ServerId)] = Server,
                [nameof(TreeTab.RangeMinutes)] = 5,
                [nameof(TreeTab.Zone)] = new ReaderClock(),
            }));

            return root.ToHtmlString();
        });
    }

    /// <summary>Fails each request as Quasar's SDK does, and keeps the server it was for.</summary>
    private sealed class FailingJs : IJSRuntime
    {
        public List<string> Asked { get; } = [];

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            object request = args![2]!;
            Asked.Add((string)request.GetType().GetProperty("Server")!.GetValue(request)!);
            return ValueTask.FromException<TValue>(new JSException("503"));
        }
    }

    private sealed class FixedNavigation : NavigationManager
    {
        public FixedNavigation() => Initialize("http://localhost/", "http://localhost/monitor");
    }
}
