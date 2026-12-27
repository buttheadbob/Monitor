using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>A run whose server can't be reached for a moment is still saved, and only once.</summary>
public sealed class RunFollowTests : IDisposable
{
    private const string Server = "server-1";

    private static readonly MonitorServer s_server = new(Server, "One", Server);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly ScriptedServers _servers = new();
    private readonly MonitorRuns _runs;

    public RunFollowTests() => _runs = NewRuns();

    private MonitorRuns NewRuns(TimeSpan tryAgainAfter = default) =>
        new(_servers, _directory, new MonitorSettings(_directory), new NoLifetime(), NoLog.Instance) { PollEvery = TimeSpan.FromMilliseconds(1), TryAgainAfter = tryAgainAfter };

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private Task CollectAsync() => _runs.CollectFinishedRunsAsync(s_server, CancellationToken.None);

    private async Task StartAsync() => await _runs.StartAsync(s_server, new RunStartRequest(), CancellationToken.None);

    private Task OverAsync() => TimedTabs.UntilAsync(() => !_runs.Running(Server));

    [Fact]
    public async Task A_run_whose_follower_lost_the_server_is_collected_when_it_finishes()
    {
        _servers.FailResults = true;
        await StartAsync();
        await OverAsync();
        Assert.NotNull(_runs.Problem(Server));
        Assert.Empty(_runs.List(Server));

        _servers.FailResults = false;
        _runs.NoteRunFinished(Server, 1L);
        await CollectAsync();

        Assert.Single(_runs.List(Server));
        Assert.Null(_runs.Problem(Server));
    }

    [Fact]
    public async Task A_refused_start_doesnt_hide_what_became_of_a_lost_run()
    {
        _servers.FailResults = true;
        await StartAsync();
        await OverAsync();

        _servers.Refuse = "Another run is going.";
        await StartAsync();
        Assert.NotNull(_runs.Problem(Server));

        _servers.FailResults = false;
        _servers.Result = new RunResultResponse { State = RunState.Failed, Problem = "why" };
        _runs.NoteRunFinished(Server, 1L);
        await CollectAsync();

        Assert.Equal("why", _runs.Problem(Server));
    }

    [Fact]
    public async Task A_run_the_server_no_longer_has_isnt_said_to_have_failed()
    {
        _servers.Result = new RunResultResponse { State = RunState.Unknown };
        await StartAsync();
        await OverAsync();

        Assert.Equal("The server no longer has that run's result.", _runs.Problem(Server));
    }

    [Fact]
    public async Task A_very_long_requester_is_cut_in_a_saved_run()
    {
        _servers.Result.RequestedBy = new string('x', 5000);
        _runs.NoteRunFinished(Server, 1L);
        await CollectAsync();

        RunResultResponse? saved = await _runs.LoadAsync(Server, Assert.Single(_runs.List(Server)).Id, CancellationToken.None);
        Assert.Equal(GameNames.Longest, saved!.RequestedBy!.Length);
    }

    [Fact]
    public async Task A_run_heard_to_be_finished_before_its_follower_gave_up_is_still_collected()
    {
        _servers.Hold = new TaskCompletionSource();
        await StartAsync();

        _runs.NoteRunFinished(Server, 1L);
        await CollectAsync();
        Assert.True(_runs.Running(Server));

        _servers.FailResults = true;
        await OverAsync();
        _servers.FailResults = false;
        _servers.Hold.SetResult();
        await CollectAsync();

        Assert.Single(_runs.List(Server));
    }

    [Fact]
    public async Task A_run_heard_to_be_finished_before_its_follower_got_it_is_saved_once()
    {
        _servers.Hold = new TaskCompletionSource();
        await StartAsync();
        _runs.NoteRunFinished(Server, 1L);
        await CollectAsync();

        _servers.Hold.SetResult();
        await OverAsync();
        await CollectAsync();

        Assert.Single(_runs.List(Server));
    }

    [Fact]
    public async Task A_restarted_server_isnt_asked_for_the_run_its_old_process_had()
    {
        _servers.Hold = new TaskCompletionSource();
        await StartAsync();
        _runs.NoteRunFinished(Server, 1L);
        await CollectAsync();

        _runs.ForgetRuns(Server);
        _servers.FailResults = true;
        await OverAsync();
        _servers.FailResults = false;
        _servers.Hold.SetResult();
        await CollectAsync();

        Assert.Empty(_runs.List(Server));
        Assert.Equal("The server restarted, so the run may have no result.", _runs.Problem(Server));
    }

    [Fact]
    public async Task A_run_started_before_a_restart_is_noticed_is_saved_once()
    {
        _servers.Result = new RunResultResponse { State = RunState.Finished, EndedUtcTicks = DateTime.UtcNow.Ticks };
        _servers.Hold = new TaskCompletionSource();
        await StartAsync();
        _runs.ForgetRuns(Server);
        _servers.Hold.SetResult();
        await OverAsync();

        _runs.NoteRunFinished(Server, 1L);
        await CollectAsync();

        Assert.Single(_runs.List(Server));
    }

    [Fact]
    public async Task Two_runs_that_ended_at_different_times_are_both_saved()
    {
        _servers.Result = new RunResultResponse { State = RunState.Finished, EndedUtcTicks = DateTime.UtcNow.Ticks };
        await StartAsync();
        await OverAsync();
        _runs.ForgetRuns(Server);

        _servers.Result = new RunResultResponse { State = RunState.Finished, EndedUtcTicks = DateTime.UtcNow.Ticks + 1L };
        _runs.NoteRunFinished(Server, 1L);
        await CollectAsync();

        Assert.Equal(2, _runs.List(Server).Count);
    }

