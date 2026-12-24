using Bunit;
using Microsoft.JSInterop;
using Quasar.Plugin.Abstractions.Extensions;
using Quasar.Plugin.Abstractions.Security;
using SenX.Monitor.Browser.Components.Entities;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Quasar;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What Monitor adds to Quasar's Entities page: a grid's cost, and the button that measures one.</summary>
public sealed class EntityExtensionTests
{
    // The costs are kept for a while by agent, for every cell on the page, so no two tests use the same one.
    private static string NewAgent() => "agent-" + Guid.NewGuid().ToString("N");

    private static PageScript Costs() =>
        new PageScript().On<GridCostsRequest>(MonitorOperations.GridCosts, _ => new List<GridCost> { new("7", 1.254d), new("9", 30d) });

    private static Task<string> CellAsync(PageScript script, string? agent, long entity, string? type) =>
        PageBench.DrawOnceAsync<EntityCostCell>(script, ("AgentId", agent), ("EntityId", entity), ("EntityType", type), ("EntityName", "More that Quasar passes"));

    [Theory]
    [InlineData(7L, "Grid", "1.25")]
    [InlineData(7L, null, "1.25")]
    [InlineData(8L, "Grid", "-")]
    public async Task A_grid_shows_its_cost_or_a_dash_when_it_isnt_among_the_costliest(long grid, string? type, string shown)
    {
        string agent = NewAgent();
        PageScript script = Costs();

        Assert.Contains(">" + shown + "</td>", await CellAsync(script, agent, grid, type), StringComparison.Ordinal);
        Assert.Equal(new GridCostsRequest(agent), Assert.Single(script.Asked).Request);
    }

    [Fact]
    public async Task What_isnt_a_grid_or_has_no_agent_shows_a_dash_and_asks_nothing()
    {
        PageScript script = Costs();

        Assert.Contains(">-</td>", await CellAsync(script, NewAgent(), 7L, "Character"), StringComparison.Ordinal);
        Assert.Contains(">-</td>", await CellAsync(script, null, 7L, "Grid"), StringComparison.Ordinal);
        Assert.Empty(script.Asked);
    }

    [Fact]
    public async Task A_cost_that_cant_be_read_shows_a_dash()
    {
        string agent = NewAgent();
        PageScript script = new PageScript().On<GridCostsRequest>(MonitorOperations.GridCosts, _ => throw new JSException("404"));

        Assert.Contains(">-</td>", await CellAsync(script, agent, 7L, "Grid"), StringComparison.Ordinal);
        Assert.Equal(1, script.Count(MonitorOperations.GridCosts));
    }

    [Fact]
    public async Task The_cells_of_one_server_share_a_request_and_another_server_has_its_own()
    {
        string agent = NewAgent();
        PageScript script = Costs();

        await CellAsync(script, agent, 7L, "Grid");
        Assert.Contains(">30.00</td>", await CellAsync(script, agent, 9L, "Grid"), StringComparison.Ordinal);
        Assert.Equal(1, script.Count(MonitorOperations.GridCosts));

        await CellAsync(script, NewAgent(), 7L, "Grid");
        Assert.Equal(2, script.Count(MonitorOperations.GridCosts));
    }

    [Fact]
    public async Task A_cell_the_table_uses_for_another_grid_doesnt_keep_the_cost_of_the_one_before()
    {
        await using var bench = new PageBench(Costs());
        Assert.Contains(">1.25</td>", await bench.DrawAsync<EntityCostCell>(("AgentId", NewAgent()), ("EntityId", 7L), ("EntityType", "Grid")), StringComparison.Ordinal);

        await bench.ChangeAsync(("EntityId", 8L));

        Assert.Contains(">-</td>", await bench.HtmlAsync(), StringComparison.Ordinal);
    }

    private static IRenderedComponent<EntityProfileAction> Action(DrawnPage page, string? agent = "agent-1", string type = "Grid") =>
        page.Draw<EntityProfileAction>(p => p.Add(a => a.AgentId, agent).Add(a => a.EntityId, long.MaxValue).Add(a => a.EntityType, type));

    [Fact]
    public async Task Profile_measures_the_grid_and_links_to_its_servers_runs()
    {
        PageScript script = new PageScript().On<ProfileRequest>(MonitorOperations.GridProfile, _ => new ProfileStarted("Measuring this grid for 10 seconds.", "c 1/2"));
        await using var page = new DrawnPage(script);
        using IRenderedComponent<EntityProfileAction> action = Action(page);

        await action.Button("Profile").ClickAsync();

        // The id is sent as text, because a number this long doesn't come through a browser whole.
        Assert.Equal(new ProfileRequest("agent-1", "9223372036854775807", 10), Assert.Single(script.Asked).Request);
        Assert.Contains("Measuring this grid for 10 seconds.", action.Markup, StringComparison.Ordinal);
        Assert.Equal("monitor?server=c%201%2F2&tab=Runs", action.Find("a").GetAttribute("href"));

        // The same button for another grid says nothing of the one before.
        action.Render(p => p.Add(a => a.EntityId, 5L));
        Assert.DoesNotContain("Measuring", action.Markup, StringComparison.Ordinal);
        Assert.Empty(action.FindAll("a"));
    }

    [Theory]
    [InlineData("404", false, "The run didn't start. 404")]
    [InlineData("The operation deadline expired; a write outcome may be unknown.", false, "The run may have started.")]
    [InlineData("Quasar took too long to answer.", true, "The run may have started.")]
    public async Task Profile_says_whether_the_run_may_have_started_when_the_request_fails(string message, bool gaveUp, string said)
    {
        PageScript script = new PageScript().On<ProfileRequest>(MonitorOperations.GridProfile, _ => throw (gaveUp ? new JSException(message, new OperationCanceledException()) : new JSException(message)));
        await using var page = new DrawnPage(script);
        using IRenderedComponent<EntityProfileAction> action = Action(page);

        await action.Button("Profile").ClickAsync();

        Assert.StartsWith(said, action.WordsOf("[role=status]").Trim(), StringComparison.Ordinal);
        Assert.Empty(action.FindAll("a"));
        Assert.False(action.Button("Profile").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("agent-1", "Character")]
    [InlineData(null, "Grid")]
    [InlineData("", "Grid")]
    public async Task Profile_isnt_offered_for_what_isnt_a_grid_or_has_no_agent(string? agent, string type)
    {
        await using var page = new DrawnPage(new PageScript());

        using IRenderedComponent<EntityProfileAction> action = Action(page, agent, type);

        Assert.Empty(action.FindAll("button"));
    }

    [Fact]
    public void Anyone_who_may_look_sees_the_cost_and_only_who_may_control_servers_gets_profile()
    {
        Assert.Equal(
            [
                (QuasarExtensionTargets.EntityViewerColumnHeader, typeof(EntityCostHeader), QuasarPolicyNames.CanView),
                (QuasarExtensionTargets.EntityViewerColumnCell, typeof(EntityCostCell), QuasarPolicyNames.CanView),
                (QuasarExtensionTargets.EntityActions, typeof(EntityProfileAction), QuasarPolicyNames.CanControlServers),
            ],
            new MonitorQuasarPlugin().GetExtensions().Select(added => (added.TargetKey, added.ComponentType, added.Policy!)));
    }
}
