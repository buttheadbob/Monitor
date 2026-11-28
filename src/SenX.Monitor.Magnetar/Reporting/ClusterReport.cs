#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Havok;
using Sandbox.Engine.Multiplayer;
using Sandbox.Engine.Physics;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Character.Components;
using Sandbox.Game.GameSystems;
using Sandbox.Game.World;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Hooks;
using VRage.Game.Entity;
using VRage.ModAPI;
using VRage.Network;
using VRageMath;
using VRageMath.Spatial;

namespace SenX.Monitor.Magnetar.Reporting;

/// <summary>
/// Lists the costliest physics clusters from a measuring run, and remembers them so an admin can
/// look inside one or go to it afterwards. Each caller has their own last result, so one admin's run
/// can't change what another's follow-up finds. Game thread only, on demand only.
/// </summary>
internal static class ClusterReport
{
    // Far enough out that a character arriving can't land inside the grid or be hit by its parts moving.
    private const double ClearanceMeters = 50d;
    private const float CharacterRadius = 2f;

    // In gravity, how far above the top of the biggest grid's box a character arrives, with its jetpack on.
    private const double AboveTopMeters = 4d;

    internal const string StillSeated = "Leave your seat first, then --takeme=done brings you back.";

    // A new cluster list forgets where its --takeme came from, so both replies say so.
    internal const string AfterTakeMe = "--takeme=N goes to another. --takeme=done brings you back, unless you run physics or diagnose again first.";

    internal const string MarkersRemoved = "Your Monitor GPS markers are removed.";

    internal const string NoSpotToGoBack = MarkersRemoved
        + " There's no spot to take you back to: a new physics or diagnose run, a respawn or leaving the server forgets it.";

    internal const string NeedsLivingCharacter = "You need a living character to do that.";

    // How often the kept return spots are checked against who's online and in which character, in frames: about a second.
    private const int TidyEveryFrames = 60;

    private static readonly Func<ulong, long> s_livingCharacterOf = LivingCharacterOf;
    private static int s_framesToTidy;

    private static readonly Dictionary<ulong, LastResult> s_last = new();

    // Where each admin was before their first --takeme, so --takeme=done can bring them back.
    private static readonly ReturnSpots s_returnTo = new();

    private sealed class LastResult
    {
        public List<ClusterView> Views = new();
        public long TakenAt;
    }

    private sealed class GridView
    {
        public string Name = string.Empty;
        public string Owner = string.Empty;
        public string Faction = string.Empty;
        public Vector3D Position;
        public double PerFrame;
        public long Id;
        public long Blocks;
        public RollupRow Row;
    }

    private sealed class ClusterView
    {
        public List<GridView> Grids = new();
        public double SizeKm;
        public Vector3D Center;
    }

    private const int MembersShown = 30;

#if TORCH
    private const string RunsTab = "Monitor's Runs tab in Torch";
#else
    private const string RunsTab = "The Quasar Runs tab";
#endif
    private const int TopGridsShown = 10;

    private static string Ms(double units) => (units / 10000d).ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Adds the clusters to a report, and keeps them as <paramref name="caller"/>'s last result.</summary>
    public static void Add(ChatReport report, CaptureResult result, int top, ulong caller)
    {
        RollupRow[] rows = result.Clusters.Top(top, AverageStep);
        double total = 0d;
        result.Clusters.Visit(row => total += AverageStep(row));

        double added = result.PerFrame(result.SiteTotal(Site.PhysicsCluster).MainUnits);
        report.Text(string.Create(CultureInfo.InvariantCulture, $"Timed {result.Clusters.Count} of {PhysicsHooks.CountActive()} active clusters, each alone in turn."));
        report.Note("This added at most " + Ms(added) + " ms/f. Alone and Peak are ms per physics step, with every physics thread to itself, so they add up to more than normal physics.");

        var views = new List<ClusterView>();
        ChatTable table = report.Table("Cluster", "Grids", "Km", "Alone", "Share", "Peak");

        foreach (RollupRow row in rows)
        {
            ClusterView? view = Describe(ClusterTurns.ClusterIdOf(row), result);
            int index = views.Count;
            views.Add(view ?? new ClusterView());

            double step = AverageStep(row);
            double share = total > 0d ? step / total * 100d : 0d;
            string names = view == null
                ? "(cluster gone)"
                : string.Join(", ", view.Grids.OrderByDescending(g => g.PerFrame).Take(2).Select(g => g.Name));

            table.Row(
                string.Create(CultureInfo.InvariantCulture, $"[{index}] {names}"),
                (view?.Grids.Count ?? 0).ToString(CultureInfo.InvariantCulture),
                (view?.SizeKm ?? 0d).ToString("0.0", CultureInfo.InvariantCulture),
                Ms(step),
                share.ToString("0.0", CultureInfo.InvariantCulture) + "%",
                Ms(row.MaxUnits));
        }

        if (rows.Length == 0)
            report.Text("No clusters were timed.");
        else
            report.Note("!monitor physics --inspect=N lists a cluster's grids. --takeme=N takes you there. --takeme=done brings you back.");

        s_last[caller] = new LastResult { Views = views, TakenAt = FrameEngine.UnitsSinceStartNow() };

        // A return spot belongs to the list it was taken from.
        s_returnTo.ForgetCaller(caller);
    }

