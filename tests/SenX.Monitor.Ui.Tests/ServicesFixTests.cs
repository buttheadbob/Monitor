using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using Microsoft.Extensions.DependencyInjection;
using Quasar.Plugin.Abstractions.Companion;
using Quasar.Plugin.Abstractions.Operations;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Contracts;
using SenX.Monitor.Quasar;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What the worker side says about now, what it keeps of a replaced or deleted server, and what it does with bad requests.</summary>
public sealed class ServicesFixTests : IDisposable
{
    private const string Universe = "*universe/c1";
    private const string One = "c1/1";
    private const string Two = "c1/2";
    private const string FirstUrl = "https://discord.com/api/webhooks/1/first";
    private const string SecondUrl = "https://discord.com/api/webhooks/2/second";

    private static readonly TimeSpan s_longest = TimeSpan.FromSeconds(60);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime _started = DateTime.UtcNow.AddMinutes(-20);
    private readonly ScriptedServers _servers = new();
    private readonly MonitorSettings _settings;
    private readonly HistoryStore _store;
    private readonly MonitorIncidents _incidents;
    private readonly MonitorCollector _collector;
    private readonly MonitorRunReads _runs;
    private readonly MonitorFleetReads _reads;
    private readonly MonitorPageReads _page;

    public ServicesFixTests()
    {
        _settings = new MonitorSettings(_directory);
        _store = new HistoryStore(_directory, _settings, NoLog.Instance);
        var baselines = new MonitorBaselines(_store, _settings, NoLog.Instance);
        var runs = new MonitorRuns(_servers, _directory, _settings, new NoLifetime(), NoLog.Instance);
        _incidents = new MonitorIncidents(_servers, _directory, _settings, baselines, NoLog.Instance);
        _collector = new MonitorCollector(_servers, _store, _incidents, runs, _settings, NoLog.Instance);
        _runs = new MonitorRunReads(_servers, _store, runs);
        _reads = new MonitorFleetReads(_servers, _store, _incidents, _collector, _runs);
        _page = new MonitorPageReads(_servers, _store, _collector, _incidents, _settings, baselines);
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

    private static string Name(HistoryDimension kind, long key) => kind + " " + key.ToString(CultureInfo.InvariantCulture);

    private static long Units(double seconds) => TimeSpan.FromSeconds(seconds).Ticks;

    private static HistoryCensus Count(double at, uint grids, uint players = 1U, uint partitions = 1U) =>
        new() { UnitsSinceStart = Units(at), Grids = grids, OnlinePlayers = players, Ownership = HistoryOwnership.Known, Partitions = partitions };

    private static HistoryRollup Second(double at, double frameMs = 5d)
    {
        var scopes = new uint[43];
        scopes[HistoryScopes.Frame] = (uint)(frameMs * 10_000d * 60d);
        return new HistoryRollup { UnitsSinceStart = Units(at), Frames = 60U, SimulatedFrames = 60U, WindowUnits = 10_000_000U, ScopeUnits = scopes };
    }

    private static HistoryGroup Grid(double at) => new() { UnitsSinceStart = Units(at), Dimension = HistoryDimension.Grids, Key = 7L, MainUnits = 10_000U };

    private void Add(string server, Action<HistoryBatch> fill, DateTime? started = null)
    {
        var batch = new HistoryBatch { StartedUtcTicks = (started ?? _started).Ticks };
        fill(batch);
        _store.Add(server, batch, Name);
    }

    private UniverseView Together() => _reads.Universe(new UniverseRequest(Universe))!;

    private static async Task UntilAsync(Func<bool> done)
    {
        DateTime end = DateTime.UtcNow + s_longest;

        while (!done())
        {
            Assert.True(DateTime.UtcNow < end, "It never happened.");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task A_node_whose_reads_keep_failing_isnt_counted_and_says_why()
    {
        Connect(Node("1"), Node("2"));

        foreach (string node in new[] { One, Two })
        {
            Add(node, batch =>
            {
                batch.Rollups.Add(Second(1d));
                batch.Census.Add(Count(1d, 5U));
                batch.Groups.Add(Grid(1d));
            });
        }

        _collector.NoteFigures(Node("1"));
        _collector.NoteFigures(Node("2"), DateTime.UtcNow.AddMinutes(-19));
        Assert.Equal(10L, Together().Grids);

        // Every pull of these servers fails.
        await _collector.StartAsync(CancellationToken.None);
        await UntilAsync(() => _collector.Problem(One) != null && _collector.Problem(Two) != null);
        await _collector.StopAsync(CancellationToken.None);

        UniverseView view = Together();

        // The first one's figures came a moment ago, so one failed read doesn't take them away.
        Assert.Equal(["Node 2"], view.Waiting);
        Assert.Null(view.Grids);
        Assert.Equal((5L, null), (view.Nodes[0].Grids, view.Nodes[1].Grids));
        Assert.NotNull(view.Nodes[0].SimSpeed);
        Assert.Null(view.Nodes[1].SimSpeed);
        Assert.NotNull(view.Nodes[1].Problem);
        Assert.Equal(One, Assert.Single(view.Costliest).NodeId);
        Assert.Empty(_reads.GridCosts(new GridCostsRequest("agent-2"))!);
        Assert.Null(_page.Overview(new OverviewRequest(Two, 5))!.Grids);
    }

    [Fact]
    public async Task A_node_never_read_since_the_host_started_isnt_counted_when_its_reads_fail()
    {
        Connect(Node("1"));
        Add(One, batch => batch.Census.Add(Count(1d, 5U)));

        await _collector.StartAsync(CancellationToken.None);
        await UntilAsync(() => _collector.Problem(One) != null);
        await _collector.StopAsync(CancellationToken.None);

        UniverseView view = Together();
        Assert.Equal(["Node 1"], view.Waiting);
        Assert.Null(view.Grids);
        Assert.NotNull(view.Nodes[0].Problem);
    }

    [Fact]
    public void A_node_that_stopped_counting_isnt_in_the_totals_and_says_so()
    {
        Connect(Node("1"), Node("2"));
        Add(One, batch => batch.Census.Add(Count(1d, 5U)));
        Add(Two, batch => batch.Census.Add(Count(1d, 4U)));
        Assert.Equal(9L, Together().Grids);

        Add(Two, batch =>
        {
            for (int second = 2; second < 200; second++)
                batch.Rollups.Add(Second(second));
        });

        UniverseView view = Together();

        Assert.Equal(["Node 2"], view.Waiting);
        Assert.Null(view.Grids);
        Assert.Null(view.Nodes[1].Grids);
        Assert.NotNull(view.Nodes[1].SimSpeed);
        Assert.Equal("Count stopped", view.Nodes[1].Part);
        Assert.Contains("has stopped", view.Nodes[1].Problem, StringComparison.Ordinal);

        Add(Two, batch => batch.Census.Add(Count(201d, 4U)));
        Assert.Equal(9L, Together().Grids);
        Assert.Null(Together().Nodes[1].Problem);
    }

    [Fact]
    public void A_paused_server_keeps_its_last_count()
    {
        Connect(Node("1"));
        Add(One, batch =>
        {
            batch.Rollups.Add(Second(1d));
            batch.Census.Add(Count(2d, 5U));
        });

        // Ten minutes of pause, then the first seconds after it, before the count that follows them.
        Add(One, batch =>
        {
            batch.Rollups.Add(Second(602d));
            batch.Rollups.Add(Second(603d));
        });

        Assert.Equal(5L, Together().Grids);
        Assert.Null(Together().Nodes[0].Problem);
    }

    private CapacityReport Capacity(string server) => new HistoryWindows(_store).Capacity(server, _started.AddDays(-1), DateTime.UtcNow);

    // Half a minute between moments, as a server counts.
    private static void Moments(HistoryBatch batch, Func<uint, double> frameMs)
    {
        for (int moment = 0; moment < 400; moment++)
        {
            uint online = (uint)(moment % 40);
            batch.Rollups.Add(Second(moment * 30, frameMs(online)));
            batch.Census.Add(Count(moment * 30, 1U, online));
        }
    }

    [Fact]
    public void Idle_hours_dont_count_as_moments_with_nobody_on()
    {
        DateTime started = DateTime.UtcNow.AddHours(-20);

        Add(One, batch => Moments(batch, online => 2d + (online * 0.25d)), started);
        CapacityReport busy = Capacity(One);

        // Ten hours of counts without a second.
        Add(One, batch =>
        {
            for (int count = 400; count < 1600; count++)
                batch.Census.Add(Count(count * 30, 0U, 0U, partitions: 0U));
        }, started);

        CapacityReport after = Capacity(One);

        Assert.NotNull(busy.PlayersAtBudget);
        Assert.InRange(after.PlayersAtBudget ?? -1, busy.PlayersAtBudget.Value - 2, busy.PlayersAtBudget.Value + 2);
        Assert.InRange(after.Rows[0].Moments - busy.Rows[0].Moments, 0, 5);
    }

    [Fact]
    public void Counts_with_no_second_near_them_give_no_rows()
    {
        Add(One, batch =>
        {
            // A minute is kept once the next one begins.
            batch.Rollups.Add(Second(1d));
            batch.Rollups.Add(Second(121d));
            batch.Census.Add(Count(600d, 0U, 0U, partitions: 0U));
        });

        Assert.Empty(Capacity(One).Rows);
    }

    [Fact]
    public void A_server_over_budget_with_nobody_on_has_room_for_no_players()
    {
        Add(One, batch => Moments(batch, online => 20d + (online * 0.25d)), DateTime.UtcNow.AddHours(-20));

        Assert.Equal(0, Capacity(One).PlayersAtBudget);
    }

    [Fact]
    public void The_first_player_to_join_shows_by_name_at_once()
    {
        Connect(Node("1"));
        double now = (DateTime.UtcNow - _started).TotalSeconds;

        Add(One, batch =>
        {
            batch.Census.Add(Count(now - 40d, 1U, 0U));
            batch.HasDetail = true;
        });

        Assert.Empty(Together().Online);

        Add(One, batch =>
        {
            batch.Census.Add(Count(now - 10d, 1U));
            batch.HasDetail = true;
            batch.Players.Add(new HistoryPlayer { IdentityId = 11L, PingMs = 30U });
        });

        Assert.Equal("Owners 11", Assert.Single(Together().Online).Name);
    }

    [Fact]
    public void Lag_never_ends_before_it_began()
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };
        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = Units(100d), Kind = HistoryMarkerKind.LagTripped, Value = 1U });
        _incidents.Apply(One, batch);

