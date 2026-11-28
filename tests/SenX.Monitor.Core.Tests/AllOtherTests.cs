using System;
using System.Collections.Generic;
using System.Linq;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using Xunit;

namespace SenX.Monitor.Core.Tests;

/// <summary>The "All other" row each list of a background total ends with, so its rows add up to its real total.</summary>
public class AllOtherTests
{
    private const int TurnFrames = 10;

    private static readonly int[] s_allSites = SiteGroups.All.SelectMany(group => group.Sites).Distinct().ToArray();

    private readonly byte[] _buffer = new byte[HistoryWriter.MaxBytes];

    public AllOtherTests()
    {
        TestSetup.Reset();
        FrameEngine.Initialize();
        FrameEngine.Start();
        DetailController.TurnFrames = TurnFrames;
        DetailController.ResetCounters();
        DetailController.Configure(s_allSites);
        Calibration.Set(readBiasNanos: 0d, timedCallNanos: 50d);
        Background.Inline = true;
    }

    private static long Raw(long units) => (long)Math.Ceiling(units * (double)Clock.Frequency / Clock.UnitsPerSecond);

    // One grid a frame for a turn, each with one block of its own type.
    private static void RecordGrids(int count, long bytesForFirst = 0L)
    {
        for (int frame = 0; frame < TurnFrames; frame++)
        {
            for (long grid = 1L; grid <= count; grid++)
            {
                long bytes = grid == 1L ? bytesForFirst : 0L;
                ref EntitySlot created = ref Recorder.AddEntity(Site.EntityBefore, Phase.Before, 100_000L + grid, Raw(100L + (grid * 10L)), 0, out bool isCreated, bytes);
                if (!isCreated)
                    continue;

                created.GridId = 5000L + grid;
                created.DefinitionKey = 0x22220000L + (grid << 4);
            }

            Sweep.OnFrame(Clock.Now(), true, false);
            DetailController.OnFrame(true, false, 1000L);
        }
    }

    private static void RunSweep()
    {
        Sweep.MakeDue();
        Sweep.OnFrame(Clock.Now(), false, false);

        for (int i = 0; i < 16 && Sweep.Busy; i++)
            Sweep.OnFrame(Clock.Now(), true, false);

        Assert.False(Sweep.Busy);
    }

    private static List<GroupRecord> RowsSince(long from, GroupDimension dimension)
    {
        var rows = new List<GroupRecord>();

        for (long sequence = from; sequence < Sweep.Rows.Head; sequence++)
        {
            GroupRecord row = default;
            Assert.True(Sweep.Rows.TryCopy(sequence, out row));

            if (row.Dimension == dimension)
                rows.Add(row);
        }

        return rows;
    }

    private static double PerFrameTotal(RollupTable table)
    {
        CaptureResult totals = Sweep.LatestTotals!;
        return totals.PerFrame(table.TotalMainUnits + table.TotalWorkerUnits);
    }

    [Fact]
    public void A_lists_rows_and_its_rest_add_up_to_its_real_total()
    {
        DetailController.SetMode(DetailMode.Everything);
        long from = Sweep.Rows.Head;

        RecordGrids(Sweep.RowsPerDimension + 15);
        RunSweep();

        List<GroupRecord> grids = RowsSince(from, GroupDimension.Grids);
        GroupRecord rest = Assert.Single(grids, row => row.IsAllOther);

        // Each row is rounded down on its own, so the sum can fall short by up to one unit a row.
        double total = PerFrameTotal(Sweep.LatestTotals!.Grids);
        double sum = grids.Sum(row => (double)row.MainUnits + row.WorkerUnits);

        Assert.Equal(Sweep.RowsPerDimension + 1, grids.Count);
        Assert.InRange(sum, total - grids.Count, total);
        Assert.Equal(RollupTable.AllOtherKey, grids[grids.Count - 1].Key);
        Assert.True(rest.MainUnits > 0U);
        Assert.Equal(0L, rest.Representative);
        Assert.Equal(0U, rest.Blocks);

        // Block types are a list too, and every grid here has a type of its own.
        List<GroupRecord> types = RowsSince(from, GroupDimension.BlockTypes);
        Assert.Single(types, row => row.IsAllOther);
        Assert.InRange(types.Sum(row => (double)row.MainUnits + row.WorkerUnits), PerFrameTotal(Sweep.LatestTotals!.BlockTypes) - types.Count, PerFrameTotal(Sweep.LatestTotals!.BlockTypes));
    }

    [Fact]
    public void The_rest_is_exactly_the_rows_left_out()
    {
        DetailController.SetMode(DetailMode.Everything);
        long from = Sweep.Rows.Head;

        RecordGrids(Sweep.RowsPerDimension + 15);
        RunSweep();

        CaptureResult totals = Sweep.LatestTotals!;
        RollupRow[] all = totals.Grids.Top(int.MaxValue);
        double leftOut = totals.PerFrame(all.Skip(Sweep.RowsPerDimension).Sum(row => row.MainUnits));

        GroupRecord rest = Assert.Single(RowsSince(from, GroupDimension.Grids), row => row.IsAllOther);

        Assert.InRange((double)rest.MainUnits, leftOut - 1d, leftOut);
    }

