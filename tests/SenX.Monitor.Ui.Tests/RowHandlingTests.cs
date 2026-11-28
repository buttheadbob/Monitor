using System.Globalization;
using System.Reflection;
using SenX.Monitor.Components.Charts;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>Reads that hand back only the points they were given, for charts that need nothing else.</summary>
internal sealed class PointReads(List<HistoryPoint> points) : IHistoryReads
{
    public List<HistoryPoint> Points(string serverId, DateTime from, DateTime to, int maxPoints) => points;

    public List<StoredCensus> Census(string serverId, DateTime from, DateTime to) => [];

    public List<StoredPlayer> Players(string serverId, DateTime from, DateTime to) => [];

    public List<StoredFaction> Factions(string serverId, DateTime from, DateTime to) => [];

    public List<StoredGroup> Groups(string serverId, HistoryDimension list, DateTime from, DateTime to) => [];

    public List<StoredGroup> LatestGroups(string serverId, HistoryDimension list) => [];

    public List<StoredMarker> Markers(string serverId, DateTime from, DateTime to) => [];

    public List<StoredBlockType> BlockTypes(string serverId, DateTime from, DateTime to) => [];

    public List<StoredGroup> Remainders(string serverId, HistoryDimension list, DateTime from, DateTime to) => [];
}

