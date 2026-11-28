using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using Xunit;

namespace SenX.Monitor.Core.Tests;

/// <summary>The Advanced "Who allocates" measurement in Core: the reading, the recorder, background totals and the history format.</summary>
public class WhoAllocatesTests
{
    private static readonly string[] WordsAlloc = { "--alloc" };
    private static readonly string[] WordsFactionSpacePiratesTop3 = { "--faction=Space", "Pirates", "--top=3" };
    private static readonly string[] WordsSecs5Five = { "--secs=5", "five" };

    private const int TurnFrames = 10;
    private const int SomeSite = 11;

    private static readonly int[] s_allSites = SiteGroups.All.SelectMany(group => group.Sites).Distinct().ToArray();

    private readonly byte[] _buffer = new byte[HistoryWriter.MaxBytes];

    public WhoAllocatesTests()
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

    private static void Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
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

            // The rest of a list is a row of its own, which tests of the list leave out.
            if (row.Dimension == dimension && !row.IsAllOther)
                rows.Add(row);
        }

        return rows;
    }

    // One grid a frame for a turn, each grid's block costing its own time and allocating its own bytes.
    private static void RecordGrids(params (long Grid, long Units, long Bytes)[] grids)
    {
        for (int frame = 0; frame < TurnFrames; frame++)
        {
            foreach ((long grid, long units, long bytes) in grids)
            {
                ref EntitySlot created = ref Recorder.AddEntity(Site.EntityBefore, Phase.Before, grid, Raw(units), 0, out bool isCreated, bytes);
                if (isCreated)
                    created.GridId = grid;
            }

            Frames(1);
        }
    }

    [Fact]
    public void Off_it_reads_nothing_and_reports_nothing()
    {
        Allocations.Enabled = false;

        long before = Allocations.Before();
        byte[] garbage = new byte[4096];

        Assert.True(before < 0L);
        Assert.Equal(0L, Allocations.Since(before));
        GC.KeepAlive(garbage);
    }

    [Fact]
    public void On_it_sees_what_a_call_allocates()
    {
        Allocations.Enabled = true;

        long before = Allocations.Before();
        byte[] garbage = new byte[4096];
        long allocated = Allocations.Since(before);

        Assert.True(before >= 0L);
        Assert.True(allocated >= 4096L, $"Measured {allocated.ToString(CultureInfo.InvariantCulture)} bytes.");
        GC.KeepAlive(garbage);
    }

    [Fact]
    public void A_call_that_allocates_nothing_reads_zero()
    {
        Allocations.Enabled = true;
        long sink = 0L;

        long before = Allocations.Before();
        for (int i = 0; i < 1000; i++)
            sink += i;

        Assert.Equal(0L, Allocations.Since(before));
        GC.KeepAlive(sink);
    }

    [Fact]
    public void Switching_it_part_way_through_a_period_marks_the_period_as_not_measured()
    {
        Allocations.Enabled = true;
        Allocations.StartPeriod();
        Assert.True(Allocations.MeasuredWholePeriod);

        Allocations.Enabled = false;
        Allocations.Enabled = true;
        Assert.False(Allocations.MeasuredWholePeriod);

        Allocations.StartPeriod();
        Assert.True(Allocations.MeasuredWholePeriod);

        Allocations.Enabled = false;
        Allocations.StartPeriod();
        Assert.False(Allocations.MeasuredWholePeriod);
    }

    [Fact]
    public void Setting_it_to_what_it_already_is_doesnt_spoil_the_period()
    {
        Allocations.Enabled = true;
        Allocations.StartPeriod();

        Allocations.Enabled = true;

        Assert.True(Allocations.MeasuredWholePeriod);
    }

    [Fact]
    public void The_recorder_adds_bytes_scaled_by_the_sample_shift()
    {
        Recorder.AddEntity(SomeSite, Phase.Before, 42L, 100L, 2, out _, allocatedBytes: 1000L);
        Recorder.AddEntity(SomeSite, Phase.After, 42L, 100L, 2, out _, allocatedBytes: 500L);
        Recorder.AddKey(SomeSite, 7L, 100L, 1, allocatedBytes: 300L);

        ThreadBlock block = ThreadBlocks.Current()!;

        Assert.Equal(6000L, EntityBytes(block, 42L));
        Assert.Equal(600L, block.Keys.At(block.Keys.Claim(7L, out _)).AllocBytes);
    }

    [Fact]
    public void A_script_s_bytes_arent_added_again_to_its_block()
    {
        Recorder.AddEntity(SomeSite, Phase.Before, 42L, 100L, 0, out _, allocatedBytes: 1000L);
        Recorder.AddEntity(SomeSite, Phase.Other, 42L, 100L, 0, out _, allocatedBytes: 400L);

        Assert.Equal(1000L, EntityBytes(ThreadBlocks.Current()!, 42L));
        Assert.Equal(400L, EntityBytes(ThreadBlocks.Current()!, EntityKeys.Script(42L)));
    }

    [Fact]
    public void Turning_it_off_while_its_memory_is_being_readied_always_leaves_it_off()
    {
        // The pool thread that readies the memory decides to start measuring while the setting is turned off on
        // another thread. Whichever order they land in, off has to win. Many rounds, to give each order its chance.
        for (int round = 0; round < 20_000; round++)
        {
            Allocations.Enabled = true;
            using var go = new ManualResetEventSlim();
            var readier = new Thread(() =>
            {
                go.Wait();
                Allocations.DetailMemoryReady();
            });

            readier.Start();
            go.Set();
            Allocations.Enabled = false;
            readier.Join();

            Assert.False(Allocations.Measuring, "Round " + round.ToString(CultureInfo.InvariantCulture) + " left it measuring.");
        }
    }

    [Fact]
    public void Turning_it_on_while_its_memory_is_being_readied_always_ends_measuring()
    {
        for (int round = 0; round < 2_000; round++)
        {
            Allocations.Enabled = false;
            using var go = new ManualResetEventSlim();
            var readier = new Thread(() =>
            {
                go.Wait();
                Allocations.DetailMemoryReady();
            });

            readier.Start();
            go.Set();
            Allocations.Enabled = true;
            readier.Join();

            Assert.True(Allocations.Measuring);
        }
    }

    private static long EntityBytes(ThreadBlock block, long id) => block.EntityAlloc![block.Entities.Claim(id, out _)];

    [Fact]
    public void A_failed_try_for_its_memory_reads_as_a_fault_only_until_a_later_try_works()
    {
        Allocations.Enabled = false;
        Exception? before = Allocations.Fault;
        ThreadBlocks.ForgetAllocationTablesForTests();
        // On a server it's out of memory, most likely, but any failure is handled the same way, so the test throws its
        // own: the runtime keeps OutOfMemoryException for itself.
        var noRoom = new InvalidOperationException("No room for the tables.");
        Allocations.AddTablesForTests = () => throw noRoom;

        try
        {
            // Turning it on tries on a pool thread, which fails: on, but nothing measured, and the reason kept.
            Allocations.Enabled = true;
            Assert.True(SpinWait.SpinUntil(() => Allocations.Fault is { } fault && !ReferenceEquals(fault, before), TimeSpan.FromSeconds(10)));
            Assert.True(Allocations.Enabled);
            Assert.False(Allocations.Measuring);
            Assert.Same(noRoom, Allocations.Fault);

            // Off and on tries again. This time it works, so it measures, and nothing says it failed.
            Allocations.AddTablesForTests = null;
            Allocations.Enabled = false;
            Allocations.Enabled = true;
            Assert.True(SpinWait.SpinUntil(() => Allocations.Measuring, TimeSpan.FromSeconds(10)));
            Assert.True(ThreadBlocks.AllocationsReady);
            Assert.Null(Allocations.Fault);
        }
        finally
        {
            Allocations.AddTablesForTests = null;
            ThreadBlocks.AddAllocationTables();
            Allocations.Enabled = false;
        }
    }

    [Fact]
    public void The_entity_bytes_table_is_cleared_with_the_rest()
    {
        Recorder.AddEntity(SomeSite, Phase.Before, 42L, 100L, 0, out _, allocatedBytes: 1000L);
        ThreadBlock block = ThreadBlocks.Current()!;
        int index = block.Entities.Claim(42L, out _);

        ThreadBlocks.ClearAll();

        Assert.Equal(0L, block.EntityAlloc![index]);
    }

    [Fact]
    public void A_background_total_keeps_bytes_per_frame_when_it_was_on()
    {
        Allocations.Enabled = true;
        DetailController.SetMode(DetailMode.Everything);
        ThreadBlocks.ClearAll();
        long from = Sweep.Rows.Head;

        RecordGrids((1001L, 100L, 2048L));
        RunSweep();

        GroupRecord row = Assert.Single(RowsSince(from, GroupDimension.Grids));
        Assert.Equal(2048U, row.AllocBytesPerFrame);
    }

    [Fact]
    public void A_background_total_says_not_measured_when_it_was_off()
    {
        DetailController.SetMode(DetailMode.Everything);
        ThreadBlocks.ClearAll();
        long from = Sweep.Rows.Head;

        RecordGrids((1001L, 100L, 2048L));
        RunSweep();

        GroupRecord row = Assert.Single(RowsSince(from, GroupDimension.Grids));
        Assert.Null(row.AllocBytesPerFrame);
        Assert.Equal(0U, row.AllocStored);
    }

    [Fact]
    public void A_total_measured_but_with_nothing_allocated_reads_zero_not_unmeasured()
    {
        Allocations.Enabled = true;
        DetailController.SetMode(DetailMode.Everything);
        ThreadBlocks.ClearAll();
        long from = Sweep.Rows.Head;

        RecordGrids((1001L, 100L, 0L));
        RunSweep();

        Assert.Equal(0U, Assert.Single(RowsSince(from, GroupDimension.Grids)).AllocBytesPerFrame);
    }

    [Fact]
    public void A_total_switched_on_part_way_says_not_measured()
    {
        DetailController.SetMode(DetailMode.Everything);
        ThreadBlocks.ClearAll();
        long from = Sweep.Rows.Head;

        RecordGrids((1001L, 100L, 0L));
        Allocations.Enabled = true;
        RecordGrids((1001L, 100L, 2048L));
        RunSweep();

        Assert.Null(Assert.Single(RowsSince(from, GroupDimension.Grids)).AllocBytesPerFrame);
    }

    [Fact]
    public void A_quick_grid_that_allocates_most_is_kept_beside_the_top_by_time()
    {
        Allocations.Enabled = true;
        DetailController.SetMode(DetailMode.Everything);
        ThreadBlocks.ClearAll();
        long from = Sweep.Rows.Head;

        var grids = new List<(long, long, long)>();
        for (long grid = 1L; grid <= Sweep.RowsPerDimension + 10L; grid++)
            grids.Add((5000L + grid, 100L + grid, 0L));

        const long quick = 9999L;
        grids.Add((quick, 1L, 50_000L));

        RecordGrids(grids.ToArray());
        RunSweep();

        List<GroupRecord> rows = RowsSince(from, GroupDimension.Grids);

        Assert.Equal(Sweep.RowsPerDimension + 1, rows.Count);
        Assert.DoesNotContain(rows.Take(Sweep.RowsPerDimension), row => row.Key == quick);
        Assert.Equal(quick, rows[Sweep.RowsPerDimension].Key);
        Assert.Equal(50_000U, rows[Sweep.RowsPerDimension].AllocBytesPerFrame);
    }

    [Fact]
    public void An_allocator_already_in_the_top_by_time_isn_t_written_twice()
    {
        Allocations.Enabled = true;
        DetailController.SetMode(DetailMode.Everything);
        ThreadBlocks.ClearAll();
        long from = Sweep.Rows.Head;

        RecordGrids((1001L, 500L, 50_000L), (1002L, 100L, 10L));
        RunSweep();

        Assert.Equal(2, RowsSince(from, GroupDimension.Grids).Count);
    }

    [Fact]
    public void Nothing_extra_is_kept_when_it_is_off()
    {
        DetailController.SetMode(DetailMode.Everything);
        ThreadBlocks.ClearAll();
        long from = Sweep.Rows.Head;

        var grids = new List<(long, long, long)>();
        for (long grid = 1L; grid <= Sweep.RowsPerDimension + 10L; grid++)
            grids.Add((5000L + grid, 100L + grid, 1000L * grid));

        RecordGrids(grids.ToArray());
        RunSweep();

        Assert.Equal(Sweep.RowsPerDimension, RowsSince(from, GroupDimension.Grids).Count);
    }

    [Fact]
    public void The_history_reader_gets_bytes_per_frame_and_tells_unmeasured_apart()
    {
        DetailController.SetMode(DetailMode.Everything);
        ThreadBlocks.ClearAll();
        long from = Sweep.Rows.Head;

        RecordGrids((1001L, 100L, 2048L));
        RunSweep();

        Allocations.Enabled = true;
        ThreadBlocks.ClearAll();
        RecordGrids((1001L, 100L, 2048L));
        RunSweep();

        {
            int length = HistoryWriter.Write(FrameEngine.Rollups.Head, Census.Rows.Head, 0L, _buffer, from, fromBlockTypes: Census.TypeRows.Head);
            HistoryBatch batch = HistoryReader.Read(_buffer.Take(length).ToArray())!;

            List<HistoryGroup> grids = batch.Groups.Where(row => row.Dimension == HistoryDimension.Grids).ToList();

            Assert.Equal(2, grids.Count);
            Assert.Null(grids[0].AllocBytesPerFrame);
            Assert.Equal(2048U, grids[1].AllocBytesPerFrame);
        }
    }

    [Theory]
    [InlineData("--alloc")]
    [InlineData("--allocs")]
    public void The_alloc_option_is_read(string word)
    {
        CaptureArgs args = CaptureArgs.Parse(new[] { word }, out string? error)!;

        Assert.Null(error);
        Assert.True(args.Alloc);
        Assert.Null(args.ProblemWith(CaptureOptions.Alloc));
    }

    [Fact]
    public void The_alloc_option_is_refused_where_rows_can_t_be_ranked_by_it()
    {
        CaptureArgs args = CaptureArgs.Parse(WordsAlloc, out _)!;

        Assert.Equal(
            "--alloc works with grids, blocktypes, blocks, players, factions, scripts, session, entities, logic, callbacks and mods.",
            args.ProblemWith(CaptureOptions.Filters));
    }

    [Theory]
    [InlineData("Player One", new[] { "--player=Player", "One" })]
    [InlineData("Player One", new[] { "--player=\"Player", "One\"" })]
    [InlineData("Big Old Name", new[] { "--player=Big", "Old", "Name", "--secs=5" })]
    public void A_player_name_with_spaces_is_read_whole(string expected, string[] words)
    {
        CaptureArgs? args = CaptureArgs.Parse(words, out string? error);

        Assert.Null(error);
        Assert.Equal(expected, args!.Player);
    }

    [Fact]
    public void A_faction_name_with_spaces_is_read_whole_and_later_options_still_count()
    {
        CaptureArgs args = CaptureArgs.Parse(WordsFactionSpacePiratesTop3, out string? error)!;

        Assert.Null(error);
        Assert.Equal("Space Pirates", args.Faction);
        Assert.Equal(3, args.Top);
    }

    [Fact]
    public void A_stray_word_says_how_options_are_written()
    {
        Assert.Null(CaptureArgs.Parse(WordsSecs5Five, out string? error));
        Assert.Equal("'five' isn't an option. Options start with --, for example --secs=30.", error);
    }
}