    [Fact]
    public async Task A_lost_run_that_turns_out_to_have_failed_says_why()
    {
        _servers.FailResults = true;
        await StartAsync();
        await OverAsync();

        _servers.FailResults = false;
        _servers.Result = new RunResultResponse { State = RunState.Failed, Problem = "A test said so." };
        _runs.NoteRunFinished(Server, 1L);
        await CollectAsync();

        Assert.Equal("A test said so.", _runs.Problem(Server));
        Assert.Empty(_runs.List(Server));
    }

    [Fact]
    public async Task A_lost_run_isnt_promised_any_more_once_the_server_restarted()
    {
        _servers.FailResults = true;
        await StartAsync();
        await OverAsync();
        _runs.ForgetRuns(Server);

        Assert.Equal("The server restarted, so the run may have no result.", _runs.Problem(Server));
    }

    [Fact]
    public async Task A_restarted_servers_message_goes_once_its_new_run_is_collected()
    {
        _servers.Hold = new TaskCompletionSource();
        await StartAsync();
        _runs.ForgetRuns(Server);
        _servers.FailResults = true;
        await OverAsync();
        Assert.NotNull(_runs.Problem(Server));

        _servers.FailResults = false;
        _servers.Hold.SetResult();
        _runs.NoteRunFinished(Server, 1L);
        await CollectAsync();

        Assert.Single(_runs.List(Server));
        Assert.Null(_runs.Problem(Server));
    }

    [Fact]
    public async Task A_run_saved_before_quasar_restarted_isnt_saved_again()
    {
        _servers.Result = new RunResultResponse { State = RunState.Finished, EndedUtcTicks = DateTime.UtcNow.Ticks };
        await StartAsync();
        await OverAsync();

        MonitorRuns after = NewRuns();
        after.NoteRunFinished(Server, 1L);
        await after.CollectFinishedRunsAsync(s_server, CancellationToken.None);

        Assert.Single(Directory.GetFiles(_directory, "*.json", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_connection_that_breaks_any_way_says_so()
    {
        foreach (Exception exception in new Exception[] { new IOException("broken"), new OperationCanceledException("aborted") })
        {
            _servers.FailResults = true;
            _servers.FailWith = exception;
            await StartAsync();
            await OverAsync();

            Assert.Contains(exception.Message, _runs.Problem(Server), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_result_that_can_never_be_read_is_given_up_on_and_never_fails_the_pull()
    {
        _servers.FailResults = true;
        _servers.FailWith = new InvalidOperationException("too large");
        await StartAsync();
        await OverAsync();
        _runs.NoteRunFinished(Server, 1L);
        int before = _servers.ResultsAsked;

        for (int pull = 0; pull < 20; pull++)
            await CollectAsync();

        Assert.Equal(10, _servers.ResultsAsked - before);
        Assert.Contains("couldn't be read", _runs.Problem(Server), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chat_commands_run_that_can_never_be_read_is_told_too()
    {
        _servers.FailResults = true;
        _runs.NoteRunFinished(Server, 1L);

        for (int pull = 0; pull < 9; pull++)
            await CollectAsync();

        Assert.Null(_runs.Problem(Server));
        await CollectAsync();
        Assert.Contains("couldn't be read", _runs.Problem(Server), StringComparison.Ordinal);

        // The next one that's kept takes that back.
        _servers.FailResults = false;
        _runs.NoteRunFinished(Server, 2L);
        await CollectAsync();
        Assert.Single(_runs.List(Server));
        Assert.Null(_runs.Problem(Server));
    }

    [Fact]
    public async Task A_chat_commands_run_doesnt_hide_why_a_run_started_here_failed()
    {
        _servers.Result = new RunResultResponse { State = RunState.Failed, Problem = "why" };
        await StartAsync();
        await OverAsync();

        _servers.Result = new RunResultResponse { State = RunState.Finished };
        _runs.NoteRunFinished(Server, 2L);
        await CollectAsync();

        Assert.Single(_runs.List(Server));
        Assert.Equal("why", _runs.Problem(Server));
    }

    [Theory]
    [InlineData(RunLists.Players, GameNames.Longest)]
    [InlineData(RunLists.Factions, GameNames.Longest)]
    [InlineData(RunLists.Grids, GameNames.LongestText)]
    public void A_row_that_is_one_name_is_cut_as_one(string list, int longest)
    {
        var run = new RunResultResponse { Rows = [new RunRow { List = list, Name = new string('x', 5000) }] };
        GameNames.Shorten(run);
        Assert.Equal(longest, run.Rows[0].Name.Length);
    }

    [Fact]
    public async Task A_result_that_couldnt_be_read_isnt_asked_for_again_at_once()
    {
        MonitorRuns runs = NewRuns(TimeSpan.FromMinutes(1));
        _servers.FailResults = true;
        runs.NoteRunFinished(Server, 1L);

        for (int pull = 0; pull < 3; pull++)
            await runs.CollectFinishedRunsAsync(s_server, CancellationToken.None);

        Assert.Equal(1, _servers.ResultsAsked);
    }

    [Fact]
    public async Task Very_long_names_in_a_run_are_cut_before_its_saved()
    {
        _servers.Result = new RunResultResponse
        {
            State = RunState.Finished,
            Rows = [new RunRow { List = RunLists.Grids, Name = new string('x', 100_000), PlainName = new string('x', 100_000), Gps = new string('x', 100_000) }],
            SlowCalls = [new SlowCallRow { Name = new string('x', 100_000) }],
        };
        await StartAsync();
        await OverAsync();

        string file = Assert.Single(Directory.GetFiles(_directory, "*.json", SearchOption.AllDirectories));
        Assert.True(new FileInfo(file).Length < 10_000L);
    }
}
