using System;
using System.Collections.Generic;
using System.Linq;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Reporting;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>The frame tree in !monitor status and frames, where an indented row reads as part of the row above it.</summary>
public sealed class FrameTreeTests
{
    [Fact]
    public void Players_a_node_couldnt_tell_are_a_dash_and_not_a_number()
    {
        Assert.Equal("12", SpikeReport.Players(12U, 3U));
        Assert.Equal("-", SpikeReport.Players(12U, Census.PlayersUnknown));
    }

    private static List<int> Shown() => SpikeReport.ShownScopes().Select(scope => scope.Id).ToList();

    private static int ParentOf(int id) => ScopeTable.All.First(scope => scope.Id == id).Parent;

    [Fact]
    public void The_parts_of_components_come_straight_after_it_not_under_block_limits()
    {
        List<int> shown = Shown();

        Assert.Equal(shown.IndexOf(Scope.Components) + 1, shown.IndexOf(Scope.Physics));
        Assert.True(shown.IndexOf(Scope.EntitiesOnce) < shown.IndexOf(Scope.Gps));
        Assert.True(shown.IndexOf(Scope.EntitiesOnce) < shown.IndexOf(Scope.BlockLimits));
    }

    [Fact]
    public void Every_row_is_inside_the_nearest_row_above_it_that_is_one_level_up()
    {
        // Walked as the reply prints it: a row's parent is the last row still open above it, or Update at the top.
        var open = new Stack<int>();

        foreach (int id in Shown())
        {
            int parent = ParentOf(id);

            while (open.Count > 0 && open.Peek() != parent)
                open.Pop();

            Assert.True(parent == Scope.Update || open.Count > 0, "Row " + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + " isn't under its parent.");
            open.Push(id);
        }
    }

    [Fact]
    public void Every_part_down_to_the_children_of_components_is_shown_once()
    {
        int[] shown = Shown().ToArray();
        int[] expected = ScopeTable.All
            .Where(scope => scope.Parent == Scope.Update || scope.Parent == Scope.Session || scope.Parent == Scope.Components)
            .Select(scope => scope.Id)
            .ToArray();

        Array.Sort(shown);
        Array.Sort(expected);
        Assert.Equal(expected, shown);
    }
}
