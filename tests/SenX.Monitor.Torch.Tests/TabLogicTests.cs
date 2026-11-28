using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SenX.Monitor.Core;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using SenX.Monitor.Torch.Ui.Tabs;
using Xunit;

namespace SenX.Monitor.Torch.Tests;

public class TreeTotalsTests
{
    private static readonly int s_length = TreeShape.All.Length + 1;

    [Fact]
    public void With_Not_running_off_there_is_no_row_for_it_and_no_NaN()
    {
        // History stores NaN for an Advanced part in a second its setting was off, which is the default.
        List<HistoryPoint> points = Points(60, notRunning: float.NaN, waiting: float.NaN);

        (double[] Totals, double[] FrameOf) totals = TreeAverages.Average(points);
        List<TreeLine> lines = TreeTotals.Lines(totals, new HashSet<int>());

        Assert.NotEmpty(lines);
        Assert.DoesNotContain(lines, line => line.Id == HistoryScopes.NotRunning || line.Id == HistoryScopes.WaitingForCore);
        Assert.DoesNotContain(lines, line => IsNaN(line.TotalMs) || IsNaN(line.SelfMs) || IsNaN(line.Share));
    }

    [Fact]
    public void An_Advanced_part_averages_over_the_seconds_that_measured_it()
    {
        // Turned on half way: 30 seconds unmeasured, then 30 at 2 ms, of which 0.5 ms waiting for a core.
        List<HistoryPoint> points = Points(30, notRunning: float.NaN, waiting: float.NaN);
        points.AddRange(Points(30, notRunning: 2f, waiting: 0.5f));

        (double[] Totals, double[] FrameOf) totals = TreeAverages.Average(points);
        List<TreeLine> lines = TreeTotals.Lines(totals, new HashSet<int>());

        TreeLine notRunning = Assert.Single(lines, line => line.Id == HistoryScopes.NotRunning);
        TreeLine waiting = Assert.Single(lines, line => line.Id == HistoryScopes.WaitingForCore);

        Assert.Equal(2d, notRunning.TotalMs!.Value, 6);
        Assert.Equal(1.5d, notRunning.SelfMs!.Value, 6);
        Assert.Equal(25d, notRunning.Share!.Value, 6);
        Assert.Equal(0.5d, waiting.TotalMs!.Value, 6);

        // The frame's own parts still average over every point.
        Assert.Equal(8d, totals.Totals[TreeShape.Frame], 6);
    }

    [Fact]
    public void A_part_under_a_measured_one_that_wasnt_measured_shows_as_not_available()
    {
        List<HistoryPoint> points = Points(10, notRunning: 1f, waiting: float.NaN);

        List<TreeLine> lines = TreeTotals.Lines(TreeAverages.Average(points), new HashSet<int>());

        TreeLine waiting = Assert.Single(lines, line => line.Id == HistoryScopes.WaitingForCore);
        Assert.Null(waiting.TotalMs);
        Assert.Null(waiting.SelfMs);
        Assert.Null(waiting.Share);

        TreeLine notRunning = Assert.Single(lines, line => line.Id == HistoryScopes.NotRunning);
        Assert.Equal(1d, notRunning.SelfMs!.Value, 6);
    }

    [Fact]
    public void A_closed_part_hides_what_is_inside_it()
    {
        List<HistoryPoint> points = Points(10, notRunning: 1f, waiting: 0.5f);

        List<TreeLine> lines = TreeTotals.Lines(TreeAverages.Average(points), new HashSet<int> { HistoryScopes.NotRunning });

        Assert.Contains(lines, line => line.Id == HistoryScopes.NotRunning);
        Assert.DoesNotContain(lines, line => line.Id == HistoryScopes.WaitingForCore);
    }

    [Fact]
    public void History_from_before_the_Advanced_parts_existed_shows_no_row_for_them()
    {
        // The version before kept 43 parts, so its points stop just before Not running.
        List<HistoryPoint> points = OldPoints(30);
        points.AddRange(Points(30, notRunning: float.NaN, waiting: float.NaN));

        (double[] Totals, double[] FrameOf) totals = TreeAverages.Average(points);
        List<TreeLine> lines = TreeTotals.Lines(totals, new HashSet<int>());

        Assert.True(double.IsNaN(totals.Totals[HistoryScopes.NotRunning]));
        Assert.True(double.IsNaN(totals.Totals[HistoryScopes.WaitingForCore]));
        Assert.DoesNotContain(lines, line => line.Id == HistoryScopes.NotRunning || line.Id == HistoryScopes.WaitingForCore);

        // Only old points: still nothing for them.
        Assert.True(double.IsNaN(TreeAverages.Average(OldPoints(10)).Totals[HistoryScopes.NotRunning]));
    }

    [Fact]
    public void An_Advanced_part_averages_only_over_the_new_points_that_measured_it()
    {
        // Half the range is from the version before, which didn't measure it, and half is at 2 ms, 0.5 ms waiting.
        List<HistoryPoint> points = OldPoints(30);
        points.AddRange(Points(30, notRunning: 2f, waiting: 0.5f));

        List<TreeLine> lines = TreeTotals.Lines(TreeAverages.Average(points), new HashSet<int>());

        Assert.Equal(2d, Assert.Single(lines, line => line.Id == HistoryScopes.NotRunning).TotalMs!.Value, 6);
        Assert.Equal(0.5d, Assert.Single(lines, line => line.Id == HistoryScopes.WaitingForCore).TotalMs!.Value, 6);
    }

