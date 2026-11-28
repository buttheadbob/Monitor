using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using HarmonyLib;
using Havok;
using Sandbox.Engine.Physics;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Hooks;
using SenX.Monitor.Magnetar.Patching;
using SenX.Monitor.Magnetar.Reporting;
using VRage.Library.Threading;
using VRageMath;
using VRageMath.Spatial;

namespace SenX.Monitor.Checks;

/// <summary>
/// Proves cluster timing against the real thing with no server: the game's own MyPhysics code, with
/// Monitor's real patches and hooks, stepping real worlds in the real Havok library. What it can't
/// cover is a full game session, so entity callbacks during a step aren't exercised.
/// </summary>
internal static class PhysicsCheck
{
    private const int Frames = 300;
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static readonly List<string> s_failures = new();
    // Set by StartHavok, before anything reads them through the properties below.
    private static HkJobThreadPool? s_pool;
    private static HkJobQueue? s_queue;
    private static MyPhysics? s_physics;
    private static MethodInfo? s_stepInternal;
    private static MethodInfo? s_stepWorlds;

    private static HkJobThreadPool Pool => s_pool ?? throw NotStarted();

    private static HkJobQueue Queue => s_queue ?? throw NotStarted();

    private static MyPhysics Physics => s_physics ?? throw NotStarted();

    private static MethodInfo StepInternal => s_stepInternal ?? throw NotStarted();

    private static MethodInfo StepWorldsMethod => s_stepWorlds ?? throw NotStarted();

    private static InvalidOperationException NotStarted() => new("Havok isn't started. StartHavok runs first.");

    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetDllDirectory(string path);

    private sealed class NoSection : ISharedCriticalSection
    {
        public SharedCriticalSection_UniqueLock EnterUnique() => new(this);

        public SharedCriticalSection_SharedLock EnterShared() => new(this);

        public void LeaveUnique_Internal()
        {
        }

        public void LeaveShared_Internal()
        {
        }

        public void Dispose()
        {
        }
    }

    // Havok keeps it for the life of the process.
    private static readonly NoSection s_section = new();

    // A Havok world with a floor, boxes resting on it and one body falling far from everything. It owns all of them.
    private sealed class World : IDisposable
    {
        public World(int boxes)
        {
            Havok = new HkWorld(true, 8000f, float.MaxValue, true, 8);
            Havok.MarkForWrite();
            Havok.InitMultithreading(Pool, Queue);

            // Havok copies what it needs from an info, so each is let go once its body is made.
            using (var floor = new HkRigidBodyCinfo
            {
                MotionType = HkMotionType.Fixed,
                Position = new Vector3(0f, -1f, 0f),
                Shape = new HkBoxShape(new Vector3(300f, 1f, 300f)),
                QualityType = HkCollidableQualityType.Fixed,
            })
            {
                Floor = new HkRigidBody(floor);
            }

            Havok.AddRigidBody(Floor);

            var box = new HkBoxShape(new Vector3(0.5f));

            for (int i = 0; i < boxes; i++)
            {
                HkRigidBody body = Body(box, new Vector3((i % 10) * 1.2f, 1f + ((i / 100) * 1.2f), ((i / 10) % 10) * 1.2f), 100f);
                body.EnableDeactivation = false;
                Havok.AddRigidBody(body);
                Boxes.Add(body);
            }

            // Far from everything, so its height counts exactly how many steps this world took.
            FreeFall = Body(box, new Vector3(2000f, 3000f, 2000f), 10f);
            FreeFall.EnableDeactivation = false;
            Havok.AddRigidBody(FreeFall);
        }

        public int ClusterId;
        public readonly HkWorld Havok;
        public readonly HkRigidBody Floor;
        public readonly HkRigidBody FreeFall;
        public readonly List<HkRigidBody> Boxes = new();

        // The world goes first, as it always did. Then each body it held is let go, which its finalizer would otherwise
        // do later; one the world already let go of is left alone.
        public void Dispose()
        {
            Havok.Dispose();

            if (!Floor.IsDisposed)
                Floor.Dispose();

            if (!FreeFall.IsDisposed)
                FreeFall.Dispose();

            foreach (HkRigidBody body in Boxes)
            {
                if (!body.IsDisposed)
                    body.Dispose();
            }
        }
    }

