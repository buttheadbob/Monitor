using System;
using System.Collections.Generic;
using System.Linq;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Reporting;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>The row with the rest of a list is for charts that add a list up. Nothing on the worker that lists rows shows it.</summary>
public sealed class AllOtherReadersTests
{
    public AllOtherReadersTests()
    {
        MonitorCore.Initialize();
        FrameEngine.Start();
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.AddMinutes(-5).Ticks;
    }

    // A total of one grid and the rest of the grids list.
    private static long WriteTotalWithRest(long grid)
    {
        long since = FrameEngine.UnitsSinceStart(Clock.Now());

        Sweep.WriteForTests(
            new GroupRecord { UnitsSinceStart = since, Dimension = GroupDimension.Grids, Key = grid, Representative = grid, MainUnits = 500U },
            new GroupRecord { UnitsSinceStart = since, Dimension = GroupDimension.Grids, Key = RollupTable.AllOtherKey, MainUnits = 300U });

        return since;
    }

    [Fact]
    public void The_latest_total_for_chat_and_mine_leaves_the_rest_out()
    {
        long since = WriteTotalWithRest(9201L);

        List<GroupRecord>? grids = LagReport.LatestSweep(GroupDimension.Grids, out long latest);

        Assert.Equal(since, latest);
        Assert.Equal(9201L, Assert.Single(grids!).Key);
    }

    [Fact]
    public void Plugin_samples_leave_the_rest_out()
    {
        long since = WriteTotalWithRest(9202L);

        List<List<GroupRecord>> sweeps = ServerApi.ReadSweeps(since, since, new HashSet<long> { since });

        GroupRecord row = Assert.Single(Assert.Single(sweeps));
        Assert.Equal(9202L, row.Key);
    }

    [Fact]
    public void Plugin_lists_over_a_range_leave_the_rest_out()
    {
        long since = WriteTotalWithRest(9203L);
        var totals = new Dictionary<uint, Dictionary<long, ServerApi.Totals>>();
        var sweeps = new Dictionary<uint, HashSet<long>>();

        ServerApi.ReadGroups(since, since, totals, sweeps);

        Assert.Equal(9203L, Assert.Single(totals[(uint)GroupDimension.Grids]).Key);
    }

    [Fact]
    public void A_row_over_time_is_never_the_rest()
    {
        long since = WriteTotalWithRest(9204L);

        Dictionary<long, long> keys = ServerApi.ReadKeys(HistoryDimension.Grids, since, since);

        Assert.Equal(9204L, Assert.Single(keys).Key);
        Assert.Empty(ServerApi.ReadCostPoints(HistoryDimension.Grids, since, since, new HashSet<long> { RollupTable.AllOtherKey }));
    }

    [Fact]
    public void A_name_asked_for_the_rest_needs_no_game()
    {
        Assert.Equal("All other", LagReport.NameFor(HistoryDimension.Grids, RollupTable.AllOtherKey, 0L));
    }
}
