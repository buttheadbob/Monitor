using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using SenX.Monitor.Components.Charts;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using SenX.Monitor.Tests;
using SenX.Monitor.Torch.Ui;
using SenX.Monitor.Torch.Ui.Tabs;
using Xunit;

namespace SenX.Monitor.Torch.Tests;

/// <summary>How the Torch page writes numbers and colours charts, which must match Quasar's page.</summary>
public class TorchLookTests
{
    private static readonly string[] s_chartColours = ["physics", "network", "session", "other", "idle", "0", "1", "2", "3", "4", "5", "6", "7"];

    [Fact]
    public void No_two_chart_colours_look_alike() =>
        ColorDistance.AssertToldApart(s_chartColours.ToDictionary(name => name, name =>
        {
            Color color = ((SolidColorBrush)ChartPaints.Of("monitor-c-" + name)).Color;
            return (color.R << 16) | (color.G << 8) | color.B;
        }, StringComparer.Ordinal));

    [Fact]
    public void Rank_colours_are_worked_out_as_the_page_does_and_never_grey()
    {
        // hsl(200 62% 58%) and the next ranks, from CSS's own conversion.
        Assert.Equal(0x51AAD6, ChartColors.RankRgb(0));
        Assert.Equal(0xE283A7, ChartColors.RankRgb(1));
        Assert.Equal(0x3BC62F, ChartColors.RankRgb(2));

        Color grey = ((SolidColorBrush)ChartPaints.Of("monitor-c-5")).Color;
        Color[] colours = Enumerable.Range(0, 12).Select(rank => ((SolidColorBrush)ChartPaints.Of(ChartColors.Rank(rank))).Color).ToArray();

        Assert.Equal(colours.Length, colours.Distinct().Count());
        Assert.DoesNotContain(grey, colours);
        Assert.Equal(Color.FromRgb(0x51, 0xAA, 0xD6), colours[0]);
    }

    [Fact]
    public void A_rank_colour_is_made_once_and_kept()
    {
        Assert.Same(ChartPaints.Of(ChartColors.Rank(3)), ChartPaints.Of(ChartColors.Rank(3)));
        Assert.True(ChartPaints.Of(ChartColors.Rank(100000)).IsFrozen);
    }

    [Theory]
    [InlineData("monitor-rank-")]
    [InlineData("monitor-rank-x")]
    [InlineData("monitor-rank--1")]
    [InlineData("monitor-rank-99999999999")]
    [InlineData("monitor-c-1")]
    [InlineData("")]
    [InlineData(null)]
    public void Only_a_rank_name_reads_as_a_rank(string? name)
    {
        Assert.False(ChartColors.TryRank(name, out _));
    }

    [Fact]
    public void Chart_numbers_read_the_same_whatever_Windows_language()
    {
        InCulture("de-DE", () =>
        {
            Assert.Equal("9,750", ChartView.Number(9750d, string.Empty, whole: true));
            Assert.Equal("5", ChartView.Number(5d, string.Empty, whole: true));
            Assert.Equal("1.50 ms", ChartView.Number(1.5d, " ms"));
            Assert.Equal("12.3 KB/s", ChartView.Number(12.34d, " KB/s"));
            Assert.Equal("263 KB/s", ChartView.Number(263.2d, " KB/s"));
            Assert.Equal("-", ChartView.Number(null, " ms"));
            Assert.Equal("9,750", Look.Count(9750d));
            Assert.Equal("-", Look.Count(null));
            Assert.Equal("2026-11-19 13:47", Look.When(new DateTime(2026, 11, 19, 13, 47, 0, DateTimeKind.Local).ToUniversalTime()));
        });
    }

    [Theory]
    [InlineData(1d, 0)]
    [InlineData(2.5d, 1)]
    [InlineData(0.25d, 2)]
    [InlineData(500d, 0)]
    [InlineData(0.000001d, 6)]
    [InlineData(0d, 0)]
    public void An_axis_has_as_many_decimals_as_its_step_needs(double step, int decimals)
    {
        Assert.Equal(decimals, ChartView.StepDecimals(step));
    }

    [Theory]
    [InlineData(5.5d, 2d)]
    [InlineData(1.1d, 1d)]
    [InlineData(0.2d, 1d)]
    [InlineData(11000d, 5000d)]
    public void A_count_steps_by_whole_numbers(double top, double step)
    {
        Assert.Equal(step, ChartView.NiceStep(top, 5, whole: true));
    }

    [Fact]
    public void A_measurement_keeps_its_fine_steps()
    {
        Assert.Equal(0.25d, ChartView.NiceStep(1.1d, 5));
        Assert.Equal(0.2d, ChartView.NiceStep(1d, 5), 10);
    }

    [Fact]
    public void A_run_shows_Not_running_only_when_it_measured_it() => OnSta(() =>
    {
        Assert.DoesNotContain(RunReportView.Tiles(new RunResultResponse()), tile => Label(tile) == "Not running");

        var measured = new RunResultResponse { NotRunningMsPerFrame = 0.83d };
        Tile notRunning = Assert.Single(RunReportView.Tiles(measured), tile => Label(tile) == "Not running");
        Assert.Equal("0.83 ms/f", notRunning.Value);
        List<Tile> tiles = RunReportView.Tiles(measured);
        Assert.Equal("Coverage", Label(tiles[tiles.Count - 1]));
    });

    [Fact]
    public void Torch_lists_a_run_in_the_same_order_as_Quasar()
    {
        Assert.Equal(ReportText.Lists, RunReportView.Lists);
    }

    private static string Label(Tile tile) =>
        ((System.Windows.Controls.TextBlock)((System.Windows.Controls.StackPanel)tile.Child).Children[0]).Text;

    // Controls can only be made on a thread WPF can use.
    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure != null)
            throw new InvalidOperationException("The check failed on its UI thread.", failure);
    }

    private static void InCulture(string name, Action action)
    {
        CultureInfo culture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new CultureInfo(name);

        try
        {
            action();
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }
    }
}
