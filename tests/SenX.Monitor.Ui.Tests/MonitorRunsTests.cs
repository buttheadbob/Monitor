using System.Globalization;
using Microsoft.Extensions.Hosting;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

public sealed class MonitorRunsTests : IDisposable
{
    private const string Server = "server-1";

    private static readonly MonitorServer s_server = new(Server, "One", Server);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeServers _servers = new();
    private readonly MonitorSettings _settings;
    private readonly MonitorRuns _runs;

    public MonitorRunsTests()
    {
        _settings = new MonitorSettings(_directory);
        _runs = new MonitorRuns(_servers, _directory, _settings, new FakeLifetime(), NoLog.Instance)
        {
            PollEvery = TimeSpan.FromMilliseconds(1),
        };
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private sealed class FakeLifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => CancellationToken.None;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication()
        {
        }
    }

    private sealed class FakeServers : IMonitorServers
    {
        public bool Refuse { get; set; }

        /// <summary>When set, starting a run waits for this, as a slow server would.</summary>
        public TaskCompletionSource? HoldStart { get; set; }

        public RunResultResponse Result { get; set; } = new() { State = RunState.Finished, Seconds = 10d, SimSpeed = 0.9d, AverageFrameMs = 15d };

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
            throw new NotSupportedException();

        public Task<IdentityResponse> LookUpAsync(string serverId, IdentityRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public async Task<RunStartResponse> StartRunAsync(string serverId, RunStartRequest request, CancellationToken cancellationToken)
        {
            if (HoldStart is { } hold)
                await hold.Task.WaitAsync(cancellationToken);

            return new RunStartResponse { Started = !Refuse, RunId = 1L, Message = Refuse ? "Busy." : null };
        }

        public Task<RunResultResponse> RunResultAsync(string serverId, RunResultRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(Result);
    }

    private async Task RunAndWaitAsync()
    {
        await _runs.StartAsync(s_server, new RunStartRequest(), CancellationToken.None);

        for (int i = 0; i < 2000 && _runs.Running(Server); i++)
            await Task.Delay(5);

        Assert.False(_runs.Running(Server));
    }

    private static async Task WaitUntilAsync(Func<bool> done)
    {
        for (int i = 0; i < 2000 && !done(); i++)
            await Task.Delay(5);

        Assert.True(done());
    }

    private static RunResultResponse Finished() => new() { State = RunState.Finished, Seconds = 10d, SimSpeed = 0.9d, AverageFrameMs = 15d };

    [Fact]
    public async Task A_plugin_that_stops_waiting_leaves_the_run_going_for_everyone_else()
    {
        _servers.Result = new RunResultResponse { State = RunState.Running };
        Task<RunOutcome> first = _runs.RunAsync(s_server, new RunStartRequest(), "PluginA", CancellationToken.None);
        await WaitUntilAsync(() => _runs.Running(Server));

        using var giveUp = new CancellationTokenSource();
        Task<RunOutcome> second = _runs.RunAsync(s_server, new RunStartRequest(), "PluginB", giveUp.Token);
        Task<RunOutcome> third = _runs.RunAsync(s_server, new RunStartRequest(), "PluginC", CancellationToken.None);
        await giveUp.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None));
        Assert.True(_runs.Running(Server));
        Assert.False(first.IsCompleted);

        _servers.Result = Finished();
        RunOutcome outcome = await first.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None);

