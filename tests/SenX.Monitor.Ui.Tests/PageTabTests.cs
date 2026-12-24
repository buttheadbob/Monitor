using System.Collections.Concurrent;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using SenX.Monitor.Browser.Components;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Pages;
using SenX.Monitor.Browser.Services;
using SenX.Monitor.Components;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>Monitor's page and its tabs: whose server they show, when they ask again, what they offer, and what they draw.</summary>
public sealed class PageTabTests
{
    private const string Server = "a/1";
    private const string Other = "b/2";

    private static readonly DateTime s_total = new(2026, 11, 20, 9, 30, 5, DateTimeKind.Utc);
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
        Shows = server == PageRequest.All ? PageShows.AllServers : PageShows.Server,
        RetentionDays = 3,
        Rights = s_operator,
    };

    private static IElement Tab(IRenderedComponent<MonitorPage> page, string name) => page.FindAll("[role=tab]").Single(tab => tab.TextContent.Trim() == name);

    private static string Picked(IRenderedComponent<MonitorPage> page)
    {
        IElement list = page.Field("Server");
        return list.QuerySelectorAll("option").Single(option => option.GetAttribute("value") == list.GetAttribute("value")).TextContent;
    }

    private static Task PickAsync(IRenderedComponent<MonitorPage> page, string name)
    {
        IElement list = page.Field("Server");
        return list.ChangeAsync(list.QuerySelectorAll("option").Single(option => option.TextContent == name).GetAttribute("value"));
    }

    [Fact]
    public async Task Nothing_of_the_server_before_can_be_used_while_the_one_picked_is_on_its_way()
    {
        var picked = new TaskCompletionSource<object?>();
        PageScript script = new PageScript { Broken = true }
            .OnLater<PageRequest>(MonitorOperations.PageRead, request => request.Server == Other ? picked.ComesAsync() : Task.FromResult<object?>(Page(Server)))
            .On<ServerRequest>(MonitorOperations.RunsList, _ => new RunsView { Online = true, Indexed = true });
        await using var drawn = new DrawnPage(script);
        using IRenderedComponent<MonitorPage> page = drawn.Draw<MonitorPage>(_ => { });
        await Tab(page, MonitorTabs.Runs).ClickAsync();
        Assert.NotNull(page.Button("Start run"));
        Assert.NotEmpty(page.FindAll("a"));

        Task pick = PickAsync(page, "Second");
        await DrawnPage.UntilAsync(page, () => page.FindAll("[role=tab]").Count == 0);

        Assert.Equal("Second", Picked(page));
        Assert.Contains("Loading...", page.Markup, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("button"));
        Assert.Empty(page.FindAll("a"));

        picked.SetResult(Page(Other));
        await pick;

        // The tab that was open is the other server's now.
        await DrawnPage.UntilAsync(page, () => page.FindAll("[role=tab]").Count > 0);
        Assert.Equal("Second", Picked(page));
        Assert.NotNull(page.Button("Start run"));
        Assert.Equal(new ServerRequest(Other), script.Asked.Last(asked => asked.Operation == MonitorOperations.RunsList).Request);
    }

    [Fact]
    public async Task An_incident_on_another_server_opens_once_a_refresh_brings_that_server()
    {
        bool answers = false;
        PageScript script = new PageScript { Broken = true }
            .On<PageRequest>(MonitorOperations.PageRead, request => request.Server switch
            {
                Other when answers => Page(Other),
                Other => throw new JSException("503"),
                _ => Page(Server),
            })
            .On<OverviewRequest>(MonitorOperations.OverviewRead, _ => new OverviewView())
            .On<ServerRequest>(MonitorOperations.IncidentsList, _ => new List<IncidentRow>())
            .On<IncidentRequest>(MonitorOperations.IncidentRead, request => new IncidentView { Id = request.Id, Opened = s_total, Closed = s_total, Reason = "The lag that was linked" });
        await using var bench = new PageBench(script);
        await bench.DrawAsync<MonitorPage>();

        await bench.GoToAsync("http://localhost/monitor?server=b%2F2&incident=lag-1");

        string waiting = await bench.HtmlWithAsync("get an answer from Quasar");
        Assert.Contains("get an answer from Quasar", waiting, StringComparison.Ordinal);
        Assert.DoesNotContain("role=\"tab\"", waiting, StringComparison.Ordinal);
        Assert.Equal(0, script.Count(MonitorOperations.IncidentRead));

        answers = true;

        Assert.Contains("The lag that was linked", await bench.HtmlWithAsync("The lag that was linked"), StringComparison.Ordinal);
        Assert.Equal(new IncidentRequest(Other, "lag-1"), Assert.Single(script.Asked, asked => asked.Operation == MonitorOperations.IncidentRead).Request);
        Assert.Contains("server=b%2F2", bench.Address, StringComparison.Ordinal);
        Assert.Contains("incident=lag-1", bench.Address, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_opened_from_all_servers_starts_on_overview()
    {
        PageScript script = new PageScript { Broken = true }
            .On<PageRequest>(MonitorOperations.PageRead, request => Page(request.Server ?? Server))
            .On<FleetRequest>(MonitorOperations.FleetRead, _ => new FleetView(true, 5, [new FleetServer(Server, "First", string.Empty), new FleetServer(Other, "Second", string.Empty)]))
            .On<RangeRequest>(MonitorOperations.TreeRead, _ => new TreeView([]))
            .On<OverviewRequest>(MonitorOperations.OverviewRead, _ => new OverviewView());
        await using var drawn = new DrawnPage(script);
        using IRenderedComponent<MonitorPage> page = drawn.Draw<MonitorPage>(_ => { });
        await Tab(page, MonitorTabs.Tree).ClickAsync();
        await PickAsync(page, "All servers");
        Assert.Empty(page.FindAll("[role=tab]"));

        await page.Find("button[title='Open Second']").ClickAsync();

        Assert.Equal("Second", Picked(page));
        Assert.Equal(MonitorTabs.Overview, page.Find("[role=tab][aria-selected=true]").TextContent.Trim());
        Assert.Equal(Other, ((OverviewRequest)script.Asked.Last(asked => asked.Operation == MonitorOperations.OverviewRead).Request).Server);
    }

    [Theory]
    [InlineData(MonitorTabs.Patches, MonitorOperations.PatchesRead, "Patches by plugin")]
    [InlineData(MonitorTabs.Inside, MonitorOperations.InsideFind, "Methods")]
    public async Task What_an_offline_server_couldnt_answer_is_asked_again_by_itself_once_it_is_back(string tab, string operation, string table)
    {
        const string Offline = "The server is offline. This needs it running.";
        bool back = false;
        PageScript script = new PageScript { Broken = true }
            .On<PageRequest>(MonitorOperations.PageRead, _ => Page(Server) with { OfflineSince = back ? null : s_total })
            .On<ServerRequest>(MonitorOperations.PatchesRead, _ => back ? new PatchesView { Methods = [new PatchedMethod("A.One()", [new MethodPatch("Some plugin", "Prefix")])] } : new PatchesView { Problem = Offline })
            .On<InsideSearch>(MonitorOperations.InsideFind, _ => back ? new InsideFound(null, [new InsideMethod("id-1", "Outer.Run", "Some plugin")]) : new InsideFound(Offline, []));
        await using var bench = new PageBench(script, "http://localhost/monitor?server=a%2F1&tab=" + tab);
        Assert.Contains(Offline, await bench.DrawAsync<MonitorPage>(), StringComparison.Ordinal);

        // Refreshes while it's away ask it nothing.
        int before = script.Count(MonitorOperations.PageRead);
        await TimedTabs.UntilAsync(() => script.Count(MonitorOperations.PageRead) >= before + 2);
        Assert.Equal(1, script.Count(operation));

        back = true;

        string shown = await bench.HtmlWithAsync("aria-label=\"" + table + "\"");
        Assert.Contains("aria-label=\"" + table + "\"", shown, StringComparison.Ordinal);
        Assert.DoesNotContain(Offline, shown, StringComparison.Ordinal);
        Assert.Equal(2, script.Count(operation));
    }

    [Fact]
    public Task The_tabs_with_a_range_ask_again_on_each_refresh_only_while_live_is_on()
    {
        (string Tab, string Operation)[] tabs =
        [
            (MonitorTabs.Overview, MonitorOperations.OverviewRead),
            (MonitorTabs.Tree, MonitorOperations.TreeRead),
            (MonitorTabs.Costs, MonitorOperations.CostsRead),
            (MonitorTabs.Mods, MonitorOperations.ModsRead),
            (MonitorTabs.Network, MonitorOperations.NetworkRead),
            (MonitorTabs.World, MonitorOperations.WorldRead),
        ];

        // A page each, side by side, because a refresh takes two seconds.
        return Task.WhenAll(tabs.Select(tab => AsksAgainOnlyWhileLiveAsync(tab.Tab, tab.Operation)));
    }

    private static async Task AsksAgainOnlyWhileLiveAsync(string tab, string operation)
    {
        var asked = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        int Count(string of) => asked.GetValueOrDefault(of);

        Func<T, object?> Noted<T>(string of, object answer) => _ =>
        {
            asked.AddOrUpdate(of, 1, (_, count) => count + 1);
            return answer;
        };

        PageScript script = new PageScript { Broken = true }
            .On(MonitorOperations.PageRead, Noted<PageRequest>(MonitorOperations.PageRead, Page(Server)))
            .On(MonitorOperations.OverviewRead, Noted<OverviewRequest>(MonitorOperations.OverviewRead, new OverviewView()))
            .On(MonitorOperations.TreeRead, Noted<RangeRequest>(MonitorOperations.TreeRead, new TreeView([])))
            .On(MonitorOperations.CostsRead, Noted<CostsRequest>(MonitorOperations.CostsRead, new CostsView()))
            .On(MonitorOperations.ModsRead, Noted<ModsRequest>(MonitorOperations.ModsRead, new ModsView()))
            .On(MonitorOperations.NetworkRead, Noted<ServerRequest>(MonitorOperations.NetworkRead, new NetworkView()))
            .On(MonitorOperations.WorldRead, Noted<RangeRequest>(MonitorOperations.WorldRead, new WorldView()))
            .On(MonitorOperations.BlockTypesRead, Noted<RangeRequest>(MonitorOperations.BlockTypesRead, new List<BlockTypeCount>()));
        await using var drawn = new DrawnPage(script);
        using IRenderedComponent<MonitorPage> page = drawn.Draw<MonitorPage>(_ => { });
        await Tab(page, tab).ClickAsync();
        int opened = Count(operation);
        Assert.True(opened > 0, tab + " asked nothing when it opened.");

        await TimedTabs.UntilAsync(() => Count(operation) >= opened + 2);

        await page.Field("Live").ChangeAsync(false);
        int held = Count(operation);
        int refreshes = Count(MonitorOperations.PageRead);

        // The third has begun, so the page has been drawn for the two before it.
        await TimedTabs.UntilAsync(() => Count(MonitorOperations.PageRead) >= refreshes + 3);
        Assert.True(Count(operation) == held, tab + " asked again with Live off.");

        await page.Field("Live").ChangeAsync(true);
        await TimedTabs.UntilAsync(() => Count(operation) > held);
    }

    private static CostRow Cost(string name) => new(name, 1.5d, 0.25d, 4d, "Main", 90d) { CallsPerFrame = 3d, KbPerSecond = 12.5d };

    private static PageScript WithRows() => new PageScript { Broken = true }
        .On<ModsRequest>(MonitorOperations.ModsRead, request => new ModsView { Time = s_total, Mods = [Cost("Some mod")], Mod = request.Mod, Parts = request.Mod == null ? [] : [Cost("Mod.Part")] })
        .On<ServerRequest>(MonitorOperations.NetworkRead, _ => new NetworkView
        {
            SentKb = 120.25d,
            ReceivedKb = 30.5d,
            RpcsIn = 44d,
            Players = [new NetworkPlayer("Alex", 10.5d, 2.25d, 3.5d, 7d, 1d, 48d)],
            SentTime = s_total,
            Sent = [Cost("Game.SentRpc")],
            ReceivedTime = s_total,
            Received = [Cost("Game.ReceivedRpc")],
        });

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public async Task Look_inside_is_only_offered_to_who_may_control_a_server_that_is_there(bool mayControl, bool offline, bool offered)
    {
        PageScript script = WithRows()
            .On<PageRequest>(MonitorOperations.PageRead, _ => Page(Server) with { Rights = new PageRights(mayControl, true, true), OfflineSince = offline ? s_total : null })
            .On<InsideSearch>(MonitorOperations.InsideFind, _ => new InsideFound(null, []));
        await using var drawn = new DrawnPage(script);
        using IRenderedComponent<MonitorPage> page = drawn.Draw<MonitorPage>(_ => { });

        await Tab(page, MonitorTabs.Network).ClickAsync();
        await DrawnPage.RowsAsync(page, "RPCs from clients");
        Assert.Equal(offered ? 1 : 0, page.FindAll("button[aria-label='Look inside Game.ReceivedRpc']").Count);

        await Tab(page, MonitorTabs.Mods).ClickAsync();
        await DrawnPage.RowsAsync(page, "Mods and plugins");
        await page.Find("button[aria-label='Parts of Some mod']").ClickAsync();
        await DrawnPage.RowsAsync(page, "Parts of Some mod");
        Assert.Equal(offered ? 1 : 0, page.FindAll("button[aria-label='Look inside Mod.Part']").Count);

        if (!offered)
            return;

        // It goes to the Inside tab, which looks for that part.
        await page.Find("button[aria-label='Look inside Mod.Part']").ClickAsync();
        Assert.Equal(MonitorTabs.Inside, page.Find("[role=tab][aria-selected=true]").TextContent.Trim());
        Assert.Equal(new InsideSearch(Server, "Mod.Part"), Assert.Single(script.Asked, asked => asked.Operation == MonitorOperations.InsideFind).Request);
    }

    private static IRenderedComponent<T> Draw<T, TView>(DrawnPage page)
        where T : PageTab<TView>
        where TView : class =>
        page.Draw<T>(p => p.Add(t => t.ServerId, Server).Add(t => t.RangeMinutes, 5).Add(t => t.Zone, Zone));

    private static List<string> Texts((string Column, string Text)[] row) => row.Select(cell => cell.Text).ToList();

    [Fact]
    public async Task Mods_says_when_there_is_nothing_yet()
    {
        await using var page = new DrawnPage(new PageScript { Broken = true }.On<ModsRequest>(MonitorOperations.ModsRead, _ => new ModsView()));
        using IRenderedComponent<ModsTab> tab = Draw<ModsTab, ModsView>(page);

        Assert.Contains("No mod or plugin code in the latest total.", tab.Markup, StringComparison.Ordinal);
        Assert.Empty(tab.FindAll("table"));
    }

    [Fact]
    public async Task Mods_lists_each_one_and_opens_and_closes_its_parts()
    {
        PageScript script = WithRows();
        await using var page = new DrawnPage(script);
        using IRenderedComponent<ModsTab> tab = Draw<ModsTab, ModsView>(page);

        List<string> row = Texts(Assert.Single(await DrawnPage.RowsAsync(tab, "Mods and plugins")));
        Assert.EndsWith("Some mod", row[0], StringComparison.Ordinal);
        Assert.Equal(["1.50", "0.25", "4.00", "3", "Main"], row[1..]);
        Assert.Contains("Latest total, ", tab.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("No mod or plugin code", tab.Markup, StringComparison.Ordinal);

        await tab.Find("button[aria-label='Parts of Some mod']").ClickAsync();
        Assert.Equal(["Mod.Part", "1.50", "0.25", "4.00", "3", "Main"], Texts(Assert.Single(await DrawnPage.RowsAsync(tab, "Parts of Some mod"))));
        Assert.Equal([new ModsRequest(Server, null), new ModsRequest(Server, "Some mod")], script.Asked.Select(asked => asked.Request));

        await tab.Find("button[aria-label='Parts of Some mod']").ClickAsync();
        Assert.Empty(tab.FindAll("table[aria-label='Parts of Some mod']"));
    }

    [Fact]
    public async Task A_mod_with_no_parts_in_the_total_says_so()
    {
        PageScript script = new PageScript { Broken = true }.On<ModsRequest>(MonitorOperations.ModsRead, request => new ModsView { Time = s_total, Mods = [Cost("Some mod")], Mod = request.Mod });
        await using var page = new DrawnPage(script);
        using IRenderedComponent<ModsTab> tab = Draw<ModsTab, ModsView>(page);
        await DrawnPage.RowsAsync(tab, "Mods and plugins");

        await tab.Find("button[aria-label='Parts of Some mod']").ClickAsync();

        Assert.Contains("Nothing from this one made the latest total's top rows.", tab.WordsOf(".monitor-details"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Network_says_when_there_is_nothing_yet()
    {
        await using var page = new DrawnPage(new PageScript { Broken = true }.On<ServerRequest>(MonitorOperations.NetworkRead, _ => new NetworkView()));
        using IRenderedComponent<NetworkTab> tab = Draw<NetworkTab, NetworkView>(page);
        await DrawnPage.UntilAsync(tab, () => tab.Markup.Contains("Nobody online", StringComparison.Ordinal));

        Assert.Empty(tab.FindAll(".monitor-tiles"));

        // One for what's sent, and one for what comes in.
        Assert.Equal(2, tab.FindAll("section").Count(part => part.TextContent.Contains("No RPCs in the latest total.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Network_shows_the_traffic_each_player_and_the_rpcs_both_ways()
    {
        await using var page = new DrawnPage(WithRows());
        using IRenderedComponent<NetworkTab> tab = Draw<NetworkTab, NetworkView>(page);

        Assert.Equal(["Alex", "10.5", "2.3", "3.5", "7.0", "1", "48"], Texts(Assert.Single(await DrawnPage.RowsAsync(tab, "Players now"))));
        Assert.Equal(["Game.SentRpc", "12.5", "3"], Texts(Assert.Single(await DrawnPage.RowsAsync(tab, "RPCs sent"))));
        Assert.Equal(["Game.ReceivedRpc", "1.50", "0.25", "4.00", "3", "Main"], Texts(Assert.Single(await DrawnPage.RowsAsync(tab, "RPCs from clients"))));

        string tiles = tab.WordsOf(".monitor-tiles");
        Assert.Contains("120.3 KB/s", tiles, StringComparison.Ordinal);
        Assert.Contains("30.5 KB/s", tiles, StringComparison.Ordinal);
        Assert.Contains("44/s", tiles, StringComparison.Ordinal);
        Assert.DoesNotContain("No RPCs in the latest total.", tab.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Help_on_the_tree_goes_to_the_wiki_for_what_each_part_needs_explained()
    {
        PageScript script = new PageScript { Broken = true }.On<RangeRequest>(MonitorOperations.TreeRead, _ => new TreeView(
        [
            new TreePart(1, 0, "Frame", 16d, 1d, 100d, true, false, "Main"),
            new TreePart(2, 1, "Not running", 3d, 3d, 20d, false, true, "Main"),
            new TreePart(3, 1, "Never measured", null, null, null, false, false, "Main"),
        ]));
        await using var page = new DrawnPage(script);
        using IRenderedComponent<TreeTab> tab = Draw<TreeTab, TreeView>(page);
        await DrawnPage.RowsAsync(tab, "Parts of the frame");

        List<string?[]> links = tab.FindAll("table[aria-label='Parts of the frame'] tbody tr").Select(row => row.QuerySelectorAll("a").Select(link => link.GetAttribute("href")).ToArray()).ToList();

        Assert.Equal([[], [HelpLinks.NotRunning], [HelpLinks.NotAvailable]], links);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Patches_asks_again_until_a_server_that_came_back_answers(bool backWhileAsking)
    {
        var first = new TaskCompletionSource<object?>();
        int asked = 0;
        PageScript script = new PageScript().OnLater<ServerRequest>(MonitorOperations.PatchesRead, _ => ++asked switch
        {
            1 when backWhileAsking => first.ComesAsync(),
            1 or 2 => Task.FromResult<object?>(new PatchesView { Problem = "The world is loading." }),
            _ => Task.FromResult<object?>(new PatchesView()),
        });
        var memory = new PageMemory();
        await using var bench = new PageBench(script);
        await bench.BeginAsync<PatchesTab>(("ServerId", Server), ("Memory", memory), ("Rights", s_operator), ("Online", false));
        await bench.ChangeAsync(("Online", true));
        first.TrySetResult(new PatchesView { Problem = "The server is offline." });

        await TimedTabs.UntilAsync(() => memory.Patches(Server).Unanswered != null);

        // Each refresh asks nothing more yet, as a question can cost the server a frame.
        int before = asked;
        await bench.ChangeAsync(("Online", true));
        Assert.Equal(before, asked);

        for (int tries = 0; tries < 3 && memory.Patches(Server).Unanswered != null; tries++)
        {
            memory.Patches(Server).Unanswered = DateTime.UtcNow.AddMinutes(-1);
            await bench.ChangeAsync(("Online", true));
        }

        Assert.Equal(3, asked);
        Assert.Null(memory.Patches(Server).Message);
        Assert.NotNull(memory.Patches(Server).View);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_result_a_server_was_away_for_is_read_once_its_back(bool audit)
    {
        bool answers = false;
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.PatchesRead, _ => new PatchesView())
            .On<ServerRequest>(MonitorOperations.AuditRead, _ => answers ? new AuditView { Seconds = 5 } : new AuditView { Problem = "The server is offline." })
            .On<ServerRequest>(MonitorOperations.InsideRead, _ => answers ? new InsideView { Finished = true } : new InsideView { Problem = "The server is offline." });
        var memory = new PageMemory();
        TimedMemory timing = audit ? memory.Patches(Server) : memory.Inside(Server);
        memory.Patches(Server).View = new PatchesView();
        memory.Inside(Server).Searched = true;
        timing.Until = DateTime.UtcNow;
        timing.FailedReads = 4;
        (string, object?)[] parameters = [("ServerId", Server), ("Memory", memory), ("Rights", s_operator), ("Online", false)];
        await using var bench = new PageBench(script);
        await (audit ? bench.BeginAsync<PatchesTab>(parameters) : bench.BeginAsync<InsideTab>(parameters));
        await TimedTabs.UntilAsync(() => !timing.Busy);
        Assert.Equal("The server is offline.", timing.Message);

        answers = true;
        await bench.ChangeAsync(("Online", true));
        await TimedTabs.UntilAsync(() => audit ? memory.Patches(Server).Audit.Seconds == 5 : memory.Inside(Server).Result != null);

        Assert.Null(timing.Message);
        Assert.Null(timing.Unanswered);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_a_start_said_of_a_server_that_was_away_goes_once_its_back(bool audit)
    {
        var away = new LiveStarted(false, 0, "The server is offline.") { Offline = true };
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.PatchesRead, _ => new PatchesView())
            .On<AuditRequest>(MonitorOperations.AuditBegin, _ => away)
            .On<InsideRequest>(MonitorOperations.InsideBegin, _ => away);
        var memory = new PageMemory();
        TimedMemory timing = audit ? memory.Patches(Server) : memory.Inside(Server);
        memory.Patches(Server).View = new PatchesView();
        memory.Inside(Server).Searched = true;
        memory.Inside(Server).Found = [new InsideMethod("1", "First.Method", "Game")];
        (string, object?)[] parameters = [("ServerId", Server), ("Memory", memory), ("Rights", s_operator), ("Online", true)];
        await using var bench = new PageBench(script);
        await (audit ? bench.DrawAsync<PatchesTab>(parameters) : bench.DrawAsync<InsideTab>(parameters));

        await (audit ? bench.OnPageAsync<PatchesTab>(tab => tab.AuditAsync()) : bench.OnPageAsync<InsideTab>(tab => tab.LookAsync(new InsideMethod("1", "First.Method", "Game"))));
        Assert.Equal("The server is offline.", timing.Message);

        await bench.ChangeAsync(("Online", false));
        Assert.Equal("The server is offline.", timing.Message);
        await bench.ChangeAsync(("Online", true));
        await TimedTabs.UntilAsync(() => timing.Message == null);
        Assert.Equal(0, script.Count(MonitorOperations.InsideFind));
    }

    [Fact]
    public async Task Nothing_is_looked_inside_while_a_search_goes_on()
    {
        var found = new TaskCompletionSource<object?>();
        PageScript script = new PageScript()
            .OnLater<InsideSearch>(MonitorOperations.InsideFind, _ => found.ComesAsync())
            .On<InsideRequest>(MonitorOperations.InsideBegin, _ => new LiveStarted(false, 0, "It may or may not have started."));
        var memory = new PageMemory();
        await using var bench = new PageBench(script);
        await bench.BeginAsync<InsideTab>(("ServerId", Server), ("Memory", memory), ("Rights", s_operator));
        await TimedTabs.UntilAsync(() => script.Count(MonitorOperations.InsideFind) == 1);

        await bench.OnPageAsync<InsideTab>(tab => tab.LookAsync(new InsideMethod("1", "First.Method", "Game")));

        Assert.Equal(0, script.Count(MonitorOperations.InsideBegin));
        Assert.Empty(memory.Inside(Server).Trail);
        found.SetResult(new InsideFound(null, []));
    }

    [Fact]
    public async Task Inside_searches_again_for_the_text_it_shows_once_the_server_is_back()
    {
        bool answers = false;
        PageScript script = new PageScript().On<InsideSearch>(MonitorOperations.InsideFind, search => search.Text switch
        {
            "first" => new InsideFound(null, [new InsideMethod("1", "First.Method", "Game")]),
            _ => answers ? new InsideFound(null, [new InsideMethod("2", "Second.Method", "Game")]) : throw new JSException("503"),
        });
        var memory = new PageMemory();
        InsideMemory inside = memory.Inside(Server);
        inside.Search = "first";
        await using var bench = new PageBench(script);
        await bench.DrawAsync<InsideTab>(("ServerId", Server), ("Memory", memory), ("Rights", s_operator), ("Online", true));
        Assert.Equal("First.Method", Assert.Single(inside.Found).Name);

        await bench.ChangeAsync(("StartWith", "second"), ("StartVersion", 1));

        // What the first search found isn't what this one looked for.
        Assert.Empty(inside.Found);
        Assert.NotNull(inside.Message);

        answers = true;
        await bench.ChangeAsync(("Online", false));
        await bench.ChangeAsync(("Online", true));

        Assert.Equal("Second.Method", Assert.Single(inside.Found).Name);
        Assert.Null(inside.Message);
    }
}
