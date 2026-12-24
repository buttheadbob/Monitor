using System.Globalization;
using System.Reflection;
using Microsoft.JSInterop;
using Quasar.Plugin.Abstractions.Operations;
using Microsoft.Extensions.DependencyInjection;
using SenX.Monitor.Browser.Components;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Pages;
using SenX.Monitor.Browser.Services;
using SenX.Monitor.Components.Charts;
using SenX.Monitor.Contracts;
using SenX.Monitor.Quasar;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>That the pages never show one server's, range's or request's figures as another's, and say so when a read fails.</summary>
public sealed class BrowserPageFixTests
{
    private const string Server = "a/1";
    private const string Other = "b/2";

    private static readonly PageRights s_operator = new(true, false, false);
    private static readonly DateTime s_past = new(2026, 11, 15, 3, 12, 9, DateTimeKind.Utc);
    private static readonly ReaderClock s_zone = new();

    private static PageScript Worldly(Func<RangeRequest, Task<object?>> types) => new PageScript()
        .On<RangeRequest>(MonitorOperations.WorldRead, _ => new WorldView { BlockTypesTime = s_past, OfflineTime = s_past, Offline = [new CostRow("Owner", 1d, 0d, 1d, string.Empty, 100d)] })
        .OnLater(MonitorOperations.BlockTypesRead, types);

    private static Task<object?> Answer(object? answer) => Task.FromResult(answer);

    private static string Named(string name, int index) => name + index.ToString(CultureInfo.InvariantCulture);

    private static List<BlockTypeCount> Many(string name) => Enumerable.Range(0, 30).Select(index => new BlockTypeCount(Named(name, index), 5L, 1L)).ToList();

