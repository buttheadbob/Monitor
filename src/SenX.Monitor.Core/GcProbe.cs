#nullable enable
using System;
using System.Reflection;
using System.Runtime;
using System.Threading;

namespace SenX.Monitor.Core;

/// <summary>
/// Facts from the runtime, not the game, so they pass the trust rule. Monitor only reports GC
/// settings and never changes them.
/// </summary>
public static class GcProbe
{
    private static Func<long>? s_allocatedOnThread;
    private static volatile bool s_initialized;
    private static Exception? s_fault;

    /// <summary>Why the runtime's per-thread count can't be used, when asking it threw, once, for the host to log.</summary>
    public static Exception? TakeFault() => Interlocked.Exchange(ref s_fault, null);

    /// <summary>Whether this process runs Server GC. Fixed at process start.</summary>
    public static bool IsServerGc => GCSettings.IsServerGC;

    public static GCLatencyMode LatencyMode => GCSettings.LatencyMode;

    /// <summary>
    /// True if the runtime can report per-thread allocation: the call exists, and its count grew when this thread
    /// allocated. Without it, "Who allocates" can't be turned on, because every call would read as allocating nothing.
    /// </summary>
    public static bool CanReadThreadAllocation
    {
        get
        {
            // Asked before start, such as by a setting that arrives early, it finds out first. Never on a hot path.
            if (!s_initialized)
                Initialize();

            return s_allocatedOnThread != null;
        }
    }

    // No lock: Core has none (CoreRulesTests checks it). Two threads asking at once both bind the same runtime call and
    // both store an equal answer, which costs a few bytes once, at start. The volatile flag is written after the reader,
    // so whoever sees it set sees the reader too.
    internal static void Initialize()
    {
        if (s_initialized)
            return;

        Func<long>? reader = null;

        // Not part of netstandard2.0, and its visibility differs by runtime, so bind it if present.
        MethodInfo? method = typeof(GC).GetMethod(
            "GetAllocatedBytesForCurrentThread",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        if (method != null && method.ReturnType == typeof(long) && method.GetParameters().Length == 0)
        {
            var bound = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
            reader = Counts(bound) ? bound : null;
        }

        if (s_initialized)
            return;

        s_allocatedOnThread = reader;
        s_initialized = true;
    }

    /// <summary>
    /// True when a reader's count grows as this thread allocates. A runtime can have the call and still answer 0
    /// every time. This allocates a little, once, at start.
    /// </summary>
    internal static bool Counts(Func<long> reader)
    {
        try
        {
            long before = reader();
            object[] probe = new object[64];
            long after = reader();
            GC.KeepAlive(probe);
            return after > before;
        }
        catch (Exception exception)
        {
            // This runtime has the call but can't answer it. Kept for the host to log; "Who allocates" stays unavailable.
            Interlocked.Exchange(ref s_fault, exception);
            return false;
        }
    }

    /// <summary>Replaces the runtime's reader, for tests. Null acts as a runtime that can't count.</summary>
    internal static Func<long>? UseReaderForTests(Func<long>? reader)
    {
        Func<long>? before = s_allocatedOnThread;
        s_allocatedOnThread = reader;
        s_initialized = true;
        return before;
    }

    /// <summary>Bytes allocated by the calling thread so far, or 0 when unavailable.</summary>
    public static long AllocatedOnThread() => s_allocatedOnThread?.Invoke() ?? 0L;
}
