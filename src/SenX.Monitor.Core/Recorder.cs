#nullable enable
using System.Runtime.CompilerServices;

namespace SenX.Monitor.Core;

/// <summary>
/// Writes a timed call into the calling thread's block. Runs only on the timed path, never for
/// closed gates or unsampled calls. No locks, no allocation, and slots are only ever reached by reference.
/// </summary>
public static class Recorder
{
    /// <summary>A single call at or above this goes to the slow-call ring. Default 1 ms.</summary>
    public static long SlowThresholdUnits { get; private set; }

    /// <summary>The current frame number, stamped on slow calls. Set once per frame.</summary>
    public static ulong Frame { get; set; }

    // What a call that found no slot gets back. Nothing ever writes it, because created is false for it.
    private static EntitySlot s_noSlot;

    // Set here rather than with an initializer, so hot code carries no class-init check.
    internal static void Initialize() => SlowThresholdUnits = Clock.UnitsPerSecond / 1000;

    /// <summary>
    /// Records a call against an entity. <paramref name="created"/> is true only when its slot was just created, so the
    /// caller can fill in grid, owner and definition through the slot returned. That read happens once per entity, not
    /// per call. When <paramref name="created"/> is false the slot returned must not be written.
    /// A script run (<see cref="Phase.Other"/>) goes to a slot of its own, keyed by <see cref="EntityKeys.Script"/>, so its
    /// runs, peak and bytes stay apart from its block's own updates. Fill that slot from the block as usual.
    /// Sums count real calls: with a shift of k one timed call stands for 2^k, for its time and for its count alike.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref EntitySlot AddEntity(int site, int phase, long id, long rawTicks, int shift, out bool created, long allocatedBytes = 0L)
    {
        created = false;

        ThreadBlock? block = ThreadBlocks.Current();
        if (block == null)
        {
            ThreadBlocks.CountUnattached();
            return ref s_noSlot;
        }

        // Sums keep raw ticks, so no part of a unit is lost on any call. Units are for this call's own peak.
        long units = Clock.ToUnits(rawTicks);
        long scaled = (rawTicks > 0L ? rawTicks : 0L) << shift;

        block.SiteTicks[site] += scaled;
        block.SiteSamples[site] += 1L << shift;

        if (units >= SlowThresholdUnits)
            PushSlow(block, site, id, units);

        int index = block.Entities.Claim(phase == Phase.Other ? EntityKeys.Script(id) : id, out bool fresh);
        if (index < 0)
        {
            block.OverflowTicks[site] += scaled;
            return ref s_noSlot;
        }

        ref EntitySlot slot = ref block.Entities.At(index);
        slot.PhaseTicks.Add(phase, scaled);
        slot.Samples += 1u << shift;

        // A script's bytes stay on its own slot, which only the scripts list reads: whatever ran the script, usually its
        // block's own update, has already counted them.
        long[]? allocated = block.EntityAlloc;
        if (allocatedBytes > 0L && allocated != null)
            allocated[index] += allocatedBytes << shift;

        uint narrow = units > uint.MaxValue ? uint.MaxValue : (uint)units;
        if (narrow > slot.MaxUnits)
            slot.MaxUnits = narrow;

        created = fresh;
        return ref slot;
    }

    /// <summary>
    /// Records a call against a non-entity key: a delegate code pointer or a type id.
    /// Returns true when the key was just created, so the caller can note what it means.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AddKey(int site, long key, long rawTicks, int shift, long allocatedBytes = 0L)
    {
        ThreadBlock? block = ThreadBlocks.Current();
        if (block == null)
        {
            ThreadBlocks.CountUnattached();
            return false;
        }

        long units = Clock.ToUnits(rawTicks);
        long scaled = (rawTicks > 0L ? rawTicks : 0L) << shift;

        block.SiteTicks[site] += scaled;
        block.SiteSamples[site] += 1L << shift;

        if (units >= SlowThresholdUnits)
            PushSlow(block, site, key, units);

        int index = block.Keys.Claim(key, out bool created);
        if (index < 0)
        {
            block.OverflowTicks[site] += scaled;
            return false;
        }

        ref KeySlot slot = ref block.Keys.At(index);
        slot.ScaledTicks += scaled;
        slot.Scope = site;
        slot.Samples += 1u << shift;

        if (allocatedBytes > 0L)
            slot.AllocBytes += allocatedBytes << shift;

        uint narrow = units > uint.MaxValue ? uint.MaxValue : (uint)units;
        if (narrow > slot.MaxUnits)
            slot.MaxUnits = narrow;

        return created;
    }

    private static void PushSlow(ThreadBlock block, int site, long id, long units)
    {
        ref SlowEntry entry = ref block.Slow[block.SlowHead++ & block.SlowMask];
        entry.Frame = Frame;
        entry.Id = id;
        entry.Units = units;
        entry.Site = site;
    }
}
