#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace SenX.Monitor.Core;

/// <summary>Sizes for detail memory. Everything is allocated once from this.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DetailLayout
{
    public int MainSlots;
    public int WorkerSlots;
    public int KeySlots;
    public int SlowEntries;
    public int WorkerBlocks;

    public static DetailLayout Default(int workerThreads) => new()
    {
        MainSlots = 1 << 18,
        WorkerSlots = 1 << 14,
        KeySlots = 1 << 12,
        SlowEntries = 1 << 10,
        WorkerBlocks = workerThreads + 8,
    };

    public readonly long TotalBytes
    {
        get
        {
            const long siteBytes = 3L * Gates.Capacity * sizeof(long);
            long shared = siteBytes + (long)KeySlots * KeySlot.Size + (long)SlowEntries * SlowEntry.Size;
            long main = shared + (long)MainSlots * EntitySlot.Size;
            long worker = shared + (long)WorkerSlots * EntitySlot.Size;
            return main + worker * WorkerBlocks;
        }
    }
}

/// <summary>
/// Everything one thread records, in managed arrays allocated once and never replaced. Written only by its owner, so
/// nothing here needs Interlocked.
/// </summary>
public sealed class ThreadBlock
{
    public readonly int Index;
    public readonly OpenTable<EntitySlot> Entities;
    public readonly OpenTable<KeySlot> Keys;

    /// <summary>Scaled time per site, in raw clock ticks.</summary>
    internal readonly long[] SiteTicks;
    internal readonly long[] SiteSamples;

    /// <summary>Scaled raw ticks that found no table slot. Keeps totals right and feeds the coverage figure.</summary>
    internal readonly long[] OverflowTicks;

    internal readonly SlowEntry[] Slow;
    public readonly uint SlowMask;
    public uint SlowHead;

    /// <summary>
    /// Scaled bytes allocated per entity slot, at the slot's own index, with the Advanced "Who allocates" setting. Null
    /// until that is first turned on. Script runs have slots of their own, so their bytes are kept apart here and only
    /// the scripts list reads them.
    /// </summary>
    public long[]? EntityAlloc;

    internal ThreadBlock(int index, int entitySlots, DetailLayout layout)
    {
        Index = index;
        Entities = new OpenTable<EntitySlot>(entitySlots);
        Keys = new OpenTable<KeySlot>(layout.KeySlots);
        SiteTicks = new long[Gates.Capacity];
        SiteSamples = new long[Gates.Capacity];
        OverflowTicks = new long[Gates.Capacity];
        Slow = new SlowEntry[layout.SlowEntries];
        SlowMask = (uint)layout.SlowEntries - 1;
    }
}

/// <summary>
/// The fixed pool of per-thread blocks. A thread reaches its block through a thread-static reference on the
/// timed path only. Blocks are bound per period through a generation, so threads that have gone
/// away hold nothing, and a thread pool bigger than expected drops to a counter instead of growing.
/// The generation a thread bound in is kept on the thread, not on the block: a new period hands block indexes out
/// again in whatever order threads arrive, so a block's own generation would say "current" to the thread that held
/// it last period while another thread has just claimed it, and both would write it.
/// </summary>
public static class ThreadBlocks
{
    [ThreadStatic] private static ThreadBlock? t_block;
    [ThreadStatic] private static int t_generation;
    [ThreadStatic] private static bool t_isMain;

    private static ThreadBlock[]? s_blocks;
    private static int s_count;
    private static int s_next;
    private static int s_generation;
    private static long s_unattached;
    private static int s_allocating;
    private static volatile bool s_allocationsReady;

    /// <summary>True once detail memory exists.</summary>
    public static bool Ready => s_blocks != null;

    public static int Count => s_count;

    public static int Generation => s_generation;

    /// <summary>True once every block has its <see cref="ThreadBlock.EntityAlloc"/>.</summary>
    public static bool AllocationsReady => s_allocationsReady;

    /// <summary>Records lost because more threads recorded than there are blocks.</summary>
    public static long Unattached => Interlocked.Read(ref s_unattached);

