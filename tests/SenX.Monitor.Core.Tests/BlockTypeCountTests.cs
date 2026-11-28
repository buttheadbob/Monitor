using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using Xunit;

namespace SenX.Monitor.Core.Tests;

/// <summary>Block counts by type: counted inside the census's visit of each grid, and sent to Quasar a row per type.</summary>
public class BlockTypeCountTests
{
    private const long Assembler = 0x7F0000001000L;
    private const long Refinery = 0x7F0000002000L;
    private const long Turret = 0x7F0000003000L;

    private readonly byte[] _buffer = new byte[HistoryWriter.MaxBytes];

    public BlockTypeCountTests()
    {
        TestSetup.Reset();
        FrameEngine.Initialize();
        FrameEngine.Start();
        TypedWorld.Reset();
    }

    // Grids with the counts the game keeps on each one, by type.
    private readonly struct TypedWorld : ICensusSource
    {
        public static List<(int Blocks, bool Concealed, (long Type, int Count)[] Types)> Grids = new();
        public static int NewTypes;

        public int Snapshot() => Grids.Count;

        public void Visit(int index)
        {
            (int blocks, bool concealed, (long Type, int Count)[] types) = Grids[index];
            Census.AddGrid(100L, blocks, blocks, concealed, gridId: 1000L + index);

            foreach ((long type, int count) in types)
            {
                if (Census.AddBlockType(type, count))
                    NewTypes++;
            }
        }

        public void Finish()
        {
        }

        public static void Reset()
        {
            Grids = new List<(int, bool, (long, int)[])>();
            NewTypes = 0;
        }
    }

    private static void Pass()
    {
        var world = default(TypedWorld);
        Census.MakeDue();
        Census.Step(ref world, paused: false);

        for (int i = 0; i < 100_000 && Census.Walking; i++)
            Census.Step(ref world, paused: false);

        Assert.False(Census.Walking);
    }

    // The rows of the latest whole pass, by key.
    private static Dictionary<long, uint> LatestTypes()
    {
        CensusRecord census = default;
        Assert.True(Census.Rows.TryCopy(Census.Rows.Head - 1L, out census));

        var rows = new Dictionary<long, uint>();
        BlockTypeRecord row = default;

        for (long sequence = Census.WholeTypeRows - 1L; sequence >= Census.TypeRows.Oldest; sequence--)
        {
            if (!Census.TypeRows.TryCopy(sequence, out row) || row.UnitsSinceStart != census.UnitsSinceStart)
                break;

            rows.Add(row.Key, row.Blocks);
        }

        return rows;
    }

    [Fact]
    public void Counts_add_up_across_grids_and_armor_is_what_the_types_leave()
    {
        TypedWorld.Grids.Add((10, false, new[] { (Assembler, 3), (Refinery, 2) }));
        TypedWorld.Grids.Add((20, false, new[] { (Assembler, 5) }));

        Pass();
        Dictionary<long, uint> rows = LatestTypes();

        Assert.Equal(8U, rows[Assembler]);
        Assert.Equal(2U, rows[Refinery]);
        Assert.Equal(20U, rows[Census.SimpleBlocksKey]);
        Assert.False(rows.ContainsKey(Census.OtherTypesKey));
        Assert.Equal(30U, (uint)rows.Values.Sum(blocks => blocks));
    }

    [Fact]
    public void Concealed_grids_count_too()
    {
        TypedWorld.Grids.Add((10, true, new[] { (Turret, 4) }));

        Pass();

        Assert.Equal(4U, LatestTypes()[Turret]);
    }

    [Fact]
    public void Types_past_the_table_share_one_row_and_the_total_stays_right()
    {
        var types = Enumerable.Range(0, Census.MaxBlockTypes + 10).Select(i => (0x7F0000100000L + (i * 0x100L), 1)).ToArray();
        TypedWorld.Grids.Add((types.Length + 5, false, types));

        Pass();
        Dictionary<long, uint> rows = LatestTypes();

        Assert.Equal(Census.MaxBlockTypes, Census.BlockTypesCounted);
        Assert.Equal(10U, rows[Census.OtherTypesKey]);
        Assert.Equal(5U, rows[Census.SimpleBlocksKey]);
        Assert.Equal((uint)(types.Length + 5), (uint)rows.Values.Sum(blocks => blocks));
    }

    [Fact]
    public void A_type_is_new_only_once_so_its_name_is_made_once()
    {
        TypedWorld.Grids.Add((10, false, new[] { (Assembler, 1) }));
        TypedWorld.Grids.Add((10, false, new[] { (Assembler, 1), (Refinery, 1) }));

        Pass();
        Pass();
        Pass();

        Assert.Equal(2, TypedWorld.NewTypes);
    }

    [Fact]
    public void A_type_that_has_gone_has_no_row_and_counts_start_again_each_pass()
    {
        TypedWorld.Grids.Add((10, false, new[] { (Assembler, 3), (Refinery, 2) }));
        Pass();

        TypedWorld.Grids[0] = (10, false, new[] { (Assembler, 3) });
        Pass();
        Dictionary<long, uint> rows = LatestTypes();

        Assert.Equal(3U, rows[Assembler]);
        Assert.False(rows.ContainsKey(Refinery));
    }

