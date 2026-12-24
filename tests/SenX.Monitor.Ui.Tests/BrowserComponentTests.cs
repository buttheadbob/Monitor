using System.Globalization;
using SenX.Monitor.Browser.Components;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Pages;
using SenX.Monitor.Browser.Services;
using SenX.Monitor.Components;
using SenX.Monitor.Components.Charts;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What a reader is told and offered, and what the pages ask again when they draw again or another server is picked.</summary>
public sealed class BrowserComponentTests
{
    private const string Server = "server-1";
    private const string Other = "server-2";

    private static readonly ReaderClock Zone = new();
    private static readonly PageRights s_viewer = new(false, false, false);
    private static readonly PageRights s_operator = new(true, false, false);

    [Fact]
    public async Task The_runs_tab_says_when_the_server_is_offline_and_offers_no_run()
    {
        PageScript script = new PageScript().On<ServerRequest>(MonitorOperations.RunsList, _ => new RunsView { Indexed = true });

        string html = await PageBench.DrawOnceAsync<RunsTab>(script, ("ServerId", Server), ("Zone", Zone), ("Rights", s_operator));

        Assert.Contains("The server is offline, so a run can&#x27;t start.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Start run", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_runs_tab_offers_to_start_a_run_only_to_a_reader_who_may(bool allowed)
    {
        PageScript script = new PageScript().On<ServerRequest>(MonitorOperations.RunsList, _ => new RunsView { Online = true, Indexed = true });

        string html = await PageBench.DrawOnceAsync<RunsTab>(script, ("ServerId", Server), ("Zone", Zone), ("Rights", allowed ? s_operator : s_viewer));

        Assert.Equal(allowed, html.Contains("Start run", StringComparison.Ordinal));
        Assert.Equal(!allowed, html.Contains("Starting a run needs permission to control servers.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_inside_tab_asks_a_server_nothing_for_a_reader_who_may_only_view()
    {
        var script = new PageScript();

        string html = await PageBench.DrawOnceAsync<InsideTab>(script, ("ServerId", Server), ("Memory", new PageMemory()), ("Rights", s_viewer));

        Assert.Contains("This needs permission to control servers.", html, StringComparison.Ordinal);
        Assert.Empty(script.Asked);
    }

    [Fact]
    public async Task The_copy_button_never_puts_what_it_copies_on_the_page()
    {
        string html = await PageBench.DrawOnceAsync<CopyButton>(new PageScript(), ("Text", "REPORT-TEXT"), ("Label", "Copy the numbers"), ("Hint", "Puts them on the clipboard"));

        Assert.Contains("Copy the numbers", html, StringComparison.Ordinal);
        Assert.Contains("title=\"Puts them on the clipboard\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("REPORT-TEXT", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_donut_of_counts_reads_whole_numbers_and_says_when_it_leaves_rows_out()
    {
        List<ChartSlice> slices = Enumerable.Range(0, 10).Select(index => new ChartSlice("Faction " + index.ToString(CultureInfo.InvariantCulture), ChartColors.At(index), 1000d + index)).ToList();

        string html = await PageBench.DrawOnceAsync<Donut>(new PageScript(), ("Title", "Blocks"), ("Slices", slices), ("Unit", string.Empty), ("Whole", true), ("ByTime", true));

        Assert.Contains("<b>1,009</b>", html, StringComparison.Ordinal);
        Assert.Contains("Top 8 by time", html, StringComparison.Ordinal);
        Assert.Equal(8, html.Split("class=\"monitor-slice").Length - 1);
    }

    [Fact]
    public async Task A_donut_with_nothing_big_enough_to_draw_does_not_say_there_is_no_data()
    {
        List<ChartSlice> slices = [new ChartSlice("Small grid", ChartColors.At(0), 0.01d)];

        string small = await PageBench.DrawOnceAsync<Donut>(new PageScript(), ("Title", "Grids"), ("Slices", slices), ("ByTime", true));
        string none = await PageBench.DrawOnceAsync<Donut>(new PageScript(), ("Title", "Grids"), ("Slices", new List<ChartSlice>()), ("ByTime", true));

        Assert.Contains("too small to draw", small, StringComparison.Ordinal);
        Assert.DoesNotContain("Top 0", small, StringComparison.Ordinal);
        Assert.Contains("No data yet.", none, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_row_says_which_thread_it_ran_on_only_when_that_means_something()
    {
        string mixed = await PageBench.DrawOnceAsync<ThreadTag>(new PageScript(), ("Thread", "Mixed"), ("MainPercent", 25d), ("MainMs", 1d), ("WorkerMs", 3d));
        string none = await PageBench.DrawOnceAsync<ThreadTag>(new PageScript(), ("Thread", string.Empty));

        Assert.Contains("monitor-thread-mixed", mixed, StringComparison.Ordinal);
        Assert.Contains("width: 25%", mixed, StringComparison.Ordinal);
        Assert.DoesNotContain("monitor-thread", none, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_report_says_when_it_ran_and_who_started_it()
    {
        var run = new RunResultResponse
        {
            Seconds = 10d,
            RequestedBy = "Sam",
            EndedUtcTicks = new DateTime(2026, 11, 15, 3, 12, 10, DateTimeKind.Utc).Ticks,
            MainWaitMsPerFrame = 0.4d,
            ParallelWorkerMsPerFrame = 2.5d,
            Rows = [new RunRow { List = RunLists.Grids, Name = "Miner", WorkerMsPerFrame = 2d }, new RunRow { List = RunLists.Clusters, Name = "Cluster 0", MainMsPerFrame = 3d }],
        };

        string html = await ReportAsync(run, Zone);

        Assert.Contains("<h2>Run of 2026-11-15 03:12", html, StringComparison.Ordinal);
        Assert.Contains("started by Sam</h2>", html, StringComparison.Ordinal);
        Assert.Contains("0.40 ms/f", html, StringComparison.Ordinal);
        Assert.Contains("2.50 ms/f", html, StringComparison.Ordinal);
        Assert.Contains("can read slightly high", html, StringComparison.Ordinal);

        // Each list is a panel that opens and closes, in one of two stacks.
        Assert.Equal(2, html.Split("class=\"monitor-panel-stack\"").Length - 1);
        Assert.Contains("data-panel=\"runs.Grids\"", html, StringComparison.Ordinal);
    }

    [NeedsLocaleDataFact("zone:Asia/Tokyo")]
    public async Task A_run_report_writes_its_time_in_the_browsers_zone_not_quasars()
    {
        var tokyo = new ReaderClock();
        tokyo.Set("Asia/Tokyo", 0);

        string html = await ReportAsync(new RunResultResponse { Seconds = 10d, EndedUtcTicks = new DateTime(2026, 11, 15, 3, 12, 10, DateTimeKind.Utc).Ticks }, tokyo);

        Assert.Contains("<h2>Run of 2026-11-15 12:12", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(long.MaxValue, 10d)]
    [InlineData(1L, 10d)]
    [InlineData(638000000000000000L, double.NaN)]
    [InlineData(638000000000000000L, -1e300)]
    public async Task A_run_with_an_end_time_that_cant_be_a_time_still_shows(long endedTicks, double seconds)
    {
        var run = new RunResultResponse { State = RunState.Finished, EndedUtcTicks = endedTicks, Seconds = seconds };

        string html = await ReportAsync(run, Zone);

        Assert.Contains("<h2>Run ", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Run of", html, StringComparison.Ordinal);
        Assert.StartsWith("Run on Main ", ReportText.RunHeading(run, "Main"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_shows_not_running_with_a_help_link_only_when_it_was_measured()
    {
        string measured = await ReportAsync(new RunResultResponse { NotRunningMsPerFrame = 1.25d }, Zone);
        string off = await ReportAsync(new RunResultResponse(), Zone);

        Assert.Contains("1.25 ms/f", measured, StringComparison.Ordinal);
        Assert.Contains(HelpLinks.NotRunning, measured, StringComparison.Ordinal);
        Assert.DoesNotContain(HelpLinks.NotRunning, off, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, false, false, false)]
    [InlineData(1.5d, false, true, false)]
    [InlineData(null, true, true, true)]
    public async Task What_things_allocate_shows_only_when_measured_or_when_it_cant_be(double? kb, bool cantMeasure, bool shown, bool saysNotAvailable)
    {
        CostRow[] rows = [new CostRow("Ship", 1d, 0d, 1d, "Main", 100d) { AllocKb = kb }];

        string html = await PageBench.DrawOnceAsync<CostTable>(new PageScript(), ("Rows", rows), ("Label", "Grids"), ("ShowAllocations", cantMeasure));

        Assert.Equal(shown, html.Contains(HelpLinks.WhoAllocates, StringComparison.Ordinal));
        Assert.Equal(saysNotAvailable, html.Contains(HelpLinks.NotAvailable, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task The_settings_show_n_a_by_each_advanced_box_the_server_cant_measure(bool notRunning, bool allocations)
    {
        PageScript script = new PageScript().On<ServerRequest>(MonitorOperations.SettingsRead, _ => new SettingsView { RetentionDays = 3, MostRetentionDays = 30, NotRunningUnavailable = notRunning, AllocationsUnavailable = allocations });

        string html = await PageBench.DrawOnceAsync<LagSettings>(script, ("ServerId", Server));

        Assert.Equal((notRunning ? 1 : 0) + (allocations ? 1 : 0), html.Split("n/a on this server").Length - 1);
    }

    [Fact]
    public async Task A_tab_holds_still_when_the_page_draws_again_and_reads_again_on_a_tick()
    {
        PageScript script = new PageScript().On<OverviewRequest>(MonitorOperations.OverviewRead, _ => new OverviewView());
        await using var bench = new PageBench(script);

        await bench.DrawAsync<OverviewTab>(("ServerId", Server), ("RangeMinutes", 5), ("Zone", Zone), ("Tick", 0));

        // The page draws again for its notices only, as it does with Live off.
        await bench.ChangeAsync(("Live", false));
        Assert.Equal(1, script.Count(MonitorOperations.OverviewRead));

        await bench.ChangeAsync(("Tick", 1));
        Assert.Equal(2, script.Count(MonitorOperations.OverviewRead));
    }

    [Fact]
    public async Task A_slow_answer_for_the_server_before_is_dropped()
    {
        var first = new TaskCompletionSource<object?>();
        PageScript script = new PageScript().OnLater<OverviewRequest>(MonitorOperations.OverviewRead, request =>
            request.Server == Server ? first.ComesAsync() : Task.FromResult<object?>(new OverviewView { Latest = DateTime.UtcNow, GcMode = "of the second" }));
        await using var bench = new PageBench(script);

        await bench.BeginAsync<OverviewTab>(("ServerId", Server), ("RangeMinutes", 5), ("Zone", Zone));
        await bench.ChangeAsync(("ServerId", Other));
        await bench.HtmlWithAsync("of the second");
        first.SetResult(new OverviewView { Latest = DateTime.UtcNow, GcMode = "of the first" });

        // The page takes what comes in on one thread, in order, so it has dealt with that answer before it gives its HTML.
        string html = await bench.HtmlAsync();
        Assert.Contains("of the second", html, StringComparison.Ordinal);
        Assert.DoesNotContain("of the first", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Inside_gets_the_result_from_the_server_it_ran_on_and_asks_for_it_once(bool backAgain)
    {
        // Held back, because one that has its answer ends the timing, and a second asker would then find nothing to ask for.
        var result = new TaskCompletionSource<object?>();
        PageScript script = new PageScript()
            .On<InsideSearch>(MonitorOperations.InsideFind, _ => new InsideFound(null, []))
            .OnLater<ServerRequest>(MonitorOperations.InsideRead, _ => result.ComesAsync());
        var memory = new PageMemory();
        InsideMemory timing = memory.Inside(Server);
        timing.Searched = true;
        timing.Until = DateTime.UtcNow.AddSeconds(1);
        await using var bench = new PageBench(script);

        await bench.BeginAsync<InsideTab>(("ServerId", Server), ("Memory", memory), ("Rights", s_operator));
        await bench.ChangeAsync(("ServerId", Other));

        if (backAgain)
            await bench.ChangeAsync(("ServerId", Server));

        await TimedTabs.UntilAsync(() => script.Count(MonitorOperations.InsideRead) > 0);
        await TimedTabs.AllLookedAgainAsync();
        result.SetResult(new InsideView { Finished = true });
        await TimedTabs.UntilAsync(() => !timing.Busy);

        Assert.NotNull(timing.Result);
        Assert.Null(memory.Inside(Other).Result);
        Assert.Equal(Server, Assert.IsType<ServerRequest>(Assert.Single(script.Asked, asked => asked.Operation == MonitorOperations.InsideRead).Request).Server);
    }

    [Fact]
    public async Task The_page_says_when_times_are_utc_because_the_browser_didnt_say_its_zone()
    {
        PageScript script = new PageScript { Broken = true }.On<PageRequest>(MonitorOperations.PageRead, _ => new PageView { RetentionDays = 3 });

        string html = await PageBench.DrawOnceAsync<MonitorPage>(script);

        Assert.Contains("Times on this page are in UTC", html, StringComparison.Ordinal);
        Assert.Contains("No servers are connected.", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1d, 1d, true, "0.00", "No change")]
    [InlineData(33.4d, 33.6d, false, "0", "+1 (+3%), worse")]
    [InlineData(33.6d, 34.4d, false, "0", "No change")]
    [InlineData(0.944d, 0.946d, true, "0.00", "+0.01 (+1%), better")]
    [InlineData(20d, 18d, false, "0.0", "-2.0 (-10%), better")]
    public void A_change_follows_the_two_figures_as_shown(double before, double after, bool higherIsBetter, string format, string change) =>
        Assert.Equal(change, MonitorCompareReads.Change(before, after, higherIsBetter, format));

    private static Task<string> ReportAsync(RunResultResponse run, ReaderClock zone) =>
        PageBench.DrawOnceAsync<RunReport>(new PageScript(), ("Run", RunViews.Of(run, "Main")), ("Zone", zone));
}