    /// <summary>
    /// Drops the return spots of admins who disconnected, died or respawned since. Every frame on the game thread, and
    /// with no spots kept it does nothing at all.
    /// </summary>
    public static void Step()
    {
        if (s_returnTo.Count == 0 || --s_framesToTidy > 0)
            return;

        s_framesToTidy = TidyEveryFrames;
        s_returnTo.Tidy(s_livingCharacterOf);
    }

    // The entity id of the living character this Steam id plays now, or zero when they're offline, dead or have none.
    private static long LivingCharacterOf(ulong steamId) =>
        CharacterOf(steamId) is { } character && !character.IsDead ? character.EntityId : 0L;

    /// <summary>The same clusters as rows for Quasar. A cluster's time is per step alone, not per frame.</summary>
    public static void AddRunRows(RunResultResponse response, CaptureResult result, int top)
    {
        foreach (RollupRow row in result.Clusters.Top(top, AverageStep))
        {
            ClusterView? view = Describe(ClusterTurns.ClusterIdOf(row), result);
            string name = view == null
                ? "(cluster gone)"
                : string.Create(CultureInfo.InvariantCulture, $"{view.Grids.Count} grids, {view.SizeKm:0.0} km: ")
                  + string.Join(", ", view.Grids.OrderByDescending(g => g.PerFrame).Take(3).Select(g => "\"" + g.Name + "\""));

            response.Rows.Add(new RunRow
            {
                List = RunLists.Clusters,
                Name = name,
                Members = view?.Grids.OrderByDescending(g => g.PerFrame).Take(MembersShown).Select(g => g.Name).ToList(),
                Key = ClusterTurns.ClusterIdOf(row),
                MainMsPerFrame = AverageStep(row) / 10000d,
                PeakMs = row.MaxUnits / 10000d,
                Grids = view?.Grids.Count ?? 0,
                SizeKm = view?.SizeKm ?? 0d,
                TopGrids = view?.Grids.OrderByDescending(g => g.PerFrame).Take(TopGridsShown).Select(g => TopGrid(g, result)).ToList(),
            });
        }
    }

    private static RunRow TopGrid(GridView grid, CaptureResult result) => new()
    {
        List = RunLists.Grids,
        Name = grid.Name,
        Key = grid.Id,
        Blocks = grid.Blocks,
        MainMsPerFrame = result.PerFrame(grid.Row.MainUnits) / 10000d,
        WorkerMsPerFrame = result.PerFrame(grid.Row.WorkerUnits) / 10000d,
        PeakMs = grid.Row.MaxUnits / 10000d,
        CallsPerFrame = result.PerFrame(grid.Row.Calls),
    };

    private static double AverageStep(RollupRow row) => row.Calls == 0L ? 0d : row.TotalUnits / (double)row.Calls;

    private static ClusterView? Describe(int clusterId, CaptureResult result)
    {
        foreach (MyClusterTree.MyCluster cluster in MyPhysics.Clusters.GetClusters())
        {
            if (cluster.ClusterId == clusterId && cluster.UserData is HkWorld world)
                return Describe(world, result);
        }

        return null;
    }

    private static ClusterView Describe(HkWorld world, CaptureResult result)
    {
        var view = new ClusterView();
        var seen = new HashSet<long>();
        var bounds = BoundingBoxD.CreateInvalid();

        foreach (HkRigidBody body in world.RigidBodies)
        {
            if (!(body.GetBody()?.Entity is IMyEntity entity) || !(entity.GetTopMostParent() is MyCubeGrid grid) || !seen.Add(grid.EntityId))
                continue;

            Vector3D position = grid.PositionComp.WorldAABB.Center;
            bounds.Include(ref position);

            long owner = grid.BigOwners.Count > 0 ? grid.BigOwners[0] : 0L;
            bool timed = result.Grids.TryFind(grid.EntityId, out RollupRow row);

            view.Grids.Add(new GridView
            {
                Name = grid.DisplayName,
                Owner = owner == 0L ? "Nobody" : MySession.Static?.Players?.TryGetIdentity(owner)?.DisplayName ?? "Unknown",
                Faction = MySession.Static?.Factions?.TryGetPlayerFaction(owner)?.Tag ?? "<no faction>",
                Position = position,
                PerFrame = timed ? result.PerFrame(row.TotalUnits) : 0d,
                Id = grid.EntityId,
                Blocks = grid.BlocksCount,
                Row = row,
            });
        }

        if (view.Grids.Count > 0)
        {
            view.Center = bounds.Center;
            view.SizeKm = bounds.Size.Max() / 1000d;
        }

        return view;
    }

