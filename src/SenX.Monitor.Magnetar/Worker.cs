#nullable enable
using System;
using System.Threading;
using Sandbox;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage.ModAPI;
using SenX.Monitor.Api;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Hooks;
using SenX.Monitor.Magnetar.Native;
using SenX.Monitor.Magnetar.Patching;
using SenX.Monitor.Magnetar.Reporting;
using SenX.Monitor.Magnetar.World;

namespace SenX.Monitor.Magnetar;

/// <summary>
/// The worker, whichever host loaded it. It patches once, then only measures. Magnetar and Torch
/// each start it and call <see cref="Update"/> every frame on the game thread. If anything here goes
/// wrong, Monitor shuts itself down and the game carries on as if it were never installed.
/// </summary>
internal sealed class Worker
{
    // Long enough for tiered compilation to settle, so calibration measures optimized code.
    private const int WarmUpSeconds = 30;
    private const int LogEverySeconds = 60;

    private static readonly object s_historyGate = new();
    private static readonly byte[] s_history = new byte[HistoryWriter.MaxBytes];

    private static int s_detailMemoryReady;
    private static Exception? s_allocationFaultLogged;

    /// <summary>What the log says when the memory "Who allocates" needs couldn't be set up.</summary>
    internal const string AllocationFaultLine = "Monitor could not set up the memory \"Who allocates\" needs, so it measures nothing until it's turned off and on again, which tries again, or the server restarts. Everything else still works.";

    private static readonly Action s_abandon = Capture.Abandon;
    private static readonly Func<long, long> s_ownerOf = CodeOwners.OwnerOf;

    // Made once with the worker, so starting doesn't make it on the game thread.
    private readonly Action _onSecond;

    private int _seconds;
    private bool _running;
    private bool _gameReady;
    private bool _detailBound;
    private bool _detailStarted;
    private bool _modsRead;
    private bool _pluginsHooked;
    private bool _lostSitesLogged;
    private IMyEntities? _entities;

    public Worker() => _onSecond = OnSecond;

    /// <summary>
    /// What other plugins on this server get: on Torch through <see cref="MonitorServerApi.Current"/>, and on Magnetar
    /// through Monitor's topics on PluginSdk's message channel, which answer from it. A host with the whole history gives
    /// them that instead.
    /// </summary>
    public IMonitorServerApi Api { get; set; } = ServerApi.Instance;

    /// <summary>Everything that doesn't touch the game. Other code can read the rings from here on.</summary>
    public void Prepare()
    {
        Closed = false;
        Capture.Closed = false;
        MonitorCore.Initialize();
    }

    /// <summary>Patches the game and starts measuring. Call once it's safe to patch.</summary>
    public void Start()
    {
        PatchEngine.Apply();
        MonitorLog.Info(SpikeReport.Patches(int.MaxValue).ToString());
        _running = true;
    }

    public void Update()
    {
        if (!_running)
            return;

        try
        {
            if (FrameEngine.TakeFault() is { } frameFault)
            {
                MonitorLog.Error("Monitor's frame hook failed, so it has shut itself down. The game isn't affected.", frameFault);
                GiveUp();
                return;
            }

            if (!_gameReady)
            {
                if (MySandboxGame.IsGameReady)
                    OnGameReady();

                return;
            }

            if (!_detailBound && Volatile.Read(ref s_detailMemoryReady) == 1)
            {
                ThreadBlocks.BindMainThread();
                _detailBound = true;
            }

            if (!_modsRead && MySession.Static != null)
                _modsRead = ServerInventory.ReadMods(MySession.Static);

            if (!_pluginsHooked && ServerInventory.PluginTypes is { } plugins)
            {
                _pluginsHooked = true;
                PatchEngine.HookPlugins(plugins);
            }

            PhysicsHooks.RestoreOptimizer();
            Capture.Deliver();
            Markers.Flush();
            IncidentService.Step();
            PatchAudit.Step();
            DrillDown.Step();
            ServerApi.Instance.Step();
            CensusWalker.Step();
            ClusterReport.Step();

            if (Sweep.TakeFault() is { } fault)
                MonitorLog.Error("Monitor's background total failed, so that one was dropped. The next one carries on.", fault);

            if (SlotMeta.TakeFault() is { } slotFault)
                MonitorLog.Error("Monitor could not read what an entity is, so detail has been turned off.", slotFault);

            LogKeptFaults();
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor stopped after an error. Its commands and charts stop until the server restarts. The game is not affected.", exception);
            GiveUp();
        }
    }

