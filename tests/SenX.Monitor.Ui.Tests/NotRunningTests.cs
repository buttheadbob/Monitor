using System.Globalization;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Components;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>The Advanced "Not running" measurement in Quasar: history, charts, the Tree tab, runs and the setting.</summary>
public sealed class NotRunningTests : IDisposable
{
    private const string Server = "server-1";
    private const int Scopes = HistoryScopes.WaitingForCore + 1;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime _started = DateTime.UtcNow.AddMinutes(-2);
    private readonly MonitorSettings _settings;
    private readonly HistoryStore _store;

    public NotRunningTests()
    {
        _settings = new MonitorSettings(_directory);
        _store = new HistoryStore(_directory, _settings, NoLog.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static string Name(HistoryDimension kind, long key) => "Grid " + key.ToString(CultureInfo.InvariantCulture);

    // Seconds of history. Each second has 1 ms/f of frame, and 0.5 ms/f not running and 0.2 ms/f waiting for a core where measured.
    private HistoryBatch Seconds(int first, int count, bool notRunning, bool queueWait, DateTime? started = null)
    {
        var batch = new HistoryBatch { StartedUtcTicks = (started ?? _started).Ticks, RollupFirst = first, RollupHead = first + count };

        for (int second = first; second < first + count; second++)
        {
            var scopes = new uint[Scopes];
            scopes[HistoryScopes.Frame] = 10000U * 60U;
            scopes[HistoryScopes.NotRunning] = notRunning ? 5000U * 60U : 0U;
            scopes[HistoryScopes.WaitingForCore] = queueWait ? 2000U * 60U : 0U;

            batch.Rollups.Add(new HistoryRollup
            {
                Sequence = second,
                UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks,
                Frames = 60U,
                SimulatedFrames = 60U,
                WindowUnits = 10_000_000U,
                ScopeUnits = scopes,
                NotRunningMeasured = notRunning,
                QueueWaitMeasured = queueWait,
            });
        }

        return batch;
    }

    private List<HistoryPoint> Recent() => _store.Points(Server, _started, DateTime.UtcNow, 1000);

    [Fact]
    public void A_measured_second_keeps_its_time_and_an_unmeasured_one_is_a_gap()
    {
        _store.Add(Server, Seconds(0, 1, notRunning: true, queueWait: false), Name);
        _store.Add(Server, Seconds(1, 1, notRunning: false, queueWait: false), Name);

        List<HistoryPoint> points = Recent();

        Assert.Equal(0.5f, points[0].Scopes[HistoryScopes.NotRunning], 3);
        Assert.True(float.IsNaN(points[0].Scopes[HistoryScopes.WaitingForCore]));
        Assert.True(float.IsNaN(points[1].Scopes[HistoryScopes.NotRunning]));
        Assert.True(float.IsNaN(points[1].Scopes[HistoryScopes.WaitingForCore]));
        Assert.Equal(1f, points[1].Scopes[HistoryScopes.Frame], 3);
    }

    [Fact]
    public void A_wait_for_a_core_counts_only_where_both_were_measured()
    {
        _store.Add(Server, Seconds(0, 1, notRunning: true, queueWait: true), Name);

        Assert.Equal(0.2f, Recent()[0].Scopes[HistoryScopes.WaitingForCore], 3);
    }

    [Fact]
    public void A_minute_averages_only_the_seconds_that_measured_it()
    {
        // Old enough that a read of it comes from the minute tier.
        DateTime started = DateTime.UtcNow.AddHours(-8);
        _store.Add(Server, Seconds(0, 30, notRunning: true, queueWait: false, started), Name);
        _store.Add(Server, Seconds(30, 35, notRunning: false, queueWait: false, started), Name);

        HistoryPoint minute = _store.Points(Server, started, started.AddMinutes(1), 100)[0];

        Assert.Equal(0.5f, minute.Scopes[HistoryScopes.NotRunning], 3);
        Assert.True(float.IsNaN(minute.Scopes[HistoryScopes.WaitingForCore]));
        Assert.Equal(1f, minute.Scopes[HistoryScopes.Frame], 3);
    }

    [Fact]
    public void Its_own_chart_draws_unmeasured_seconds_as_gaps()
    {
        _store.Add(Server, Seconds(0, 2, notRunning: true, queueWait: false), Name);
        _store.Add(Server, Seconds(2, 2, notRunning: false, queueWait: false), Name);

        ChartData chart = new ChartBuilder(_store, new FakeServers()).Build("overview", Server, 5, HistoryDimension.Grids).Charts.Single(c => c.Id == "notRunning");
        double?[] notRunning = chart.Lines.Single(line => line.Name == "Not running").Values;

        Assert.Equal(0.5d, notRunning[0]!.Value, 3);
        Assert.Null(notRunning[^1]);
        Assert.All(chart.Lines.Single(line => line.Name == "Waiting for a core").Values, Assert.Null);
    }

    [Fact]
    public void Off_it_takes_no_part_in_what_s_using_the_frame()
    {
        _store.Add(Server, Seconds(0, 2, notRunning: true, queueWait: true), Name);

        ChartData cause = new ChartBuilder(_store, new FakeServers()).Build("overview", Server, 5, HistoryDimension.Grids).Charts.Single(c => c.Id == "cause");

        Assert.DoesNotContain(cause.Lines, line => line.Name is "Not running" or "Waiting for a core");
    }

    [Fact]
    public void The_tree_shows_it_and_marks_an_unavailable_wait()
    {
        _store.Add(Server, Seconds(0, 2, notRunning: true, queueWait: false), Name);

        TreePart notRunning = Tree().Single(part => part.Name == "Game thread not running");
        TreePart waiting = Tree().Single(part => part.Name == "Waiting for a core");

        Assert.Equal(0.5d, notRunning.TotalMs!.Value, 3);
        Assert.True(notRunning.Advanced);
        Assert.Null(waiting.TotalMs);
        Assert.Null(waiting.SharePercent);
    }

    [Fact]
    public void A_point_from_before_the_part_existed_isnt_counted_as_measuring_it()
    {
        // One measured second, and one from an older worker whose list stops before the Advanced parts.
        HistoryBatch batch = Seconds(0, 2, notRunning: true, queueWait: false);
        batch.Rollups[1].ScopeUnits = batch.Rollups[1].ScopeUnits.Take(HistoryScopes.NotRunning).ToArray();
        batch.Rollups[1].NotRunningMeasured = false;
        _store.Add(Server, batch, Name);

        // 0.5 ms/f over the one second that measured it, not 0.25 averaged with the one that couldn't.
        Assert.Equal(0.5d, Tree().Single(part => part.Name == "Game thread not running").TotalMs!.Value, 3);
    }

    private static HistoryPoint Point(float frame, float notRunning, float waiting)
    {
        var scopes = new float[Scopes];
        scopes[HistoryScopes.Frame] = frame;
        scopes[HistoryScopes.NotRunning] = notRunning;
        scopes[HistoryScopes.WaitingForCore] = waiting;
        return new HistoryPoint { Scopes = scopes };
    }

    [Fact]
    public void Advanced_parts_are_shares_of_the_frame_on_the_same_points_and_a_wait_is_never_more_than_its_parent()
    {
        // Not running on three points; the wait for a core on only the last of them, the busiest; and a fourth point,
        // with a longer frame, that measured neither.
        List<HistoryPoint> points =
        [
            Point(1f, 0.2f, float.NaN),
            Point(1f, 0.2f, float.NaN),
            Point(1f, 0.8f, 0.6f),
            Point(2f, float.NaN, float.NaN),
        ];

        (double[] totals, double[] frameOf) = TreeAverages.Average(points);

        Assert.Equal(1.25d, totals[TreeShape.Frame], 6);
        Assert.Equal(0.4d, totals[HistoryScopes.NotRunning], 6);

        // 40% of the frame on the points that measured it, not 32% of the frame over every point.
        Assert.Equal(40d, TreeAverages.Share(totals[HistoryScopes.NotRunning], frameOf[HistoryScopes.NotRunning]), 4);

        // 0.6 of 0.8 where both were measured, of the parent's 0.4: 0.3, not 0.6 over its one point, which was more than
        // its parent and left the parent no Self.
        Assert.Equal(0.3d, totals[HistoryScopes.WaitingForCore], 6);
        Assert.True(totals[HistoryScopes.WaitingForCore] <= totals[HistoryScopes.NotRunning]);
        Assert.Equal(frameOf[HistoryScopes.NotRunning], frameOf[HistoryScopes.WaitingForCore]);
    }

    [Fact]
    public void Advanced_parts_measured_on_every_point_average_as_before()
    {
        List<HistoryPoint> points = [Point(1f, 0.5f, 0.2f), Point(1f, 0.5f, 0.2f)];

        (double[] totals, double[] frameOf) = TreeAverages.Average(points);

        Assert.Equal(0.5d, totals[HistoryScopes.NotRunning], 6);
        Assert.Equal(0.2d, totals[HistoryScopes.WaitingForCore], 6);
        Assert.Equal(1d, frameOf[HistoryScopes.WaitingForCore], 6);
        Assert.Equal(1d, frameOf[HistoryScopes.Frame], 6);
        Assert.True(double.IsNaN(TreeAverages.Average([Point(1f, float.NaN, float.NaN)]).Totals[HistoryScopes.NotRunning]));
        Assert.Equal(0d, TreeAverages.Share(1d, 0d));
    }

    [Fact]
    public void With_the_setting_off_the_tree_has_no_such_row()
    {
        _store.Add(Server, Seconds(0, 2, notRunning: false, queueWait: false), Name);

        Assert.Equal("Frame", Tree()[0].Name);
        Assert.DoesNotContain(Tree(), part => part.Advanced || part.Name == "Game thread not running");
    }

    [Fact]
    public void The_help_links_are_fixed_wiki_addresses()
    {
        Assert.StartsWith("https://github.com/buttheadbob/Monitor/wiki/Advanced#", HelpLinks.NotRunning, StringComparison.Ordinal);
        Assert.StartsWith("https://github.com/buttheadbob/Monitor/wiki/Advanced#", HelpLinks.NotAvailable, StringComparison.Ordinal);
    }

    [Fact]
    public void The_setting_is_off_by_default_and_survives_a_restart()
    {
        Assert.False(_settings.Triggers.NotRunning);

        _settings.Triggers = new TriggerSettings { NotRunning = true };

        Assert.True(new MonitorSettings(_directory).Triggers.NotRunning);
    }

    private IReadOnlyList<TreePart> Tree()
    {
        _store.NoteServer(new MonitorServer("node-1", "One", Server));
        var servers = new ScriptedServers();
        var incidents = new MonitorIncidents(servers, _directory, _settings, new MonitorBaselines(_store, _settings, NoLog.Instance), NoLog.Instance);
        using var collector = new MonitorCollector(servers, _store, incidents, new MonitorRuns(servers, _directory, _settings, new NoLifetime(), NoLog.Instance), _settings, NoLog.Instance);

        return new MonitorHistoryReads(servers, _store, new HistoryWindows(_store), collector, _settings).Tree(new RangeRequest(Server, 5))!.Parts;
    }

    private sealed class FakeServers : IMonitorServers
    {
        public List<MonitorServer> Servers { get; } = [];

        public IReadOnlyList<MonitorServer> Connected() => Servers;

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

        public Task<RunStartResponse> StartRunAsync(string serverId, RunStartRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<RunResultResponse> RunResultAsync(string serverId, RunResultRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
