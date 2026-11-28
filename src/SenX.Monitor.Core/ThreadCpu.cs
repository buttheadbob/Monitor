#nullable enable
using System;
using System.Threading;

namespace SenX.Monitor.Core;

/// <summary>
/// The game thread's own CPU time, for the Advanced "Not running" measurement. The readers are operating system calls,
/// so the host gives them, and Core makes none itself. Off by default: then a frame does no more than read <see cref="Enabled"/>.
/// </summary>
public static class ThreadCpu
{
    // A double kept as its bits, so it's read and written whole.
    private static long s_queueWaitShare = BitConverter.DoubleToInt64Bits(-1d);
    private static Exception? s_fault;

    /// <summary>The Advanced "Not running" setting.</summary>
    public static volatile bool Enabled;

    /// <summary>The calling thread's CPU time so far, in raw clock ticks. Null where the system can't give it.</summary>
    public static Func<long>? Reader { get; set; }

    /// <summary>
    /// The share of wall time, from 0 to 1, the game thread spent ready to run but waiting for a core, over the host's
    /// latest reading interval of about a second. A rate rather than a running total, so a second that no reading
    /// landed in still gets its share, the next one doesn't get two, and the time the setting was off or the server
    /// paused is never charged to one second. Negative where the system doesn't give it, or until the host has two
    /// readings in a row with the setting on.
    /// </summary>
    public static double QueueWaitShare => BitConverter.Int64BitsToDouble(Volatile.Read(ref s_queueWaitShare));

    /// <summary>Called by the host, off the game thread, with the latest share, or a negative number when there is none.</summary>
    public static void SetQueueWaitShare(double share) => Volatile.Write(ref s_queueWaitShare, BitConverter.DoubleToInt64Bits(share));

    /// <summary>
    /// What made <see cref="Reader"/> fail, once, for the host to log. The reader runs inside the game's frame, where
    /// nothing may log.
    /// </summary>
    public static Exception? TakeFault() => Interlocked.Exchange(ref s_fault, null);

    /// <summary>The reader threw: "Not running" turns off, and the reason is kept for <see cref="TakeFault"/>.</summary>
    internal static void Fail(Exception exception)
    {
        Enabled = false;
        Interlocked.Exchange(ref s_fault, exception);
    }
}