    /// <summary>
    /// Allocates all detail memory. Run this on a background thread at game ready: it writes every page, and doing
    /// that during lag would hurt the game. The arrays live until the process ends, so a straggler thread can never
    /// write into memory that went away.
    /// </summary>
    public static void Initialize(DetailLayout layout)
    {
        if (s_blocks != null)
            return;

        int count = layout.WorkerBlocks + 1;
        var blocks = new ThreadBlock[count];

        for (int i = 0; i < count; i++)
            blocks[i] = new ThreadBlock(i, i == 0 ? layout.MainSlots : layout.WorkerSlots, layout);

        s_count = count;
        s_next = 1;

        // With a full fence, so it pairs with the Who allocates setter, which sets the setting with one and then looks
        // here. A plain store could still be on its way when the setting is read just below, and each side could miss
        // the other: no Prepare from either, and the setting on with nothing measured.
        Interlocked.Exchange(ref s_blocks, blocks);

        Allocations.DetailMemoryReady();
    }

    /// <summary>
    /// Allocates each block's table of entity bytes, once. Not on the game thread: it writes every page. A block's
    /// table is set before measuring starts, and is never replaced, so a worker can't write to one that went away.
    /// One caller at a time does the work, without a lock (Core has none): a caller that finds another one at it returns
    /// at once, and <see cref="Allocations"/> starts measuring when the one doing the work has finished. If it fails, the
    /// next caller can try again.
    /// </summary>
    internal static void AddAllocationTables()
    {
        ThreadBlock[]? blocks = s_blocks;
        if (s_allocationsReady || blocks == null || Interlocked.CompareExchange(ref s_allocating, 1, 0) != 0)
            return;

        try
        {
            for (int i = 0; i < s_count; i++)
            {
                ThreadBlock block = blocks[i];
                if (block.EntityAlloc == null)
                    block.EntityAlloc = new long[block.Entities.Capacity];
            }

            s_allocationsReady = true;
        }
        finally
        {
            Volatile.Write(ref s_allocating, 0);
        }
    }

    /// <summary>
    /// Tests only: says the entity byte tables don't exist yet, as before the first try, so a test can see what a failed
    /// try does. The tables stay, so the next <see cref="AddAllocationTables"/> only says they're ready again.
    /// </summary>
    internal static void ForgetAllocationTablesForTests() => s_allocationsReady = false;

    /// <summary>Gives the calling thread block 0, the one with the large table. Call on the game thread.</summary>
    public static void BindMainThread()
    {
        t_block = s_blocks![0];
        t_generation = Volatile.Read(ref s_generation);
        t_isMain = true;
    }

    /// <summary>The calling thread's block, or null if detail memory is missing or the pool is exhausted.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ThreadBlock? Current()
    {
        ThreadBlock? block = t_block;
        return block != null && t_generation == s_generation ? block : Claim();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ThreadBlock? Claim()
    {
        ThreadBlock[]? blocks = s_blocks;
        if (blocks == null)
            return null;

        int generation = Volatile.Read(ref s_generation);
        if (t_isMain)
        {
            ThreadBlock main = blocks[0];
            t_generation = generation;
            t_block = main;
            return main;
        }

        if (Volatile.Read(ref s_next) >= s_count)
        {
            t_block = null;
            return null;
        }

        int index = Interlocked.Increment(ref s_next) - 1;
        if (index >= s_count)
        {
            t_block = null;
            return null;
        }

        ThreadBlock block = blocks[index];
        t_generation = generation;
        t_block = block;
        return block;
    }

    public static ThreadBlock At(int index) => s_blocks![index];

    internal static void CountUnattached() => Interlocked.Increment(ref s_unattached);

    /// <summary>
    /// Starts a new period. Call only after gates have been closed for two frame boundaries and
    /// <see cref="ClearAll"/> has finished, so stragglers can't write into the new period.
    /// </summary>
    public static void BeginPeriod()
    {
        Volatile.Write(ref s_next, 1);
        Interlocked.Increment(ref s_generation);
    }

    /// <summary>Clears every block. Run on the background thread so a later capture finds clean memory.</summary>
    public static void ClearAll()
    {
        Allocations.StartPeriod();

        ThreadBlock[]? blocks = s_blocks;
        if (blocks == null)
            return;

        for (int i = 0; i < s_count; i++)
        {
            ThreadBlock block = blocks[i];
            block.Entities.Clear();
            block.Keys.Clear();
            Array.Clear(block.SiteTicks, 0, block.SiteTicks.Length);
            Array.Clear(block.SiteSamples, 0, block.SiteSamples.Length);
            Array.Clear(block.OverflowTicks, 0, block.OverflowTicks.Length);
            Array.Clear(block.Slow, 0, block.Slow.Length);
            block.SlowHead = 0;

            long[]? allocated = block.EntityAlloc;
            if (allocated != null)
                Array.Clear(allocated, 0, allocated.Length);
        }
    }
}