    public static int Run(string ds64)
    {
        SetDllDirectory(ds64);
        StartHavok();

        double[] baseline = Baseline();
        ExpectStage("Patching with Harmony");
        PatchEngine.Apply();
        Check("every physics site is patched exactly as verified", PatchEngine.ClusterTurnProblem() == null);
        Console.WriteLine("  Cluster turns: " + (PatchEngine.ClusterTurnProblem() ?? "safe to use"));

        ThreadBlocks.Initialize(new DetailLayout { MainSlots = 1 << 12, WorkerSlots = 1 << 8, KeySlots = 1 << 8, SlowEntries = 1 << 6, WorkerBlocks = 4 });
        ThreadBlocks.BindMainThread();
        DetailController.Configure(new[] { Site.EntityBefore });
        DetailController.SetMode(DetailMode.Grouped);
        Capture.Inline = true;

        CheckAnotherPluginStopsIt();
        CheckClosedGateChangesNothing(baseline);
        CheckTurnsChangeNothing(baseline);
        CheckOptimizerIsLeftAlone();
        CheckFullRun();

        PatchEngine.Remove();
        Console.WriteLine();

        foreach (string failure in s_failures)
            Console.WriteLine("FAILED: " + failure);

        Console.WriteLine(s_failures.Count == 0 ? "All physics checks passed." : s_failures.Count.ToString(CultureInfo.InvariantCulture) + " physics checks failed.");
        return s_failures.Count == 0 ? 0 : 1;
    }

    private static void StartHavok()
    {
        HkBaseSystem.Init(16777216, message => { }, false, s_section);
        HkAccessControl.TakeOwnership();

        s_pool?.Dispose();
        var pool = new HkJobThreadPool();
        s_pool = pool;
        s_queue?.Dispose();
        var queue = new HkJobQueue(pool.ThreadCount + 1);
        s_queue = queue;

        Type type = typeof(MyPhysics);
        type.GetField("m_threadPool", Any)!.SetValue(null, pool);
        type.GetField("m_jobQueue", Any)!.SetValue(null, queue);

        // Only the stepping code is under test, so this skips a session-bound load.
        var physics = (MyPhysics)FormatterServices.GetUninitializedObject(type);
        s_physics = physics;
        type.GetField("m_timings", Any)!.SetValue(physics, new List<VRage.MyTuple<HkWorld, VRage.Library.Utils.MyTimeSpan>>());
        type.GetMethod("InitStepOptimizer", Any)!.Invoke(physics, null);

        s_stepInternal = type.GetMethod("StepWorldsInternal", Any) ?? throw new MissingMethodException(type.FullName, "StepWorldsInternal");
        s_stepWorlds = type.GetMethod("StepWorlds", Any) ?? throw new MissingMethodException(type.FullName, "StepWorlds");

        Console.WriteLine(FormattableString.Invariant($"Real Havok running, {pool.ThreadCount} worker threads."));
    }

    private static void ExpectStage(string name) => Console.WriteLine(name + "...");

    private static List<World> MakeWorlds(params int[] boxes)
    {
        var worlds = new List<World>();
        var tree = new MyClusterTree(null, false);
        int next = 0;

        tree.OnClusterCreated = (Func<int, BoundingBoxD, object>)((id, box) =>
        {
            var world = new World(boxes[next++]);
            world.ClusterId = id;
            worlds.Add(world);
            return world.Havok;
        });

        MethodInfo create = typeof(MyClusterTree).GetMethod("CreateCluster", Any)!;
        for (int i = 0; i < boxes.Length; i++)
        {
            var bounds = new BoundingBoxD(new Vector3D(i * 100000d), new Vector3D((i * 100000d) + 50000d));
            create.Invoke(tree, new object[] { bounds });
        }

        MyPhysics.Clusters = tree;
        return worlds;
    }

    private static HkRigidBody Body(HkShape shape, Vector3 position, float mass)
    {
        using var info = new HkRigidBodyCinfo
        {
            MotionType = HkMotionType.Box_Inertia,
            Position = position,
            Mass = mass,
            Shape = shape,
            QualityType = HkCollidableQualityType.Moving,
            LinearDamping = 0f,
        };

        info.CalculateBoxInertiaTensor(new Vector3(0.5f), mass);
        return new HkRigidBody(info);
    }

    private static void StepFrame() => StepInternal.Invoke(Physics, new object?[] { null });

    private static double[] Heights(List<World> worlds) =>
        worlds.Select(world => (double)world.FreeFall.Position.Y).ToArray();

    private static void Release(List<World> worlds)
    {
        foreach (World world in worlds)
            world.Dispose();
    }

    private static double[] Baseline()
    {
        ExpectStage("Unpatched game code, for comparison");

        List<World> worlds = MakeWorlds(20, 20, 20, 20);
        for (int frame = 0; frame < Frames; frame++)
            StepFrame();

        double[] heights = Heights(worlds);
        Release(worlds);
        return heights;
    }

    // A prefix that returns a value can skip the method, so this one can't be trusted to leave stepping alone.
    private static bool OtherPluginPrefix() => true;