    [Fact]
    public void A_count_of_zero_or_less_is_left_out()
    {
        TypedWorld.Grids.Add((10, false, new[] { (Assembler, 0), (Refinery, -2) }));

        Pass();
        Dictionary<long, uint> rows = LatestTypes();

        Assert.False(rows.ContainsKey(Assembler));
        Assert.False(rows.ContainsKey(Refinery));
        Assert.Equal(10U, rows[Census.SimpleBlocksKey]);
        Assert.Equal(0, TypedWorld.NewTypes);
    }

    [Fact]
    public void More_counted_than_a_grid_has_never_makes_armor_go_below_zero()
    {
        TypedWorld.Grids.Add((2, false, new[] { (Assembler, 5) }));

        Pass();

        Assert.False(LatestTypes().ContainsKey(Census.SimpleBlocksKey));
    }

    [Fact]
    public void Counting_allocates_nothing()
    {
        // About thirty types a grid, as a busy base has.
        var types = Enumerable.Range(0, 30).Select(i => (0x7F0000200000L + (i * 0x100L), 2)).ToArray();
        for (int grid = 0; grid < 50; grid++)
            TypedWorld.Grids.Add((100, false, types));

        Pass();

        long bytes = Allocation.Measure(() =>
        {
            var world = default(TypedWorld);
            for (int i = 0; i < 20; i++)
            {
                Census.MakeDue();
                Census.Step(ref world, paused: false);

                for (int step = 0; step < 1000 && Census.Walking; step++)
                    Census.Step(ref world, paused: false);
            }
        });

        Assert.Equal(0L, bytes);
    }

    [Fact]
    public void The_shared_rows_have_the_keys_the_reader_names()
    {
        Assert.Equal(HistoryBlockType.SimpleBlocksKey, Census.SimpleBlocksKey);
        Assert.Equal(HistoryBlockType.OtherTypesKey, Census.OtherTypesKey);
    }

    [Theory]
    [InlineData("UnitsSinceStart", 0)]
    [InlineData("Key", 2)]
    [InlineData("Blocks", 4)]
    [InlineData("Unused", 5)]
    public void Block_type_fields_are_in_the_columns_the_reader_expects(string field, int column)
    {
        Assert.Equal(column * sizeof(uint), (int)Marshal.OffsetOf<BlockTypeRecord>(field));
        Assert.Equal(6 * sizeof(uint), Marshal.SizeOf<BlockTypeRecord>());
    }

    [Fact]
    public void Block_types_survive_the_trip_with_the_time_of_their_pass()
    {
        long from = Census.TypeRows.Head;
        TypedWorld.Grids.Add((10, false, new[] { (Assembler, 3) }));
        Pass();

        HistoryBatch batch = Pull(from);
        CensusRecord census = default;
        Assert.True(Census.Rows.TryCopy(Census.Rows.Head - 1L, out census));
        long passTime = census.UnitsSinceStart;

        Assert.Equal(2, batch.BlockTypes.Count);
        Assert.All(batch.BlockTypes, row => Assert.Equal(passTime, row.UnitsSinceStart));

        HistoryBlockType assembler = batch.BlockTypes.Single(row => row.Key == Assembler);
        Assert.Equal(3U, assembler.Blocks);
        Assert.False(assembler.IsShared);
        Assert.Equal(from, batch.BlockTypeFirst);
        Assert.Equal(Census.TypeRows.Head, batch.BlockTypeHead);
        Assert.Equal(batch.BlockTypeHead, batch.NextBlockTypes);

        HistoryBlockType armor = batch.BlockTypes.Single(row => row.IsShared);
        Assert.Equal(HistoryBlockType.SimpleBlocksKey, armor.Key);
        Assert.Equal(7U, armor.Blocks);
    }

    [Fact]
    public void A_pull_carries_on_where_the_last_one_stopped()
    {
        long from = Census.TypeRows.Head;
        TypedWorld.Grids.Add((10, false, new[] { (Assembler, 3) }));
        Pass();

        HistoryBatch first = Pull(from);
        Pass();
        HistoryBatch second = Pull(first.NextBlockTypes);

        Assert.Equal(2, first.BlockTypes.Count);
        Assert.Equal(2, second.BlockTypes.Count);
        Assert.Equal(first.NextBlockTypes, second.BlockTypeFirst);
    }

    [Fact]
    public void A_pass_still_being_written_isnt_sent()
    {
        long whole = Census.WholeTypeRows;

        Census.TypeRows.Reserve() = new BlockTypeRecord { Key = Assembler, Blocks = 1U };
        Census.TypeRows.Commit();

        HistoryBatch batch = Pull(whole);

        Assert.Empty(batch.BlockTypes);
        Assert.Equal(whole, batch.BlockTypeHead);
    }

    private HistoryBatch Pull(long fromBlockTypes)
    {
        {
            int length = HistoryWriter.Write(FrameEngine.Rollups.Head, Census.Rows.Head, Census.DetailSequence, _buffer, Sweep.Rows.Head, fromBlockTypes: fromBlockTypes);
            HistoryBatch? batch = HistoryReader.Read(_buffer.Take(length).ToArray());
            Assert.NotNull(batch);
            return batch!;
        }
    }
}