        // The node that replaces it was up already when the lag came.
        _incidents.ServerRestarted(One, _started.AddSeconds(50d).Ticks);

        IncidentInfo incident = Assert.Single(_incidents.List(One));
        Assert.Equal(MonitorIncidents.EndedByRestart, incident.ClosedBy);
        Assert.Equal(TimeSpan.Zero, incident.Length);
    }

    private static void Fill(HistoryBatch batch)
    {
        for (int second = 0; second < 600; second += 10)
        {
            batch.Rollups.Add(Second(second));
            batch.Census.Add(Count(second, 1U));
            batch.Groups.Add(Grid(second));
        }
    }

    private static void InOrder(IEnumerable<DateTime> times)
    {
        List<DateTime> read = times.ToList();
        Assert.NotEmpty(read);
        Assert.Equal(read.Order(), read);
    }

    [Fact]
    public void A_replacement_that_started_earlier_leaves_history_in_time_order()
    {
        DateTime replaced = _started.AddSeconds(300d);
        Add(One, Fill);
        _store.Restart(One, replaced.Ticks);

        // The old process's rows from after the new one's start say nothing about the new one.
        Assert.Null(_store.CurrentCensus(One));
        Assert.Null(_store.CurrentPoint(One));
        Assert.Empty(_store.CurrentGroups(One, HistoryDimension.Grids));

        Add(One, Fill, replaced);
        DateTime now = DateTime.UtcNow;

        // From memory, then from files.
        foreach (DateTime from in new[] { _started, _started.AddDays(-2) })
        {
            InOrder(_store.Points(One, from, now, int.MaxValue).Select(point => point.Time));
            InOrder(_store.Census(One, from, now).Select(row => row.Time));
            InOrder(_store.Groups(One, HistoryDimension.Grids, from, now).Select(row => row.Time));
        }

        // Kept as a sample, though the old process had one from later.
        Assert.Contains(_store.AllGroups(One, _started, now), row => row.Time == replaced);
    }

    [Fact]
    public void Figures_from_before_a_restart_arent_shown_as_now()
    {
        MonitorServer node = Node("1");
        Connect(node, Node("2"));
        double now = (DateTime.UtcNow - _started).TotalSeconds;

        Add(One, batch =>
        {
            batch.Rollups.Add(Second(now - 5d));
            batch.Census.Add(Count(now - 5d, 5U));
            batch.Groups.Add(Grid(now - 5d));
        });

        var boards = new BoardBuilder(_store, _servers, _settings, _collector);

        void Shown(bool shown)
        {
            OverviewView overview = _page.Overview(new OverviewRequest(One, 5))!;
            Assert.Equal(shown, overview.Grids != null);
            Assert.Equal(shown, overview.FrameP99Ms != null);
            Assert.Equal(shown, overview.SimSpeed != null);
            Assert.NotNull(overview.Latest);
            Assert.Equal(shown, _reads.GridCosts(new GridCostsRequest("agent-1"))!.Count == 1);

            IReadOnlyList<BoardCell> row = boards.Build(string.Empty, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow).Sections
                .SelectMany(section => section.Panels).Single(panel => panel.Id == "allTable").Table!.Rows.Single(cells => cells[0].Text == "Node 1");
            Assert.Equal(shown ? "5" : "-", row[5].Text);
            Assert.Equal(shown, row[1].Text != "-");
        }

        Shown(true);

        // Replaced, and the new one hasn't sent anything yet.
        _collector.NoteFigures(node with { Id = "the one before" });
        Shown(false);

        _collector.NoteFigures(node);
        Shown(true);

        _store.Restart(One, DateTime.UtcNow.Ticks);
        Shown(false);
    }

    [Fact]
    public void An_idle_nodes_last_costs_arent_shown_as_now()
    {
        Connect(Node("1"));
        Add(One, batch =>
        {
            batch.Groups.Add(Grid(1d));
            batch.Census.Add(Count(30d, 0U, 0U, partitions: 0U));
        });

        Assert.Empty(_reads.GridCosts(new GridCostsRequest("agent-1"))!);
    }

    [Fact]
    public async Task Stopping_writes_nothing_back_for_a_server_whose_history_was_deleted()
    {
        const string Gone = "gone";
        string folder = Path.Combine(_directory, StateFiles.FolderFor(Gone));
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "server.json"), StateJson.Serialize(new KnownServer(Gone, "Gone", string.Empty, DateTime.UtcNow.AddYears(-1))));

        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };
        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = Units(100d), Kind = HistoryMarkerKind.LagTripped, Value = 1U });
        _incidents.Apply(Gone, batch);
        Assert.NotNull(_incidents.OpenSince(Gone));

        await _collector.StartAsync(CancellationToken.None);
        await UntilAsync(() => !Directory.Exists(folder));
        await _collector.StopAsync(CancellationToken.None);

        Assert.False(Directory.Exists(folder));
        Assert.Null(_incidents.OpenSince(Gone));
    }

    [Fact]
    public async Task A_dropped_connection_gives_the_plain_message_for_an_audit()
    {
        Connect(Node("1"));
        var live = new MonitorLiveReads(_servers, _store, NoLog.Instance);
        _servers.AuditResult = _ => throw new WebSocketException("It dropped.");

        AuditView audit = (await live.AuditAsync(new ServerRequest(One), CancellationToken.None))!;

        Assert.StartsWith("The server didn't answer.", audit.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_dropped_connection_gives_the_plain_message_for_a_run()
    {
        Connect(Node("1"));
        _servers.HoldStart = new TaskCompletionSource();
        _servers.HoldStart.SetException(new WebSocketException("It dropped."));

        RunStarted started = (await _runs.StartAsync(new RunStart(One, 10, false), "Someone", CancellationToken.None))!;

        // It can have begun and only the answer been lost, so the page mustn't say it didn't.
        Assert.Equal("The server didn't answer, so the run may or may not have started. (It dropped.)", started.Note);
    }

    [Fact]
    public async Task A_start_without_an_answer_doesnt_say_it_never_began()
    {
        const string Unsure = "The server didn't answer, so it may or may not have started. (Timed out.)";
        Connect(Node("1"));
        var live = new MonitorLiveReads(_servers, _store, NoLog.Instance);
        _servers.StartFails = new TimeoutException("Timed out.");

        LiveStarted audit = (await live.StartAuditAsync(new AuditRequest(One, ["A.B()"], 10), "Someone", CancellationToken.None))!;
        LiveStarted inside = (await live.StartInsideAsync(new InsideRequest(One, "1", "A.B()", 10), "Someone", CancellationToken.None))!;

        Assert.Equal(new LiveStarted(false, 0, Unsure), audit);
        Assert.Equal(new LiveStarted(false, 0, Unsure), inside);
    }

    [Fact]
    public async Task A_start_the_server_refuses_isnt_called_unsure()
    {
        // How Quasar says that the companion isn't there, or that no agent is connected.
        const string Refused = "The server couldn't do that. (It isn't loaded.)";
        Connect(Node("1"));
        var live = new MonitorLiveReads(_servers, _store, NoLog.Instance);
        _servers.StartFails = new InvalidOperationException("It isn't loaded.");
        _servers.HoldStart = new TaskCompletionSource();
        _servers.HoldStart.SetException(new InvalidOperationException("It isn't loaded."));

        LiveStarted audit = (await live.StartAuditAsync(new AuditRequest(One, ["A.B()"], 10), "Someone", CancellationToken.None))!;
        RunStarted run = (await _runs.StartAsync(new RunStart(One, 10, false), "Someone", CancellationToken.None))!;

        Assert.Equal(Refused, audit.Problem);
        Assert.Equal(Refused, run.Note);
    }

    [Fact]
    public async Task A_start_on_a_server_that_is_away_says_so_to_the_page()
    {
        Connect(Node("1"));
        _servers.Servers.Clear();
        var live = new MonitorLiveReads(_servers, _store, NoLog.Instance);

        LiveStarted inside = (await live.StartInsideAsync(new InsideRequest(One, "1", "A.B()", 10), "Someone", CancellationToken.None))!;

        Assert.False(inside.Started);
        Assert.True(inside.Offline);
    }

    [Fact]
    public void Players_a_node_couldnt_tell_apart_read_the_same_from_disk()
    {
        Add(One, batch =>
        {
            HistoryCensus unsure = Count(30d, 0U, 0U);
            unsure.OnlinePlayers = 9U;
            unsure.PlayersElsewhere = null;
            batch.Census.Add(unsure);
        });

        foreach (HistoryStore store in new[] { _store, new HistoryStore(_directory, new MonitorSettings(_directory), NoLog.Instance) })
        {
            HistoryCensus row = Assert.Single(store.Census(One, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(1))).Row;
            Assert.Null(row.KnownPlayers);
            Assert.Equal(9L, MonitorApi.ToWorld(DateTime.UtcNow, row).Players);
            Assert.True(MonitorApi.ToWorld(DateTime.UtcNow, row).MayHoldCopies);
        }
    }

    [Fact]
    public async Task A_name_no_one_could_have_starts_no_run()
    {
        Connect(Node("1"));
        string tooLong = new('x', 513);

        foreach (RunStart start in new[]
        {
            new RunStart(One, 10, false) { Player = tooLong },
            new RunStart(One, 10, false) { Faction = tooLong },
            new RunStart(One, 10, false) { BlockType = tooLong },
        })
        {
            Assert.Contains("too long", (await _runs.StartAsync(start, "Someone", CancellationToken.None))!.Note, StringComparison.Ordinal);
        }

        Assert.Empty(_servers.Started);

        await _runs.StartAsync(new RunStart(One, 10, false) { Player = tooLong[1..] }, "Someone", CancellationToken.None);
        Assert.Single(_servers.Started);
    }

    [Theory]
    [InlineData(MonitorOperations.AuditRead)]
    [InlineData(MonitorOperations.InsideRead)]
    public void A_read_that_asks_the_server_waits_longer_than_the_channel_does(string id)
    {
        var services = new ServiceCollection();
        MonitorQuasarPlugin.AddPageReads(services, MonitorOperations.PluginId);
        QuasarOperation operation = services.Select(service => service.ImplementationInstance).OfType<QuasarOperation>().Single(row => row.OperationId == id);

        Assert.Equal(TimeSpan.FromMinutes(1), operation.Metadata.Deadline);
    }

    private sealed class TimedChannel : IQuasarCompanionChannel
    {
        public TimeSpan? Timeout { get; private set; }

        public Task<TResponse> SendAsync<TRequest, TResponse>(string serverId, string companionPluginId, string operation, TRequest request, CancellationToken cancellationToken) =>
            Task.FromException<TResponse>(new TimeoutException());

        public Task<TResponse> SendAsync<TRequest, TResponse>(string serverId, string companionPluginId, string operation, TRequest request, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Timeout = timeout;
            return Task.FromException<TResponse>(new TimeoutException());
        }
    }

    [Fact]
    public async Task A_history_pull_doesnt_wait_as_long_as_the_channel_would()
    {
        var channel = new TimedChannel();

        await Assert.ThrowsAsync<TimeoutException>(() => new QuasarMonitorServers(channel).PullHistoryAsync(One, new HistoryPullRequest(), CancellationToken.None));

        Assert.Equal(TimeSpan.FromSeconds(10), channel.Timeout);
    }

    [Fact]
    public void A_name_with_half_a_character_doesnt_cost_the_server_its_rows()
    {
        const char HalfACharacter = (char)0xD83D;
        const char StandIn = (char)0xFFFD;

        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };
        batch.Groups.Add(Grid(1d));
        batch.Census.Add(Count(1d, 5U));

        Assert.True(_store.Add(One, batch, (_, _) => "Ship " + HalfACharacter));

        Assert.Equal("Ship " + StandIn, Assert.Single(_store.AllGroups(One, _started, DateTime.UtcNow)).Name);
    }

    private static readonly RefusingDiscord s_refusing = new();
    private static readonly HttpClient s_refused = new(s_refusing);

    private sealed class RefusingDiscord : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task A_replaced_or_removed_webhooks_address_isnt_kept_for_its_failure()
    {
        using var webhooks = new MonitorWebhooks(_incidents, _settings, _store, s_refused, NoLog.Instance);

        _settings.SetWebhook(One, FirstUrl);
        await webhooks.SendTestAsync(One, forAll: false, CancellationToken.None);
        Assert.Equal(1, webhooks.FailuresKept);

        _settings.SetWebhook(One, SecondUrl);
        Assert.Equal(0, webhooks.FailuresKept);

        // One that another server still uses keeps its failure.
        _settings.SetWebhook(Two, SecondUrl);
        await webhooks.SendTestAsync(One, forAll: false, CancellationToken.None);
        _settings.SetWebhook(One, null);
        Assert.NotNull(webhooks.LastFailure(Two));

        _settings.SetWebhook(Two, null);
        Assert.Equal(0, webhooks.FailuresKept);
    }
}