    private static void OtherPluginWatches(out long __state) => __state = 0L;

    private static void CheckAnotherPluginStopsIt()
    {
        ExpectStage("Another plugin patching the same methods");

        const string Owner = "some.other.plugin";
        var other = new Harmony(Owner);
        MethodInfo prefix = typeof(PhysicsCheck).GetMethod(nameof(OtherPluginPrefix), Any)!;

        foreach (string name in new[] { "StepWorldsParallel", "StepSingleWorld", "IsClusterActive", "StepWorldsInternal" })
        {
            other.Patch(typeof(MyPhysics).GetMethod(name, Any), new HarmonyMethod(prefix));
            string? problem = PatchEngine.ClusterTurnProblem();
            SenX.Monitor.Magnetar.Patching.OwnPatches.Remove(other);

            Console.WriteLine("  " + name + ": " + (problem ?? "not noticed"));
            Check("a patch on " + name + " turns cluster timing off", problem != null && problem.IndexOf(Owner, StringComparison.Ordinal) >= 0);
        }

        Check("cluster timing comes back once it's gone", PatchEngine.ClusterTurnProblem() == null);

        // The way Quasar's agent times StepWorldsInternal on every managed server.
        MethodBase stepping = typeof(MyPhysics).GetMethod("StepWorldsInternal", Any)!;
        other.Patch(stepping, new HarmonyMethod(typeof(PhysicsCheck).GetMethod(nameof(OtherPluginWatches), Any)!));
        Check("a plugin that only watches leaves cluster timing on", PatchEngine.ClusterTurnProblem() == null);
        SenX.Monitor.Magnetar.Patching.OwnPatches.Remove(other);

        // A game update, or a hook that failed to apply, must turn it off the same way.
        Check("real results are accepted", PatchEngine.ClusterSitesVerified(PatchEngine.Results));
        Check("changed game code turns cluster timing off", !PatchEngine.ClusterSitesVerified(Altered(SiteState.Drifted, 0)));
        Check("an unavailable site turns cluster timing off", !PatchEngine.ClusterSitesVerified(Altered(SiteState.Unavailable, 0)));
        Check("a call site left unpatched turns cluster timing off", !PatchEngine.ClusterSitesVerified(Altered(SiteState.Ok, 1)));
        Check(
            "one hook without the other turns cluster timing off",
            !PatchEngine.ClusterSitesVerified(PatchEngine.Results.Where(result => result.Target.Method != "IsClusterActive")));
    }

    // Keeps the real results, but changes the last cluster site, so each case has exactly one thing wrong.
    private static List<SiteResult> Altered(SiteState state, int fewerPatched)
    {
        List<SiteResult> results = PatchEngine.Results.ToList();
        int index = results.FindLastIndex(result => result.Target.Scope == Site.PhysicsCluster);
        SiteResult site = results[index];

        results[index] = new SiteResult(site.Caller, site.Target, state, site.Found, site.Patched - fewerPatched, "altered by this check");
        return results;
    }

    private static void CheckClosedGateChangesNothing(double[] baseline)
    {
        ExpectStage("Patched, but not timing");

        List<World> worlds = MakeWorlds(20, 20, 20, 20);
        for (int frame = 0; frame < Frames; frame++)
            StepFrame();

        Compare("closed hooks change nothing", baseline, Heights(worlds));
        Release(worlds);
    }

    private static void CheckTurnsChangeNothing(double[] baseline)
    {
        ExpectStage("Patched and timing, with clusters taking turns");

        List<World> worlds = MakeWorlds(20, 20, 20, 20);
        ClusterTurns.Reset();
        Gates.Open(Site.PhysicsCluster, 0);

        for (int frame = 0; frame < Frames; frame++)
            StepFrame();

        Gates.Close(Site.PhysicsCluster);
        Compare("taking turns steps every world exactly once per frame", baseline, Heights(worlds));
        Release(worlds);
    }

    private static void Compare(string name, double[] expected, double[] actual)
    {
        double worst = expected.Zip(actual, (a, b) => Math.Abs(a - b)).Max();
        Console.WriteLine(FormattableString.Invariant($"  Largest difference from unpatched physics: {worst:0.000000} m"));
        Check(name, worst < 0.0001d);
    }

