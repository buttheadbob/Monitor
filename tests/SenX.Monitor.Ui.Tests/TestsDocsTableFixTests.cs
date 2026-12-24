using AngleSharp.Dom;
using Bunit;
using SenX.Monitor.Browser.Components;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Services;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What stands under each title in the tables. Every figure in a row is another one, so two that change places show.</summary>
public sealed class TestsDocsTableFixTests
{
    private static readonly DateTime s_opened = new(2026, 11, 15, 3, 12, 0, DateTimeKind.Utc);

    private static readonly FleetServer s_node = new("c/1", "Node 1", "The Cluster")
    {
        Part = "3",
        SimSpeed = 0.91d,
        AvailableMs = 4.2d,
        FrameP99Ms = 21.5d,
        Players = 7L,
        PingMs = 63.4d,
        Grids = 1234L,
        Blocks = 45678L,
        Pcu = 912345L,
        CopiedGrids = 88L,
    };

    private static readonly (string, string)[] s_figures =
    [
        ("Sim speed", "0.91"), ("Available", "4.2 ms"), ("Frame p99", "21.5 ms"), ("Players", "7"), ("Ping", "63.4 ms"), ("Grids", "1,234"), ("Blocks", "45,678"), ("PCU", "912,345"),
    ];

    private static ReaderClock Utc()
    {
        var zone = new ReaderClock();
        zone.UseUtc();
        return zone;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Latest_figures_puts_each_figure_under_its_own_title(bool nodes)
    {
        await using var page = new DrawnPage(new PageScript());
        string? picked = null;

        using IRenderedComponent<ServerFigures> drawn = page.Draw<ServerFigures>(p => p.Add(t => t.Servers, [s_node]).Add(t => t.Nodes, nodes).Add(t => t.OnPick, (string id) => picked = id));

        (string, string)[] expected = nodes
            ? [("Server", "Node 1"), ("Part", "3"), .. s_figures, ("Copies", "88")]
            : [("Server", "Node 1"), .. s_figures];
        Assert.Equal(expected, Assert.Single(await DrawnPage.RowsAsync(drawn, "Latest figures")));

        await drawn.Find("tbody button").ClickAsync();
        Assert.Equal("c/1", picked);
    }

    [Fact]
    public async Task Latest_figures_shows_a_dash_for_what_is_not_known_and_says_why()
    {
        await using var page = new DrawnPage(new PageScript());

        using IRenderedComponent<ServerFigures> drawn = page.Draw<ServerFigures>(p => p.Add(t => t.Nodes, true).Add(t => t.Servers,
            [new FleetServer("1", "New", string.Empty), new FleetServer("2", "Broken", string.Empty) { Problem = "It doesn't answer." }, new FleetServer("3", "Spare", string.Empty) { Idle = true, Part = "Idle" }]));

        List<(string Column, string Text)[]> rows = await DrawnPage.RowsAsync(drawn, "Latest figures");
        Assert.EndsWith("Nothing collected yet.", rows[0][0].Text, StringComparison.Ordinal);
        Assert.EndsWith("It doesn't answer.", rows[1][0].Text, StringComparison.Ordinal);
        Assert.Equal("Spare", rows[2][0].Text);
        Assert.Equal(["-", "-", "Idle"], rows.Select(row => row[1].Text), StringComparer.Ordinal);
        Assert.All(rows, row => Assert.All(row.Skip(2), cell => Assert.Equal("-", cell.Text)));
    }

    [Fact]
    public async Task Latest_figures_says_what_is_wrong_beside_the_figures_that_still_come()
    {
        await using var page = new DrawnPage(new PageScript());

        using IRenderedComponent<ServerFigures> drawn = page.Draw<ServerFigures>(p => p.Add(t => t.Servers, [s_node with { Problem = "Its count has stopped." }]));

        (string Column, string Text)[] row = Assert.Single(await DrawnPage.RowsAsync(drawn, "Latest figures"));
        Assert.EndsWith("Its count has stopped.", row[0].Text, StringComparison.Ordinal);
        Assert.Equal("0.91", row[1].Text);
    }

    [Theory]
    [InlineData(0, "leaves no room in the frame budget for even one player")]
    [InlineData(40, "at about 40 players")]
    public async Task Capacity_says_where_the_limit_is_or_that_it_is_passed_already(int players, string expected)
    {
        PageScript script = new PageScript()
            .On<RangeRequest>(MonitorOperations.WorldRead, _ => new WorldView())
            .On<ServerRequest>(MonitorOperations.CapacityRead, _ => new CapacityView { Steps = [new CapacityStep(0, 1, 18d, 20d, 9)], PlayersAtBudget = players });
        await using var page = new DrawnPage(script);

        using IRenderedComponent<WorldTab> drawn = page.Draw<WorldTab>(p => p.Add(t => t.ServerId, "1").Add(t => t.RangeMinutes, 60).Add(t => t.Zone, Utc()));
        await drawn.FindAll("button").Single(button => button.TextContent.Contains("Work it out", StringComparison.Ordinal)).ClickAsync();

        await DrawnPage.UntilAsync(drawn, () => drawn.Markup.Contains(expected, StringComparison.Ordinal));
        Assert.Contains(expected, drawn.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Costs_puts_each_figure_under_its_own_title()
    {
        await using var page = new DrawnPage(new PageScript());
        CostRow[] rows =
        [
            new CostRow("Miner", 1.11d, 2.22d, 3.33d, "Mixed", 33.3d) { CallsPerFrame = 4.4d, AllocKb = 5.5d },
            new CostRow("Hauler", 0.11d, 0d, 0.33d, "Main", 100d) { CallsPerFrame = 1d },
        ];
        string? looked = null;

        using IRenderedComponent<CostTable> drawn = page.Draw<CostTable>(p => p.Add(t => t.Rows, rows).Add(t => t.Label, "Grids").Add(t => t.NameTitle, "Grid").Add(t => t.ShowCalls, true).Add(t => t.OnLookInside, (string name) => looked = name));

        Assert.Equal(
            [
                [("Grid", "Miner"), ("Main ms/f", "1.11"), ("Work ms/f", "2.22"), ("Peak ms", "3.33"), ("Calls/f", "4.4"), ("Alloc KB/f", "5.5"), ("Thread", "Mixed"), ("Actions", "Look inside")],
                [("Grid", "Hauler"), ("Main ms/f", "0.11"), ("Work ms/f", "0.00"), ("Peak ms", "0.33"), ("Calls/f", "1"), ("Alloc KB/f", "n/a"), ("Thread", "Main"), ("Actions", "Look inside")],
            ],
            await DrawnPage.RowsAsync(drawn, "Grids"));

        await drawn.Find("button[aria-label='Look inside Hauler']").ClickAsync();
        Assert.Equal("Hauler", looked);
    }

    [Fact]
    public async Task Physics_clusters_and_traffic_have_columns_of_their_own()
    {
        await using var page = new DrawnPage(new PageScript());

        using IRenderedComponent<CostTable> clusters = page.Draw<CostTable>(p => p.Add(t => t.Rows, [new CostRow("Cluster 0", 1.11d, 2.22d, 3.33d, "Main", 100d)]).Add(t => t.Label, "Clusters").Add(t => t.Kind, RunListKind.Clusters));
        using IRenderedComponent<CostTable> sent = page.Draw<CostTable>(p => p.Add(t => t.Rows, [new CostRow("Chat", 1.11d, 2.22d, 3.33d, "Main", 100d) { KbPerSecond = 6.6d, CallsPerFrame = 7.7d }]).Add(t => t.Label, "Sent").Add(t => t.Kind, RunListKind.Sent));

        Assert.Equal([("Name", "Cluster 0"), ("ms alone", "1.11"), ("Work ms/f", "2.22"), ("Peak ms", "3.33")], Assert.Single(await DrawnPage.RowsAsync(clusters, "Clusters")));
        Assert.Equal([("Name", "Chat"), ("KB/s", "6.6"), ("Events/f", "7.7")], Assert.Single(await DrawnPage.RowsAsync(sent, "Sent")));
    }

    [Fact]
    public async Task The_universe_view_puts_each_figure_under_its_own_title()
    {
        var view = new UniverseView("The Cluster", [s_node])
        {
            Costliest = [new UniverseGrid("g1", "Miner", "Node 1", "c/1", 1.11d, 2.22d, 3333L)],
            Online = [new UniversePlayer("Sam", "ABC", "Node 2", "c/2", 44L, 5.5d)],
            Lag =
            [
                new UniverseLag("i1", "Node 3", "c/3", s_opened, s_opened.AddMinutes(12d), "Sim speed fell"),
                new UniverseLag("i2", "Node 4", "c/4", s_opened.AddHours(-1d), null, "One long frame"),
            ],
        };
        await using var page = new DrawnPage(new PageScript().On<UniverseRequest>(MonitorOperations.UniverseRead, _ => view));
        List<string> picked = [];
        UniverseLag? opened = null;

        using IRenderedComponent<UniverseTab> drawn = page.Draw<UniverseTab>(p => p.Add(t => t.ServerId, "*universe/c").Add(t => t.RangeMinutes, 5).Add(t => t.Zone, Utc()).Add(t => t.OnPick, picked.Add).Add(t => t.OnIncident, (UniverseLag lag) => opened = lag));

        (string Column, string Text)[] figures = Assert.Single(await DrawnPage.RowsAsync(drawn, "Latest figures"));
        Assert.Equal([("Server", "Node 1"), ("Part", "3"), .. s_figures, ("Copies", "88")], figures);
        Assert.Equal([("Grid", "Miner"), ("Node", "Node 1"), ("Main ms/f", "1.11"), ("Work ms/f", "2.22"), ("Blocks", "3,333")], Assert.Single(await DrawnPage.RowsAsync(drawn, "Costliest grids")));
        Assert.Equal([("Player", "Sam"), ("Faction", "ABC"), ("Node", "Node 2"), ("Ping", "44 ms"), ("KB/s", "5.5")], Assert.Single(await DrawnPage.RowsAsync(drawn, "Players and their nodes")));
        Assert.Equal(
            [
                [("When", "2026-11-15 03:12"), ("Node", "Node 3"), ("Lasted", "12 min"), ("Reason", "Sim speed fell"), ("Actions", "Open")],
                [("When", "2026-11-15 02:12"), ("Node", "Node 4"), ("Lasted", "Still going"), ("Reason", "One long frame"), ("Actions", "Open")],
            ],
            await DrawnPage.RowsAsync(drawn, "Latest lag"));

        // Each button goes to its own row's node.
        await drawn.Find("table[aria-label='Costliest grids'] tbody button").ClickAsync();
        await drawn.Find("table[aria-label='Players and their nodes'] tbody button").ClickAsync();
        await drawn.Find("table[aria-label='Latest lag'] tbody button").ClickAsync();
        Assert.Equal(["c/1", "c/2", "c/3"], picked);

        await drawn.Find("button[aria-label='Open the incident on Node 4']").ClickAsync();
        Assert.Equal("i2", opened?.Incident);
    }
}