        Assert.NotNull(outcome.Result);
        Assert.Equal(Assert.Single(_runs.List(Server)).Id, outcome.RunId);
        Assert.Same(outcome, await third.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None));
    }

    [Fact]
    public async Task Every_plugin_waiting_on_a_run_hears_how_it_went()
    {
        _servers.Result = new RunResultResponse { State = RunState.Running };
        Task<RunOutcome> first = _runs.RunAsync(s_server, new RunStartRequest(), "PluginA", CancellationToken.None);
        await WaitUntilAsync(() => _runs.Running(Server));

        var waiting = new List<Task<RunOutcome>> { first };

        for (int plugin = 0; plugin < 50; plugin++)
            waiting.Add(_runs.RunAsync(s_server, new RunStartRequest(), "Plugin" + plugin.ToString(CultureInfo.InvariantCulture), CancellationToken.None));

        _servers.Result = Finished();
        RunOutcome[] outcomes = await Task.WhenAll(waiting).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.NotNull(outcomes[0].Result);
        Assert.All(outcomes, outcome => Assert.Same(outcomes[0], outcome));
        Assert.Single(_runs.List(Server));
    }

    [Fact]
    public async Task A_run_over_before_its_plugin_starts_waiting_still_gives_its_outcome()
    {
        // A refused start is over before the plugin's wait begins, so the wait is told straight away.
        _servers.Refuse = true;

        RunOutcome outcome = await _runs.RunAsync(s_server, new RunStartRequest(), "PluginA", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("Busy.", outcome.Refused);
        Assert.False(_runs.Running(Server));
    }

    [Fact]
    public async Task Giving_up_on_a_start_still_follows_and_saves_the_run()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _servers.HoldStart = hold;

        using var giveUp = new CancellationTokenSource();
        Task<string?> start = _runs.StartAsync(s_server, new RunStartRequest(), giveUp.Token);
        await giveUp.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None));
        Assert.True(_runs.Running(Server));

        hold.SetResult();
        await WaitUntilAsync(() => !_runs.Running(Server));

        Assert.Single(_runs.List(Server));
    }

    private string RunFile(string id) => Path.Combine(_directory, StateFiles.FolderFor(Server), "runs", id + ".json");

    [Fact]
    public async Task A_finished_run_is_saved()
    {
        await RunAndWaitAsync();

        SavedRunInfo run = Assert.Single(_runs.List(Server));

        Assert.Equal(0.9d, run.SimSpeed, 6);
        Assert.Equal(15d, (await _runs.LoadAsync(Server, run.Id, CancellationToken.None))!.AverageFrameMs, 6);
    }

    [Fact]
    public async Task A_refused_run_says_why_and_isnt_left_running()
    {
        _servers.Refuse = true;

        string? note = await _runs.StartAsync(s_server, new RunStartRequest(), CancellationToken.None);

        Assert.Equal("Busy.", note);
        Assert.False(_runs.Running(Server));
    }

    [Fact]
    public async Task A_failed_run_says_so_and_saves_nothing()
    {
        _servers.Result = new RunResultResponse { State = RunState.Failed };

        await RunAndWaitAsync();

        Assert.NotNull(_runs.Problem(Server));
        Assert.Empty(_runs.List(Server));
    }

    [Fact]
    public async Task A_new_run_clears_the_last_runs_problem()
    {
        _servers.Result = new RunResultResponse { State = RunState.Failed };
        await RunAndWaitAsync();

        _servers.Result = new RunResultResponse { State = RunState.Finished };
        await RunAndWaitAsync();

        Assert.Null(_runs.Problem(Server));
    }

    [Fact]
    public async Task A_saved_run_can_be_deleted()
    {
        await RunAndWaitAsync();

        _runs.Delete(Server, _runs.List(Server)[0].Id);

        Assert.Empty(_runs.List(Server));
    }

    [Fact]
    public async Task Runs_past_retention_are_left_out_and_pruning_deletes_them()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(RunFile("x"))!);

        string old = DateTime.UtcNow.AddDays(-4).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string recent = DateTime.UtcNow.AddDays(-1).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        StateFiles.Write(RunFile(old), "{}");
        StateFiles.Write(RunFile(recent), "{}");
        MonitorRuns runs = await IndexedAsync();

        Assert.Equal(recent, Assert.Single(runs.List(Server)).Id);

        runs.Prune(Server);

        Assert.False(File.Exists(RunFile(old)));
        Assert.Equal(recent, Assert.Single(runs.List(Server)).Id);
    }

    // A fresh MonitorRuns over what's on disk now, once it has read the saved runs in.
    private async Task<MonitorRuns> IndexedAsync()
    {
        var runs = new MonitorRuns(_servers, _directory, _settings, new FakeLifetime(), NoLog.Instance);
        runs.StartIndexing();

        for (int i = 0; i < 2000 && !runs.Indexed; i++)
            await Task.Delay(5);

        Assert.True(runs.Indexed);
        return runs;
    }

    [Fact]
    public async Task Runs_saved_before_a_restart_are_listed_from_memory_after_it()
    {
        await RunAndWaitAsync();
        string id = Assert.Single(_runs.List(Server)).Id;

        MonitorRuns restarted = await IndexedAsync();

        SavedRunInfo listed = Assert.Single(restarted.List(Server));
        Assert.Equal(id, listed.Id);
        Assert.Equal(0.9d, listed.SimSpeed, 6);

        // The list is kept in memory: a file changed behind its back isn't read again to list it.
        File.Delete(RunFile(id));
        Assert.Single(restarted.List(Server));
    }

    [Fact]
    public async Task Saving_and_deleting_keep_the_list_up_to_date_without_reading_files()
    {
        MonitorRuns runs = await IndexedAsync();
        Assert.Empty(runs.List(Server));

        await RunAndWaitAsync();
        string id = Assert.Single(_runs.List(Server)).Id;
        _runs.Delete(Server, id);

        Assert.Empty(_runs.List(Server));
        Assert.False(File.Exists(RunFile(id)));
    }

    [Fact]
    public async Task A_run_file_that_cant_be_read_is_left_out_of_the_list()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(RunFile("x"))!);
        string id = DateTime.UtcNow.AddHours(-1).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        StateFiles.Write(RunFile(id), "{ not json");

        MonitorRuns runs = await IndexedAsync();

        Assert.Empty(runs.List(Server));
    }

    [Theory]
    [InlineData("../../settings")]
    [InlineData("..")]
    [InlineData("")]
    [InlineData("20260301")]
    public async Task Anything_but_a_run_id_never_reaches_a_path(string id)
    {
        // What the first of those would reach if it were ever put in a path. Nothing here would notice otherwise.
        string target = Path.Combine(_directory, "settings.json");
        Directory.CreateDirectory(_directory);
        StateFiles.Write(target, "{}");

        Assert.Null(await _runs.LoadAsync(Server, id, CancellationToken.None));

        _runs.Delete(Server, id);

        Assert.True(File.Exists(target));
    }

    [Fact]
    public void A_comparison_puts_the_biggest_change_first()
    {
        RunResultResponse before = Run(("Small", 1d), ("Big", 5d));
        RunResultResponse after = Run(("Small", 1.5d), ("Big", 9d));

        List<ComparedRow> rows = RunComparison.Compare(before, after, RunLists.Grids);

        Assert.Equal("Big", rows[0].Name);
        Assert.Equal(4d, rows[0].Change!.Value, 6);
    }

    [Fact]
    public void A_row_in_only_one_run_has_no_change_rather_than_a_wrong_one()
    {
        // Lists hold the top rows only, so a missing row isn't zero.
        List<ComparedRow> rows = RunComparison.Compare(Run(("Gone", 8d)), Run(("New", 3d), ("Both", 1d)), RunLists.Grids);

        ComparedRow gone = rows.Single(row => row.Name == "Gone");

        Assert.Null(gone.After);
        Assert.Null(gone.Change);
    }

    [Fact]
    public void Rows_with_a_change_come_before_rows_without_one()
    {
        RunResultResponse before = Run(("Both", 1d), ("Gone", 50d));
        RunResultResponse after = Run(("Both", 1.1d));

        Assert.Equal("Both", RunComparison.Compare(before, after, RunLists.Grids)[0].Name);
    }

    [Fact]
    public void A_comparison_only_looks_at_one_list()
    {
        RunResultResponse run = Run(("Ship", 1d));
        run.Rows.Add(new RunRow { List = RunLists.Players, Name = "Sam", MainMsPerFrame = 2d });

        Assert.Single(RunComparison.Compare(run, run, RunLists.Grids));
    }

    private static RunResultResponse Run(params (string Name, double Ms)[] rows)
    {
        var run = new RunResultResponse { State = RunState.Finished };

        foreach ((string name, double ms) in rows)
            run.Rows.Add(new RunRow { List = RunLists.Grids, Name = name, MainMsPerFrame = ms });

        return run;
    }
}