public sealed class ChartValuesTests
{
    private static readonly DateTime s_start = new(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

    private static ChartBuilder Charts(params HistoryPoint[] points) =>
        new(new PointReads([.. points]), DispatchProxy.Create<IMonitorServers, EmptyServers>());

    private static ChartData Chart(ChartBuilder charts, string id) =>
        charts.Build("overview", "server-1", s_start.AddMinutes(-1), s_start.AddHours(1), HistoryDimension.Grids).Charts.Single(chart => chart.Id == id);

    private static HistoryPoint Point(int second, float sim = 1f, float frameMs = 6f, bool afterGap = false)
    {
        var scopes = new float[HistoryScopes.WaitingForCore + 1];
        scopes[HistoryScopes.Frame] = frameMs;
        scopes[HistoryScopes.Physics] = frameMs / 3f;
        scopes[HistoryScopes.Components] = frameMs / 2f;
        scopes[HistoryScopes.Network] = 0.123456f;
        scopes[HistoryScopes.NotRunning] = float.NaN;
        scopes[HistoryScopes.WaitingForCore] = float.NaN;

        return new HistoryPoint { Time = s_start.AddSeconds(second), SimSpeed = sim, FrameP99 = frameMs, Scopes = scopes, Seconds = 1f, AfterGap = afterGap };
    }

    [Fact]
    public void Values_go_out_to_three_decimals()
    {
        // A float widened to a double reads 0.9879999756813049, which is most of what a chart sends.
        ChartData sim = Chart(Charts(Point(0, sim: 0.988f), Point(1, sim: 1f)), "sim");

        Assert.Equal(0.988d, sim.Lines[0].Values[0]);
        Assert.Equal(1d, sim.Lines[0].Values[1]);
    }

    [Fact]
    public void A_value_that_was_not_measured_is_a_gap_and_a_pause_is_an_empty_place()
    {
        ChartData chart = Chart(Charts(Point(0), Point(600, afterGap: true), Point(601)), "notRunning");

        Assert.Equal(4, chart.Times.Length);
        Assert.All(chart.Lines, line => Assert.Equal(chart.Times.Length, line.Values.Length));
        Assert.All(chart.Lines, line => Assert.All(line.Values, value => Assert.Null(value)));

        ChartData sim = Chart(Charts(Point(0), Point(600, afterGap: true), Point(601)), "sim");

        Assert.Null(sim.Lines[0].Values[1]);
        Assert.NotNull(sim.Lines[0].Values[2]);
    }

    [Fact]
    public void Each_part_of_the_frame_is_its_split_rounded()
    {
        HistoryPoint[] points = [Point(0, frameMs: 6.5f), Point(1, frameMs: 9.3f), Point(700, frameMs: 14.25f, afterGap: true)];
        ChartData cause = Chart(Charts(points), "cause");
        int place = 0;

        foreach (HistoryPoint point in points)
        {
            if (point.AfterGap)
            {
                foreach (ChartLine band in cause.Lines.Take(FrameParts.All.Length - 1))
                    Assert.Null(band.Values[place]);

                place++;
            }

            double[] split = FrameParts.Split(point);

            for (int part = 0; part < FrameParts.All.Length - 1; part++)
                Assert.Equal(Math.Round(split[part], 3, MidpointRounding.ToEven), cause.Lines[part].Values[place]);

            place++;
        }

        Assert.Equal(place, cause.Times.Length);
        Assert.DoesNotContain(cause.Lines.Take(FrameParts.All.Length - 1), line => line.Name == FrameParts.IdleName);
    }

    [Fact]
    public void A_point_that_covers_a_minute_is_shown_a_second_at_a_time()
    {
        HistoryPoint second = Point(0);
        second.Gen0 = 1;
        second.Gen1 = 2;
        second.Gen2 = 3;
        second.AllocatedKb = 1024U;

        HistoryPoint minute = Point(60);
        minute.Seconds = 60f;
        minute.Gen0 = 60;
        minute.Gen1 = 120;
        minute.Gen2 = 180;
        minute.AllocatedKb = 61440U;

        ChartBuilder charts = Charts(second, minute);
        ChartData gc = Chart(charts, "gc");

        Assert.Equal(new double?[] { 1d, 1d }, gc.Lines[0].Values);
        Assert.Equal(new double?[] { 2d, 2d }, gc.Lines[1].Values);
        Assert.Equal(new double?[] { 3d, 3d }, gc.Lines[2].Values);
        Assert.Equal(new double?[] { 1d, 1d }, Chart(charts, "allocated").Lines[0].Values);
    }

    [Fact]
    public void A_point_with_no_window_is_left_as_it_is()
    {
        HistoryPoint point = Point(0);
        point.Seconds = 0f;
        point.Gen0 = 5;

        Assert.Equal(new double?[] { 5d }, Chart(Charts(point), "gc").Lines[0].Values);
    }

    [Fact]
    public void The_parts_of_a_frame_are_the_same_from_scopes_as_from_a_way_to_read_them()
    {
        float[][] frames =
        [
            [],
            [0f, 6f, 5f, 0f, 1.5f],
            Point(0, frameMs: 11.7f).Scopes,
            Point(0, frameMs: 40f).Scopes,
        ];

        foreach (float[] scopes in frames)
        {
            var into = new double[FrameSplit.Names.Length];
            FrameSplit.Of(scopes, into);

            Assert.Equal(FrameSplit.Of(id => id < scopes.Length ? scopes[id] : 0d), into);
        }
    }

    [Fact]
    public void A_place_for_the_parts_has_to_hold_them_all()
    {
        Assert.Throws<ArgumentException>(() => FrameSplit.Of([], new double[FrameSplit.Names.Length - 1]));
    }
}

public sealed class MinuteChartTests : IDisposable
{
    private const string Server = "server-1";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly HistoryStore _store;

