using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PreviewHost;
using SenX.Monitor.Components.Charts;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Services;
using SenX.Monitor.Torch.Ui;
using SenX.Monitor.Torch.Ui.Tabs;
using Xunit;

namespace SenX.Monitor.Torch.Tests;

/// <summary>
/// Builds the whole Torch page against the simulated server, shows every tab in Torch's own theme and in its dark one,
/// lays each out at a real window's size and draws it to a bitmap. No window is ever shown. The pictures go to
/// MONITOR_RENDER_DIR for a person to look at. Without it they go to a folder of the run's own, deleted after.
/// </summary>
/// <remarks>
/// Everything WPF happens on an STA thread of this test's own, which pumps its dispatcher. The simulated server drives
/// the worker's statics (frame engine, lag watch, thread blocks) from a thread of its own; it's stopped and waited for,
/// and every static the render touched is put back after, so nothing leaks into the other tests in this process. The
/// collection runs alone, so no other test sees them while it runs. Torch's theme, MahApps and ControlzEx come from
/// Torch's folder as ordinary references, copied next to the tests.
/// </remarks>
[Collection(nameof(OnePerProcess))]
public class TabRenderTests
{
    private const int HistorySeconds = 30;

    // Charts of counts, which show whole numbers, as on the page.
    private static readonly string[] s_wholeCharts = ["players", "blocks", "gridKinds", "pcu", "blockTypes"];

    // Charts with a band per block type, which each need a colour of their own.
    private static readonly (string Tab, string Chart)[] s_rankedCharts = [("Costs", "costTypes"), ("World", "blockTypes")];

