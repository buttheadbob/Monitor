using System.Globalization;
using Microsoft.JSInterop;
using SenX.Monitor.Browser.Data;

namespace SenX.Monitor.Browser.Services;

/// <summary>
/// What grids cost, for Quasar's Entities page. Each row there has its own cell, and they all share one request for
/// their server, asked again only once the figures are old. The browser runs this on one thread.
/// </summary>
internal static class EntityCosts
{
    // Background totals arrive every 30 seconds.
    private static readonly TimeSpan s_good = TimeSpan.FromSeconds(15);

    private static readonly Dictionary<string, (DateTime Asked, Task<Dictionary<string, double>> Costs)> s_agents = new(StringComparer.Ordinal);

    /// <summary>The grid's ms per frame, or null when it isn't among the costliest or the figures couldn't be read.</summary>
    public static async Task<double?> OfAsync(IJSRuntime js, string agent, long grid, CancellationToken cancellationToken)
    {
        if (!s_agents.TryGetValue(agent, out (DateTime Asked, Task<Dictionary<string, double>> Costs) known) || DateTime.UtcNow - known.Asked > s_good)
            s_agents[agent] = known = (DateTime.UtcNow, ReadAsync(js, agent));

        Dictionary<string, double> costs = await known.Costs.WaitAsync(cancellationToken);
        return costs.TryGetValue(grid.ToString(CultureInfo.InvariantCulture), out double ms) ? ms : null;
    }

    private static async Task<Dictionary<string, double>> ReadAsync(IJSRuntime js, string agent)
    {
        try
        {
            List<GridCost> costs = await new MonitorClient(js).AskAsync<List<GridCost>>(MonitorOperations.GridCosts, new GridCostsRequest(agent), CancellationToken.None);
            var byGrid = new Dictionary<string, double>(StringComparer.Ordinal);

            foreach (GridCost cost in costs)
                byGrid[cost.Grid] = cost.Ms;

            return byGrid;
        }
        catch (Exception exception) when (exception is JSException or OperationCanceledException)
        {
            // Monitor isn't on that server, or Quasar didn't answer. The page is Quasar's, so the cells just show a dash.
            return new Dictionary<string, double>(StringComparer.Ordinal);
        }
    }
}
