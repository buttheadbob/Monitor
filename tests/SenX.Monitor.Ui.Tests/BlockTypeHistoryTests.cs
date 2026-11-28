using System.Globalization;
using SenX.Monitor.Components.Charts;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>
/// Block counts by type, the rest of each list, and the World and Costs charts built on them: how Quasar keeps them,
/// and that the rest of a list never turns up as a row of it.
/// </summary>
public sealed class BlockTypeHistoryTests : IDisposable
{
    private const string Server = "server-1";

    private static readonly DateTime s_started = new(DateTime.UtcNow.AddMinutes(-20).Ticks / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute, DateTimeKind.Utc);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private HistoryStore NewStore() => new(_directory, new MonitorSettings(_directory), NoLog.Instance);

    // What the server would answer when asked for a name: the game's own type name.
    private static string Name(HistoryDimension kind, long key) => kind == HistoryDimension.BlockCounts ? "MyObjectBuilder_Type" + key.ToString(CultureInfo.InvariantCulture) : "Grid " + key.ToString(CultureInfo.InvariantCulture);

    // One census pass, with a row per type. A head past the rows says more are coming.
    private static HistoryBatch Pass(int second, long head = 0L, params (long Key, uint Blocks)[] types)
    {
        var batch = new HistoryBatch { StartedUtcTicks = s_started.Ticks, BlockTypeHead = head };

        foreach ((long key, uint blocks) in types)
            batch.BlockTypes.Add(new HistoryBlockType { UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks, Key = key, Blocks = blocks });

        if (head == 0L)
            batch.BlockTypeHead = batch.BlockTypes.Count;

        batch.BlockTypeFirst = batch.BlockTypeHead - batch.BlockTypes.Count;
        return batch;
    }

    private static readonly (long, uint)[] s_types = [(10L, 5U), (11L, 3U), (HistoryBlockType.SimpleBlocksKey, 100U)];

    [Fact]
    public void A_pass_is_kept_by_name_without_the_games_prefix()
    {
        HistoryStore store = NewStore();
        store.Add(Server, Pass(0, types: s_types), Name);

        List<StoredBlockType> latest = store.LatestBlockTypes(Server);

        Assert.Equal([BlockTypeNames.SimpleBlocks, "Type10", "Type11"], latest.Select(row => row.Name), StringComparer.Ordinal);
        Assert.Equal([100U, 5U, 3U], latest.Select(row => row.Blocks));
        Assert.All(latest, row => Assert.Equal(s_started, row.Time));
    }

    [Fact]
    public void The_shared_rows_are_named_here_and_never_asked_about()
    {
        HistoryStore store = NewStore();
        store.Add(Server, Pass(0, types: [(HistoryBlockType.OtherTypesKey, 7U), (HistoryBlockType.SimpleBlocksKey, 9U)]), (_, key) => throw new InvalidOperationException("Asked about " + key.ToString(CultureInfo.InvariantCulture)));

        Assert.Equal([BlockTypeNames.SimpleBlocks, BlockTypeNames.OtherTypes], store.LatestBlockTypes(Server).Select(row => row.Name), StringComparer.Ordinal);
    }

    [Fact]
    public void Files_keep_a_pass_a_minute_and_memory_keeps_every_one()
    {
        HistoryStore store = NewStore();
        store.Add(Server, Pass(0, types: s_types), Name);
        store.Add(Server, Pass(30, types: s_types), Name);
        store.Add(Server, Pass(60, types: s_types), Name);

        Assert.Equal(3, store.BlockTypes(Server, s_started, s_started.AddMinutes(5)).Select(row => row.Time).Distinct().Count());

        // A Quasar restart leaves only the files, which skipped the pass between.
        List<StoredBlockType> fromFiles = NewStore().BlockTypes(Server, s_started.AddHours(-2), s_started.AddMinutes(5));

        Assert.Equal([s_started, s_started.AddSeconds(60)], fromFiles.Select(row => row.Time).Distinct());
        Assert.Equal(6, fromFiles.Count);
    }