    private static void CheckOptimizerIsLeftAlone()
    {
        ExpectStage("The game's physics optimizer");

        Type type = typeof(MyPhysics);
        FieldInfo average = type.GetField("m_averageFrameTime", Any)!;
        FieldInfo slow = type.GetField("m_slowFrames", Any)!;
        FieldInfo fast = type.GetField("m_fastFrames", Any)!;
        FieldInfo optimize = type.GetField("m_optimizeNextFrame", Any)!;

        // Heavy enough to pass the 10 ms the game treats as slow, or nothing here could ever trigger it.
        List<World> worlds = MakeWorlds(4000);
        Gates.Open(Site.PhysicsCluster, 0);

        int triggered = 0;
        int restored = 0;
        const int Attempts = 20;

        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            // One slow frame from turning collision checks off. Resetting turns makes this a timed step.
            average.SetValue(Physics, 0.001f);
            slow.SetValue(Physics, 10);
            fast.SetValue(Physics, 5);
            optimize.SetValue(Physics, false);
            ClusterTurns.Reset();

            StepWorldsMethod.Invoke(Physics, null);

            if ((bool)optimize.GetValue(Physics))
                triggered++;

            PhysicsHooks.RestoreOptimizer();

            if (Math.Abs((float)average.GetValue(Physics) - 0.001f) < 1e-7f
                && (int)slow.GetValue(Physics) == 10
                && (int)fast.GetValue(Physics) == 5
                && !(bool)optimize.GetValue(Physics))
            {
                restored++;
            }
        }

        Gates.Close(Site.PhysicsCluster);
        optimize.SetValue(Physics, false);

        Console.WriteLine(FormattableString.Invariant($"  A timed step tripped the optimizer {triggered} of {Attempts} times, and the state was put back {restored} of {Attempts} times."));
        Check("a timed step really would have tripped the optimizer", triggered > 0);
        Check("the optimizer's state always comes back exactly", restored == Attempts);

        Release(worlds);
    }

    private static void CheckFullRun()
    {
        ExpectStage("A full measuring run with worlds of different weights");

        List<World> worlds = MakeWorlds(10, 700, 100, 300);
        var record = default(FrameRecord);
        CaptureResult? result = null;

        Capture.TryStart(600, null, delivered => result = delivered, clusters: true);

        for (int i = 0; i < 32 && Capture.State != CaptureState.Measuring; i++)
            Capture.OnFrame(ref record, true, false);

        for (int frame = 0; frame < 1800; frame++)
        {
            StepFrame();
            PhysicsHooks.RestoreOptimizer();
            Capture.OnFrame(ref record, true, false);
        }

        Capture.ExpireForTests();
        for (int i = 0; i < 32 && Capture.State != CaptureState.Idle; i++)
            Capture.OnFrame(ref record, true, false);

        Capture.Deliver();

        Check("the run finished", result != null);
        if (result == null)
            return;

        Check("every world was timed", result.Clusters.Count == worlds.Count);

        RollupRow[] rows = result.Clusters.Top(worlds.Count, row => row.TotalUnits / (double)row.Calls);
        int[] boxes = rows.Select(row => worlds.First(world => world.ClusterId == ClusterTurns.ClusterIdOf(row)).Boxes.Count).ToArray();

        foreach (RollupRow row in rows)
        {
            World world = worlds.First(candidate => candidate.ClusterId == ClusterTurns.ClusterIdOf(row));
            Console.WriteLine(FormattableString.Invariant($"  {world.Boxes.Count,4} boxes: {row.TotalUnits / (double)row.Calls / 10000d:0.000} ms alone, {row.Calls} steps, peak {row.MaxUnits / 10000d:0.000} ms"));
        }

        Check("clusters rank by their real weight", boxes.SequenceEqual(new[] { 700, 300, 100, 10 }));

        double perFrame = result.PerFrame(result.SiteTotal(Site.PhysicsCluster).MainUnits) / 10000d;
        const double budget = ClusterTurns.FrameShare * 1000d / 60d;
        Console.WriteLine(FormattableString.Invariant($"  Stepping alone took {perFrame:0.000} ms/f, against a budget of {budget:0.000} ms/f."));
        Check("stepping alone stays inside its budget", perFrame <= budget * 1.1d);

        List<string> report = LagReport.Build(LagView.Physics, CaptureArgs.Parse(Array.Empty<string>(), out _)!, result, null).ToString().Split('\n').Select(line => line.Trim()).ToList();
        foreach (string line in report)
            Console.WriteLine("  | " + line);

        Check("the report counts the clusters", report.Exists(line => line.StartsWith("Timed 4 of 4 active clusters", StringComparison.Ordinal)));
        int listed = report.Count(line => line.Length > 2 && line[0] == '[' && char.IsDigit(line[1]) && line[2] == ']');
        Check("the report lists each cluster", listed == worlds.Count);
        Release(worlds);
    }

    private static void Check(string name, bool passed)
    {
        Console.WriteLine($"  {(passed ? "ok" : "FAILED")}: {name}");

        if (!passed)
            s_failures.Add(name);
    }
}
