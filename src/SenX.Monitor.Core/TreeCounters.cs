#nullable enable
using System.Runtime.CompilerServices;

namespace SenX.Monitor.Core;

/// <summary>
/// The always-on tree's live counters. Written only on the game thread, so there is no TLS and
/// no Interlocked, just an indexed add. Readers work from per-frame committed copies.
/// </summary>
public static class TreeCounters
{
    // Plain statics with no initializer, so hot code carries no class-init check. Set before any hook is patched in,
    // so they're only null before Initialize, and every reader runs after it and reads them with '!'.
    public static long[]? RawTicks { get; private set; }
    public static long[]? Calls { get; private set; }

    internal static void Initialize()
    {
        if (RawTicks != null)
            return;

        Calls = new long[Gates.Capacity];
        RawTicks = new long[Gates.Capacity];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Add(int scope, long rawTicks)
    {
        RawTicks![scope] += rawTicks;
        Calls![scope]++;
    }
}
