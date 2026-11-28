#nullable enable
using System.Runtime.CompilerServices;

namespace SenX.Monitor.Core;

/// <summary>
/// One byte per detail site. <see cref="Closed"/> means the site costs a byte read and a branch.
/// Any other value is the sample shift k for that site, so a site times 1 in 2^k calls and k=0
/// times every call. Written by the controller once a second, read by every hook.
/// </summary>
public static class Gates
{
    /// <summary>Number of addressable sites and scopes.</summary>
    public const int Capacity = 1024;

    public const byte Closed = 0xFF;

    public const int MaxShift = 10;

    /// <summary>
    /// The gate table, one managed array of <see cref="Capacity"/> bytes. A plain static property rather than readonly with an
    /// initializer: there is no static constructor, so hot code never carries a class-init check. Set before any hook
    /// is patched in, and never replaced, so a hook can read it without a null check of its own. It's only null before
    /// Initialize, so every reader runs after it and reads it with '!', which costs nothing.
    /// </summary>
    public static byte[]? Table { get; private set; }

    internal static void Initialize()
    {
        if (Table != null)
            return;

        var table = new byte[Capacity];
        for (int i = 0; i < Capacity; i++)
            table[i] = Closed;

        Table = table;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte Read(int site) => Table![site];

    public static void Open(int site, int shift)
    {
        if (shift < 0)
            shift = 0;
        else if (shift > MaxShift)
            shift = MaxShift;

        Table![site] = (byte)shift;
    }

    public static void Close(int site) => Table![site] = Closed;

    public static void CloseAll()
    {
        byte[] table = Table!;
        for (int i = 0; i < Capacity; i++)
            table[i] = Closed;
    }
}
