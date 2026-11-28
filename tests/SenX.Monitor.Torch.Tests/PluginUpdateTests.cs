using System;
using System.Threading;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Hooks;
using Xunit;

namespace SenX.Monitor.Torch.Tests;

/// <summary>The thread tables, gates and "Who allocates" are one per process, so this runs with the others that change them.</summary>
[Collection(nameof(OnePerProcess))]
public class PluginUpdateTests
{
    public PluginUpdateTests() => MonitorCore.Initialize();

    [Fact]
    public void Who_allocates_counts_what_a_plugin_s_update_allocates_on_Torch()
    {
        // A plugin's Update runs outside every other timed call, so its bytes are counted here or nowhere.
        // Turned on first, so detail memory and the allocation tables are made as the blocks are, or soon after.
        Allocations.Enabled = true;
        ThreadBlocks.Initialize(new DetailLayout { MainSlots = 1 << 8, WorkerSlots = 1 << 6, KeySlots = 1 << 6, SlowEntries = 1 << 4, WorkerBlocks = 2 });
        ThreadBlocks.ClearAll();
        ThreadBlocks.BeginPeriod();
        ThreadBlocks.BindMainThread();
        Gates.Open(Site.PluginUpdate, 0);
        var plugin = new SomePlugin();

        try
        {
            Assert.True(SpinWait.SpinUntil(() => Allocations.Measuring, TimeSpan.FromSeconds(10)));

            // Torch hands both calls the same two locals.
            long started = 0L;
            long allocated = 0L;
            PluginUpdateShims.Prefix(plugin, ref started, ref allocated);
            Assert.NotEqual(0L, started);

            byte[] garbage = new byte[1 << 20];
            PluginUpdateShims.Suffix(plugin, ref started, ref allocated);
            GC.KeepAlive(garbage);

            ThreadBlock block = ThreadBlocks.Current()!;
            long key = SiteKeys.Pack(typeof(SomePlugin).TypeHandle.Value.ToInt64(), Site.PluginUpdate);
            Assert.True(block.Keys.At(block.Keys.Claim(key, out _)).AllocBytes >= 1L << 20);
        }
        finally
        {
            Allocations.Enabled = false;
            Gates.CloseAll();
            ThreadBlocks.ClearAll();
        }
    }

    [Fact]
    public void An_untimed_update_records_nothing()
    {
        ThreadBlocks.Initialize(new DetailLayout { MainSlots = 1 << 8, WorkerSlots = 1 << 6, KeySlots = 1 << 6, SlowEntries = 1 << 4, WorkerBlocks = 2 });
        ThreadBlocks.ClearAll();
        ThreadBlocks.BeginPeriod();
        ThreadBlocks.BindMainThread();
        Gates.CloseAll();
        var plugin = new SomePlugin();
        long started = 123L;
        long allocated = 0L;

        try
        {
            PluginUpdateShims.Prefix(plugin, ref started, ref allocated);
            Assert.Equal(0L, started);

            // Timing turned on during the Update: the call wasn't timed from its start, so it's still left out.
            Gates.Open(Site.PluginUpdate, 0);
            PluginUpdateShims.Suffix(plugin, ref started, ref allocated);

            ThreadBlock block = ThreadBlocks.Current()!;
            long key = SiteKeys.Pack(typeof(SomePlugin).TypeHandle.Value.ToInt64(), Site.PluginUpdate);
            Assert.Equal(-1, block.Keys.Find(key));
        }
        finally
        {
            Gates.CloseAll();
            ThreadBlocks.ClearAll();
        }
    }

    private sealed class SomePlugin
    {
    }
}