    [Fact]
    public void A_part_that_isnt_Advanced_counts_as_nothing_in_a_point_that_doesnt_have_it()
    {
        const int last = HistoryScopes.NotRunning - 1;
        List<HistoryPoint> points = OldPoints(10);
        points.AddRange(Points(10, notRunning: float.NaN, waiting: float.NaN));

        // Cut to just before the last of the frame's own parts, which then averages over every point.
        foreach (HistoryPoint point in points.Take(10))
            point.Scopes = point.Scopes.Take(last).ToArray();

        foreach (HistoryPoint point in points.Skip(10))
            point.Scopes[last] = 4f;

        Assert.Equal(2d, TreeAverages.Average(points).Totals[last], 6);
    }

    [Fact]
    public void An_Advanced_part_is_a_share_of_the_frame_on_the_points_that_measured_it()
    {
        // Off while frames took 4 ms, then on at 2 ms while they took 8: a quarter of those frames, not a third of all.
        List<HistoryPoint> points = Points(30, notRunning: float.NaN, waiting: float.NaN);
        points.ForEach(point => point.Scopes[TreeShape.Frame] = 4f);
        points.AddRange(Points(30, notRunning: 2f, waiting: float.NaN));

        TreeLine notRunning = Assert.Single(TreeTotals.Lines(TreeAverages.Average(points), new HashSet<int>()), line => line.Id == HistoryScopes.NotRunning);

        Assert.Equal(2d, notRunning.TotalMs!.Value, 6);
        Assert.Equal(25d, notRunning.Share!.Value, 6);
    }

    [Fact]
    public void Waiting_for_a_core_is_never_more_than_Not_running()
    {
        // Waiting measured on only half the points Not running was, and high there.
        List<HistoryPoint> points = Points(10, notRunning: 1f, waiting: float.NaN);
        points.AddRange(Points(10, notRunning: 1f, waiting: 3f));

        (double[] Totals, double[] FrameOf) averages = TreeAverages.Average(points);
        List<TreeLine> lines = TreeTotals.Lines(averages, new HashSet<int>());

        Assert.Equal(1d, averages.Totals[HistoryScopes.WaitingForCore], 6);
        Assert.Equal(0d, Assert.Single(lines, line => line.Id == HistoryScopes.NotRunning).SelfMs!.Value, 6);
    }

    private static bool IsNaN(double? value) => value is { } number && double.IsNaN(number);

    private static List<HistoryPoint> OldPoints(int count) =>
        Enumerable.Range(0, count).Select(_ =>
        {
            var scopes = new float[HistoryScopes.NotRunning];
            scopes[TreeShape.Frame] = 8f;
            return new HistoryPoint { Time = DateTime.UtcNow, Scopes = scopes };
        }).ToList();

    private static List<HistoryPoint> Points(int count, float notRunning, float waiting) =>
        Enumerable.Range(0, count).Select(_ =>
        {
            var scopes = new float[s_length];
            scopes[TreeShape.Frame] = 8f;
            scopes[HistoryScopes.NotRunning] = notRunning;
            scopes[HistoryScopes.WaitingForCore] = waiting;
            return new HistoryPoint { Time = DateTime.UtcNow, Scopes = scopes };
        }).ToList();
}

[Collection(nameof(OnePerProcess))]
public class RuntimeInfoTests
{
    [Fact]
    public async Task Torch_says_when_Not_running_can_t_be_measured()
    {
        Func<long>? reader = ThreadCpu.Reader;
        var servers = new LocalServers("Test");

        try
        {
            ThreadCpu.Reader = null;
            Assert.True((await servers.RuntimeInfoAsync(LocalServers.LocalId, CancellationToken.None)).NotRunningUnavailable);

            ThreadCpu.Reader = () => 0L;
            Assert.False((await servers.RuntimeInfoAsync(LocalServers.LocalId, CancellationToken.None)).NotRunningUnavailable);
        }
        finally
        {
            ThreadCpu.Reader = reader;
        }
    }
}

public class ShownRunTests
{
    [Fact]
    public void A_run_still_loading_cant_be_compared_so_no_run_is_compared_with_itself()
    {
        var a = new RunResultResponse { SimSpeed = 0.5d };
        var b = new RunResultResponse { SimSpeed = 0.9d };
        var shown = new ShownRun();

        shown.Loading("a");
        Assert.True(shown.Loaded("a", a));

        // View on b, then Compare on a before b has loaded. a is still on screen, but it's no longer the run on show.
        shown.Loading("b");
        Assert.False(shown.CanCompareWith("a"));
        Assert.Null(shown.Value);

        Assert.True(shown.Loaded("b", b));
        Assert.True(shown.CanCompareWith("a"));
        Assert.False(shown.CanCompareWith("b"));
        Assert.True(shown.Still(b));
    }

    [Fact]
    public void A_run_that_loads_after_another_was_asked_for_is_not_shown()
    {
        var a = new RunResultResponse();
        var shown = new ShownRun();

        shown.Loading("a");
        shown.Loading("b");

        Assert.False(shown.Loaded("a", a));
        Assert.Equal("b", shown.Id);
        Assert.Null(shown.Value);
    }

    [Fact]
    public void Deleting_the_run_on_show_forgets_it()
    {
        var shown = new ShownRun();
        shown.Loading("a");
        shown.Loaded("a", new RunResultResponse());

        Assert.False(shown.Forget("b"));
        Assert.True(shown.Forget("a"));
        Assert.Null(shown.Id);
        Assert.False(shown.CanCompareWith("b"));
    }
}