    // The cluster at index in the caller's last result, or null with the reason in problem.
    private static ClusterView? Find(ulong caller, int index, out long takenAt, out string problem)
    {
        takenAt = 0L;
        problem = string.Empty;

        if (!s_last.TryGetValue(caller, out LastResult? last) || last.Views.Count == 0)
        {
            problem = "Run !monitor physics or !monitor diagnose first.";
            return null;
        }

        if (index < 0 || index >= last.Views.Count)
        {
            problem = "That cluster isn't in the last result. Pick 0 to " + (last.Views.Count - 1).ToString(CultureInfo.InvariantCulture) + ".";
            return null;
        }

        takenAt = last.TakenAt;
        return last.Views[index];
    }

    /// <summary>The grids in a cluster from the caller's last run, by faction.</summary>
    public static ChatReport Inspect(ulong caller, int index)
    {
        if (Find(caller, index, out long _, out string problem) is not { } view)
            return problem;

        var report = new ChatReport().Title(string.Create(CultureInfo.InvariantCulture, $"Grids in cluster {index}, as of the last run"));

        foreach (GridView grid in view.Grids.OrderBy(g => g.Faction, StringComparer.InvariantCulture).ThenBy(g => g.Owner, StringComparer.InvariantCulture).Take(MembersShown))
            report.Item("[" + grid.Faction + "] " + grid.Owner + ": " + grid.Name);

        if (view.Grids.Count > MembersShown)
            report.Text("And " + (view.Grids.Count - MembersShown).ToString(CultureInfo.InvariantCulture) + " more, not listed here. " + RunsTab + " shows the " + MembersShown.ToString(CultureInfo.InvariantCulture) + " that cost most.");

        return report;
    }

    /// <summary>
    /// Moves the caller's character to a free spot by a cluster's biggest grid, and marks its grids with GPS. In gravity
    /// that's a few metres above the top of the grid, with the jetpack turned on so they don't fall. The first one
    /// remembers where they were, for <see cref="Back"/>. Game thread only.
    /// </summary>
    public static string TakeMe(ulong caller, ulong steamId, long identity, int index)
    {
        if (Find(caller, index, out long takenAt, out string problem) is not { } view)
            return problem;

        if (view.Grids.Count == 0)
            return "That cluster has gone.";

        if (!(CharacterOf(steamId) is { } character))
            return "You need a character to do that.";

        if (character.IsDead)
            return NeedsLivingCharacter;

        if (Seated(character))
            return "Leave your seat first.";

        s_returnTo.Remember(identity, caller, steamId, character.EntityId, character.PositionComp.GetPosition());

        Vector3D spot = FreeSpotBy(view, out bool inGravity);
        Teleport(character, spot);

        if (inGravity)
            JetpackOn(character, steamId);

        GpsMarkers.Send(identity, view.Grids.Select(g => (g.Name, g.Position)));

        long seconds = Math.Max(0L, (FrameEngine.UnitsSinceStartNow() - takenAt) / Clock.UnitsPerSecond);

        return "You're near cluster " + index.ToString(CultureInfo.InvariantCulture) + " (positions from the run " + RunWords.Ago(seconds)
               + " ago). " + AfterTakeMe;
    }

    /// <summary>
    /// Takes the caller back to where they were before their first --takeme, and removes the markers. A seated admin is
    /// told to stand up first, and their spot is kept. Game thread only.
    /// </summary>
    public static string Back(ulong steamId, long identity)
    {
        MyCharacter? character = CharacterOf(steamId);

        // A dead character is no character: nobody is moved, and the spot goes when they respawn.
        if (character != null && character.IsDead)
            character = null;

        Vector3D before = default;
        bool hasSpot = character != null && s_returnTo.TryGet(identity, character.EntityId, out before);

        switch (PlanBack(hasSpot, character != null, character != null && Seated(character)))
        {
            case BackStep.StaySeated:
                return StillSeated;

            case BackStep.Move:
                GpsMarkers.Clean(identity);
                s_returnTo.Remove(identity);
                Teleport(character!, before);
                return "Back where you were. " + MarkersRemoved;

            case BackStep.NoSpot:
                GpsMarkers.Clean(identity);
                return NoSpotToGoBack;

            default:
                GpsMarkers.Clean(identity);
                return MarkersRemoved;
        }
    }