    [Fact]
    public void The_latest_pass_is_only_whole_once_a_later_one_starts_or_the_pull_catches_up()
    {
        HistoryStore store = NewStore();

        // The first half of a pass, with more rows still to come in the next batch.
        HistoryBatch half = Pass(0, head: 10L, types: [(10L, 5U)]);
        half.BlockTypeFirst = 8L;
        store.Add(Server, half, Name);
        Assert.Empty(store.LatestBlockTypes(Server));

        HistoryBatch rest = Pass(0, head: 10L, types: [(11L, 3U)]);
        rest.BlockTypeFirst = 9L;
        store.Add(Server, rest, Name);

        Assert.Equal(2, store.LatestBlockTypes(Server).Count);
        Assert.Equal(10L, store.Position(Server).NextBlockTypes);
    }

    [Fact]
    public void A_long_range_reads_no_more_passes_than_a_chart_can_draw()
    {
        HistoryStore store = NewStore();

        for (int second = 0; second < 60 * 60 * 2; second += 60)
            store.Add(Server, Pass(second, types: s_types), Name);

        List<StoredBlockType> rows = NewStore().BlockTypes(Server, s_started, s_started.AddDays(7));

        // Two hours of passes in a week's chart is far less than a pass for each stretch, so most are skipped unread.
        Assert.InRange(rows.Select(row => row.Time).Distinct().Count(), 1, 119);
        Assert.All(rows.GroupBy(row => row.Time), pass => Assert.Equal(s_types.Length, pass.Count()));
    }

    [Fact]
    public void The_first_pass_of_a_range_comes_from_memory_or_from_the_files()
    {
        HistoryStore store = NewStore();
        store.Add(Server, Pass(0, types: [(10L, 5U)]), Name);
        store.Add(Server, Pass(60, types: [(10L, 8U)]), Name);

        Assert.Equal(5U, Assert.Single(store.FirstBlockTypes(Server, s_started.AddSeconds(-10), s_started.AddMinutes(5))).Blocks);
        Assert.Equal(8U, Assert.Single(NewStore().FirstBlockTypes(Server, s_started.AddSeconds(30), s_started.AddMinutes(5))).Blocks);
        Assert.Empty(NewStore().FirstBlockTypes(Server, s_started.AddMinutes(2), s_started.AddMinutes(5)));
    }

    [Fact]
    public void A_change_is_counted_from_the_first_pass_and_types_that_came_or_went_are_listed()
    {
        var first = new List<StoredBlockType> { new(s_started, "Assembler", 5U), new(s_started, "Refinery", 2U) };
        var latest = new List<StoredBlockType> { new(s_started, "Assembler", 9U), new(s_started, "Turret", 4U) };

        List<BlockTypeChange> rows = HistoryWindows.BlockTypeChanges(first, latest);

        Assert.Equal([new BlockTypeChange("Assembler", 9L, 4L), new BlockTypeChange("Turret", 4L, 4L), new BlockTypeChange("Refinery", 0L, -2L)], rows);
    }

    [Fact]
    public void Block_type_files_go_with_the_rest_past_retention()
    {
        var settings = new MonitorSettings(_directory) { RetentionDays = 1 };
        var store = new HistoryStore(_directory, settings, NoLog.Instance);

        HistoryBatch old = Pass(0, types: s_types);
        old.StartedUtcTicks = DateTime.UtcNow.AddDays(-30).Ticks;
        old.Groups.Add(new HistoryGroup { Dimension = HistoryDimension.Grids, Key = HistoryGroup.AllOtherKey, MainUnits = 100U });
        store.Add(Server, old, Name);

        string folder = Path.Combine(_directory, StateFiles.FolderFor(Server));
        Assert.Empty(Directory.GetFiles(Path.Combine(folder, "blocktypes"), "*.bin"));
        Assert.Empty(Directory.GetFiles(Path.Combine(folder, "others"), "*.bin"));
    }

    // A total of three grids and the rest of the list, as the worker sends it.
    private static HistoryBatch Total(int second, uint rest = 30000U)
    {
        var batch = new HistoryBatch { StartedUtcTicks = s_started.Ticks };
        long units = TimeSpan.FromSeconds(second).Ticks;

        foreach (long key in new[] { 1L, 2L, 3L })
            batch.Groups.Add(new HistoryGroup { UnitsSinceStart = units, Dimension = HistoryDimension.Grids, Key = key, MainUnits = (uint)(key * 10000L) });

        batch.Groups.Add(new HistoryGroup { UnitsSinceStart = units, Dimension = HistoryDimension.Grids, Key = HistoryGroup.AllOtherKey, MainUnits = rest, WorkerUnits = 5000U });
        return batch;
    }