    // A decimal comma, such as "5,00", which the page never writes.
    private static readonly Regex s_decimalComma = new(@"\d,\d{1,2}(?!\d)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // A player's whole name, as the simulated server makes them.
    private static readonly Regex s_playerName = new(@"^Player 10\d$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly string[] s_tabs = ["Overview", "Tree", "Costs", "Mods", "Network", "World", "Incidents", "Compare", "Patches", "Inside", "Runs"];

    // Text each tab always has, so a tab that came up empty or as the wrong one fails.
    private static readonly Dictionary<string, string> s_keyText = new(StringComparer.Ordinal)
    {
        ["Overview"] = "What's using the frame, against sim speed",
        ["Tree"] = "Where the frame went over this range.",
        ["Costs"] = "Background numbers. For a lag cause, use a run",
        ["Mods"] = "Time by whose code it is",
        ["Network"] = "Averages since the last census",
        ["World"] = "Players online",
        ["Incidents"] = "Monitor watches for lag by itself",
        ["Compare"] = "Compares two stretches of history",
        ["Patches"] = "Which plugins change the game's own methods.",
        ["Inside"] = "Looks inside a plugin, a mod or the game",
        ["Runs"] = "A run times every call for its length",
    };

    [Fact]
    [Trait("Category", "Render")]
    public void Every_tab_renders_in_both_themes_with_its_content()
    {
        // The pictures are for a person to look at, so they stay where MONITOR_RENDER_DIR says. Otherwise they go to a
        // folder of this run's own that is deleted after, so two runs never write over each other.
        string? asked = Environment.GetEnvironmentVariable("MONITOR_RENDER_DIR");
        bool keep = asked is { Length: > 0 };
        string folder = keep ? asked! : Path.Combine(Path.GetTempPath(), "monitor-torch-renders-" + Guid.NewGuid().ToString("N"));

        try
        {
            RenderAndCheck(folder);
        }
        finally
        {
            if (!keep && Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    private static void RenderAndCheck(string folder)
    {
        Directory.CreateDirectory(folder);

        RenderReport report = RenderRunner.Run(folder, HistorySeconds);
        File.WriteAllLines(Path.Combine(folder, "report.txt"), report.Describe());

        Assert.True(report.Failure == null, report.Failure);
        Assert.Empty(report.LogErrors);
        Assert.Empty(report.BindingErrors);

        foreach (string theme in RenderRunner.Themes)
        {
            foreach (string tab in s_tabs)
            {
                TabRender? render = report.Tabs.Find(item => item.Theme == theme && item.Tab == tab);
                Assert.True(render != null, theme + " " + tab + " wasn't drawn.");

                string where = theme + " " + tab + ": ";
                Assert.True(render!.Exception == null, where + render.Exception);
                Assert.True(render.Fault == null, where + "the page said " + render.Fault);
                Assert.True(File.Exists(render.Png), where + "no picture.");
                Assert.True(render.Colours > 8, where + "the picture is blank.");
                Assert.True(render.Texts.Exists(text => text.IndexOf(s_keyText[tab], StringComparison.Ordinal) >= 0), where + "missing \"" + s_keyText[tab] + "\".");
            }

            // What the simulated server always has by the time history has built.
            TabRender overview = report.Tabs.Single(item => item.Theme == theme && item.Tab == "Overview");
            Assert.True(overview.ChartsWithData > 0, theme + " Overview drew no chart.");

            TabRender tree = report.Tabs.Single(item => item.Theme == theme && item.Tab == "Tree");
            Assert.True(tree.GridRows > 0, theme + " Tree has no rows.");

            TabRender runs = report.Tabs.Single(item => item.Theme == theme && item.Tab == "Runs");
            // MahApps writes a button's text in capitals on the dark theme.
            Assert.True(runs.Texts.Contains("Copy as text", StringComparer.OrdinalIgnoreCase) && runs.Texts.Contains("Measured"), theme + " Runs didn't show the finished run.");
            Assert.True(runs.Texts.Contains("Not running") && runs.Texts.Contains("Alloc KB/f"), theme + " Runs lacks Not running or Alloc KB/f, which Quasar's page shows.");

            TabRender incidents = report.Tabs.Single(item => item.Theme == theme && item.Tab == "Incidents");
            // MahApps writes an expander's header in capitals on the dark theme too.
            Assert.True(incidents.Texts.Contains("History and logs", StringComparer.OrdinalIgnoreCase) && incidents.Texts.Contains("Advanced", StringComparer.OrdinalIgnoreCase), theme + " Incidents lacks the History and logs or Advanced part.");

            CheckTables(report, theme);
            CheckCharts(report, theme);
        }
    }

    // A table never cuts a word off mid-letter: text that doesn't fit stops with an ellipsis and has the whole of it in a
    // tooltip. Short names, such as "Player 105" or "Ship 6000000", fit whole.
    private static void CheckTables(RenderReport report, string theme)
    {
        foreach (TabRender render in report.Tabs.Where(item => item.Theme == theme))
        {
            Assert.True(render.Clipped.Count == 0, theme + " " + render.Tab + " cuts off: " + string.Join(" | ", render.Clipped));

            List<string> shortTrimmed = render.Trimmed.Where(text => text.Length <= 16).ToList();
            Assert.True(shortTrimmed.Count == 0, theme + " " + render.Tab + " has no room for: " + string.Join(" | ", shortTrimmed));
        }

        TabRender network = report.Tabs.Single(item => item.Theme == theme && item.Tab == "Network");
        Assert.True(network.Texts.Exists(s_playerName.IsMatch), theme + " Network shows no whole player name.");
    }

    // Counts read as whole numbers, every number reads the same whatever Windows' language, each block type's band has a
    // colour of its own, and a chart of one sample is spread over a minute rather than drawn on its axis.
    private static void CheckCharts(RenderReport report, string theme)
    {
        foreach (TabRender render in report.Tabs.Where(item => item.Theme == theme))
        {
            foreach (string line in render.ChartLines.Concat(render.DonutLines).Concat(render.Texts))
                Assert.False(s_decimalComma.IsMatch(line), theme + " " + render.Tab + " writes a decimal comma: " + line);

            foreach (string line in render.ChartLines)
            {
                string[] parts = line.Split('\t');

                if (parts.Length == 3 && s_wholeCharts.Contains(parts[0], StringComparer.Ordinal) && parts[1] is "legend" or "axis")
                    Assert.False(parts[2].IndexOf('.') >= 0, theme + " " + render.Tab + " shows decimals on a count: " + line);
            }

            foreach (string span in render.ChartLines.Where(line => line.Split('\t') is { Length: 3 } parts && parts[1] == "lone"))
                Assert.True(span.EndsWith("\t60", StringComparison.Ordinal), theme + " " + render.Tab + " squeezes one sample onto its axis: " + span);
        }

        TabRender world = report.Tabs.Single(item => item.Theme == theme && item.Tab == "World");
        Assert.True(world.DonutLines.Count > 0, theme + " World drew no faction donut.");
        Assert.All(world.DonutLines, line => Assert.DoesNotContain(".", line, StringComparison.Ordinal));

        foreach ((string tab, string chart) in s_rankedCharts)
        {
            TabRender render = report.Tabs.Single(item => item.Theme == theme && item.Tab == tab);
            List<string> colours = render.ChartLines.Select(line => line.Split('\t')).Where(parts => parts.Length == 3 && parts[0] == chart && parts[1] == "colour").Select(parts => parts[2]).ToList();

            Assert.True(colours.Count >= 2, theme + " " + tab + " " + chart + " has " + colours.Count.ToString(CultureInfo.InvariantCulture) + " bands.");
            Assert.True(new HashSet<string>(colours, StringComparer.Ordinal).Count == colours.Count, theme + " " + tab + " " + chart + " repeats a colour: " + string.Join(" ", colours));
            Assert.DoesNotContain(report.Grey, colours, StringComparer.Ordinal);
        }
    }
}

/// <summary>What one tab looked like in one theme.</summary>
internal sealed class TabRender
{
    public string Theme { get; set; } = string.Empty;

    public string Tab { get; set; } = string.Empty;

    public string Png { get; set; } = string.Empty;

    public int Width { get; set; }

    public int Height { get; set; }

    public int Colours { get; set; }

    public int Grids { get; set; }

    public int GridRows { get; set; }

    public int Charts { get; set; }

    public int ChartsWithData { get; set; }

    public string? Fault { get; set; }

    public string? Exception { get; set; }

    public List<string> Texts { get; set; } = [];

    /// <summary>Table text cut off with no ellipsis or no tooltip holding the whole of it.</summary>
    public List<string> Clipped { get; set; } = [];

    /// <summary>Table text that didn't fit, shown with an ellipsis and the whole of it in a tooltip.</summary>
    public List<string> Trimmed { get; set; } = [];

    /// <summary>What each chart drew: "id, tab, what, tab, text", for a legend line, an axis label, a band colour or a lone sample's span.</summary>
    public List<string> ChartLines { get; set; } = [];

    public List<string> DonutLines { get; set; } = [];
}

/// <summary>Everything the render found.</summary>
internal sealed class RenderReport
{
    // The log sink and the binding trace write from whichever thread logs, so both lists are added to under this.
    private readonly object _gate = new();

    public List<TabRender> Tabs { get; set; } = [];

    public List<string> LogErrors { get; set; } = [];

    public List<string> BindingErrors { get; set; } = [];

    public List<string> Notes { get; set; } = [];

    /// <summary>The colour a chart falls back to for a name it doesn't know.</summary>
    public string Grey { get; set; } = string.Empty;

    public string? Failure { get; set; }

    public void AddLogError(string line)
    {
        lock (_gate)
            LogErrors.Add(line);
    }

    public void AddBindingError(string line)
    {
        lock (_gate)
            BindingErrors.Add(line);
    }

    public IEnumerable<string> Describe()
    {
        if (Failure != null)
            yield return "Failure: " + Failure;

        foreach (string note in Notes)
            yield return "Note: " + note;

        foreach (TabRender tab in Tabs)
        {
            yield return string.Format(
                CultureInfo.InvariantCulture,
                "{0} {1}: {2}x{3}, colours {4}, tables {5} ({6} rows), charts {7} ({8} with data), fault {9}, exception {10}",
                tab.Theme,
                tab.Tab,
                tab.Width,
                tab.Height,
                tab.Colours,
                tab.Grids,
                tab.GridRows,
                tab.Charts,
                tab.ChartsWithData,
                tab.Fault ?? "none",
                tab.Exception ?? "none");
        }

        yield return "Log errors: " + LogErrors.Count.ToString(CultureInfo.InvariantCulture);

        foreach (string line in LogErrors)
            yield return "  " + line;

        yield return "Binding errors: " + BindingErrors.Count.ToString(CultureInfo.InvariantCulture);

        foreach (string line in BindingErrors)
            yield return "  " + line;

        foreach (TabRender tab in Tabs)
        {
            yield return string.Empty;
            yield return "== " + tab.Theme + " " + tab.Tab + " text";

            foreach (string text in tab.Texts.Distinct(StringComparer.Ordinal))
                yield return "  " + text;

            foreach (string text in tab.ChartLines.Concat(tab.DonutLines))
                yield return "  chart: " + text;

            foreach (string text in tab.Trimmed)
                yield return "  trimmed: " + text;

            foreach (string text in tab.Clipped)
                yield return "  CLIPPED: " + text;
        }
    }
}

/// <summary>Everything WPF happens on an STA thread of its own, which pumps its dispatcher.</summary>
internal static class RenderRunner
{
    public const string TorchTheme = "torch";
    public const string DarkTheme = "dark";

    private const double Width = 1280d;
    private const double Height = 860d;

    public static readonly string[] Themes = [TorchTheme, DarkTheme];

    // Far longer than the renders take, so a page that never settles fails the test rather than hanging it.
    private static readonly TimeSpan s_longest = TimeSpan.FromMinutes(10);

    // Without a cost total by then, one isn't coming, and the Costs page's own check says so.
    private static readonly TimeSpan s_longestForCosts = TimeSpan.FromMinutes(2);

    public static RenderReport Run(string folder, int historySeconds)
    {
        var report = new RenderReport();
        var thread = new Thread(() =>
        {
            try
            {
                // A language that writes 1.234,5, so a number written in Windows' style shows up.
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                Thread.CurrentThread.CurrentUICulture = new CultureInfo("de-DE");
                report.Grey = Hex(ChartPaints.Of("monitor-unknown"));

                // WPF allows one application per domain, and no other test makes one.
                if (Application.Current == null)
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

                Task work = RenderAllAsync(folder, historySeconds, report);
                PumpUntil(work, s_longest);

                if (!work.IsCompleted)
                    report.Failure = "The renders didn't finish within " + s_longest.TotalMinutes.ToString("0", CultureInfo.InvariantCulture) + " minutes.";
                else if (work.Exception is { } failed)
                    report.Failure = failed.ToString();
            }
            catch (Exception exception)
            {
                // Thrown on a thread of its own, it would end the test run rather than fail this test.
                report.Failure = exception.ToString();
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        })
        {
            IsBackground = true,
            Name = "Tab renders",
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return report;
    }

    private static async Task RenderAllAsync(string folder, int historySeconds, RenderReport report)
    {
        bool debugLogs = MonitorDebugLogs.On;
        MonitorDebugLogs.On = true;
        MonitorLogSink.Write = (level, source, text, exception) =>
        {
            if (level is MonitorLogLevel.Warning or MonitorLogLevel.Error)
                report.AddLogError(level + " " + MonitorLogSink.Line(source, text) + (exception == null ? string.Empty : " " + exception));
        };

        var bindings = new BindingErrors(report);
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindings);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;

        WorkerStatics saved = WorkerStatics.Save();
        string data = Path.Combine(Path.GetTempPath(), "monitor-torch-render-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(data);

        try
        {
            using var servers = new SimulatedServers();
            using var services = new MonitorServices(servers, data);

            // Both advanced measurements on, as an admin may have them, so the run shows Not running and Alloc KB/f.
            services.Settings.ChangeTriggers(changed =>
            {
                changed.NotRunning = true;
                changed.Allocations = true;
            });

            services.Start();

            // A short run, so the Runs tab has a finished one to show, the way it would after an admin ran one.
            string? refused = await services.Runs.StartAsync(servers.Connected()[0], new RunStartRequest { Seconds = 3, Clusters = true }, CancellationToken.None).ConfigureAwait(true);
            report.Notes.Add("Run start: " + (refused ?? "started"));

            var waited = Stopwatch.StartNew();
            Pump(TimeSpan.FromSeconds(historySeconds));

            // The cost totals come every 30 seconds, so on a busy machine the first can still be on its way.
            string server = servers.Connected()[0].HistoryId;

            while (services.Store.LatestGroups(server, HistoryDimension.BlockTypes).Count == 0 && waited.Elapsed < s_longestForCosts)
                Pump(TimeSpan.FromMilliseconds(250));

            report.Notes.Add("Costs after: " + waited.Elapsed.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " s");

            foreach (string theme in Themes)
                RenderTheme(services, theme, folder, report);

            // The simulated thread stops within a frame, and the page's last awaits come back.
            services.Dispose();
            servers.Dispose();
            Pump(TimeSpan.FromMilliseconds(200));
        }
        finally
        {
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindings);
            MonitorLogSink.Write = null;
            MonitorDebugLogs.On = debugLogs;
            saved.Restore();

            try
            {
                Directory.Delete(data, recursive: true);
            }
            catch (IOException)
            {
                // A history file the store still had open. The temp folder is cleaned up later.
            }
            catch (UnauthorizedAccessException)
            {
                // The same.
            }
        }
    }

    private static void RenderTheme(MonitorServices services, string theme, string folder, RenderReport report)
    {
        var view = new MonitorView(services);

        // Torch puts a plugin's page in a Frame, which stops text colour being inherited, and gives the page its
        // theme as the one merged dictionary.
        if (theme == DarkTheme)
            view.Resources.MergedDictionaries.Add(DarkResources());

        var frame = new Frame { NavigationUIVisibility = System.Windows.Navigation.NavigationUIVisibility.Hidden, Content = view };
        var host = new Border { Background = theme == DarkTheme ? new SolidColorBrush(Color.FromRgb(0x25, 0x25, 0x25)) : Brushes.White, Child = frame };

        var tabs = (TabControl)typeof(MonitorView).GetField("_tabs", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(view)!;

        try
        {
            for (int i = 0; i < tabs.Items.Count; i++)
            {
                var item = (TabItem)tabs.Items[i];
                var render = new TabRender { Theme = theme, Tab = item.Header?.ToString() ?? i.ToString(CultureInfo.InvariantCulture) };
                report.Tabs.Add(render);

                try
                {
                    RenderTab(view, tabs, i, host, render, folder);
                }
                catch (Exception exception)
                {
                    render.Exception = exception.ToString();
                }
            }
        }
        finally
        {
            view.Stop();
        }
    }

    private static void RenderTab(MonitorView view, TabControl tabs, int index, Border host, TabRender render, string folder)
    {
        tabs.SelectedIndex = index;
        Lay(host, new Size(Width, Height));

        // Off screen the page never counts as visible, so it won't fill a tab by itself. This is what it would do.
        var tab = (MonitorTab)((TabItem)tabs.Items[index]).Content;
        tab.Shown();
        Pump(TimeSpan.FromSeconds(2));
        tab.Refresh();
        Pump(TimeSpan.FromMilliseconds(500));
        Lay(host, new Size(Width, Height));

        // The whole tab, not just the part a window shows, so nothing below the fold goes unseen.
        double height = Height;

        if (tab.Content is ScrollViewer scroll && scroll.ExtentHeight > scroll.ViewportHeight)
        {
            height = Math.Min(Height + scroll.ExtentHeight - scroll.ViewportHeight, 12000d);
            Lay(host, new Size(Width, height));
        }

        render.Width = (int)Width;
        render.Height = (int)Math.Ceiling(height);

        var bitmap = new RenderTargetBitmap(render.Width, render.Height, 96d, 96d, PixelFormats.Pbgra32);
        bitmap.Render(host);
        render.Colours = Colours(bitmap);
        render.Png = Path.Combine(folder, render.Theme + "-" + (index + 1).ToString("00", CultureInfo.InvariantCulture) + "-" + render.Tab + ".png");

        using (FileStream file = File.Create(render.Png))
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            png.Save(file);
        }

        List<DependencyObject> all = Walk(tab).ToList();
        render.Texts = all.OfType<TextBlock>().Where(Shown).Select(block => block.Text ?? string.Empty).Where(text => text.Length > 0).ToList();
        render.Grids = all.OfType<DataGrid>().Count(Shown);
        render.GridRows = all.OfType<DataGrid>().Where(Shown).Sum(grid => grid.Items.Count);
        render.Charts = all.OfType<ChartBox>().Count(Shown);
        render.ChartsWithData = all.OfType<ChartBox>().Count(box => Shown(box) && !Walk(box).OfType<TextBlock>().Any(text => text.Text == "No data for this range yet." && Shown(text)));
        render.Fault = Walk(view).OfType<Notice>().FirstOrDefault(notice => notice.Text?.StartsWith("Part of this page failed", StringComparison.Ordinal) == true)?.Text;

        double dpi = VisualTreeHelper.GetDpi(host).PixelsPerDip;

        foreach (TextBlock block in all.OfType<TextBlock>().Where(Shown))
        {
            if (string.IsNullOrEmpty(block.Text) || !Inside<DataGridCell>(block))
                continue;

            var typeface = new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch);
            double natural = new FormattedText(block.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, block.FontSize, Brushes.Black, dpi).WidthIncludingTrailingWhitespace
                + block.Padding.Left + block.Padding.Right;

            if (natural <= block.ActualWidth + 1d)
                continue;

            bool marked = block.TextTrimming != TextTrimming.None && Equals(block.ToolTip, block.Text);
            (marked ? render.Trimmed : render.Clipped).Add(block.Text);
        }

        foreach (ChartBox box in all.OfType<ChartBox>().Where(Shown))
        {
            foreach ((string text, Color colour) in box.Chart.Legend())
            {
                render.ChartLines.Add(box.Id + "\tlegend\t" + text);
                render.ChartLines.Add(box.Id + "\tcolour\t" + Hex(colour));
            }

            foreach (string label in box.Chart.AxisLabels())
                render.ChartLines.Add(box.Id + "\taxis\t" + label);

            if (box.Chart.Lone is { } span)
                render.ChartLines.Add(box.Id + "\tlone\t" + span.ToString("0", CultureInfo.InvariantCulture));
        }

        foreach (Donut donut in all.OfType<Donut>().Where(Shown))
            render.DonutLines.AddRange(donut.Lines());
    }

    private static bool Inside<T>(DependencyObject element) where T : DependencyObject
    {
        for (DependencyObject? at = element; at != null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is T)
                return true;
        }

        return false;
    }

    private static string Hex(Brush brush) => Hex(((SolidColorBrush)brush).Color);

    private static string Hex(Color colour) => "#" + colour.R.ToString("X2", CultureInfo.InvariantCulture) + colour.G.ToString("X2", CultureInfo.InvariantCulture) + colour.B.ToString("X2", CultureInfo.InvariantCulture);

    // Off screen nothing counts as visible, so this asks whether the element and everything around it would be.
    private static bool Shown(UIElement element)
    {
        for (DependencyObject? at = element; at != null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is UIElement { Visibility: not Visibility.Visible })
                return false;
        }

        return true;
    }

    private static void Lay(UIElement root, Size size)
    {
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        Pump(TimeSpan.FromMilliseconds(100));
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
    }

    // Torch's own dark theme, from the copy of Torch.Server next to the tests. If it can't be read, the test fails with
    // the reason, because a page drawn in some other theme proves nothing about Torch's.
    private static ResourceDictionary DarkResources() =>
        new() { Source = new Uri("pack://application:,,,/Torch.Server;component/Themes/Dark%20Theme.xaml", UriKind.Absolute) };

    private static int Colours(BitmapSource bitmap)
    {
        int stride = bitmap.PixelWidth * 4;
        byte[] pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        var seen = new HashSet<int>();

        for (int i = 0; i + 3 < pixels.Length && seen.Count < 1000; i += 4 * 7)
            seen.Add(BitConverter.ToInt32(pixels, i));

        return seen.Count;
    }

    // Runs this thread's dispatcher until the work is done, or for at most the longest it may take.
    private static void PumpUntil(Task work, TimeSpan longest)
    {
        var frame = new DispatcherFrame();
        var deadline = Stopwatch.StartNew();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) =>
        {
            if (work.IsCompleted || deadline.Elapsed > longest)
            {
                timer.Stop();
                frame.Continue = false;
            }
        };

        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    // Runs this thread's dispatcher for a while, so pages update and their awaits come back, as they would on screen.
    private static void Pump(TimeSpan time)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = time };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };

        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static IEnumerable<DependencyObject> Walk(DependencyObject? root)
    {
        if (root == null)
            yield break;

        yield return root;

        int count = root is Visual ? VisualTreeHelper.GetChildrenCount(root) : 0;

        for (int i = 0; i < count; i++)
        {
            foreach (DependencyObject child in Walk(VisualTreeHelper.GetChild(root, i)))
                yield return child;
        }
    }

    private sealed class BindingErrors(RenderReport report) : TraceListener
    {
        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
            if (message != null)
                report.AddBindingError(message);
        }
    }
}

