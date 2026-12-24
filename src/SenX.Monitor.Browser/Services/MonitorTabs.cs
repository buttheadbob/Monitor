namespace SenX.Monitor.Browser.Services;

/// <summary>The page's tabs, by the names they have in its address.</summary>
internal static class MonitorTabs
{
    public const string Overview = "Overview";
    public const string Tree = "Tree";
    public const string Costs = "Costs";
    public const string Mods = "Mods";
    public const string Network = "Network";
    public const string World = "World";
    public const string Incidents = "Incidents";
    public const string Compare = "Compare";
    public const string Patches = "Patches";
    public const string Inside = "Inside";
    public const string Runs = "Runs";

    private static readonly string[] s_all = [Overview, Tree, Costs, Mods, Network, World, Incidents, Compare, Patches, Inside, Runs];

    /// <summary>The tab's name as the page writes it, or null when there's no such tab. The address can hold anything.</summary>
    public static string? Known(string? tab) => Array.Find(s_all, known => string.Equals(known, tab, StringComparison.OrdinalIgnoreCase));

    /// <summary>True for a tab that shows the picked range. The others show their own stretch of time.</summary>
    public static bool HasRange(string tab) => tab is Overview or Tree or Costs or Mods or Network or World;
}
