using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Sandbox.Game.Entities.Blocks;
using Sandbox.ModAPI;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Hooks;
using VRage.Game.Entity;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>
/// The programmable block hook, run as the game runs it: the game's own method is replaced for the test with a script
/// that allocates, because the real one needs a running game.
/// </summary>
public sealed class ScriptHookTests : IDisposable
{
    private const long BlockId = 4242L;
    private const int ScriptBytes = 1 << 20;

    private static readonly MethodInfo s_run = AccessTools.Method(typeof(MyProgrammableBlock), "RunSandboxedProgramAction");

    // The one patch this test adds, so it removes exactly that one and nothing anyone else put on the method.
    private static readonly MethodInfo s_script = AccessTools.Method(typeof(ScriptHookTests), nameof(Script));

    private readonly Harmony _harmony = new("senx.monitor.tests.scripts." + Guid.NewGuid().ToString("N"));
    private readonly MyProgrammableBlock _block;

    public ScriptHookTests()
    {
        _harmony.Patch(s_run, prefix: new HarmonyMethod(s_script));

        // Built without running the game's constructors, which need a running game.
        _block = (MyProgrammableBlock)Blank(typeof(MyProgrammableBlock));
        AccessTools.Field(typeof(MyEntity), "m_entityId").SetValue(_block, BlockId);
    }

    public void Dispose()
    {
        _harmony.Unpatch(s_run, s_script);
        Allocations.Enabled = false;
        Gates.CloseAll();
        ThreadBlocks.ClearAll();
    }

#if NETFRAMEWORK
    private static object Blank(Type type) => System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
#else
    private static object Blank(Type type) => RuntimeHelpers.GetUninitializedObject(type);
#endif

    // Stands in for the game's sandboxed run: a script that allocates a megabyte and finishes.
    private static bool Script(out string response, ref MyProgrammableBlock.ScriptTerminationReason __result)
    {
        GC.KeepAlive(new byte[ScriptBytes]);
        response = "Ran.";
        __result = MyProgrammableBlock.ScriptTerminationReason.None;
        return false;
    }

    private static Action<IMyGridProgram> NoAction() => _ => { };

    // On the thread the test runs on, because a thread finds its block through a thread-static.
    private static void Record()
    {
        MonitorCore.Initialize();
        ThreadBlocks.Initialize(new DetailLayout { MainSlots = 1 << 8, WorkerSlots = 1 << 6, KeySlots = 1 << 6, SlowEntries = 1 << 4, WorkerBlocks = 2 });
        ThreadBlocks.AddAllocationTables();
        ThreadBlocks.ClearAll();
        ThreadBlocks.BeginPeriod();
        ThreadBlocks.BindMainThread();
        Gates.Open(Site.Script, 0);
    }

    private static (long Bytes, uint Samples) ScriptSlot()
    {
        ThreadBlock block = ThreadBlocks.Current()!;
        int index = block.Entities.Claim(EntityKeys.Script(BlockId), out _);
        return (block.EntityAlloc![index], block.Entities.At(index).Samples);
    }

    [Fact]
    public void Who_allocates_gives_a_script_its_own_bytes()
    {
        Record();
        Allocations.Enabled = true;
        Assert.True(Allocations.Measuring);

        MyProgrammableBlock.ScriptTerminationReason result = ScriptHook.Run(_block, NoAction(), out string response);

        Assert.Equal(MyProgrammableBlock.ScriptTerminationReason.None, result);
        Assert.Equal("Ran.", response);
        (long bytes, uint samples) = ScriptSlot();
        Assert.Equal(1u, samples);
        Assert.True(bytes >= ScriptBytes, "The script's slot has " + bytes.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bytes.");
    }

    [Fact]
    public void With_who_allocates_off_the_script_is_timed_and_no_bytes_are_kept()
    {
        Record();
        Allocations.Enabled = false;

        ScriptHook.Run(_block, NoAction(), out string response);

        Assert.Equal("Ran.", response);
        (long bytes, uint samples) = ScriptSlot();
        Assert.Equal(1u, samples);
        Assert.Equal(0L, bytes);
    }
}
