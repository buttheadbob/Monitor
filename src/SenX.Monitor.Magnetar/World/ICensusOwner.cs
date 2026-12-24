#nullable enable
using SenX.Monitor.Core;

namespace SenX.Monitor.Magnetar.World;

/// <summary>
/// Tells the census which things are this server's own, on a server that shares one world with others. Without one,
/// everything is the server's own. Game thread only.
/// </summary>
internal interface ICensusOwner
{
    /// <summary>A pass is starting.</summary>
    void Begin();

    /// <summary>False only for something known to be another node's.</summary>
    bool Owns(long entityId);

    /// <summary>False only for a player known to be on another node.</summary>
    bool HasPlayer(ulong steamId);

    /// <summary>
    /// How the pass went for grids and characters, once everything has been asked about. With it, whether players on other
    /// nodes were told apart, and how many parts of the world this server runs if that's known.
    /// </summary>
    CensusOwnership End(out bool playersKnown, out int? partitions);

    /// <summary>True while the world's other servers run all of it, and this one waits. False when that isn't known.</summary>
    bool RunsNothing();
}