/// <summary>
/// The worker's statics the simulated server sets or fills, saved before a render and put back after it, so the tests
/// that run later in this process see them as they were.
/// </summary>
internal sealed class WorkerStatics
{
    private Func<long>? _cpuReader;
    private bool _notRunning;
    private bool _allocations;
    private long _startedUtcTicks;

    public static WorkerStatics Save() => new()
    {
        _cpuReader = ThreadCpu.Reader,
        _notRunning = ThreadCpu.Enabled,
        _allocations = Allocations.Enabled,
        _startedUtcTicks = HistoryWriter.StartedUtcTicks,
    };

    /// <summary>Call once the simulated thread has stopped, so nothing it does lands after.</summary>
    public void Restore()
    {
        // Its hooks hold the simulated server, and its runs, lag spells and counts would show in a later test.
        LagWatch.ResetForTests();
        Sweep.ResetForTests();
        SenX.Monitor.Core.Capture.ResetForTests();
        Census.ResetForTests();
        NetTraffic.ResetForTests();
        DetailController.Configure(Array.Empty<int>());
        ThreadBlocks.ClearAll();
        ThreadCpu.SetQueueWaitShare(0d);

        ThreadCpu.Reader = _cpuReader;
        ThreadCpu.Enabled = _notRunning;
        Allocations.Enabled = _allocations;
        HistoryWriter.StartedUtcTicks = _startedUtcTicks;
    }
}