    public MinuteChartTests() => _store = new HistoryStore(_directory, new MonitorSettings(_directory), NoLog.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void A_minute_of_one_second_points_plots_the_same_as_one_of_them()
    {
        DateTime now = DateTime.UtcNow.AddHours(-8);
        var started = new DateTime(now.Ticks - (now.Ticks % TimeSpan.TicksPerMinute), DateTimeKind.Utc);
        var batch = new HistoryBatch { StartedUtcTicks = started.Ticks };

        // A minute is stored when the next one starts, so there's a point in it too.
        for (int second = 0; second <= 60; second++)
        {
            batch.Rollups.Add(new HistoryRollup
            {
                UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks,
                Frames = 60U,
                SimulatedFrames = 60U,
                WindowUnits = 10_000_000U,
                Gen0 = 1U,
                AllocatedKb = 1024U,
                ScopeUnits = new uint[43],
            });
        }

        _store.Add(Server, batch, (_, key) => key.ToString(CultureInfo.InvariantCulture));

        IMonitorServers servers = DispatchProxy.Create<IMonitorServers, EmptyServers>();
        var charts = new ChartBuilder(_store, servers);
        IReadOnlyList<ChartData> overview = charts.Build("overview", Server, started.AddMinutes(-1), started.AddMinutes(2), HistoryDimension.Grids).Charts;

        // The minute holds the whole sixty seconds' collections, and a chart of collections each second reads one a second.
        Assert.Equal(60, _store.Points(Server, started.AddMinutes(-1), started.AddMinutes(2), 10).Single().Gen0);
        Assert.Equal(new double?[] { 1d }, overview.Single(chart => chart.Id == "gc").Lines[0].Values);
        Assert.Equal(new double?[] { 1d }, overview.Single(chart => chart.Id == "allocated").Lines[0].Values);
    }
}

public sealed class WindowRowsTests
{
    private static readonly DateTime s_start = new(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

    // Totals that are 111, 120, 60 and 500 seconds apart, so they stand for different amounts of time.
    private static readonly int[] s_gaps = [111, 120, 60, 500];

    // What the rows of a list have always added up to, kept here as it was written.
    private static List<WindowRow> Reference(List<StoredGroup> rows)
    {
        Dictionary<DateTime, double> weights = SampleRate.Weights(rows.Select(row => row.Time));
        double all = weights.Values.Sum();

        return rows
            .GroupBy(row => row.Identity, StringComparer.Ordinal)
            .Select(group =>
            {
                List<IGrouping<DateTime, StoredGroup>> totals = group.GroupBy(row => row.Time).ToList();
                double seen = totals.Sum(total => weights[total.Key]);

                double Mean(Func<StoredGroup, double> value) => totals.Sum(total => total.Sum(value) * weights[total.Key]) / seen;

                StoredGroup latest = group.Last();

                double allocSum = 0d;
                double allocSeen = 0d;

                foreach (IGrouping<DateTime, StoredGroup> total in totals)
                {
                    if (!total.Any(row => row.AllocKb.HasValue))
                        continue;

                    allocSum += total.Sum(row => row.AllocKb ?? 0f) * weights[total.Key];
                    allocSeen += weights[total.Key];
                }

                return new WindowRow(latest.Name, latest.Key, Mean(row => row.MainMs), Mean(row => row.WorkerMs), group.Max(row => row.PeakMs), Mean(row => row.CallsPerFrame), seen / all)
                {
                    BytesPerSecond = Mean(row => row.BytesPerSecond),
                    Blocks = latest.Blocks,
                    Grids = latest.Grids,
                    AllocKb = allocSeen > 0d ? allocSum / allocSeen : null,
                };
            })
            .OrderByDescending(row => row.TotalMs)
            .ThenByDescending(row => row.BytesPerSecond)
            .ToList();
    }

    private static StoredGroup Row(DateTime time, string name, long key, int total, int seed, bool alloc = false) =>
        new(time, HistoryDimension.Grids, name, 1f + ((total + seed) % 7), ((total * seed) % 3) * 0.5f, 0.25f * (1 + ((total + seed) % 4)), 2f + ((total * 3 + seed) % 11))
        {
            Key = key,
            BytesPerSecond = ((total + seed) % 5) * 100f,
            Blocks = (uint)(total * 10 + seed),
            Grids = (uint)seed,
            AllocKb = alloc ? 0.5f * (1 + ((total + seed) % 3)) : null,
        };

    private static List<StoredGroup> Rows()
    {
        var rows = new List<StoredGroup>();
        DateTime time = s_start;

        for (int total = 0; total < 40; total++)
        {
            for (int key = 1; key <= 5; key++)
            {
                // Some are missing from some totals, as a list that keeps the costliest of each is.
                if ((total + key) % 3 == 0)
                    continue;

                rows.Add(Row(time, "Grid " + key.ToString(CultureInfo.InvariantCulture), key, total, key, alloc: total % 2 == 0 && key % 2 == 0));
            }

            // Two with one name and no id are one row, and two with an id each are two.
            rows.Add(Row(time, "Twin", 100L, total, 20));
            rows.Add(Row(time, "Twin", 101L, total, 21));
            rows.Add(Row(time, "Mod A", 0L, total, 30));
            rows.Add(Row(time, "Mod A", 0L, total, 31));

            // These two cost the same in every total, so their order is the one they came in.
            rows.Add(Row(time, "Tie 1", 0L, total, 40));
            rows.Add(Row(time, "Tie 2", 0L, total, 40));

            time = time.AddSeconds(s_gaps[total % s_gaps.Length]);
        }

        return rows;
    }

    private static void SameRows(List<WindowRow> expected, List<WindowRow> actual)
    {
        Assert.Equal(expected.Count, actual.Count);

        for (int i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].Name, actual[i].Name);
            Assert.Equal(expected[i].Key, actual[i].Key);
            Assert.Equal(expected[i].MainMs, actual[i].MainMs, 9);
            Assert.Equal(expected[i].WorkerMs, actual[i].WorkerMs, 9);
            Assert.Equal(expected[i].PeakMs, actual[i].PeakMs, 9);
            Assert.Equal(expected[i].CallsPerFrame, actual[i].CallsPerFrame, 9);
            Assert.Equal(expected[i].SeenShare, actual[i].SeenShare, 9);
            Assert.Equal(expected[i].BytesPerSecond, actual[i].BytesPerSecond, 9);
            Assert.Equal(expected[i].Blocks, actual[i].Blocks);
            Assert.Equal(expected[i].Grids, actual[i].Grids);
            Assert.Equal(expected[i].AllocKb.HasValue, actual[i].AllocKb.HasValue);

            if (expected[i].AllocKb is { } alloc)
                Assert.Equal(alloc, actual[i].AllocKb!.Value, 9);
        }
    }

