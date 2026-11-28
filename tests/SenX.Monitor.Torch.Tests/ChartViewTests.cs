using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SenX.Monitor.Services;
using SenX.Monitor.Torch.Ui;
using Xunit;

namespace SenX.Monitor.Torch.Tests;

/// <summary>
/// What a chart draws again and what it keeps. Each chart is laid out and drawn to a bitmap on a thread of its own, with
/// no window, so nothing appears on the desktop.
/// </summary>
public class ChartViewTests
{
    private const double Start = 1_000_000_000d;
    private const double Width = 500d;

    [Fact]
    public void The_cursor_layer_is_drawn_again_only_when_the_sample_or_the_drag_changes() => OnSta(() =>
    {
        using var folder = new TempFolder();
        using var services = new MonitorServices(new NoServers(), folder.Path);
        var board = new ChartBoard(services);
        ChartView view = Shown(board, Data(0d));

        int drawn = view.OverlayDraws;
        board.MoveCursor(Start + 20d);
        Assert.Equal(drawn + 1, view.OverlayDraws);

        // Still nearest to the third sample.
        board.MoveCursor(Start + 21d);
        Assert.Equal(drawn + 1, view.OverlayDraws);

        board.MoveCursor(Start + 31d);
        Assert.Equal(drawn + 2, view.OverlayDraws);

        board.MoveCursor(null);
        Assert.Equal(drawn + 3, view.OverlayDraws);

        // Off the chart's range is the same picture as no cursor.
        board.MoveCursor(Start + 5000d);
        Assert.Equal(drawn + 3, view.OverlayDraws);

        view.RedrawCursor();
        Assert.Equal(drawn + 3, view.OverlayDraws);

        view.Redraw();
        Assert.Equal(drawn + 4, view.OverlayDraws);
    });

    [Fact]
    public void A_drag_draws_the_cursor_layer_once_for_each_move()
    {
        OnSta(() =>
        {
            using var folder = new TempFolder();
            using var services = new MonitorServices(new NoServers(), folder.Path);
            var board = new ChartBoard(services);
            ChartView view = Shown(board, Data(0d));

            Assert.True(view.BeginDrag(new Point(100d, 50d)));
            int drawn = view.OverlayDraws;

            view.PointerMoved(new Point(200d, 50d));
            Assert.Equal(drawn + 1, view.OverlayDraws);

            // The same sample, and the drag moved on.
            view.PointerMoved(new Point(201d, 50d));
            Assert.Equal(drawn + 2, view.OverlayDraws);

            // Nowhere new.
            view.PointerMoved(new Point(201d, 50d));
            Assert.Equal(drawn + 2, view.OverlayDraws);
        });
    }

    [Fact]
    public void A_new_text_colour_draws_everything_again() => OnSta(() =>
    {
        using var folder = new TempFolder();
        using var services = new MonitorServices(new NoServers(), folder.Path);
        ChartView view = Shown(new ChartBoard(services), Data(0d));
        int plots = view.PlotDraws;
        int overlays = view.OverlayDraws;

        view.SetValue(TextElement.ForegroundProperty, Brushes.Red);

        Assert.Equal(plots + 1, view.PlotDraws);
        Assert.Equal(overlays + 1, view.OverlayDraws);
    });

    [Fact]
    public void The_same_lines_keep_their_series_and_new_numbers_show()
    {
        OnSta(() =>
        {
            using var folder = new TempFolder();
            using var services = new MonitorServices(new NoServers(), folder.Path);
            ChartView view = Shown(new ChartBoard(services), Data(0d));
            int made = view.SeriesMade;
            Assert.Equal(2, made);

            Assert.True(view.Show(Data(5d)));
            Assert.Equal(made, view.SeriesMade);
            Assert.Equal(new[] { "A: " + ChartView.Number(14d, " ms"), "B: " + ChartView.Number(24d, " ms") }, view.Legend().Select(line => line.Text), StringComparer.Ordinal);

            // A name that changed is another line.
            Assert.True(view.Show(Data(5d, second: "Renamed")));
            Assert.Equal(made + 2, view.SeriesMade);
            Assert.Equal("Renamed: " + ChartView.Number(24d, " ms"), view.Legend()[1].Text);
        });
    }