    internal enum BackStep
    {
        /// <summary>No living character: only the markers go.</summary>
        MarkersOnly,

        /// <summary>Nowhere to go back to, for example after a new cluster list: the markers go, and the reply says why.</summary>
        NoSpot,

        /// <summary>Seated: nothing changes, so --takeme=done still works once they stand up.</summary>
        StaySeated,

        Move,
    }

    internal static BackStep PlanBack(bool hasSpot, bool hasCharacter, bool seated)
    {
        if (!hasCharacter)
            return BackStep.MarkersOnly;

        if (!hasSpot)
            return BackStep.NoSpot;

        return seated ? BackStep.StaySeated : BackStep.Move;
    }

    // No session means no characters, for example before the world loads.
    private static MyCharacter? CharacterOf(ulong steamId) =>
        MySession.Static?.Players is { } players && players.TryGetPlayerBySteamId(steamId, out var player) ? player.Character : null;

    private static bool Seated(MyCharacter character) => character.Parent != null;

    // As the game's own admin teleport does (MyMultiplayer.OnTeleport): off a ladder first, then the top-most entity is
    // teleported, which turns its physics off and on around the move.
    private static void Teleport(MyCharacter character, Vector3D position)
    {
        if (character.IsOnLadder)
            character.GetOffLadder();

        MyEntity top = character.GetTopMostParent();
        MatrixD matrix = top.WorldMatrix;
        matrix.Translation = position;
        top.Teleport(matrix);
    }

    // As the game does when the server turns a player's jetpack on: their game is told, then it's switched here too.
    private static void JetpackOn(MyCharacter character, ulong steamId)
    {
        MyCharacterJetpackComponent? jetpack = character.JetpackComp;

        if (jetpack == null || jetpack.TurnedOn)
            return;

        MyMultiplayer.RaiseEvent(character, (MyCharacter x) => x.SwitchJetpack, new EndpointId(steamId));
        jetpack.SwitchThrusts();
    }

    // In gravity, a few metres above the top of the biggest grid's box, so the admin lands on top of it and not inside a
    // ship or a planet. Away from gravity, outside the grid's bounding sphere, on the far side from the cluster's middle.
    private static Vector3D FreeSpotBy(ClusterView view, out bool inGravity)
    {
        GridView biggest = view.Grids.OrderByDescending(g => g.Blocks).First();
        MyCubeGrid? grid = MyEntities.TryGetEntityById(biggest.Id, out var entity) ? entity as MyCubeGrid : null;
        BoundingSphereD sphere = grid != null ? grid.PositionComp.WorldVolume : new BoundingSphereD(biggest.Position, 0d);

        Vector3D gravity = MyGravityProviderSystem.CalculateNaturalGravityInPoint(sphere.Center);
        inGravity = gravity.LengthSquared() > 0.0001d;
        Vector3D start;

        if (inGravity)
        {
            Vector3D up = Vector3D.Normalize(-gravity);
            BoundingBox local = grid?.PositionComp.LocalAABB ?? default;
            start = grid != null
                ? AboveTop(grid.WorldMatrix, new BoundingBoxD(local.Min, local.Max), up, AboveTopMeters)
                : sphere.Center + (up * ClearanceMeters);
        }
        else
        {
            Vector3D away = sphere.Center - view.Center;

            if (away.LengthSquared() < 0.0001d)
                away = Vector3D.Up;

            start = sphere.Center + (Vector3D.Normalize(away) * (sphere.Radius + ClearanceMeters));
        }

        // If nothing nearby is free, the spot itself is still clear of the grid.
        return MyEntities.FindFreePlaceCustom(start, CharacterRadius, 40, 8, 2f) ?? start;
    }

    /// <summary>
    /// The point <paramref name="meters"/> above the top of a grid's box, along <paramref name="up"/>, which must be one
    /// unit long. The box is the grid's own, turned with it, so a tilted grid's top is its highest corner.
    /// </summary>
    internal static Vector3D AboveTop(MatrixD world, BoundingBoxD localBox, Vector3D up, double meters)
    {
        Vector3D center = Vector3D.Transform(localBox.Center, world);
        Vector3D half = localBox.HalfExtents;
        double reach = (Math.Abs(Vector3D.Dot(world.Right, up)) * half.X)
                       + (Math.Abs(Vector3D.Dot(world.Up, up)) * half.Y)
                       + (Math.Abs(Vector3D.Dot(world.Backward, up)) * half.Z);

        return center + (up * (reach + meters));
    }
}