    [Fact]
    public void Rows_add_up_as_they_always_have()
    {
        List<StoredGroup> rows = Rows();

        List<WindowRow> actual = HistoryWindows.ToRows(rows);

        SameRows(Reference(rows), actual);
        Assert.Contains(actual, row => row.Name == "Twin" && row.Key == 100L);
        Assert.Contains(actual, row => row.Name == "Twin" && row.Key == 101L);
        Assert.Single(actual, row => row.Name == "Mod A");
        Assert.Contains(actual, row => row.AllocKb.HasValue);
        Assert.Contains(actual, row => !row.AllocKb.HasValue);
    }

    [Fact]
    public void Rows_that_cost_the_same_stay_in_the_order_they_came_in()
    {
        List<WindowRow> rows = HistoryWindows.ToRows(Rows());

        Assert.Equal(rows.FindIndex(row => row.Name == "Tie 1") + 1, rows.FindIndex(row => row.Name == "Tie 2"));
    }

    [Fact]
    public void Rows_out_of_time_order_add_up_the_same()
    {
        List<StoredGroup> rows = Rows();
        List<StoredGroup> shuffled = [.. rows.GroupBy(row => row.Time).Reverse().SelectMany(total => total)];

        SameRows(HistoryWindows.ToRows(rows), HistoryWindows.ToRows(shuffled));
    }

    [Fact]
    public void No_rows_make_no_rows()
    {
        Assert.Empty(HistoryWindows.ToRows([]));
    }
}

public sealed class HistoryRowsTests : IDisposable
{
    private const string Server = "server-1";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime _started = DateTime.UtcNow.AddMinutes(-30);
    private readonly HistoryStore _store;

    public HistoryRowsTests() => _store = new HistoryStore(_directory, new MonitorSettings(_directory), NoLog.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static string Name(HistoryDimension kind, long key) => kind.ToString() + " " + key.ToString(CultureInfo.InvariantCulture);

    private HistoryBatch Totals(int count, Func<int, IEnumerable<HistoryGroup>> rowsOf)
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };

        for (int total = 0; total < count; total++)
        {
            foreach (HistoryGroup row in rowsOf(total))
            {
                row.UnitsSinceStart = TimeSpan.FromSeconds(total * 120).Ticks;
                batch.Groups.Add(row);
            }
        }

        return batch;
    }

