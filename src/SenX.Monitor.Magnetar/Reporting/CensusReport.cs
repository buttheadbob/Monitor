#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.World;
using static SenX.Monitor.Contracts.ChatFigure;

namespace SenX.Monitor.Magnetar.Reporting;

/// <summary>
/// What's in the world, from the latest census pass, for !monitor census. It reads what the pass kept, so it answers at
/// once and costs the game nothing. On a cluster node it counts what that node runs itself, when the cluster can say.
/// </summary>
internal static class CensusReport
{
    /// <summary>How many block types the reply lists.</summary>
    public const int TypesShown = 10;

    public const string NoCensusYet = "No census yet. One runs every 30 seconds.";

    /// <summary>The latest pass, with names from the game. Game thread only, because names are read there.</summary>
    public static ChatReport Latest()
    {
        var rows = Census.Rows;
        CensusRecord row = default;

        if (rows.Head == 0L || !rows.TryCopy(rows.Head - 1L, out row))
            return NoCensusYet;

        List<(string Name, uint Blocks)> types = TypesOf(row.UnitsSinceStart)
            .ConvertAll(type => (CensusTypes.NameOf(type.Key), type.Blocks));

        return Build(row, types, LagReport.Ago(row.UnitsSinceStart));
    }

    /// <summary>The reply, from figures already read. Kept apart from the game so it can be tested.</summary>
    internal static ChatReport Build(CensusRecord row, IReadOnlyList<(string Name, uint Blocks)> types, string ago)
    {
        uint simple = types.Where(type => type.Name == BlockTypeNames.SimpleBlocks).Select(type => type.Blocks).FirstOrDefault();

        var report = new ChatReport()
            .Title("World census")
            .Note("From the census " + ago + " ago.")
            .Facts(
                Fig("Grids", N(row.Grids)),
                Fig("Stations", N(row.StaticGrids)),
                Fig("Ships and other moving grids", N(row.Grids - row.StaticGrids)),
                Fig("Blocks", N(row.Blocks)),
                Fig("Armor and simple blocks", N(simple)),
                Fig("PCU", N(row.Pcu)),
                Fig("Concealed grids", N(row.ConcealedGrids)),
                Fig("Concealed blocks", N(row.ConcealedBlocks)));

        if ((CensusOwnership)row.Ownership == CensusOwnership.Known)
            report.Note("These are this node's own. It also holds copies of " + N(row.CopiedGrids) + " of other nodes' grids, with " + N(row.CopiedBlocks) + " blocks.");
        else if ((CensusOwnership)row.Ownership == CensusOwnership.WorldAuthority)
            report.Note("This node is the cluster's World Authority. It runs no grids itself, so what it counts belongs to other nodes.");
        else if ((CensusOwnership)row.Ownership == CensusOwnership.Unknown)
            report.Note("The cluster couldn't say which grids are this node's own, so copies of other nodes' grids can be in these counts.");

        List<(string Name, uint Blocks)> top = types
            .Where(type => type.Name != BlockTypeNames.SimpleBlocks && type.Name != BlockTypeNames.OtherTypes)
            .OrderByDescending(type => type.Blocks)
            .ThenBy(type => type.Name, System.StringComparer.Ordinal)
            .Take(TypesShown)
            .ToList();

        if (top.Count == 0)
            return report;

        report.Section("Most common block types");
        ChatTable table = report.Table("Block type", "Blocks");

        foreach ((string name, uint blocks) in top)
            table.Row(name, N(blocks));

        return report;
    }

    // The rows of the pass at this time. Its rows are written together, after its census row, and only whole passes are read.
    private static List<(long Key, uint Blocks)> TypesOf(long unitsSinceStart)
    {
        var ring = Census.TypeRows;
        var types = new List<(long, uint)>();
        BlockTypeRecord row = default;

        for (long sequence = Census.WholeTypeRows - 1L; sequence >= ring.Oldest; sequence--)
        {
            if (!ring.TryCopy(sequence, out row) || row.UnitsSinceStart != unitsSinceStart)
                break;

            types.Add((row.Key, row.Blocks));
        }

        return types;
    }

    private static string N(uint value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