    [Fact]
    public void A_list_with_nothing_left_out_has_no_rest()
    {
        DetailController.SetMode(DetailMode.Everything);
        long from = Sweep.Rows.Head;

        RecordGrids(3);
        RunSweep();

        List<GroupRecord> grids = RowsSince(from, GroupDimension.Grids);

        Assert.Equal(3, grids.Count);
        Assert.DoesNotContain(grids, row => row.IsAllOther);
    }

    [Fact]
    public void The_allocators_a_total_kept_arent_counted_again_in_the_rest()
    {
        Allocations.Enabled = true;
        DetailController.SetMode(DetailMode.Everything);
        ThreadBlocks.ClearAll();
        long from = Sweep.Rows.Head;

        // The first grid is the cheapest, so it's left out by time, but it allocates most, so it's kept as an allocator.
        RecordGrids(Sweep.RowsPerDimension + 15, bytesForFirst: 50_000L);
        RunSweep();

        List<GroupRecord> grids = RowsSince(from, GroupDimension.Grids);
        GroupRecord rest = Assert.Single(grids, row => row.IsAllOther);
        GroupRecord allocator = grids.Single(row => row.AllocBytesPerFrame > 0U && !row.IsAllOther);

        CaptureResult totals = Sweep.LatestTotals!;
        double sum = grids.Sum(row => (double)row.MainUnits + row.WorkerUnits);
        double total = PerFrameTotal(totals.Grids);

        Assert.InRange(sum, total - grids.Count, total);
        Assert.Equal(0U, rest.AllocBytesPerFrame);
        Assert.Equal(50_000U, allocator.AllocBytesPerFrame);
    }

    [Fact]
    public void The_rest_reads_back_through_the_history_reader()
    {
        DetailController.SetMode(DetailMode.Everything);
        long from = Sweep.Rows.Head;

        RecordGrids(Sweep.RowsPerDimension + 5);
        RunSweep();

        GroupRecord expected = Assert.Single(RowsSince(from, GroupDimension.Grids), row => row.IsAllOther);

        {
            int length = HistoryWriter.Write(FrameEngine.Rollups.Head, Census.Rows.Head, Census.DetailSequence, _buffer, from, fromBlockTypes: Census.TypeRows.Head);
            HistoryBatch batch = HistoryReader.Read(_buffer.Take(length).ToArray())!;

            HistoryGroup rest = Assert.Single(batch.Groups, row => row.Dimension == HistoryDimension.Grids && row.IsAllOther);

            Assert.Equal(HistoryGroup.AllOtherKey, rest.Key);
            Assert.Equal(expected.MainUnits, rest.MainUnits);
            Assert.Equal(Sweep.RowsPerDimension, batch.Groups.Count(row => row.Dimension == HistoryDimension.Grids && !row.IsAllOther));
        }
    }

    [Fact]
    public void The_reserved_key_matches_the_readers()
    {
        Assert.Equal(HistoryGroup.AllOtherKey, RollupTable.AllOtherKey);
    }

    [Fact]
    public void A_real_row_can_never_take_the_reserved_key()
    {
        var table = new RollupTable(16);
        table.Add(RollupTable.AllOtherKey, 10L, 0L, 1L, 0U, 0L);

        RollupRow row = Assert.Single(table.Top(5));

        Assert.NotEqual(RollupTable.AllOtherKey, row.Key);
        Assert.Equal(10L, row.MainUnits);
    }

    [Fact]
    public void A_tables_total_has_the_time_that_found_no_row()
    {
        var table = new RollupTable(16);

        for (long key = 1L; key <= 40L; key++)
            table.Add(key, 10L, 5L, 1L, 0U, 0L, 2L);

        Assert.True(table.LostUnits > 0L);
        Assert.Equal(400L, table.TotalMainUnits);
        Assert.Equal(200L, table.TotalWorkerUnits);
        Assert.Equal(40L, table.TotalCalls);
        Assert.Equal(80L, table.TotalAllocBytes);

        table.Clear();

        Assert.Equal(0L, table.TotalMainUnits);
    }

    [Fact]
    public void Thread_jumps_never_read_as_the_rest_of_a_list()
    {
        var jump = new GroupRecord { Dimension = GroupDimension.ThreadJumps, Key = RollupTable.AllOtherKey };
        var rest = new GroupRecord { Dimension = GroupDimension.Grids, Key = RollupTable.AllOtherKey };

        Assert.False(jump.IsAllOther);
        Assert.True(rest.IsAllOther);
    }
}
