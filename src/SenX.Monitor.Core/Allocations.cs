#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace SenX.Monitor.Core;

/// <summary>
/// The Advanced "Who allocates" measurement: the bytes each timed call allocates on its own thread, so garbage is traced to
/// the code that made it. Read only on the timed path, around calls that are already being timed. Off by default: then a
/// timed call does no more than read one flag, and the memory that holds entity bytes isn't even allocated.
/// </summary>
public static class Allocations
{
    // Ints, not bools, so they can be swapped with a full fence: see Reconcile.
    private static int s_wanted;
    private static int s_measuring;
    private static int s_changes;
    private static int s_changesAtStart;
    private static Exception? s_fault;

    /// <summary>
    /// The Advanced "Who allocates" setting. Measuring starts once the memory for it exists, which is at once if it was
    /// on before, or shortly after on a pool thread: allocating it never happens on the game thread. On a runtime that
    /// can't count each thread's bytes (<see cref="GcProbe.CanReadThreadAllocation"/>), it stays off, because every call
    /// would read as allocating nothing.
    /// </summary>
    public static bool Enabled
    {
        get => Volatile.Read(ref s_wanted) != 0;
        set
        {
            if (value && !GcProbe.CanReadThreadAllocation)
                value = false;

            int wanted = value ? 1 : 0;
            if (Interlocked.Exchange(ref s_wanted, wanted) == wanted)
                return;

            // Without detail memory yet, ThreadBlocks.Initialize calls DetailMemoryReady when it has some.
            if (value && !ThreadBlocks.AllocationsReady && ThreadBlocks.Ready)
                ThreadPool.QueueUserWorkItem(_ => Prepare());

            Reconcile();
        }
    }

    /// <summary>True while timed calls are being measured: the setting is on and its memory exists.</summary>
    public static bool Measuring
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref s_measuring) != 0;
    }

    /// <summary>
    /// What stopped the memory being allocated the last time it was tried, while it still doesn't exist. Then nothing
    /// is measured though the setting reads on. Turning the setting off and on tries again. Once a try works the memory
    /// exists for good, so this reads null from then on and replies say what is true now.
    /// </summary>
    public static Exception? Fault => ThreadBlocks.AllocationsReady ? null : Volatile.Read(ref s_fault);

    /// <summary>
    /// Whether every call since the tables were last cleared was measured. A period in which measuring started or stopped
    /// has some calls measured and some not, so it counts as not measured rather than reading low.
    /// </summary>
    internal static bool MeasuredWholePeriod => Measuring && Volatile.Read(ref s_changes) == s_changesAtStart;

    /// <summary>Call when the tables are cleared, so the next period starts here.</summary>
    internal static void StartPeriod() => s_changesAtStart = Volatile.Read(ref s_changes);

    /// <summary>Called by <see cref="ThreadBlocks.Initialize"/> on its background thread, once detail memory exists.</summary>
    internal static void DetailMemoryReady()
    {
        if (Enabled)
            Prepare();
    }

    /// <summary>
    /// Tests only: done in place of allocating the memory, to see what a failed try does. Null on a server. It has no
    /// initializer, so the timed path's reads carry no class-init check.
    /// </summary>
    internal static Action? AddTablesForTests { get; set; }

    private static void Prepare()
    {
        try
        {
            if (AddTablesForTests is { } addTables)
                addTables();
            else
                ThreadBlocks.AddAllocationTables();
        }
        catch (Exception exception)
        {
            // Out of memory, most likely. Time is still measured; allocations show as not measured.
            Volatile.Write(ref s_fault, exception);
            return;
        }

        Reconcile();
    }

    /// <summary>
    /// Makes measuring match "the setting is on and the memory exists". The setter and the pool thread that allocates
    /// the memory can both get here at once without a lock: each writes what it saw with a full fence, then looks again,
    /// and goes round once more if what it saw has changed. Whichever writes last has seen the other's change, so
    /// measuring can't be left on after the setting went off, or off after it went on.
    /// Settings path only, never per call.
    /// </summary>
    private static void Reconcile()
    {
        while (true)
        {
            int target = Wanted();
            if (Interlocked.Exchange(ref s_measuring, target) != target)
                Interlocked.Increment(ref s_changes);

            if (Wanted() == target)
                return;
        }
    }

    private static int Wanted() => Volatile.Read(ref s_wanted) != 0 && ThreadBlocks.AllocationsReady ? 1 : 0;

    /// <summary>Before a timed call: the thread's allocated bytes so far, or a negative number when not measuring.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long Before() => Volatile.Read(ref s_measuring) != 0 ? GcProbe.AllocatedOnThread() : -1L;

    /// <summary>After it: the bytes it allocated, or zero when not measuring.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long Since(long before)
    {
        if (before < 0L)
            return 0L;

        long allocated = GcProbe.AllocatedOnThread() - before;
        return allocated > 0L ? allocated : 0L;
    }
}
