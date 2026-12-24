using SenX.Monitor.Components;

namespace SenX.Monitor.Browser.Components;

/// <summary>Words that more than one tab uses.</summary>
internal static class PageWords
{
    /// <summary>How many lines a chart of the costliest shows, as the worker side draws them.</summary>
    public const int LinesPerList = 6;

    /// <summary>How many block types their chart shows, as the worker side draws them.</summary>
    public const int BlockTypeLines = 10;

    /// <summary>The same wherever physics clusters can be timed.</summary>
    public const string PhysicsWarning = "Physics clusters are grids moving together, not server clusters. Timing them changes how physics is scheduled while it runs.";

    public const string Busy = "Busy with other long ranges. Try again in a moment.";

    /// <summary>For a chart of the costliest, which leaves the rest out.</summary>
    public static string TopLines => "Top " + PageText.Count(LinesPerList) + " by time";

    public static string BiggestTypes => "The " + PageText.Count(BlockTypeLines) + " biggest types now. Armor and blocks with no logic are in the table below.";
}
