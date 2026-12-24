using SenX.Monitor.Browser.Data;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What the worker side does for the Runs, Compare, Patches and Inside tabs.</summary>
public sealed class BrowserActionTests : IDisposable
{
    private const string Server = "server-1";
    private const string Reader = "Someone";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly ScriptedServers _servers = new();
    private readonly HistoryStore _store;
    private readonly MonitorRunReads _runs;
    private readonly MonitorCompareReads _compare;
    private readonly MonitorLiveReads _live;

    public BrowserActionTests()
    {
        var settings = new MonitorSettings(_directory);
        _store = new HistoryStore(_directory, settings, NoLog.Instance);
        _runs = new MonitorRunReads(_servers, _store, new MonitorRuns(_servers, _directory, settings, new NoLifetime(), NoLog.Instance));
        _compare = new MonitorCompareReads(_servers, _store, new HistoryWindows(_store));
        _live = new MonitorLiveReads(_servers, _store, NoLog.Instance);

        var server = new MonitorServer("node-1", "One", Server);
        _servers.Servers.Add(server);
        _store.NoteServer(server);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task Nothing_is_read_or_started_for_a_server_monitor_does_not_know()
    {
        Assert.Null(_runs.List(new ServerRequest("made up"), Reader));
        Assert.Null(await _runs.StartAsync(new RunStart("made up", 5, true), Reader, CancellationToken.None));
        Assert.Null(_runs.Delete(new RunRequest("made up", "x"), Reader));
        Assert.Null(_compare.Events(new ServerRequest("made up")));
        Assert.Null(_compare.Compare(new CompareRequest("made up", default, default, default, default)));
        Assert.Null(await _live.PatchesAsync(new ServerRequest("made up"), CancellationToken.None));
        Assert.Null(await _live.StartInsideAsync(new InsideRequest("made up", "id", "name", 5), Reader, CancellationToken.None));
        Assert.Equal(0, _servers.Starts);
    }

    [Theory]
    [InlineData(int.MinValue, 1)]
    [InlineData(int.MaxValue, MonitorRunReads.MostSeconds)]
    public async Task A_run_is_never_shorter_or_longer_than_allowed(int asked, int seconds)
    {
        Assert.Null((await _runs.StartAsync(new RunStart(Server, asked, true), Reader, CancellationToken.None))!.Note);
        Assert.Equal(seconds, Assert.Single(_servers.Started).Seconds);
    }

    [Fact]
    public async Task A_run_doesnt_start_with_a_grid_that_isnt_an_id()
    {
        RunStarted answer = (await _runs.StartAsync(new RunStart(Server, 5, true) { Grid = "12; drop" }, Reader, CancellationToken.None))!;

        Assert.Contains("isn't a grid's id", answer.Note, StringComparison.Ordinal);
        Assert.Equal(0, _servers.Starts);
    }

    [Fact]
    public async Task An_offline_server_says_so_and_starts_nothing()
    {
        _servers.Servers.Clear();

        Assert.False(_runs.List(new ServerRequest(Server), Reader)!.Online);
        Assert.Contains("offline", (await _runs.StartAsync(new RunStart(Server, 5, true), Reader, CancellationToken.None))!.Note, StringComparison.Ordinal);
        Assert.Contains("offline", (await _live.AuditAsync(new ServerRequest(Server), CancellationToken.None))!.Problem, StringComparison.Ordinal);
        Assert.Equal(0, _servers.Starts);
    }

    [Fact]
    public async Task Only_the_one_who_started_a_run_sees_it_as_theirs()
    {
        _servers.Hold = new TaskCompletionSource();
        await _runs.StartAsync(new RunStart(Server, 5, true), Reader, CancellationToken.None);

        RunsView mine = _runs.List(new ServerRequest(Server), Reader)!;
        RunsView theirs = _runs.List(new ServerRequest(Server), "Someone else")!;

        Assert.True(mine is { Running: true, RunningMine: true });
        Assert.True(theirs is { Running: true, RunningMine: false, RunningBy: Reader });
        _servers.Hold.SetResult();
    }

    [Fact]
    public async Task A_run_that_isnt_there_reads_as_nothing()
    {
        Assert.Null(await _runs.ReadAsync(new RunRequest(Server, "gone"), CancellationToken.None));
        Assert.Null(await _runs.CompareAsync(new RunCompareRequest(Server, "gone", "gone too"), CancellationToken.None));

        // An id is a file's name on Quasar's disk, so one that leaves the folder finds nothing.
        Assert.Null(await _runs.ReadAsync(new RunRequest(Server, "../../settings"), CancellationToken.None));
    }

    [Fact]
    public void Compare_says_why_there_is_nothing_to_compare()
    {
        DateTime now = DateTime.UtcNow;

        Assert.Contains("end after it starts", _compare.Compare(new CompareRequest(Server, now, now.AddHours(-1), now, now.AddHours(1)))!.Problem, StringComparison.Ordinal);
        Assert.Contains("the first", _compare.Compare(new CompareRequest(Server, now.AddHours(-2), now.AddHours(-1), now.AddHours(-1), now))!.Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1d, 1.06d, true, "+0.06 (+6%), better")]
    [InlineData(10d, 12d, false, "+2.00 (+20%), worse")]
    [InlineData(1d, 1.001d, true, "No change")]
    [InlineData(0d, 2d, false, "+2.00, worse")]
    [InlineData(double.NaN, 2d, false, "No change")]
    public void A_change_says_how_much_and_which_way(double before, double after, bool higherIsBetter, string change) =>
        Assert.Equal(change, MonitorCompareReads.Change(before, after, higherIsBetter, "0.00"));

    [Fact]
    public async Task An_audit_needs_a_method()
    {
        LiveStarted answer = (await _live.StartAuditAsync(new AuditRequest(Server, [], 10), Reader, CancellationToken.None))!;

        Assert.False(answer.Started);
        Assert.Contains("Pick a method", answer.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_audit_leaves_out_what_no_method_can_be_called()
    {
        await _live.StartAuditAsync(new AuditRequest(Server, ["A.B()", "", new string('x', 4_001), "A.B()"], 10), Reader, CancellationToken.None);

        Assert.Equal(["A.B()"], Assert.Single(_servers.Audits).Methods);
    }

    [Fact]
    public async Task What_a_server_found_inside_a_method_comes_with_what_to_know_about_it()
    {
        _servers.DrillResult = _ => new DrillResultResponse
        {
            State = RunState.Finished,
            MainMs = double.NaN,
            EndedEarly = true,
            Inflated = true,
            Rows = [new DrillRow { Id = "a", Name = "A.B", Owner = "Game", CallsPerFrame = 2d, MainMs = 1d }],
        };

        InsideView view = (await _live.InsideAsync(new ServerRequest(Server), CancellationToken.None))!;

        Assert.True(view.Finished);
        Assert.Equal(0d, view.MainMs);
        Assert.Contains(view.Notices, notice => notice.StartsWith("It never ran", StringComparison.Ordinal));
        Assert.Contains(view.Notices, notice => notice.StartsWith("It stopped early", StringComparison.Ordinal));
        Assert.Equal("A.B", Assert.Single(view.Calls).Name);
    }
}
