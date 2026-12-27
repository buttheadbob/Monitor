#nullable enable
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using SenX.Monitor.Core;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRageMath;

namespace SenX.Monitor.Magnetar.Reporting;

/// <summary>GPS markers that take an admin to the grids a run found. Game thread only.</summary>
internal static class GpsMarkers
{
    private static readonly Dictionary<long, List<IMyGps>> s_sent = new();

    /// <summary>Marks the grids of a grids list, and says how many. With --alloc they're the ones that allocated most, as the list shows.</summary>
    public static int SendTopGrids(long identity, CaptureResult result, int top, bool byAlloc = false)
    {
        var places = new List<(string Name, Vector3D Position)>();
        RollupRow[] rows = byAlloc ? result.Grids.Top(top, row => row.AllocBytes) : result.Grids.Top(top);

        foreach (RollupRow row in rows)
        {
            if (!MyEntities.TryGetEntityById(row.Key, out MyEntity entity) || !(entity is MyCubeGrid grid))
                continue;

            string figure = byAlloc
                ? (result.PerFrame(row.AllocBytes) / 1024d).ToString("0.0", CultureInfo.InvariantCulture) + " Alloc KB/f"
                : (result.PerFrame(row.TotalUnits) / 10000d).ToString("0.00", CultureInfo.InvariantCulture) + " ms/f";
            places.Add((LagReport.NameOf(grid) + " (" + figure + ")", grid.PositionComp.WorldAABB.Center));
        }

        return Send(identity, places);
    }

    /// <summary>Marks a list of places for one identity, replacing any markers Monitor sent them before. Says how many went.</summary>
    public static int Send(long identity, IEnumerable<(string Name, Vector3D Position)> places)
    {
        Clean(identity);

        IMyGpsCollection? collection = MyAPIGateway.Session?.GPS;
        if (collection == null)
            return 0;

        var sent = new List<IMyGps>();

        foreach ((string name, Vector3D position) in places)
        {
            IMyGps marker = collection.Create(name, string.Empty, position, true);
            collection.AddGps(identity, marker);
            sent.Add(marker);
        }

        s_sent[identity] = sent;
        return sent.Count;
    }

    /// <summary>Removes the markers Monitor sent this identity. Leaves their own GPS entries alone.</summary>
    public static int Clean(long identity)
    {
        if (!s_sent.TryGetValue(identity, out List<IMyGps>? sent))
            return 0;

        s_sent.Remove(identity);

        IMyGpsCollection? collection = MyAPIGateway.Session?.GPS;
        if (collection == null)
            return 0;

        foreach (IMyGps marker in sent)
            collection.RemoveGps(identity, marker);

        return sent.Count;
    }
}