    // What failed where nothing could log, kept by Core and the timer thread and written here, on the game thread.
    internal static void LogKeptFaults()
    {
        if (ThreadCpu.TakeFault() is { } cpuFault)
            MonitorLog.Error("Monitor could not read the game thread's CPU time, so \"Not running\" has been turned off.", cpuFault);

        if (ThreadCpuHost.TakeQueueWaitFault() is { } waitFault)
            MonitorLog.Error("Monitor could not read the game thread's wait for a CPU core, so that part of \"Not running\" is not available until the server restarts.", waitFault);

        if (GcProbe.TakeFault() is { } allocationFault)
            MonitorLog.Error("This runtime can't count each thread's allocations, so \"Who allocates\" is not available. Everything else still works.", allocationFault);

        if (Capture.TakePhaseFault() is { } phaseFault)
            MonitorLog.Error("Monitor could not log a run starting. The run itself carried on.", phaseFault);

        // Core keeps this one for replies to read, so it's logged here rather than taken: once for each failed try, as
        // turning the setting off and on tries again.
        if (Allocations.Fault is { } memoryFault && !ReferenceEquals(memoryFault, s_allocationFaultLogged))
        {
            s_allocationFaultLogged = memoryFault;
            MonitorLog.Error(AllocationFaultLine, memoryFault);
        }
    }

    private void OnGameReady()
    {
        _gameReady = true;

        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.Ticks;
        SetSecondHandler(_onSecond);
        FrameEngine.Start();
        ListenForSaves();
        _entities = MyAPIGateway.Entities;
        _entities.OnEntityRemove += LagReport.OnEntityRemoved;
        _entities.OnEntityAdd += OnEntityAdded;
        IncidentService.Start();
        // Native calls can fail on an odd system. That leaves "Not running" not available, and Monitor carries on.
        ThreadCpuHost.TryStart();
        SetOwnerLookup(s_ownerOf);
        MonitorServerApi.Register(Api);
        StartSetUpThread();
    }

    // The hooks into static game and Core state, kept in static methods because there is only ever one of each.
    private static void SetSecondHandler(Action? handler) => FrameEngine.SecondElapsed = handler;

    private static void SetOwnerLookup(Func<long, long>? lookup) => Sweep.OwnerOf = lookup;

    private static void ListenForSaves() => MySession.OnSaved += OnWorldSaved;

    private static void StopListeningForSaves() => MySession.OnSaved -= OnWorldSaved;

    // Once, when the game is ready. Clearing memory touches every page, so it happens on a low priority thread, never the game's.
    private static void StartSetUpThread()
    {
        var thread = new Thread(SetUpOffGameThread)
        {
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
            Name = "Monitor setup",
        };

        thread.Start();
    }

    private static void OnWorldSaved(bool succeeded, string path) => Markers.NoteSave(succeeded);

    private static void SetUpOffGameThread()
    {
        ServerInventory.ReadPlugins();
        PrepareDetailMemory();
    }

    private static void PrepareDetailMemory()
    {
        try
        {
            ThreadBlocks.Initialize(DetailLayout.Default(Math.Min(Environment.ProcessorCount, 32)));
            Volatile.Write(ref s_detailMemoryReady, 1);
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor could not allocate detail memory. Sim speed, frame times, chat commands and runs still work.", exception);
        }
    }

    private void OnSecond()
    {
        try
        {
            _seconds++;

            if (!_detailStarted && _seconds >= WarmUpSeconds && _detailBound)
            {
                _detailStarted = true;
                Calibration.Run();
                DetailController.Configure(PatchEngine.PatchedSites());
                DetailController.SetMode(DetailMode.Grouped);
            }

            // On its own, because a report of what can't be timed mustn't depend on detail starting. By now every
            // plugin has patched what it's going to, whichever order they loaded in. Off the frame hook, like the status.
            if (!_lostSitesLogged && _seconds >= WarmUpSeconds)
            {
                _lostSitesLogged = true;
                ThreadPool.QueueUserWorkItem(_ => LogLostSites());
            }

            // Not here, because this is inside the game's frame, and the report reads an hour of rings to build.
            if (_seconds % LogEverySeconds == 0)
                ThreadPool.QueueUserWorkItem(_ => LogStatus());
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor's detail control failed, so detail is off. Sim speed, frame times, chat commands and runs still work.", exception);
            DetailController.SetMode(DetailMode.Off);
        }
    }