    [Fact]
    public void The_latest_total_is_its_rows_of_one_list_costliest_first()
    {
        HistoryBatch batch = Totals(3, total =>
        [
            new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 1L, MainUnits = (uint)((total + 1) * 10000) },
            new HistoryGroup { Dimension = HistoryDimension.Mods, Key = 7L, MainUnits = 10000U },
            new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 2L, MainUnits = 50000U, BytesPerSecond = 1U },
            new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 3L, MainUnits = 50000U, BytesPerSecond = 9U },
            new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 4L, MainUnits = 20000U },
        ]);

        _store.Add(Server, batch, Name);

        // The last total's grids: 5 ms and 5 ms (the one sending more first), then 3 ms, then 2 ms.
        Assert.Equal([3L, 2L, 1L, 4L], _store.LatestGroups(Server, HistoryDimension.Grids).Select(row => row.Key));
        Assert.Equal(["Mods 7"], _store.LatestGroups(Server, HistoryDimension.Mods).Select(row => row.Name), StringComparer.Ordinal);
        Assert.Empty(_store.LatestGroups(Server, HistoryDimension.Session));
    }

    [Fact]
    public void A_short_range_holds_the_rows_in_it_of_the_lists_asked_for()
    {
        HistoryBatch batch = Totals(10, total =>
        [
            new HistoryGroup { Dimension = HistoryDimension.Grids, Key = 1L, MainUnits = (uint)(total + 1) * 10000U },
            new HistoryGroup { Dimension = HistoryDimension.Mods, Key = 7L, MainUnits = 10000U },
            new HistoryGroup { Dimension = HistoryDimension.Session, Key = 8L, MainUnits = 10000U },
        ]);

        _store.Add(Server, batch, Name);

        // Totals 3 to 6, which are 360 to 720 seconds in.
        DateTime from = _started.AddSeconds(360);
        DateTime to = _started.AddSeconds(720);

        List<StoredGroup> rows = _store.GroupsOf(Server, [HistoryDimension.Grids, HistoryDimension.Session], from, to);

        Assert.Equal(8, rows.Count);
        Assert.All(rows, row => Assert.InRange(row.Time, from, to));
        Assert.DoesNotContain(rows, row => row.Dimension == HistoryDimension.Mods);
        Assert.Equal(rows.Select(row => row.Time).Order(), rows.Select(row => row.Time));
    }

    [Fact]
    public void Names_read_from_files_are_one_string_for_all_the_rows_that_have_them()
    {
        _store.Add(Server, Totals(4, _ => [new HistoryGroup { Dimension = HistoryDimension.Mods, Key = 7L, MainUnits = 10000U }]), Name);

        List<StoredGroup> rows = _store.AllGroups(Server, _started.AddMinutes(-1), _started.AddHours(1));

        Assert.Equal(4, rows.Count);
        Assert.All(rows, row => Assert.Same(rows[0].Name, row.Name));
    }

    [Fact]
    public void Rows_go_on_being_written_when_a_folder_is_taken_away_under_them()
    {
        HistoryBatch first = SecondsFrom(0, 3);
        _store.Add(Server, first, Name);

        foreach (string folder in Directory.GetDirectories(_directory, "seconds", SearchOption.AllDirectories))
            Directory.Delete(folder, recursive: true);

        _store.Add(Server, SecondsFrom(3, 5), Name);

        // Over an hour, so it's read from the files, and the first three went with the folder.
        List<HistoryPoint> points = _store.Points(Server, _started.AddMinutes(-1), _started.AddMinutes(90), 100);

        Assert.Equal(5, points.Count);
    }

    private HistoryBatch SecondsFrom(int first, int count)
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };

        for (int second = first; second < first + count; second++)
        {
            batch.Rollups.Add(new HistoryRollup
            {
                UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks,
                Frames = 60U,
                SimulatedFrames = 60U,
                WindowUnits = 10_000_000U,
                ScopeUnits = new uint[43],
            });
        }

        return batch;
    }

    [Fact]
    public void A_stored_point_reads_back_as_it_was()
    {
        HistoryBatch batch = SecondsFrom(0, 4);
        batch.Rollups[2].Gen1 = 9U;
        batch.Rollups[2].ScopeUnits[HistoryScopes.Frame] = 6000000U;
        _store.Add(Server, batch, Name);

        List<HistoryPoint> points = _store.Points(Server, _started.AddMinutes(-1), _started.AddMinutes(90), 100);

        Assert.Equal(4, points.Count);
        Assert.Equal(9, points[2].Gen1);
        Assert.Equal(10f, points[2].Scopes[HistoryScopes.Frame], 3);
        Assert.Equal(43, points[2].Scopes.Length);
    }
}

