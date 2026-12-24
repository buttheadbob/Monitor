using System.Globalization;
using SenX.Monitor.Browser.Components;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Pages;
using SenX.Monitor.Browser.Services;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What the pages show while answers are slow, fail, or come back after the reader has moved on.</summary>
public sealed class BrowserRefreshTests
{
    private const string Server = "a/1";
    private const string Other = "b/2";

    private static readonly PageRights s_operator = new(true, false, false);

    private static ReaderClock Zone
    {
        get
        {
            var zone = new ReaderClock();
            zone.UseUtc();
            return zone;
        }
    }

    private static PageView Page(string server) => new()
    {
        Connected = [new PageServer(Server, "First", string.Empty), new PageServer(Other, "Second", string.Empty)],
        Server = server,
        RetentionDays = 3,
    };

    [Fact]
    public async Task A_refresh_during_a_pick_asks_for_the_server_picked()
    {
        var picked = new TaskCompletionSource<object?>();
        PageScript script = new PageScript { Broken = true }
            .OnLater<PageRequest>(MonitorOperations.PageRead, request => request.Server == Other ? picked.ComesAsync() : Task.FromResult<object?>(Page(Server)))
            .On<OverviewRequest>(MonitorOperations.OverviewRead, request => new OverviewView { Latest = DateTime.UtcNow, GcMode = "of " + request.Server });
        await using var bench = new PageBench(script);
        await bench.DrawAsync<MonitorPage>();
        int before = script.Count(MonitorOperations.PageRead);

        StartedWork pick = await bench.StartOnPageAsync<MonitorPage>(page => page.PickServerAsync(Other));

        // The page's own refresh comes while the pick's answer is still on its way.
        await TimedTabs.UntilAsync(() => script.Count(MonitorOperations.PageRead) >= before + 2);
        Assert.All(script.Asked.Where(asked => asked.Operation == MonitorOperations.PageRead).Skip(before), asked => Assert.Equal(Other, ((PageRequest)asked.Request).Server));

        picked.SetResult(Page(Other));
        await pick.EndAsync();
        Assert.Contains("of b/2", await bench.HtmlWithAsync("of b/2"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answer_slower_than_a_tick_is_still_shown()
    {
        var slow = new TaskCompletionSource<object?>();
        PageScript script = new PageScript().OnLater<OverviewRequest>(MonitorOperations.OverviewRead, _ => slow.ComesAsync());
        await using var bench = new PageBench(script);
        await bench.BeginAsync<OverviewTab>(("ServerId", Server), ("RangeMinutes", 5), ("Zone", Zone));

        for (int tick = 1; tick <= 3; tick++)
            await bench.ChangeAsync(("Tick", tick));

        Assert.Equal(1, script.Count(MonitorOperations.OverviewRead));

        slow.SetResult(new OverviewView { Latest = DateTime.UtcNow, GcMode = "the slow one" });
        Assert.Contains("the slow one", await bench.HtmlWithAsync("the slow one"), StringComparison.Ordinal);

        await bench.ChangeAsync(("Tick", 4));
        Assert.Equal(2, script.Count(MonitorOperations.OverviewRead));
    }

    [Fact]
    public async Task A_list_of_incidents_slower_than_a_tick_is_still_shown()
    {
        var slow = new TaskCompletionSource<object?>();
        PageScript script = new PageScript().OnLater<ServerRequest>(MonitorOperations.IncidentsList, _ => slow.ComesAsync());
        await using var bench = new PageBench(script);
        await bench.BeginAsync<IncidentsTab>(("ServerId", Server), ("Zone", Zone));
        await bench.ChangeAsync(("Tick", 1));
        await bench.ChangeAsync(("Tick", 2));

        Assert.Equal(1, script.Count(MonitorOperations.IncidentsList));

        slow.SetResult(new List<IncidentRow>());
        Assert.Contains("No lag noticed", await bench.HtmlWithAsync("No lag noticed"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_failed_is_tried_again_with_live_off()
    {
        int asked = 0;
        PageScript script = new PageScript().On<OverviewRequest>(MonitorOperations.OverviewRead, _ =>
            asked++ == 0 ? throw new Microsoft.JSInterop.JSException("503") : new OverviewView { Latest = DateTime.UtcNow, GcMode = "back again" });
        await using var bench = new PageBench(script);
        Assert.Contains("tries again by itself", await bench.DrawAsync<OverviewTab>(("ServerId", Server), ("RangeMinutes", 5), ("Zone", Zone), ("Live", false)), StringComparison.Ordinal);

        // The page draws again with nothing changed, as it does every few seconds.
        await bench.ChangeAsync();
        Assert.Contains("back again", await bench.HtmlWithAsync("back again"), StringComparison.Ordinal);

        await bench.ChangeAsync();
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task Another_list_of_costs_never_shows_the_rows_of_the_one_before()
    {
        var second = new TaskCompletionSource<object?>();
        string first = CostLists.All[0].Id;
        PageScript script = new PageScript().OnLater<CostsRequest>(MonitorOperations.CostsRead, request =>
            request.List == first ? Task.FromResult<object?>(new CostsView { Time = DateTime.UtcNow, Rows = [new CostRow("The first one's row", 1d, 0d, 1d, string.Empty, 100d)] }) : second.ComesAsync());
        await using var bench = new PageBench(script);
        Assert.Contains("The first one&#x27;s row", await bench.DrawAsync<CostsTab>(("ServerId", Server), ("RangeMinutes", 5), ("Zone", Zone)), StringComparison.Ordinal);

        StartedWork picked = await bench.StartOnPageAsync<CostsTab>(tab => tab.PickAsync(CostLists.All[1].Id));
        await bench.ChangeAsync();

        Assert.DoesNotContain("The first one&#x27;s row", await bench.HtmlAsync(), StringComparison.Ordinal);

        second.SetResult(new CostsView());
        await picked.EndAsync();
    }

    [Fact]
    public async Task A_comparison_for_the_server_before_is_dropped_when_another_is_picked()
    {
        var slow = new TaskCompletionSource<object?>();
        await using var bench = new PageBench(Comparing(_ => slow.ComesAsync()));
        await bench.DrawAsync<CompareTab>(("ServerId", Server), ("Zone", Zone));

        StartedWork compared = await bench.StartOnPageAsync<CompareTab>(tab => tab.YesterdayAsync());
        await bench.ChangeAsync(("ServerId", Other));
        slow.SetResult(new ComparedView { Problem = "for the server before" });
        await compared.EndAsync();
        await bench.ChangeAsync();

        Assert.DoesNotContain("for the server before", await bench.HtmlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Picking_an_event_while_a_comparison_works_starts_no_other()
    {
        var slow = new TaskCompletionSource<object?>();
        PageScript script = Comparing(_ => slow.ComesAsync());
        await using var bench = new PageBench(script);
        await bench.DrawAsync<CompareTab>(("ServerId", Server), ("Zone", Zone));

        StartedWork first = await bench.StartOnPageAsync<CompareTab>(tab => tab.PickEventAsync(0));
        await bench.OnPageAsync<CompareTab>(tab => tab.PickEventAsync(1));
        Assert.Equal(1, script.Count(MonitorOperations.CompareRead));

        slow.SetResult(new ComparedView { Problem = "nothing then" });
        await first.EndAsync();
        await bench.ChangeAsync();
        Assert.Contains("nothing then", await bench.HtmlAsync(), StringComparison.Ordinal);
    }

    private static PageScript Comparing(Func<CompareRequest, Task<object?>> answer) => new PageScript()
        .On<ServerRequest>(MonitorOperations.CompareEvents, _ => new List<CompareEvent> { new(DateTime.UtcNow.AddHours(-1), "Restarted"), new(DateTime.UtcNow.AddHours(-2), "Mods changed") })
        .OnLater(MonitorOperations.CompareRead, answer);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Patches_gets_the_audit_from_the_server_it_ran_on_and_asks_for_it_once(bool backAgain)
    {
        // Held back, because one that has its answer ends the timing, and a second asker would then find nothing to ask for.
        var result = new TaskCompletionSource<object?>();
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.PatchesRead, _ => new PatchesView())
            .OnLater<ServerRequest>(MonitorOperations.AuditRead, _ => result.ComesAsync());
        var memory = new PageMemory();
        PatchesMemory timing = memory.Patches(Server);
        timing.Until = DateTime.UtcNow.AddSeconds(1);
        await using var bench = new PageBench(script);

        await bench.BeginAsync<PatchesTab>(("ServerId", Server), ("Memory", memory), ("Rights", s_operator));
        await bench.ChangeAsync(("ServerId", Other));

        if (backAgain)
            await bench.ChangeAsync(("ServerId", Server));

        await TimedTabs.UntilAsync(() => script.Count(MonitorOperations.AuditRead) > 0);
        await TimedTabs.AllLookedAgainAsync();
        result.SetResult(new AuditView { Seconds = 5 });
        await TimedTabs.UntilAsync(() => !timing.Busy);

        Assert.Equal(5, timing.Audit.Seconds);
        Assert.Equal(0, memory.Patches(Other).Audit.Seconds);
        Assert.Equal(Server, Assert.IsType<ServerRequest>(Assert.Single(script.Asked, asked => asked.Operation == MonitorOperations.AuditRead).Request).Server);
    }

    [Theory]
    [InlineData(5, 0, true)]
    [InlineData(1440, 1, true)]
    [InlineData(4320, 1, false)]
    [InlineData(10080, 7, true)]
    [InlineData(7, 7, false)]
    [InlineData(-5, 7, false)]
    public void The_page_takes_only_a_range_its_list_offers(int minutes, int retentionDays, bool taken) =>
        Assert.Equal(taken, MonitorPage.Offered(minutes, retentionDays));

    [Fact]
    public async Task A_universe_shows_its_totals_only_when_every_node_can_tell_its_own()
    {
        var whole = new UniverseView("The Cluster", [new FleetServer("c/1", "Node 1", "The Cluster")]) { Players = 3L, Grids = 1234L, Blocks = 5L, Pcu = 6L };

        string html = await UniverseAsync(whole);
        Assert.Contains("1,234", html, StringComparison.Ordinal);
        Assert.DoesNotContain("No totals yet", html, StringComparison.Ordinal);

        html = await UniverseAsync(whole with { Players = null, Grids = null, Blocks = null, Pcu = null, Waiting = ["Node 1"] });
        Assert.Contains("No totals yet: Node 1 hasn&#x27;t said", html, StringComparison.Ordinal);
        Assert.DoesNotContain("1,234", html, StringComparison.Ordinal);
    }

    private static Task<string> UniverseAsync(UniverseView view) => PageBench.DrawOnceAsync<UniverseTab>(
        new PageScript().On<UniverseRequest>(MonitorOperations.UniverseRead, _ => view), ("ServerId", "*universe/c"), ("RangeMinutes", 5), ("Zone", Zone));

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public async Task All_servers_points_to_the_one_servers_own_pages_when_there_is_only_one(int count, bool said)
    {
        var fleet = new FleetView(true, 8, Enumerable.Range(1, count).Select(index => index.ToString(CultureInfo.InvariantCulture)).Select(number => new FleetServer("s" + number, "Server " + number, string.Empty)).ToList());

        string html = await PageBench.DrawOnceAsync<AllServersView>(new PageScript().On<FleetRequest>(MonitorOperations.FleetRead, _ => fleet), ("RangeMinutes", 5), ("Zone", Zone));

        Assert.Equal(said, html.Contains("With one server, its own pages show more", StringComparison.Ordinal));
        Assert.Contains("Server 1", html, StringComparison.Ordinal);
    }
}