    private static void LogLostSites()
    {
        try
        {
            // Written whatever Debug logs says: part of the game not being measured is something an admin must know. In
            // full, because !monitor health shows only the first few and points here for the rest. Drifted sites are
            // still measured, so on their own they don't make this warning: Debug logs and !monitor health show them.
            if (PatchEngine.AnyLost(PatchEngine.Results))
                MonitorLog.AlwaysWarning(SpikeReport.Patches(int.MaxValue).ToString());
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor could not check what it can't time.", exception);
        }
    }

    private static void LogStatus()
    {
        try
        {
            MonitorLog.Info(SpikeReport.Status(forLog: true).ToString());
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor could not write its status to the log.", exception);
        }
    }

    /// <summary>True once Monitor has shut itself down after a failure. Commands and the API can still reach it, and nothing they start would ever finish.</summary>
    public static bool Closed { get; private set; }

    /// <summary>Shuts down after a failure, and refuses anything new from then on.</summary>
    public void GiveUp()
    {
        Closed = true;
        Capture.Closed = true;
        Attempt(s_abandon);
        Shutdown();
    }

    public void Shutdown()
    {
        _running = false;
        SetSecondHandler(null);

        // Only this Monitor's own, so a second one whose registration was refused can't remove the one still running.
        MonitorServerApi.Unregister(Api);
        SetOwnerLookup(null);

        // Each on its own, so a failed step can't leave what comes after it in the game.
        Attempt(ServerApi.Instance.Stop);
        Attempt(StopListeningForSaves);
        Attempt(StopWatchingEntities);
        Attempt(IncidentService.Stop);
        Attempt(ThreadCpuHost.Stop);
        Attempt(PatchAudit.RemoveAll);
        Attempt(DrillDown.RemoveAll);
        Attempt(PhysicsHooks.RestoreOptimizer);
        Attempt(PatchEngine.Remove);
    }

    /// <summary>The host is unloading the plugin.</summary>
    public void Unload() => Shutdown();

    // A player's character spawning starts the game's asteroid generation around it, which can hold the frame for
    // seconds. The character's owner is set from its builder before it's added, so it's known here.
    private static void OnEntityAdded(IMyEntity entity)
    {
        if (entity is not MyCharacter character || MySession.Static?.Players is not { } players)
            return;

        long identity = character.GetPlayerIdentityId();
        if (identity == 0L)
            return;

        bool known = players.TryGetPlayerId(identity, out MyPlayer.PlayerId player);
        Markers.NoteCharacterSpawn(players.IdentityIsNpc(identity), known ? player.SteamId : 0UL, known ? player.SerialId : 0);
    }

    // A world that never loaded has nothing to stop watching, and the game's Entities is null by now.
    private void StopWatchingEntities()
    {
        if (_entities != null)
        {
            _entities.OnEntityRemove -= LagReport.OnEntityRemoved;
            _entities.OnEntityAdd -= OnEntityAdded;
        }

        _entities = null;
    }

    private static void Attempt(Action step)
    {
        try
        {
            step();
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor could not undo part of what it added to the game.", exception);
        }
    }

    public static RuntimeInfoResponse ReadRuntimeInfo() => new()
    {
        MonitorVersion = typeof(Worker).Assembly.GetName().Version?.ToString() ?? "unknown",
        Runtime = Environment.Version.ToString(),
        ServerGc = GcProbe.IsServerGc,
        GcLatencyMode = GcProbe.LatencyMode.ToString(),
        AllocationsUnavailable = !GcProbe.CanReadThreadAllocation,
        NotRunningUnavailable = !ThreadCpuHost.Available,
        Plugins = ServerInventory.Plugins,
        Mods = ServerInventory.Mods,
    };

    /// <summary>Packs one batch of history and hands the bytes over while they're still good. Safe from any thread.</summary>
    public static T PackHistory<T>(HistoryPullRequest pull, Func<byte[], int, T> take)
    {
        lock (s_historyGate)
        {
            int length = HistoryWriter.Write(pull.FromRollup, pull.FromCensus, pull.FromDetail, s_history, pull.FromGroups, pull.FromMarkers, pull.FromBlockTypes);
            return take(s_history, length);
        }
    }
}
