using System.Globalization;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What the store does with a server whose clock is far out, whose rows never get old, or whose last row is still arriving.</summary>
public sealed class HistoryLimitsTests : IDisposable
{
    private const string Server = "server-1";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly RecordingLog _log = new();

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private HistoryStore NewStore() => new(_directory, new MonitorSettings(_directory), _log);

    private static string Name(HistoryDimension kind, long key) => "Item " + key.ToString(CultureInfo.InvariantCulture);

    private static HistoryRollup Row(long units) => new()
    {
        Sequence = units / TimeSpan.TicksPerSecond,
        UnitsSinceStart = units,
        Frames = 60U,
        SimulatedFrames = 60U,
        WindowUnits = 10_000_000U,
        ScopeUnits = new uint[HistoryScopes.WaitingForCore + 1],
    };

    [Fact]
    public void Rows_whose_times_cant_be_right_are_dropped_and_the_rest_kept()
    {
        HistoryStore store = NewStore();
        DateTime started = DateTime.UtcNow.AddMinutes(-2);
        var batch = new HistoryBatch { StartedUtcTicks = started.Ticks };
        long thirty = TimeSpan.FromSeconds(30).Ticks;

        foreach (long units in new[] { 0L, thirty, long.MaxValue, long.MinValue, TimeSpan.FromDays(3).Ticks, -started.Ticks - 1L })
            batch.Rollups.Add(Row(units));

        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = long.MaxValue, Kind = HistoryMarkerKind.LagTripped });
        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = 0L, Kind = HistoryMarkerKind.LagTripped });

        int dropped = store.DropImpossibleRows(Server, batch);

        Assert.Equal(5, dropped);
        Assert.Equal([0L, thirty], batch.Rollups.Select(row => row.UnitsSinceStart));
        Assert.Single(batch.Markers);
    }

    [Fact]
    public void Rows_taken_out_are_passed_over_so_the_next_pull_starts_after_them_whatever_their_place()
    {
        HistoryStore store = NewStore();
        var batch = new HistoryBatch { StartedUtcTicks = DateTime.UtcNow.AddMinutes(-2).Ticks, RollupFirst = 100, MarkerFirst = 7 };

        // One in the middle and one at the end can't be right, and the two that can are kept.
        foreach (long units in new[] { 0L, long.MaxValue, TimeSpan.FromSeconds(30).Ticks, TimeSpan.FromDays(3).Ticks })
            batch.Rollups.Add(Row(units));

        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = long.MaxValue, Kind = HistoryMarkerKind.LagTripped });

        store.DropImpossibleRows(Server, batch);
        store.DropImpossibleRows(Server, batch);

        Assert.Equal(2, batch.Rollups.Count);
        Assert.Equal(104L, batch.NextRollup);
        Assert.Equal(8L, batch.NextMarkers);
    }

    [Fact]
    public void A_server_whose_rows_are_dated_far_ahead_is_told_of_once_and_its_rows_are_not_stored()
    {
        HistoryStore store = NewStore();
        var batch = new HistoryBatch { StartedUtcTicks = DateTime.UtcNow.AddDays(30).Ticks };
        batch.Rollups.Add(Row(0L));
        batch.Rollups.Add(Row(TimeSpan.TicksPerSecond));

        store.Add(Server, batch, Name);
        store.Add(Server, batch, Name);

        Assert.Empty(store.Points(Server, DateTime.UtcNow.AddDays(29), DateTime.UtcNow.AddDays(31), 100));
        Assert.Single(_log.Warnings, line => line.Contains("clock may be far ahead", StringComparison.Ordinal));
    }

    [Fact]
    public void A_batch_whose_start_isnt_a_date_is_refused_whole_without_a_throw()
    {
        HistoryStore store = NewStore();
        var batch = new HistoryBatch { StartedUtcTicks = long.MaxValue };
        batch.Rollups.Add(Row(0L));

        store.Add(Server, batch, Name);

        Assert.Equal(0L, store.Position(Server).StartedUtcTicks);
    }

    [Fact]
    public void A_list_of_recent_rows_that_never_gets_old_is_held_to_a_number_of_rows()
    {
        DateTime ahead = DateTime.UtcNow.AddDays(1);
        List<DateTime> rows = Enumerable.Range(0, 300_000).Select(index => ahead.AddTicks(index)).ToList();
        DateTime newest = rows[^1];

        HistoryStore.Trim(rows, DateTime.UtcNow.AddHours(-1), row => row);

        Assert.Equal(250_000, rows.Count);
        Assert.Equal(newest, rows[^1]);
    }

    [Fact]
    public void A_row_still_being_written_is_neither_damage_nor_news_but_a_cut_row_in_an_old_file_is()
    {
        // On the hour, so the five seconds written one after another can't cross into the next hour's file.
        DateTime ago = DateTime.UtcNow.AddHours(-3);
        DateTime started = new(ago.Year, ago.Month, ago.Day, ago.Hour, 0, 0, DateTimeKind.Utc);
        var batch = new HistoryBatch { StartedUtcTicks = started.Ticks, RollupFirst = 0, RollupHead = 5 };

        for (int second = 0; second < 5; second++)
            batch.Rollups.Add(Row(TimeSpan.FromSeconds(second).Ticks));

        NewAdd(NewStore(), batch);

        string file = Directory.GetFiles(_directory, "*.bin", SearchOption.AllDirectories).Single(path => path.Contains("seconds", StringComparison.Ordinal));
        byte[] whole = File.ReadAllBytes(file);

        // The last row is cut short, as when it is seen half written. The file was written a moment ago.
        StateFiles.Write(file, whole[..^3]);
        List<HistoryPoint> seen = NewStore().Points(Server, started, started.AddMinutes(1), 100);

        Assert.Equal(4, seen.Count);
        Assert.Empty(_log.Warnings);

        // The same cut in a file nothing has written to for an hour is damage, and says so.
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-1));
        List<HistoryPoint> old = NewStore().Points(Server, started, started.AddMinutes(1), 100);

        Assert.Equal(4, old.Count);
        Assert.Single(_log.Warnings, line => line.Contains("couldn't be read", StringComparison.Ordinal));
    }

    private static void NewAdd(HistoryStore store, HistoryBatch batch) => store.Add(Server, batch, Name);

    private sealed class RecordingLog : IMonitorLogger
    {
        public List<string> Warnings { get; } = [];

        public bool IsEnabled(MonitorLogLevel level) => true;

        public void Log(MonitorLogLevel level, Exception? exception, string template, params object?[] values)
        {
            if (level == MonitorLogLevel.Warning)
                Warnings.Add(MonitorLogText.Fill(template, values));
        }
    }
}