    [Fact]
    public void The_rest_of_a_list_is_never_one_of_its_rows()
    {
        HistoryStore store = NewStore();
        store.Add(Server, Total(0), Name);

        DateTime from = s_started.AddMinutes(-1);
        DateTime to = s_started.AddMinutes(5);

        Assert.Equal(3, store.LatestGroups(Server, HistoryDimension.Grids).Count);
        Assert.Equal(3, store.Groups(Server, HistoryDimension.Grids, from, to).Count);
        Assert.DoesNotContain(store.AllGroups(Server, from, to), row => row.Key == HistoryGroup.AllOtherKey);
        Assert.DoesNotContain(store.SampleGroups(Server, [HistoryDimension.Grids], from, to), row => row.Key == HistoryGroup.AllOtherKey);
        Assert.Equal(3, new HistoryWindows(store).List(Server, HistoryDimension.Grids, from, to).Count);

        // Nor after a Quasar restart, when everything comes from the files.
        HistoryStore restarted = NewStore();
        Assert.Equal(3, restarted.Groups(Server, HistoryDimension.Grids, from, to).Count);
        Assert.DoesNotContain(restarted.AllGroups(Server, from, to), row => row.Name == HistoryStore.AllOtherName);
    }

    [Fact]
    public void The_rest_of_a_list_is_kept_in_a_file_of_its_own()
    {
        NewStore().Add(Server, Total(0), Name);

        StoredGroup rest = Assert.Single(NewStore().Remainders(Server, HistoryDimension.Grids, s_started.AddHours(-1), s_started.AddHours(1)));

        Assert.Equal(HistoryStore.AllOtherName, rest.Name);
        Assert.Equal(HistoryGroup.AllOtherKey, rest.Key);
        Assert.Equal(3f, rest.MainMs, 3);
        Assert.Equal(0.5f, rest.WorkerMs, 3);
        Assert.Null(rest.AllocKb);
        Assert.Empty(NewStore().Remainders(Server, HistoryDimension.BlockTypes, s_started.AddHours(-1), s_started.AddHours(1)));
    }

    private ChartData Chart(HistoryStore store, string view, string id) =>
        new ChartBuilder(store, new ScriptedServers()).Build(view, Server, s_started.AddMinutes(-1), DateTime.UtcNow, HistoryDimension.Grids).Charts.Single(chart => chart.Id == id);

    [Fact]
    public void Stations_and_ships_add_up_to_every_grid_with_concealed_over_them()
    {
        HistoryStore store = NewStore();
        var batch = new HistoryBatch { StartedUtcTicks = s_started.Ticks };
        batch.Census.Add(new HistoryCensus { Grids = 50U, StaticGrids = 20U, ConcealedGrids = 12U });
        store.Add(Server, batch, Name);

        ChartData chart = Chart(store, "world", "gridKinds");

        Assert.True(chart.Stacked);
        Assert.True(chart.Whole);
        Assert.Equal(["Stations", "Ships and other moving grids", "Concealed"], chart.Lines.Select(line => line.Name), StringComparer.Ordinal);
        Assert.Equal(20d, chart.Lines[0].Values[0]);
        Assert.Equal(30d, chart.Lines[1].Values[0]);
        Assert.Equal(12d, chart.Lines[2].Values[0]);
        Assert.True(chart.Lines[2].Overlay);
        Assert.False(chart.Lines[1].Overlay);
    }

