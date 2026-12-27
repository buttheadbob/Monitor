using System.Globalization;
using System.Reflection;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>Drives the collector against the real worker packing, so both ends of a pull are real.</summary>
public sealed class MonitorCollectorTests : IDisposable
{
    private const string Server = "server-1";

    private static readonly MonitorServer s_server = new(Server, "One", Server);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeServers _servers = new();
    private readonly HistoryStore _store;
    private readonly MonitorCollector _collector;
    private readonly MonitorSettings _settings;
    private readonly MonitorIncidents _incidents;
    private readonly MonitorRuns _runs;

    public MonitorCollectorTests()
    {
        MonitorCore.Initialize();
        FrameEngine.Start();
        HistoryWriter.StartedUtcTicks = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc).Ticks;

        _store = new HistoryStore(_directory, new MonitorSettings(_directory), NoLog.Instance);
        _settings = new MonitorSettings(_directory);
        _incidents = NewIncidents(_servers);
        _runs = NewRuns(_servers);
        _collector = new MonitorCollector(_servers, _store, _incidents, _runs, _settings, NoLog.Instance);
    }

    // Other tests leave rows in the shared rings, so this brings the store up to date before a test writes its own.
    private async Task<int> CatchUpAsync()
    {
        for (int i = 0; i < 100 && _store.Position(Server).NextRollup < FrameEngine.Rollups.Head; i++)
            await _collector.PullAsync(s_server, CancellationToken.None);

        _servers.GroupsFrom = Sweep.Rows.Head;
        return _servers.Lookups;
    }

    [Fact]
    public async Task A_batch_that_carries_nothing_and_moves_nothing_while_saying_there_is_more_is_not_asked_for_again()
    {
        await CatchUpAsync();

        IMonitorServers proxy = DispatchProxy.Create<IMonitorServers, EmptyServers>();
        var servers = (EmptyServers)proxy;
        servers.Listed = [s_server];
        int pulls = 0;

        servers.Intercept = (method, _) =>
        {
            if (method.Name != nameof(IMonitorServers.PullHistoryAsync))
                return null;

            Interlocked.Increment(ref pulls);

            // A batch with no rows, whose header says the rollups run on for a thousand more.
            var buffer = new byte[HistoryWriter.MaxBytes];
            int length = HistoryWriter.Write(FrameEngine.Rollups.Head, Census.Rows.Head, 0L, buffer, Sweep.Rows.Head, fromBlockTypes: Census.TypeRows.Head);
            byte[] bytes = buffer.Take(length).ToArray();
            BitConverter.GetBytes(FrameEngine.Rollups.Head + 1000L).CopyTo(bytes, 32);

            return Task.FromResult(bytes);
        };

        using var collector = new MonitorCollector(proxy, _store, NewIncidents(proxy), NewRuns(proxy), _settings, NoLog.Instance);

        await collector.PullAsync(s_server, CancellationToken.None);

        Assert.Equal(1, pulls);
    }

    [Fact]
    public async Task A_thread_jump_asks_the_server_for_no_name()
    {
        int lookups = await CatchUpAsync();
        long since = FrameEngine.UnitsSinceStart(Clock.Now());

        Sweep.WriteForTests(new GroupRecord
        {
            UnitsSinceStart = since,
            Dimension = GroupDimension.ThreadJumps,
            Key = 8801L,
            Representative = 8801L,
            WorkerUnits = 500U,
            Blocks = (uint)GroupDimension.Grids,
            Grids = ((uint)ThreadUse.Main << 8) | (uint)ThreadUse.Worker,
        });

        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Equal(lookups, _servers.Lookups);
        StoredMarker jump = Assert.Single(_store.Markers(Server, DateTime.MinValue, DateTime.MaxValue), marker => marker.Kind == StoredMarkerKind.ThreadJump);
        Assert.Equal("Grid #8801 moved from the game thread to worker threads", jump.Text);
    }

    [Fact]
    public async Task A_thread_jump_takes_the_name_its_totals_own_row_brought()
    {
        int lookups = await CatchUpAsync();
        long since = FrameEngine.UnitsSinceStart(Clock.Now());

        Sweep.WriteForTests(
            new GroupRecord { UnitsSinceStart = since, Dimension = GroupDimension.Grids, Key = 8802L, Representative = 8802L, WorkerUnits = 500U },
            new GroupRecord
            {
                UnitsSinceStart = since,
                Dimension = GroupDimension.ThreadJumps,
                Key = 8802L,
                Representative = 8802L,
                WorkerUnits = 500U,
                Blocks = (uint)GroupDimension.Grids,
                Grids = ((uint)ThreadUse.Main << 8) | (uint)ThreadUse.Worker,
            });

        await _collector.PullAsync(s_server, CancellationToken.None);

        // One lookup, for the grid's own row, which a total always asks for.
        Assert.Equal(lookups + 1, _servers.Lookups);
        StoredMarker jump = Assert.Single(_store.Markers(Server, DateTime.MinValue, DateTime.MaxValue), marker => marker.Kind == StoredMarkerKind.ThreadJump);
        Assert.Equal("Grid Name 8802 moved from the game thread to worker threads", jump.Text);
    }

    // One more total, with these grids in it.
    private async Task PullGridsAsync(params long[] keys)
    {
        long since = FrameEngine.UnitsSinceStart(Clock.Now());
        Sweep.WriteForTests([.. keys.Select(key => new GroupRecord { UnitsSinceStart = since, Dimension = GroupDimension.Grids, Key = key, Representative = key, MainUnits = 500U })]);
        await _collector.PullAsync(s_server, CancellationToken.None);
    }

    private string? NameOfGrid(long key) => _collector.NameOf(Server, HistoryDimension.Grids, key);

    [Fact]
    public async Task A_renamed_grid_gets_its_new_name_after_a_while()
    {
        await CatchUpAsync();
        _servers.Naming = _ => "Large Grid 1234";
        await PullGridsAsync(8810L);

        _servers.Naming = _ => "Miner";
        await PullGridsAsync(8810L);
        Assert.Equal("Large Grid 1234", NameOfGrid(8810L));

        _collector.AskNamesAgainAfter = TimeSpan.Zero;
        await PullGridsAsync(8810L);

        Assert.Equal("Miner", NameOfGrid(8810L));
        Assert.Equal("Miner", Assert.Single(_store.LatestGroups(Server, HistoryDimension.Grids)).Name);
    }

    [Fact]
    public async Task A_restarted_server_is_asked_for_names_again()
    {
        await CatchUpAsync();
        _servers.Naming = _ => "Large Grid 1234";
        await PullGridsAsync(8811L);

        _servers.Naming = _ => "Miner";
        HistoryWriter.StartedUtcTicks += TimeSpan.TicksPerDay;
        await PullGridsAsync(8811L);

        Assert.Equal("Miner", NameOfGrid(8811L));
    }

    [Fact]
    public async Task A_grid_that_is_gone_keeps_the_name_it_had()
    {
        await CatchUpAsync();
        _servers.Naming = _ => "Miner";
        await PullGridsAsync(8812L);

        _collector.AskNamesAgainAfter = TimeSpan.Zero;
        _servers.Naming = query => "(removed grid " + query.Key.ToString(CultureInfo.InvariantCulture) + ")";
        await PullGridsAsync(8812L, 8813L);

        Assert.Equal("Miner", NameOfGrid(8812L));
        Assert.Equal("(removed grid 8813)", NameOfGrid(8813L));

        // Back and gone again, before its name was asked for in between.
        await PullGridsAsync(8812L);
        Assert.Equal("Miner", NameOfGrid(8812L));
    }

    [Theory]
    [InlineData(HistoryDimension.Grids, "(removed grid 7)", true)]
    [InlineData(HistoryDimension.Grids, "Old name (removed)", true)]
    [InlineData(HistoryDimension.Owners, "(identity 7)", true)]
    [InlineData(HistoryDimension.Factions, "(faction 7)", true)]
    [InlineData(HistoryDimension.Scripts, "(removed programmable block)", true)]
    [InlineData(HistoryDimension.Owners, "(identity 8)", false)]
    [InlineData(HistoryDimension.Grids, "New name", false)]
    public void Only_the_servers_words_for_something_gone_are_no_name(HistoryDimension kind, string answer, bool expected) =>
        Assert.Equal(expected, MonitorCollector.IsPlaceholder(new IdentityAnswer { Kind = kind, Key = 7L, Name = answer }, "Old name"));

    [Fact]
    public async Task A_grid_removed_during_a_run_keeps_its_plain_name()
    {
        await CatchUpAsync();
        _servers.Naming = _ => "Miner";
        await PullGridsAsync(8821L);

        _collector.AskNamesAgainAfter = TimeSpan.Zero;
        _servers.Naming = _ => "Miner (removed)";
        await PullGridsAsync(8821L);

        Assert.Equal("Miner", NameOfGrid(8821L));
    }

    [Fact]
    public async Task A_very_long_name_is_cut_and_never_through_a_character()
    {
        await CatchUpAsync();
        _servers.Naming = query => new string('x', GameNames.Longest - (query.Key == 8818L ? 0 : 1)) + "\U0001F680" + new string('y', 5000);
        await PullGridsAsync(8818L, 8819L);

        Assert.Equal(new string('x', GameNames.Longest), NameOfGrid(8818L));
        Assert.Equal(new string('x', GameNames.Longest - 1), NameOfGrid(8819L));
    }

    [Fact]
    public async Task A_server_that_gave_no_names_is_left_alone_for_a_while_even_when_watched()
    {
        await CatchUpAsync();
        _collector.Watch(Server);
        Assert.True(_collector.Due(Server, DateTime.UtcNow));

        _servers.FailLookups = true;
        await Assert.ThrowsAsync<TimeoutException>(() => PullGridsAsync(8820L));

        Assert.False(_collector.Due(Server, DateTime.UtcNow));
        Assert.True(_collector.Due(Server, DateTime.UtcNow.AddSeconds(31)));
    }

    [Fact]
    public async Task History_is_stored_when_only_the_check_for_new_names_fails()
    {
        await CatchUpAsync();
        await PullGridsAsync(8814L);
        int lookups = _servers.Lookups;

        _collector.AskNamesAgainAfter = TimeSpan.Zero;
        _servers.FailLookups = true;
        await PullGridsAsync(8814L);

        Assert.True(_servers.Lookups > lookups);
        Assert.Equal(Sweep.Rows.Head, _store.Position(Server).NextGroups);
        Assert.Equal("Name 8814", NameOfGrid(8814L));

        // Not asked again until the usual wait is over.
        lookups = _servers.Lookups;
        _collector.AskNamesAgainAfter = TimeSpan.FromMinutes(5);
        await PullGridsAsync(8814L);
        Assert.Equal(lookups, _servers.Lookups);
    }

    [Fact]
    public async Task A_name_history_stopped_mentioning_is_forgotten()
    {
        await CatchUpAsync();
        await PullGridsAsync(8815L);
        await Task.Delay(20);
        await PullGridsAsync(8816L);

        _collector.ForgetOldNames(TimeSpan.FromDays(1));
        Assert.NotNull(NameOfGrid(8815L));

        _collector.ForgetOldNames(TimeSpan.Zero);
        Assert.Null(NameOfGrid(8815L));
        Assert.NotNull(NameOfGrid(8816L));
    }

    // One grid of 10 blocks, 4 of them one type, so 6 are armor.
    private struct TypedWorld : ICensusSource
    {
        public const long Type = 0x7F00CAFE0000L;

        public readonly int Snapshot() => 1;

        public readonly void Visit(int index)
        {
            Census.AddGrid(Census.NoFaction, 10, 10);
            Census.AddBlockType(Type, 4);
        }

        public readonly void Finish()
        {
            // Nothing to tidy up: the one grid is all there is.
        }
    }

    [Fact]
    public async Task Block_types_come_with_names_and_the_shared_rows_are_never_asked_about()
    {
        await CatchUpAsync();
        _servers.Queries.Clear();

        var world = default(TypedWorld);
        Census.MakeDue();
        Census.Step(ref world, paused: false);

        for (int i = 0; i < 1000 && Census.Walking; i++)
            Census.Step(ref world, paused: false);

        await _collector.PullAsync(s_server, CancellationToken.None);

        List<StoredBlockType> latest = _store.LatestBlockTypes(Server);

        Assert.Contains(latest, row => row.Name == "Name " + TypedWorld.Type.ToString(CultureInfo.InvariantCulture) && row.Blocks == 4U);
        Assert.Contains(latest, row => row.Name == BlockTypeNames.SimpleBlocks && row.Blocks == 6U);
        Assert.Contains(_servers.Queries, query => query.Kind == HistoryDimension.BlockCounts && query.Key == TypedWorld.Type);
        Assert.DoesNotContain(_servers.Queries, query => query.Kind == HistoryDimension.BlockCounts && query.Key is HistoryBlockType.SimpleBlocksKey or HistoryBlockType.OtherTypesKey);
        Assert.Equal(Census.TypeRows.Head, _store.Position(Server).NextBlockTypes);
    }

    [Fact]
    public async Task The_rest_of_a_list_is_never_asked_about_or_listed()
    {
        await CatchUpAsync();
        _servers.Queries.Clear();
        long since = FrameEngine.UnitsSinceStart(Clock.Now());

        Sweep.WriteForTests(
            new GroupRecord { UnitsSinceStart = since, Dimension = GroupDimension.Grids, Key = 8803L, Representative = 8803L, MainUnits = 500U },
            new GroupRecord { UnitsSinceStart = since, Dimension = GroupDimension.Grids, Key = RollupTable.AllOtherKey, MainUnits = 300U });

        await _collector.PullAsync(s_server, CancellationToken.None);

        DateTime time = new DateTime(HistoryWriter.StartedUtcTicks, DateTimeKind.Utc).AddTicks(since);

        Assert.DoesNotContain(_servers.Queries, query => query.Key == HistoryGroup.AllOtherKey);
        Assert.Equal(8803L, Assert.Single(_store.LatestGroups(Server, HistoryDimension.Grids)).Key);
        Assert.Equal(0.03f, Assert.Single(_store.Remainders(Server, HistoryDimension.Grids, time.AddMinutes(-10), time.AddMinutes(10))).MainMs, 4);
    }

    [Fact]
    public async Task A_pull_while_the_world_loads_isnt_a_restart()
    {
        await _collector.PullAsync(s_server, CancellationToken.None);
        long started = _store.Position(Server).StartedUtcTicks;

        HistoryWriter.StartedUtcTicks = 0L;
        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.NotEqual(0L, started);
        Assert.Equal(started, _store.Position(Server).StartedUtcTicks);
    }

    private MonitorRuns NewRuns(IMonitorServers servers) =>
        new(servers, _directory, new MonitorSettings(_directory), new NoLifetime(), NoLog.Instance);

    private sealed class NoLifetime : Microsoft.Extensions.Hosting.IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => CancellationToken.None;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication()
        {
        }
    }

    private MonitorIncidents NewIncidents(IMonitorServers servers) => new(
        servers,
        _directory,
        new MonitorSettings(_directory),
        new MonitorBaselines(_store, new MonitorSettings(_directory), NoLog.Instance),
        NoLog.Instance);

    public void Dispose()
    {
        _collector.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private sealed class FakeServers : IMonitorServers
    {
        private readonly byte[] _buffer = new byte[HistoryWriter.MaxBytes];

        public int Lookups { get; private set; }

        /// <summary>What a thing is called now. Unset, it's "Name" and its key.</summary>
        public Func<IdentityQuery, string>? Naming { get; set; }

        /// <summary>While true, asking for names fails, the way a frozen server does.</summary>
        public bool FailLookups { get; set; }

        public List<IdentityQuery> Queries { get; } = [];

        /// <summary>Where group rows start for a pull. Unset, none are sent, because other tests share the ring.</summary>
        public long? GroupsFrom { get; set; }

        public List<string> Asked { get; } = [];

        public IReadOnlyList<MonitorServer> Connected() => [s_server];

        public Task<DrillRootsResponse> DrillRootsAsync(string serverId, DrillRootsRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DrillStartResponse> StartDrillAsync(string serverId, DrillStartRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DrillResultResponse> DrillResultAsync(string serverId, DrillResultRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PatchListResponse> ListPatchesAsync(string serverId, PatchListRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AuditStartResponse> StartAuditAsync(string serverId, AuditStartRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AuditResultResponse> AuditResultAsync(string serverId, AuditResultRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IncidentResultResponse> IncidentResultAsync(string serverId, IncidentResultRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(Incident);

        public Task<TriggerSetResponse> SetTriggersAsync(string serverId, TriggerSettings settings, CancellationToken cancellationToken)
        {
            TriggersSent++;
            return Task.FromResult(new TriggerSetResponse { Applied = true });
        }

        public IncidentResultResponse Incident { get; set; } = new();

        public Dictionary<long, RunResultResponse> Runs { get; } = [];

        public int TriggersSent { get; private set; }

        public RuntimeInfoResponse Runtime { get; set; } = new() { Plugins = [], Mods = [] };

        public Task<RuntimeInfoResponse> RuntimeInfoAsync(string serverId, CancellationToken cancellationToken) => Task.FromResult(Runtime);

        public Task<byte[]> PullHistoryAsync(string serverId, HistoryPullRequest request, CancellationToken cancellationToken)
        {
            Asked.Add(serverId);

            {
                long groups = GroupsFrom is { } from ? Math.Max(from, request.FromGroups) : Sweep.Rows.Head;
                int length = HistoryWriter.Write(request.FromRollup, request.FromCensus, request.FromDetail, _buffer, groups, request.FromMarkers, request.FromBlockTypes);
                return Task.FromResult(_buffer.AsSpan(0, length).ToArray());
            }
        }

        public Task<IdentityResponse> LookUpAsync(string serverId, IdentityRequest request, CancellationToken cancellationToken)
        {
            Lookups++;

            if (FailLookups)
                return Task.FromException<IdentityResponse>(new TimeoutException("A test said so."));

            var response = new IdentityResponse();

            Queries.AddRange(request.Queries);

            foreach (IdentityQuery query in request.Queries)
                response.Answers.Add(new IdentityAnswer { Kind = query.Kind, Key = query.Key, Name = Naming?.Invoke(query) ?? "Name " + query.Key.ToString(CultureInfo.InvariantCulture) });

            return Task.FromResult(response);
        }

        public Task<RunStartResponse> StartRunAsync(string serverId, RunStartRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<RunResultResponse> RunResultAsync(string serverId, RunResultRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(Runs.TryGetValue(request.RunId, out RunResultResponse? run) ? run : new RunResultResponse());
    }

    private static void Seconds(int count)
    {
        for (int second = 0; second < count; second++)
        {
            TreeCounters.Calls![Scope.Components] = 1L;
            FrameEngine.OnFrameEnd(Clock.Now());
            FrameEngine.CommitSecondNow();
        }
    }

    [Fact]
    public async Task A_pull_collects_everything_new()
    {
        Seconds(5);

        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Equal(FrameEngine.Rollups.Head, _store.Position(Server).NextRollup);
        Assert.NotNull(_store.Latest(Server));
    }

    [Fact]
    public async Task Figures_from_before_a_server_went_away_are_out_of_date_until_it_sends_more()
    {
        Assert.False(_collector.OutOfDate(s_server));
        await _collector.PullAsync(s_server, CancellationToken.None);
        Assert.False(_collector.OutOfDate(s_server));
        Assert.True(_collector.OutOfDate(s_server with { Id = "its replacement" }));

        _collector.NoteGone([]);
        Assert.True(_collector.OutOfDate(s_server));

        await _collector.PullAsync(s_server, CancellationToken.None);
        Assert.False(_collector.OutOfDate(s_server));

        // Back, and still loading its world.
        HistoryWriter.StartedUtcTicks = 0L;
        await _collector.PullAsync(s_server, CancellationToken.None);
        Assert.True(_collector.OutOfDate(s_server));
    }

    [Fact]
    public async Task A_second_pull_carries_on_from_the_first()
    {
        Seconds(3);
        await _collector.PullAsync(s_server, CancellationToken.None);

        long position = _store.Position(Server).NextRollup;
        Seconds(2);
        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Equal(position + 2L, _store.Position(Server).NextRollup);
    }

    [Fact]
    public async Task A_long_backlog_is_collected_in_one_go()
    {
        Seconds(2000);

        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Equal(FrameEngine.Rollups.Head, _store.Position(Server).NextRollup);
    }

    [Fact]
    public async Task A_restarted_server_starts_positions_again()
    {
        Seconds(3);
        await _collector.PullAsync(s_server, CancellationToken.None);

        HistoryWriter.StartedUtcTicks += TimeSpan.TicksPerDay;
        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Equal(HistoryWriter.StartedUtcTicks, _store.Position(Server).StartedUtcTicks);
    }

    [Fact]
    public async Task A_replaced_cluster_node_carries_on_its_slots_history()
    {
        const string Slot = "cluster/slot-1";

        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddMinutes(-10).Ticks;
        Seconds(3);
        await _collector.PullAsync(new MonitorServer("node-1", "Slot 1", Slot), CancellationToken.None);

        int kept = _store.Points(Slot, DateTime.UtcNow.AddMinutes(-20), DateTime.UtcNow, 100000).Count;

        HistoryWriter.StartedUtcTicks += TimeSpan.TicksPerDay;
        await _collector.PullAsync(new MonitorServer("node-2", "Slot 1", Slot), CancellationToken.None);

        Assert.Equal(["node-1", "node-2"], _servers.Asked.Distinct(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(HistoryWriter.StartedUtcTicks, _store.Position(Slot).StartedUtcTicks);
        Assert.True(kept > 0);
        Assert.True(_store.Latest(Slot) != null);
    }

    private List<StoredMarker> MarkersOn(string history) =>
        _store.Markers(history, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(1));

    [Fact]
    public async Task Saves_come_over_with_the_history()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        Seconds(1);
        Markers.NoteSave(succeeded: true);
        Markers.Flush();

        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Equal(Markers.Rows.Head, _store.Position(Server).NextMarkers);
        Assert.Contains(MarkersOn(Server), marker => marker.Kind == StoredMarkerKind.Save);
    }

    [Fact]
    public async Task A_start_is_marked_once_however_many_pulls_follow()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        Seconds(1);

        await _collector.PullAsync(s_server, CancellationToken.None);
        Seconds(1);
        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Single(MarkersOn(Server), marker => marker.Kind == StoredMarkerKind.Restart);
    }

    [Fact]
    public async Task A_server_still_starting_up_gets_asked_again()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        _servers.Runtime = new RuntimeInfoResponse();
        Seconds(1);

        await _collector.PullAsync(s_server, CancellationToken.None);
        Assert.DoesNotContain(MarkersOn(Server), marker => marker.Kind == StoredMarkerKind.Restart);

        _servers.Runtime = new RuntimeInfoResponse { Plugins = [], Mods = [] };
        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Single(MarkersOn(Server), marker => marker.Kind == StoredMarkerKind.Restart);
    }

    [Fact]
    public async Task A_server_that_can_t_count_allocations_shows_who_allocates_as_not_available()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        Seconds(1);
        Assert.False(_collector.AllocationsUnavailable(Server));

        _servers.Runtime = new RuntimeInfoResponse { Plugins = [], Mods = [], AllocationsUnavailable = true };
        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.True(_collector.AllocationsUnavailable(Server));
    }

    [Fact]
    public async Task A_server_that_can_t_read_the_game_thread_s_cpu_time_shows_not_running_as_not_available()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        Seconds(1);
        Assert.False(_collector.NotRunningUnavailable(Server));

        _servers.Runtime = new RuntimeInfoResponse { Plugins = [], Mods = [], NotRunningUnavailable = true };
        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.True(_collector.NotRunningUnavailable(Server));
        Assert.False(_collector.AllocationsUnavailable(Server));
    }

    [Fact]
    public async Task A_restart_is_compared_with_the_start_before_it()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-2).Ticks;
        _servers.Runtime = new RuntimeInfoResponse { Plugins = [], Mods = [new RuntimeItem { Id = "1", Name = "Mod One" }] };
        Seconds(1);
        await _collector.PullAsync(s_server, CancellationToken.None);

        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        _servers.Runtime = new RuntimeInfoResponse { Plugins = [], Mods = [] };
        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Contains(MarkersOn(Server), marker => marker.Text == "Mod removed: Mod One");
    }

    [Fact]
    public async Task Limits_go_to_a_server_once_per_start()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        Seconds(1);

        await _collector.PullAsync(s_server, CancellationToken.None);
        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Equal(1, _servers.TriggersSent);
    }

    [Fact]
    public async Task A_restarted_server_gets_its_limits_again()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-2).Ticks;
        Seconds(1);
        await _collector.PullAsync(s_server, CancellationToken.None);

        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Equal(2, _servers.TriggersSent);
    }

    [Fact]
    public async Task Changed_limits_go_out_on_the_next_pull()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        Seconds(1);
        await _collector.PullAsync(s_server, CancellationToken.None);

        _settings.Triggers = new TriggerSettings { Seconds = 9 };
        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.Equal(2, _servers.TriggersSent);
    }

    [Fact]
    public async Task A_run_started_in_chat_reaches_the_runs_tab()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        _servers.Runs[3L] = new RunResultResponse { State = RunState.Finished, RequestedBy = "Sam" };
        Seconds(1);
        Markers.AddRunFinished(3U);

        await _collector.PullAsync(s_server, CancellationToken.None);

        SavedRunInfo saved = Assert.Single(_runs.List(Server));
        Assert.Equal("Sam", (await _runs.LoadAsync(Server, saved.Id, CancellationToken.None))!.RequestedBy);
    }

    [Fact]
    public async Task A_lag_trip_opens_an_incident_and_marks_the_charts()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        Seconds(1);
        Markers.AddLag(7U);

        await _collector.PullAsync(s_server, CancellationToken.None);

        Assert.NotNull(_incidents.OpenSince(Server));
        Assert.Contains(MarkersOn(Server), marker => marker.Kind == StoredMarkerKind.Lag);
    }

    [Fact]
    public async Task A_restart_closes_an_open_incident()
    {
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-2).Ticks;
        Seconds(1);
        Markers.AddLag(7U);
        await _collector.PullAsync(s_server, CancellationToken.None);

        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddHours(-1).Ticks;
        await _collector.PullAsync(s_server, CancellationToken.None);

        // A real restart empties the rings. These are shared between tests, so the trip is read again as a new one, and only the first matters here.
        Assert.Equal("Server restarted", _incidents.List(Server)[^1].ClosedBy);
    }

    [Fact]
    public async Task Bytes_it_cant_read_are_an_error_and_not_a_silent_gap()
    {
        var broken = new BrokenServers();
        using var collector = new MonitorCollector(broken, _store, NewIncidents(broken), NewRuns(broken), _settings, NoLog.Instance);

        await Assert.ThrowsAsync<InvalidDataException>(() => collector.PullAsync(s_server, CancellationToken.None));
    }

    private sealed class BrokenServers : IMonitorServers
    {
        public IReadOnlyList<MonitorServer> Connected() => [];

        public Task<DrillRootsResponse> DrillRootsAsync(string serverId, DrillRootsRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DrillStartResponse> StartDrillAsync(string serverId, DrillStartRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DrillResultResponse> DrillResultAsync(string serverId, DrillResultRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PatchListResponse> ListPatchesAsync(string serverId, PatchListRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AuditStartResponse> StartAuditAsync(string serverId, AuditStartRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AuditResultResponse> AuditResultAsync(string serverId, AuditResultRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IncidentResultResponse> IncidentResultAsync(string serverId, IncidentResultRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TriggerSetResponse> SetTriggersAsync(string serverId, TriggerSettings settings, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<RuntimeInfoResponse> RuntimeInfoAsync(string serverId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<byte[]> PullHistoryAsync(string serverId, HistoryPullRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new byte[200]);

        public Task<IdentityResponse> LookUpAsync(string serverId, IdentityRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<RunStartResponse> StartRunAsync(string serverId, RunStartRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<RunResultResponse> RunResultAsync(string serverId, RunResultRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