    [Fact]
    public void A_refresh_with_the_same_numbers_and_markers_draws_nothing_and_any_change_does()
    {
        OnSta(() =>
        {
            using var folder = new TempFolder();
            using var services = new MonitorServices(new NoServers(), folder.Path);
            var board = new ChartBoard(services);
            ChartView view = Shown(board, Data(0d));
            int plots = view.PlotDraws;
            int overlays = view.OverlayDraws;

            // New arrays holding the same numbers.
            Assert.True(view.Show(Data(0d)));
            Assert.Equal(plots, view.PlotDraws);
            Assert.Equal(overlays, view.OverlayDraws);

            Assert.True(view.Show(Data(1d)));
            Assert.Equal(plots + 1, view.PlotDraws);

            SetMarkers(board, [new ChartMarker(Start + 30d, "monitor-c-network", "Saved")]);
            Assert.True(view.Show(Data(1d)));
            Assert.Equal(plots + 2, view.PlotDraws);

            Assert.True(view.Show(Data(1d)));
            Assert.Equal(plots + 2, view.PlotDraws);

            SetMarkers(board, [new ChartMarker(Start + 30d, "monitor-c-network", "Restarted")]);
            Assert.True(view.Show(Data(1d)));
            Assert.Equal(plots + 3, view.PlotDraws);

            // Cleared, a chart has nothing, and the same data after it is drawn.
            view.Clear();
            Assert.True(view.Show(Data(1d)));
            Assert.Equal(plots + 4, view.PlotDraws);
        });
    }

    [Fact]
    public void A_chart_that_kept_its_text_and_series_looks_the_same_as_one_made_fresh()
    {
        OnSta(() =>
        {
            using var folder = new TempFolder();
            using var services = new MonitorServices(new NoServers(), folder.Path);

            // The first has been through other data, other cursors and a drag. The second has only seen the last.
            var oldBoard = new ChartBoard(services);
            ChartView kept = Shown(oldBoard, Data(0d));
            oldBoard.MoveCursor(Start + 10d);
            kept.Show(Data(3d));
            oldBoard.MoveCursor(Start + 70d);
            kept.Show(Data(7d));
            kept.BeginDrag(new Point(100d, 50d));
            kept.PointerMoved(new Point(250d, 50d));

            var freshBoard = new ChartBoard(services);
            ChartView fresh = Shown(freshBoard, Data(7d));
            fresh.BeginDrag(new Point(100d, 50d));
            fresh.PointerMoved(new Point(250d, 50d));

            Assert.Equal(Pixels(fresh), Pixels(kept));
        });
    }

    private static ChartView Shown(ChartBoard board, ChartData data)
    {
        ChartView view = board.Chart("c", "Chart").Chart;
        view.Show(data);
        view.Measure(new Size(Width, 600d));
        view.Arrange(new Rect(0d, 0d, Width, view.DesiredSize.Height));
        view.UpdateLayout();
        return view;
    }

    private static ChartData Data(double shift, string second = "B")
    {
        double[] times = Enumerable.Range(0, 10).Select(i => Start + (i * 10d)).ToArray();
        double?[] first = times.Select((_, i) => (double?)(i + shift)).ToArray();
        double?[] other = times.Select((_, i) => (double?)(i + shift + 10d)).ToArray();
        return new ChartData("c", " ms", Stacked: true, Maximum: null, MinimumToShow: 0d, times, [new ChartLine("A", "monitor-c-physics", first), new ChartLine(second, "monitor-c-network", other)]);
    }

    private static void SetMarkers(ChartBoard board, IReadOnlyList<ChartMarker> markers) =>
        typeof(ChartBoard).GetProperty(nameof(ChartBoard.Markers), BindingFlags.Instance | BindingFlags.Public)!.SetValue(board, markers);

    private static byte[] Pixels(ChartView view)
    {
        var bitmap = new RenderTargetBitmap((int)Width, (int)Math.Ceiling(view.ActualHeight), 96d, 96d, PixelFormats.Pbgra32);
        bitmap.Render(view);
        int stride = bitmap.PixelWidth * 4;
        byte[] pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        Assert.Contains(pixels, value => value != 0);
        return pixels;
    }

    // Visuals can only be made and drawn on a thread WPF can use.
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
}