    [Fact]
    public void Blocks_by_type_shows_the_ten_biggest_and_the_rest_together_but_not_armor()
    {
        HistoryStore store = NewStore();
        var types = Enumerable.Range(1, 14).Select(i => (100L + i, (uint)(i * 10))).ToList();
        types.Add((HistoryBlockType.SimpleBlocksKey, 5000U));
        types.Add((HistoryBlockType.OtherTypesKey, 7U));
        store.Add(Server, Pass(0, types: [.. types]), Name);

        ChartData chart = Chart(store, "blocktypes", "blockTypes");

        // Armor would flatten every other line, so it's only in the table.
        Assert.Equal(ChartBuilder.BlockTypeLines + 1, chart.Lines.Count);
        Assert.DoesNotContain(chart.Lines, line => line.Name == BlockTypeNames.SimpleBlocks);
        Assert.Equal("Type114", chart.Lines[0].Name);
        Assert.DoesNotContain(chart.Lines, line => line.Name == "Type104");

        // The four smallest types and the worker's own row for types past its table.
        ChartLine others = chart.Lines.Single(line => line.Name == BlockTypeNames.OtherTypes);
        Assert.Equal(10d + 20d + 30d + 40d + 7d, others.Values[0]);

        Assert.True(chart.Whole);
        Assert.Equal("blocks", chart.AxisLabel);
        Assert.Equal(chart.Lines.Count, chart.Lines.Select(line => line.Color).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void The_cost_chart_of_a_list_never_draws_its_rest()
    {
        HistoryStore store = NewStore();
        store.Add(Server, Total(0), Name);

        ChartData chart = Chart(store, "costs", "costs");

        Assert.DoesNotContain(chart.Lines, line => line.Name.Contains(HistoryStore.AllOtherName, StringComparison.Ordinal));
    }

    // Block type rows of one total, and its rest.
    private static HistoryBatch TypeTotal(int second, params (long Key, uint Units)[] rows)
    {
        var batch = new HistoryBatch { StartedUtcTicks = s_started.Ticks };
        long units = TimeSpan.FromSeconds(second).Ticks;

        foreach ((long key, uint mainUnits) in rows)
            batch.Groups.Add(new HistoryGroup { UnitsSinceStart = units, Dimension = HistoryDimension.BlockTypes, Key = key, MainUnits = mainUnits, WorkerUnits = mainUnits / 2U });

        return batch;
    }

    private static string TypeName(HistoryDimension kind, long key) => key == HistoryGroup.AllOtherKey ? throw new InvalidOperationException("The rest was looked up.") : "Type " + key.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void Where_the_time_goes_stacks_every_type_and_the_rest_up_to_all_block_time()
    {
        HistoryStore store = NewStore();
        store.Add(Server, TypeTotal(0, (1L, 20000U), (2L, 10000U), (HistoryGroup.AllOtherKey, 4000U)), TypeName);
        store.Add(Server, TypeTotal(30, (3L, 30000U), (1L, 10000U), (HistoryGroup.AllOtherKey, 2000U)), TypeName);

        ChartData chart = Chart(store, "costtypes", "costTypes");

        Assert.True(chart.Stacked);
        Assert.True(chart.TopFirst);
        Assert.Equal("ms per frame", chart.AxisLabel);
        Assert.Equal(2, chart.Times.Length);

        // Biggest over the range at the top, and the rest last.
        Assert.Equal(["Type 1", "Type 3", "Type 2", ChartBuilder.AllOtherTypes], chart.Lines.Select(line => line.Name), StringComparer.Ordinal);

        // Main and worker time together, so the stack is every block's time: 2 + 1 + 0.4 ms, then 3 + 1 + 0.2 ms, each half again for workers.
        Assert.Equal(3.4d * 1.5d, chart.Lines.Sum(line => line.Values[0]!.Value), 3);
        Assert.Equal(4.2d * 1.5d, chart.Lines.Sum(line => line.Values[1]!.Value), 3);

        // A type missing from a total had no time in it.
        Assert.Equal(0d, chart.Lines.Single(line => line.Name == "Type 3").Values[0]);
        Assert.Equal(chart.Lines.Count, chart.Lines.Select(line => line.Color).Distinct(StringComparer.Ordinal).Count());
        Assert.All(chart.Lines, line => Assert.False(line.Overlay));
    }

    [Fact]
    public void Rank_colours_never_repeat()
    {
        Assert.Equal(500, Enumerable.Range(0, 500).Select(ChartColors.Rank).Distinct(StringComparer.Ordinal).Count());
        Assert.StartsWith(ChartColors.RankPrefix, ChartColors.Rank(3), StringComparison.Ordinal);
    }
}