    [Fact]
    public void Names_on_one_chart_share_no_colour_while_there_are_free_ones()
    {
        // The second and third would get the first one's colour.
        List<string> clashing = Enumerable.Range(0, 1000).Select(index => Named("Name ", index)).Where(name => ChartColors.For(name) == ChartColors.At(6)).Take(3).Order(StringComparer.Ordinal).ToList();

        Assert.Equal([ChartColors.At(6), ChartColors.At(7), ChartColors.At(0)], ChartColors.Apart(clashing));

        // Live figures change places all the time, and a line mustn't take another's colour when they do.
        Assert.Equal([ChartColors.At(0), ChartColors.At(7), ChartColors.At(6)], ChartColors.Apart(Enumerable.Reverse(clashing)));

        List<string> many = ChartColors.Apart(Enumerable.Range(0, 12).Select(index => Named("Name ", index)));
        Assert.Equal(12, many.Count);
        Assert.Equal(ChartColors.Count, many.Take(ChartColors.Count).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task Factions_in_a_donut_have_a_colour_each_and_it_says_how_many_are_left_out()
    {
        List<WorldFaction> factions = Enumerable.Range(0, 20).Select(index => new WorldFaction(Named("Faction ", index), index < 3 ? 1d : 0d, 1d, 100d - index, 1d)).ToList();
        PageScript script = new PageScript().On<RangeRequest>(MonitorOperations.WorldRead, _ => new WorldView { Factions = factions });

        string html = await PageBench.DrawOnceAsync<WorldTab>(script, ("ServerId", Server), ("RangeMinutes", 5), ("Zone", s_zone));
        string blocks = html[html.IndexOf("aria-label=\"Blocks by faction\"", StringComparison.Ordinal)..html.IndexOf("aria-label=\"Online members by faction\"", StringComparison.Ordinal)];

        Assert.Equal(8, Enumerable.Range(0, 8).Count(color => blocks.Contains("monitor-slice " + ChartColors.At(color) + "\"", StringComparison.Ordinal)));
        Assert.Contains("Top 8 of 20", html, StringComparison.Ordinal);

        // The 17 with nobody online aren't missing from the other one.
        Assert.Equal(1, html.Split("Top ").Length - 1);
    }

    [Fact]
    public async Task The_tree_of_another_range_goes_at_once_and_does_not_come_back_when_the_read_fails()
    {
        var second = new TaskCompletionSource<object?>();
        PageScript script = new PageScript().OnLater<RangeRequest>(MonitorOperations.TreeRead, request =>
            request.Minutes == 5 ? Answer(new TreeView([new TreePart(1, 0, "Frame", 1d, 1d, 100d, false, false, "Main")])) : second.ComesAsync());
        await using var bench = new PageBench(script);
        Assert.Contains("Parts of the frame", await bench.DrawAsync<TreeTab>(("ServerId", Server), ("RangeMinutes", 5), ("Zone", s_zone)), StringComparison.Ordinal);

        await bench.ChangeAsync(("RangeMinutes", 10080));
        string loading = await bench.HtmlAsync();
        Assert.DoesNotContain("Parts of the frame", loading, StringComparison.Ordinal);
        Assert.Contains("Loading...", loading, StringComparison.Ordinal);

        second.SetException(new JSException("429"));
        Assert.DoesNotContain("Parts of the frame", await bench.HtmlWithAsync("Monitor couldn&#x27;t read this."), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_range_takes_the_overviews_events_away_and_leaves_its_latest_figures()
    {
        var second = new TaskCompletionSource<object?>();
        var view = new OverviewView { Latest = DateTime.UtcNow, GcMode = "Server GC", Events = [new OverviewEvent(s_past, "Saved")], ThreadChanges = [new OverviewEvent(s_past, "Jumped")] };
        PageScript script = new PageScript().OnLater<OverviewRequest>(MonitorOperations.OverviewRead, request => request.Minutes == 5 ? Answer(view) : second.ComesAsync());
        await using var bench = new PageBench(script);
        Assert.Contains("<h2>Events</h2>", await bench.DrawAsync<OverviewTab>(("ServerId", Server), ("RangeMinutes", 5), ("Zone", s_zone)), StringComparison.Ordinal);

        await bench.ChangeAsync(("RangeMinutes", 60));
        string html = await bench.HtmlAsync();
        Assert.DoesNotContain("<h2>Events</h2>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<h2>Thread changes</h2>", html, StringComparison.Ordinal);
        Assert.Contains("Server GC", html, StringComparison.Ordinal);

        second.SetResult(view);
        Assert.Contains("<h2>Events</h2>", await bench.HtmlWithAsync("<h2>Events</h2>"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_range_takes_the_block_type_changes_away_until_its_own_are_in()
    {
        var second = new TaskCompletionSource<object?>();
        await using var bench = new PageBench(Worldly(request => request.Minutes == 5 ? Answer(Many("Type ")) : second.ComesAsync()));
        Assert.Contains("Every block type now", await bench.DrawAsync<WorldTab>(("ServerId", Server), ("RangeMinutes", 5), ("Zone", s_zone)), StringComparison.Ordinal);

        await bench.ChangeAsync(("RangeMinutes", 60));
        string html = await bench.HtmlAsync();
        Assert.DoesNotContain("Every block type now", html, StringComparison.Ordinal);
        Assert.Contains("Costing time while offline", html, StringComparison.Ordinal);

        second.SetResult(Many("Type "));
        Assert.Contains("Every block type now", await bench.HtmlWithAsync("Every block type now"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Block_types_that_cant_be_read_say_so_themselves_and_are_tried_again_with_live_off()
    {
        int asked = 0;
        PageScript script = Worldly(_ => asked++ == 0 ? throw new JSException("429") : Answer(Many("Type ")));
        await using var bench = new PageBench(script);

        string html = await bench.DrawAsync<WorldTab>(("ServerId", Server), ("RangeMinutes", 5), ("Zone", s_zone), ("Live", false));
        Assert.Equal(1, asked);
        Assert.Contains("Monitor couldn&#x27;t read the block types.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("These figures are from the last answer", html, StringComparison.Ordinal);

        await bench.ChangeAsync();
        html = await bench.HtmlWithAsync("Every block type now");
        Assert.Contains("Every block type now", html, StringComparison.Ordinal);
        Assert.DoesNotContain("read the block types", html, StringComparison.Ordinal);
        Assert.Equal(1, script.Count(MonitorOperations.WorldRead));

        await bench.ChangeAsync();
        Assert.Equal(2, asked);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("99999999999")]
    [InlineData("")]
    public async Task A_range_in_the_address_that_isnt_a_number_is_left_out(string minutes)
    {
        await using var bench = new PageBench(Paged(), "http://localhost/monitor?minutes=" + minutes);

        await bench.DrawAsync<MonitorPage>();

        Assert.Equal(5, Assert.IsType<OverviewRequest>(bench.Script.Asked.Last(asked => asked.Operation == MonitorOperations.OverviewRead).Request).Minutes);
    }

    private static PageScript Paged() => new PageScript { Broken = true }
        .On<PageRequest>(MonitorOperations.PageRead, request => new PageView
        {
            Connected = [new PageServer(Server, "First", string.Empty), new PageServer(Other, "Second", string.Empty)],
            Server = request.Server is Other ? Other : Server,
            RetentionDays = 3,
        })
        .On<OverviewRequest>(MonitorOperations.OverviewRead, request => new OverviewView { Latest = DateTime.UtcNow, GcMode = request.Server + " over " + request.Minutes.ToString(CultureInfo.InvariantCulture) })
        .On<ServerRequest>(MonitorOperations.RunsList, _ => new RunsView { Indexed = true })
        .On<ServerRequest>(MonitorOperations.IncidentsList, _ => new List<IncidentRow>())
        .On<IncidentRequest>(MonitorOperations.IncidentRead, request => new IncidentView { Id = request.Id, Opened = s_past, Closed = s_past, Reason = request.Id + " on " + request.Server });

    [Fact]
    public async Task The_page_follows_an_address_it_didnt_write()
    {
        await using var bench = new PageBench(Paged(), "http://localhost/monitor?tab=runs");
        Assert.Contains("No saved runs on this server yet.", await bench.DrawAsync<MonitorPage>(), StringComparison.Ordinal);

        // Another server's incident, which is only looked for there.
        await bench.GoToAsync("http://localhost/monitor?server=b%2F2&minutes=60&incident=lag-1");
        Assert.Contains("lag-1 on b/2", await bench.HtmlWithAsync("lag-1 on b/2"), StringComparison.Ordinal);
        Assert.DoesNotContain(bench.Script.Asked, asked => asked.Request is IncidentRequest { Server: Server });
        Assert.Contains("tab=incidents", bench.Address, StringComparison.OrdinalIgnoreCase);

        // Quasar's own link to Monitor says nothing but the page: its first tab, on the server and range picked.
        await bench.GoToAsync("http://localhost/monitor");
        Assert.Contains("b/2 over 60", await bench.HtmlWithAsync("b/2 over 60"), StringComparison.Ordinal);
        Assert.Contains("tab=overview", bench.Address, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_link_to_a_server_monitor_doesnt_know_ends_on_the_address_of_the_one_shown()
    {
        await using var bench = new PageBench(Paged(), "http://localhost/monitor?server=b%2F2&minutes=60");
        await bench.DrawAsync<MonitorPage>();

        await bench.GoToAsync("http://localhost/monitor?server=gone&incident=lag-1");
        Assert.Contains("a/1 over 60", await bench.HtmlWithAsync("a/1 over 60"), StringComparison.Ordinal);
        Assert.Contains("server=a%2F1", bench.Address, StringComparison.Ordinal);
        Assert.DoesNotContain(bench.Script.Asked, asked => asked.Request is IncidentRequest);
    }

    [Fact]
    public async Task What_the_page_writes_in_the_address_changes_nothing_and_another_page_is_left_alone()
    {
        await using var bench = new PageBench(Paged());
        await bench.DrawAsync<MonitorPage>();

        await bench.OnPageAsync<MonitorPage>(page => page.PickServerAsync(Other));
        Assert.Contains("b/2 over 5", await bench.HtmlWithAsync("b/2 over 5"), StringComparison.Ordinal);
        Assert.Contains("server=b%2F2", bench.Address, StringComparison.Ordinal);

        await bench.GoToAsync("http://localhost/servers?tab=runs");
        await bench.ChangeAsync();
        Assert.Equal("http://localhost/servers?tab=runs", bench.Address);
    }

    [Fact]
    public async Task A_request_that_is_never_answered_fails_and_one_the_tab_gave_up_does_not()
    {
        var silent = new SilentJs();

        JSException late = await Assert.ThrowsAsync<JSException>(async () => await new MonitorClient(silent).AskAsync<PageView>(MonitorOperations.PageRead, new PageRequest(null), TimeSpan.FromMilliseconds(20), CancellationToken.None));
        Assert.Contains("too long", late.Message, StringComparison.Ordinal);

        using var closing = new CancellationTokenSource();
        ValueTask<PageView> closed = new MonitorClient(silent).AskAsync<PageView>(MonitorOperations.PageRead, new PageRequest(null), closing.Token);
        await closing.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await closed);
    }

    [Fact]
    public void The_page_waits_a_little_longer_than_the_server_works()
    {
        var services = new ServiceCollection();
        MonitorQuasarPlugin.AddPageReads(services, MonitorOperations.PluginId);
        List<QuasarOperation> operations = services.Select(service => service.ImplementationInstance).OfType<QuasarOperation>().ToList();

        Assert.NotEmpty(operations);
        Assert.All(operations, operation => Assert.Equal((operation.Metadata.Deadline ?? QuasarOperationMetadata.DefaultDeadline) + TimeSpan.FromSeconds(10), MonitorClient.LimitOf(operation.OperationId)));
    }

    private sealed class SilentJs : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    [Fact]
    public async Task An_incident_open_when_its_lag_ends_gets_its_whole_chart_and_its_worst_evidence()
    {
        DateTime ended = DateTime.UtcNow.AddMinutes(30);
        var going = new IncidentView { Id = "lag-1", Opened = s_past, Evidence = [new EvidenceView { Found = "first" }, new EvidenceView { Found = "second" }], Worst = 0 };
        IncidentView now = going;
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.IncidentsList, _ => new List<IncidentRow>())
            .On<IncidentRequest>(MonitorOperations.IncidentRead, _ => now);
        await using var bench = new PageBench(script);
        string html = await bench.DrawAsync<IncidentsTab>(("ServerId", Server), ("Zone", s_zone), ("Show", "lag-1"), ("ShowVersion", 1));
        Assert.Equal(1, html.Split("data-quasar-open=\"true\"").Length - 1);

        now = going with { Closed = ended, Worst = 1, Outcome = "It ended." };
        await bench.ChangeAsync(("Tick", 1));
        html = await bench.HtmlWithAsync("It ended.");

        // The one being read stays open.
        Assert.Equal(2, html.Split("data-quasar-open=\"true\"").Length - 1);
        Assert.Equal(ended.AddMinutes(5), await bench.OnPageAsync<IncidentsTab, DateTime>(tab => tab.ChartEnds));
    }

    [NeedsLocaleDataFact("zone:Europe/Berlin")]
    public async Task An_event_in_the_hour_that_comes_twice_is_compared_around_its_own_time()
    {
        // 02:30 in Berlin twice that night, and this is the first.
        var happened = new DateTime(2026, 10, 25, 0, 30, 0, DateTimeKind.Utc);
        var berlin = new ReaderClock();
        berlin.Set("Europe/Berlin", 0);
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.CompareEvents, _ => new List<CompareEvent> { new(happened, "Restarted") })
            .On<CompareRequest>(MonitorOperations.CompareRead, _ => new ComparedView());
        await using var bench = new PageBench(script);
        await bench.DrawAsync<CompareTab>(("ServerId", Server), ("Zone", berlin));

        await bench.OnPageAsync<CompareTab>(tab => tab.PickEventAsync(0));

        Assert.Equal(
            new CompareRequest(Server, happened.AddMinutes(-30), happened, happened, happened.AddMinutes(30)),
            Assert.Single(script.Asked, asked => asked.Operation == MonitorOperations.CompareRead).Request);
    }

    [Fact]
    public async Task Patches_can_be_read_again_and_say_when_they_were()
    {
        int asked = 0;
        PageScript script = new PageScript().On<ServerRequest>(MonitorOperations.PatchesRead, _ => ++asked switch
        {
            1 => new PatchesView { Methods = [new PatchedMethod("Old.Method", [new MethodPatch("A plugin", "Prefix")])] },
            2 => new PatchesView(),
            _ => new PatchesView { Problem = "The server is offline." },
        });
        var memory = new PageMemory();
        await using var bench = new PageBench(script);
        Assert.Contains("Read at ", await bench.DrawAsync<PatchesTab>(("ServerId", Server), ("Memory", memory), ("Rights", s_operator), ("Zone", s_zone)), StringComparison.Ordinal);
        memory.Patches(Server).Chosen.Add("Old.Method");

        await bench.OnPageAsync<PatchesTab>(tab => tab.LoadAsync());
        await bench.ChangeAsync();
        Assert.Contains("No other plugin has patched anything", await bench.HtmlAsync(), StringComparison.Ordinal);
        Assert.Empty(memory.Patches(Server).Chosen);

        // One that fails leaves what was read, with its time.
        await bench.OnPageAsync<PatchesTab>(tab => tab.LoadAsync());
        await bench.ChangeAsync();
        string html = await bench.HtmlAsync();
        Assert.Contains("The server is offline.", html, StringComparison.Ordinal);
        Assert.Contains("Read at ", html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_old_time_says_its_date()
    {
        var clock = new ReaderClock();
        clock.Set(null, 120);

        Assert.Equal("05:12:09", clock.ClockOrDate(s_past, s_past.AddHours(18)));

        // Past midnight where the reader is, though not in UTC.
        Assert.Equal("2026-11-15 05:12", clock.ClockOrDate(s_past, s_past.AddHours(19)));
    }

    [Fact]
    public async Task Old_figures_are_shown_with_their_date()
    {
        string overview = await PageBench.DrawOnceAsync<OverviewTab>(new PageScript().On<OverviewRequest>(MonitorOperations.OverviewRead, _ => new OverviewView { Latest = s_past }), ("ServerId", Server), ("RangeMinutes", 5), ("Zone", s_zone));
        string discord = await PageBench.DrawOnceAsync<DiscordSettings>(new PageScript().On<ServerRequest>(MonitorOperations.DiscordRead, _ => new DiscordView { FailedAt = s_past }), ("ServerId", Server), ("Zone", s_zone));

        Assert.Contains("No data since 2026-11-15 03:12", overview, StringComparison.Ordinal);
        Assert.Contains("Last post failed at 2026-11-15 03:12", discord, StringComparison.Ordinal);
    }

    private static readonly SavedRun[] s_runs = [Run("three"), Run("two"), Run("one")];

    private static SavedRun Run(string id) => new(id, s_past, "Someone", 10d, 1d, 5d, false);

    [Fact]
    public async Task The_comparison_asked_for_last_is_the_one_shown()
    {
        var slow = new TaskCompletionSource<object?>();
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.RunsList, _ => new RunsView { Indexed = true, Rows = s_runs })
            .On<RunRequest>(MonitorOperations.RunRead, _ => new RunView())
            .OnLater<RunCompareRequest>(MonitorOperations.RunsCompare, request => request.Before == "one" ? slow.ComesAsync() : Answer(new ComparedView { Figures = [new ComparedFigure("The later", "1")] }));
        await using var bench = new PageBench(script);
        await bench.DrawAsync<RunsTab>(("ServerId", Server), ("Zone", s_zone));

        StartedWork first = await bench.StartOnPageAsync<RunsTab>(tab => tab.CompareWithAsync(s_runs[2]));
        await bench.OnPageAsync<RunsTab>(tab => tab.CompareWithAsync(s_runs[1]));
        slow.SetResult(new ComparedView { Figures = [new ComparedFigure("The earlier", "1")] });
        await first.EndAsync();
        await bench.ChangeAsync();

        string html = await bench.HtmlAsync();
        Assert.Contains("The later", html, StringComparison.Ordinal);
        Assert.DoesNotContain("The earlier", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_that_opens_slowly_leaves_the_comparison_asked_for_since()
    {
        var slow = new TaskCompletionSource<object?>();
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.RunsList, _ => new RunsView { Indexed = true, Rows = s_runs })
            .OnLater<RunRequest>(MonitorOperations.RunRead, _ => slow.ComesAsync())
            .On<RunCompareRequest>(MonitorOperations.RunsCompare, _ => new ComparedView { Figures = [new ComparedFigure("The comparison", "1")] });
        await using var bench = new PageBench(script);
        await bench.BeginAsync<RunsTab>(("ServerId", Server), ("Zone", s_zone));

        await bench.OnPageAsync<RunsTab>(tab => tab.CompareWithAsync(s_runs[1]));
        slow.SetResult(new RunView());

        Assert.Contains("The comparison", await bench.HtmlWithAsync("The comparison"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_result_that_cant_be_read_at_first_is_asked_for_again()
    {
        int asked = 0;
        PageScript script = new PageScript().On<ServerRequest>(MonitorOperations.InsideRead, _ => ++asked switch
        {
            1 => throw new JSException("503"),
            2 => new InsideView { Problem = "The server didn't answer." },
            _ => new InsideView { Finished = true },
        });
        var memory = new PageMemory();
        InsideMemory timing = memory.Inside(Server);
        timing.Searched = true;
        timing.Until = DateTime.UtcNow;
        await using var bench = new PageBench(script);
        await bench.BeginAsync<InsideTab>(("ServerId", Server), ("Memory", memory), ("Rights", s_operator));

        await TimedTabs.UntilAsync(() => !timing.Busy);
        Assert.NotNull(timing.Result);
        Assert.Null(timing.Message);
        Assert.Equal(3, asked);
    }

    [Fact]
    public async Task A_run_that_is_deleted_takes_away_what_an_earlier_try_said()
    {
        int asked = 0;
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.RunsList, _ => new RunsView { Indexed = true })
            .On<RunRequest>(MonitorOperations.RunDelete, _ => asked++ == 0 ? throw new JSException("503") : new RunsView { Indexed = true });
        await using var bench = new PageBench(script, answer: true);
        await bench.DrawAsync<RunsTab>(("ServerId", Server), ("Zone", s_zone));

        await bench.OnPageAsync<RunsTab>(tab => tab.DeleteAsync(s_runs[0]));
        await bench.ChangeAsync();
        Assert.Contains("The run wasn&#x27;t deleted.", await bench.HtmlAsync(), StringComparison.Ordinal);

        await bench.OnPageAsync<RunsTab>(tab => tab.DeleteAsync(s_runs[0]));
        await bench.ChangeAsync();
        Assert.DoesNotContain("The run wasn&#x27;t deleted.", await bench.HtmlAsync(), StringComparison.Ordinal);
    }

    private static SettingsView Settings(double simBelow) => new() { Lag = new LagLimits { SimBelow = simBelow, Seconds = 5 }, RetentionDays = 3, MostRetentionDays = 30 };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Settings_typed_while_a_save_is_on_its_way_are_kept(bool typed)
    {
        var saving = new TaskCompletionSource<object?>();
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.SettingsRead, _ => Settings(0.9d))
            .OnLater<SettingsSaveRequest>(MonitorOperations.SettingsSave, _ => saving.ComesAsync());
        await using var bench = new PageBench(script);
        await bench.DrawAsync<LagSettings>(("ServerId", Server));
        await bench.OnPageAsync<LagSettings, double>(form => form.Lag.SimBelow = 0.01d);

        StartedWork saved = await bench.StartOnPageAsync<LagSettings>(form => form.SaveAsync(LagSettings.Part.Lag));

        if (typed)
            await bench.OnPageAsync<LagSettings, double>(form => form.Lag.SimBelow = 0.55d);

        // The server moved it to the lowest allowed.
        saving.SetResult(new SettingsSaved(["Saved."], Settings(0.1d)));
        await saved.EndAsync();

        Assert.Equal(0.01d, Assert.IsType<SettingsSaveRequest>(script.Asked[^1].Request).Lag!.SimBelow);
        Assert.Equal(typed ? 0.55d : 0.1d, await bench.OnPageAsync<LagSettings, double>(form => form.Lag.SimBelow));
    }

    [Fact]
    public async Task Settings_that_cant_be_read_for_another_server_say_so()
    {
        PageScript script = new PageScript().On<ServerRequest>(MonitorOperations.SettingsRead, request =>
            request.Server == Server ? Settings(0.9d) with { NotRunningUnavailable = true } : throw new JSException("503"));
        await using var bench = new PageBench(script);
        Assert.Contains("n/a on this server", await bench.DrawAsync<LagSettings>(("ServerId", Server)), StringComparison.Ordinal);

        await bench.ChangeAsync(("ServerId", Other));
        string html = await bench.HtmlWithAsync("Try again");

        Assert.Contains("Try again", html, StringComparison.Ordinal);
        Assert.DoesNotContain("n/a on this server", html, StringComparison.Ordinal);
        Assert.Contains("What counts as lag", html, StringComparison.Ordinal);
    }

    [NeedsLocaleDataFact("culture:de-DE")]
    public async Task A_dial_is_read_out_as_it_is_drawn()
    {
        CultureInfo before = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            string html = await PageBench.DrawOnceAsync<Gauge>(new PageScript(), ("Title", "Sim speed"), ("Value", 0.98d));

            Assert.Contains("aria-label=\"Sim speed: 0.98\"", html, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public async Task A_timing_that_ended_says_so_to_a_screen_reader()
    {
        var memory = new PageMemory();
        memory.Inside(Server).Searched = true;
        memory.Inside(Server).Result = new InsideView { Finished = true };
        memory.Patches(Server).View = new PatchesView();
        memory.Patches(Server).Audit = new AuditView { Seconds = 5 };

        Assert.Contains("role=\"status\">Finished.</span>", await PageBench.DrawOnceAsync<InsideTab>(new PageScript(), ("ServerId", Server), ("Memory", memory), ("Rights", s_operator)), StringComparison.Ordinal);
        Assert.Contains("role=\"status\">Finished.</span>", await PageBench.DrawOnceAsync<PatchesTab>(new PageScript(), ("ServerId", Server), ("Memory", memory), ("Rights", s_operator)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Looking_inside_while_a_timing_goes_on_leaves_its_result()
    {
        PageScript script = new PageScript()
            .On<InsideSearch>(MonitorOperations.InsideFind, _ => new InsideFound(null, []))
            .On<ServerRequest>(MonitorOperations.InsideRead, _ => new InsideView { Finished = true });
        var memory = new PageMemory();
        InsideMemory timing = memory.Inside(Server);
        timing.Searched = true;
        timing.Until = DateTime.UtcNow;
        await using var bench = new PageBench(script);
        await bench.BeginAsync<InsideTab>(("ServerId", Server), ("Memory", memory), ("Rights", s_operator), ("StartWith", "Some.Part"), ("StartVersion", 1));
        Assert.Contains("Some.Part is in the search box", await bench.HtmlAsync(), StringComparison.Ordinal);

        await TimedTabs.UntilAsync(() => !timing.Busy);

        // The page draws again once it's done, as it does every few seconds.
        await bench.ChangeAsync();
        Assert.NotNull(timing.Result);
        Assert.Equal("Some.Part", timing.Search);
        Assert.Equal(0, script.Count(MonitorOperations.InsideFind));
    }

    [Fact]
    public async Task A_failed_discord_change_is_not_told_on_another_servers_form()
    {
        var saving = new TaskCompletionSource<object?>();
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.DiscordRead, _ => new DiscordView())
            .OnLater<LinkSaveRequest>(MonitorOperations.LinkSave, _ => saving.ComesAsync());
        await using var bench = new PageBench(script);
        await bench.DrawAsync<DiscordSettings>(("ServerId", Server), ("Zone", s_zone));

        StartedWork saved = await bench.StartOnPageAsync<DiscordSettings>(form => form.SaveLinkAsync());
        await bench.ChangeAsync(("ServerId", Other));
        saving.SetException(new JSException("503"));
        await saved.EndAsync();
        await bench.ChangeAsync();

        Assert.DoesNotContain("That didn&#x27;t work.", await bench.HtmlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Charts_that_close_while_they_start_are_stopped_before_their_script_is_let_go()
    {
        await using var module = new ChartModule();
        var charts = new OpenCharts(module);

        Task drawn = charts.DrawnAsync();
        await charts.DisposeAsync();
        Assert.Equal(["start"], module.Calls);

        module.Started.SetResult(7);
        await drawn;
        Assert.Equal(["start", "stop 7", "let go"], module.Calls);
    }

    private sealed class OpenCharts : ClientCharts
    {
        public OpenCharts(ChartModule module)
        {
            Give("JS", new ModuleJs(module));
            Give("Navigation", new Here());
        }

        // What the page is given when it's drawn, which this isn't: the bench never gets as far as starting a chart.
        private void Give(string name, object service) =>
            typeof(ClientCharts).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(this, service);

        public Task DrawnAsync() => OnAfterRenderAsync(firstRender: true);
    }

    private sealed class Here : Microsoft.AspNetCore.Components.NavigationManager
    {
        public Here() => Initialize("http://localhost/", "http://localhost/monitor");
    }

    private sealed class ModuleJs(ChartModule module) : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => new((TValue)(object)module);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => new((TValue)(object)module);
    }

    private sealed class ChartModule : IJSObjectReference
    {
        public TaskCompletionSource<int> Started { get; } = new();

        public List<string> Calls { get; } = [];

        public ValueTask DisposeAsync()
        {
            Calls.Add("let go");
            return ValueTask.CompletedTask;
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Calls.Add(identifier == "stop" ? "stop " + args![0] : identifier);
            return identifier == "start" ? (TValue)(object)await Started.Task.WaitAsync(cancellationToken) : default!;
        }
    }
}