public sealed class BaselineStreamingTests : IDisposable
{
    private const string Server = "server-1";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime _now = new(DateTime.UtcNow.Year, DateTime.UtcNow.Month, DateTime.UtcNow.Day, DateTime.UtcNow.Hour, 30, 0, DateTimeKind.Utc);
    private readonly MonitorSettings _settings;
    private readonly HistoryStore _store;
    private readonly MonitorBaselines _baselines;

    public BaselineStreamingTests()
    {
        _settings = new MonitorSettings(_directory);
        _store = new HistoryStore(_directory, _settings, NoLog.Instance);
        _baselines = new MonitorBaselines(_store, _settings, NoLog.Instance);
    }

    public void Dispose()
    {
        if (!SpinWait.SpinUntil(() => Deleted(_directory), TimeSpan.FromSeconds(5)))
            Directory.Delete(_directory, recursive: true);
    }

    private static bool Deleted(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);

            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static string Name(HistoryDimension kind, long key) => kind.ToString() + " " + key.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void What_is_normal_for_a_row_is_what_all_its_rows_in_the_files_add_up_to()
    {
        DateTime started = _now.AddDays(-2).AddHours(-12);
        var batch = new HistoryBatch { StartedUtcTicks = started.Ticks };
        int[] gaps = [111, 120, 115];
        DateTime time = started;

        // Totals that stand for different amounts of time, for two and a half days, and one in the last minutes that costs far more.
        for (int total = 0; time < _now.AddHours(-2); time = time.AddSeconds(gaps[total % gaps.Length]), total++)
        {
            long at = (time - started).Ticks;

            for (long key = 1L; key <= 3L; key++)
                batch.Groups.Add(new HistoryGroup { UnitsSinceStart = at, Dimension = HistoryDimension.Grids, Key = key, MainUnits = (uint)((1 + ((total + key) % 7)) * 10000), WorkerUnits = (uint)((total % 3) * 5000) });

            for (long key = 11L; key <= 12L; key++)
                batch.Groups.Add(new HistoryGroup { UnitsSinceStart = at, Dimension = HistoryDimension.Mods, Key = key, MainUnits = (uint)((2 + ((total * key) % 5)) * 10000) });

        }

        long recent = (_now.AddMinutes(-1) - started).Ticks;

        for (long key = 1L; key <= 3L; key++)
            batch.Groups.Add(new HistoryGroup { UnitsSinceStart = recent, Dimension = HistoryDimension.Grids, Key = key, MainUnits = 1_000_000U });

        for (long key = 11L; key <= 12L; key++)
            batch.Groups.Add(new HistoryGroup { UnitsSinceStart = recent, Dimension = HistoryDimension.Mods, Key = key, MainUnits = 1_000_000U });

        _store.Add(Server, batch, Name);
        _baselines.Rebuild(Server, _now);

        // The same sum as it was when every row was read into one list.
        List<StoredGroup> all = _store.AllGroups(Server, _now - _settings.Retention, _now.AddHours(-1));
        Dictionary<DateTime, double> weights = SampleRate.Weights(all.Select(row => row.Time));
        var expected = new Dictionary<(string List, string Name), double>();

        foreach (IGrouping<(HistoryDimension Dimension, string Identity), StoredGroup> rows in all.GroupBy(row => (row.Dimension, row.Identity)))
        {
            string list = rows.Key.Dimension == HistoryDimension.Grids ? "Grid" : "Mod or plugin";
            expected[(list, rows.First().Name)] = rows.Sum(row => (row.MainMs + row.WorkerMs) * weights[row.Time]) / rows.Sum(row => weights[row.Time]);
        }

        List<NewCost> costs = _baselines.FindNewCosts(Server, _now);

        Assert.Equal(5, costs.Count);
        Assert.Equal(5, expected.Count);

        foreach (NewCost cost in costs)
            Assert.Equal(expected[(cost.List, cost.Name)], cost.NormalMs!.Value, 9);
    }
}
