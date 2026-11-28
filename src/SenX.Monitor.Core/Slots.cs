#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace SenX.Monitor.Core;

/// <summary>Which part of the update cycle a call belongs to. Fields on a slot, so one entity needs only one slot.</summary>
public static class Phase
{
    public const int Before = 0;
    public const int After = 1;
    public const int Once = 2;
    public const int Simulate = 3;
    public const int Every10 = 4;
    public const int Every100 = 5;
    public const int Other = 6;
    public const int Count = 7;
}

/// <summary>How <see cref="EntitySlot.DefinitionKey"/> holds both a definition and a class in one number.</summary>
public static class EntityKeys
{
    /// <summary>The row for all blocks together, used when listing entities by type.</summary>
    public const long Blocks = 1L;

    private const long TypeMask = 0xFFFFFFFFL;

    public static long Pack(int definition, long typeHandle) => ((long)definition << 32) | (typeHandle & TypeMask);

    /// <summary>The class part of a key. Blocks of one class share this across their definitions.</summary>
    public static long TypeOf(long key) => key & TypeMask;

    // The game keeps an id's object type in its top byte, and its types run from 0 to 16, so flipping bit 62 gives a
    // number no entity has, and flipping it again gives the block back. Never zero, because no id has that bit set.
    private const long ScriptTag = 0x4000000000000000L;

    /// <summary>The entity table key of a programmable block's script runs, kept apart from the block's own updates.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long Script(long blockId) => blockId ^ ScriptTag;

    /// <summary>True when an entity table key holds script runs rather than an entity's updates.</summary>
    public static bool IsScript(long key) => (key & ScriptTag) != 0L;

    /// <summary>The block whose script runs a <see cref="Script"/> key holds.</summary>
    public static long BlockOf(long scriptKey) => scriptKey ^ ScriptTag;
}

/// <summary>Packs the site into the low bits of a key, so one type gets separate rows for Before and After.</summary>
public static class SiteKeys
{
    private const int SiteBits = 10;

    public static long Pack(long value, int site) => (value << SiteBits) | (long)site;

    public static long ValueOf(long key) => key >> SiteBits;
}

/// <summary>
/// Scaled time per <see cref="Phase"/>, in raw clock ticks: one plain field per phase, in phase order, so the slot keeps the
/// layout the fixed buffer it replaced had. The indexer picks the field with a switch.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct PhaseColumns
{
    public long Before;
    public long After;
    public long Once;
    public long Simulate;
    public long Every10;
    public long Every100;
    public long Other;

    public long this[int phase]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        readonly get
        {
            switch (phase)
            {
                case Phase.Before: return Before;
                case Phase.After: return After;
                case Phase.Once: return Once;
                case Phase.Simulate: return Simulate;
                case Phase.Every10: return Every10;
                case Phase.Every100: return Every100;
                case Phase.Other: return Other;
                default: throw OutOfRange(phase);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            switch (phase)
            {
                case Phase.Before: Before = value; break;
                case Phase.After: After = value; break;
                case Phase.Once: Once = value; break;
                case Phase.Simulate: Simulate = value; break;
                case Phase.Every10: Every10 = value; break;
                case Phase.Every100: Every100 = value; break;
                case Phase.Other: Other = value; break;
                default: throw OutOfRange(phase);
            }
        }
    }

    /// <summary>Adds to one phase, with one switch rather than the two a read and a write would take.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(int phase, long ticks)
    {
        switch (phase)
        {
            case Phase.Before: Before += ticks; break;
            case Phase.After: After += ticks; break;
            case Phase.Once: Once += ticks; break;
            case Phase.Simulate: Simulate += ticks; break;
            case Phase.Every10: Every10 += ticks; break;
            case Phase.Every100: Every100 += ticks; break;
            case Phase.Other: Other += ticks; break;
            default: throw OutOfRange(phase);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ArgumentOutOfRangeException OutOfRange(int phase) => new(nameof(phase), "No such phase.");
}

/// <summary>Per-entity timing. Holds ids only, never object references, so nothing keeps an entity alive.</summary>
[StructLayout(LayoutKind.Sequential, Size = Size)]
public struct EntitySlot : ITableSlot
{
    /// <summary>Bytes per slot. A test checks it against the real layout.</summary>
    public const int Size = 96;

    /// <summary>Table key, must stay first. Zero means empty.</summary>
    public long Id;
    public long GridId;
    public long OwnerId;
    public long DefinitionKey;
    public uint Samples;
    public uint MaxUnits;

    // Bytes allocated aren't here but in ThreadBlock.EntityAlloc, at the same index, so servers with "Who allocates" off
    // don't pay 8 bytes for every slot.

    /// <summary>Scaled time per <see cref="Phase"/>, in raw clock ticks.</summary>
    public PhaseColumns PhaseTicks;

    long ITableSlot.TableKey { readonly get => Id; set => Id = value; }

    long ITableSlot.CompareExchangeKey(long value, long comparand) => Interlocked.CompareExchange(ref Id, value, comparand);

#if NETCOREAPP
    // .NET 10's Volatile.Read takes a read-only reference, so this can be a readonly member there.
    readonly long ITableSlot.VolatileKey() => Volatile.Read(in Id);
#else
    long ITableSlot.VolatileKey() => Volatile.Read(ref Id);
#endif
}

/// <summary>Timing keyed by something other than an entity: a type id or a delegate code pointer.</summary>
[StructLayout(LayoutKind.Sequential, Size = Size)]
public struct KeySlot : ITableSlot
{
    /// <summary>Bytes per slot. A test checks it against the real layout.</summary>
    public const int Size = 40;

    /// <summary>Table key, must stay first. Zero means empty.</summary>
    public long Key;
    /// <summary>Scaled time in raw clock ticks.</summary>
    public long ScaledTicks;
    public long Scope;
    public uint Samples;
    public uint MaxUnits;

    /// <summary>Scaled bytes allocated, with the Advanced "Who allocates" setting.</summary>
    public long AllocBytes;

    long ITableSlot.TableKey { readonly get => Key; set => Key = value; }

    long ITableSlot.CompareExchangeKey(long value, long comparand) => Interlocked.CompareExchange(ref Key, value, comparand);

#if NETCOREAPP
    // .NET 10's Volatile.Read takes a read-only reference, so this can be a readonly member there.
    readonly long ITableSlot.VolatileKey() => Volatile.Read(in Key);
#else
    long ITableSlot.VolatileKey() => Volatile.Read(ref Key);
#endif
}

/// <summary>One call slower than the threshold. Answers "what spiked", which averages hide.</summary>
[StructLayout(LayoutKind.Sequential, Size = Size)]
public struct SlowEntry
{
    /// <summary>Bytes per entry. A test checks it against the real layout.</summary>
    public const int Size = 32;

    public ulong Frame;
    public long Id;
    public long Units;
    public int Site;
    private readonly int _padding;
}
