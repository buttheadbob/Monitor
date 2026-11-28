#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SenX.Monitor.Core;

/// <summary>
/// A slot an <see cref="OpenTable{TSlot}"/> can hold. Each slot type says which of its fields is the key, where 0 means
/// empty. Slots are structs, so the table's generic code calls these directly, with no boxing and no virtual call.
/// </summary>
public interface ITableSlot
{
    /// <summary>The slot's key. Zero means empty.</summary>
    long TableKey { get; set; }

    /// <summary>Sets the key to <paramref name="value"/> if it is <paramref name="comparand"/>, atomically, and returns what it was.</summary>
    long CompareExchangeKey(long value, long comparand);

    /// <summary>Reads the key with a volatile read, for a table that many threads write.</summary>
    long VolatileKey();
}

/// <summary>
/// Fixed-size open-addressed table over one managed array, written by a single thread, unless a caller uses
/// <see cref="ClaimShared"/>. It never grows and never blocks: when probing is exhausted the caller gets -1 and
/// puts the time in an overflow bucket, so totals stay right. Lookups hand back a slot's index, and
/// <see cref="At"/> gives the slot itself by reference, so a caller reads and writes it in place.
/// </summary>
/// <typeparam name="TSlot">Slot type. Its key is a <see cref="long"/>, where 0 means empty.</typeparam>
public struct OpenTable<TSlot> where TSlot : struct, ITableSlot
{
    private const int MaxProbes = 16;
    private const ulong HashMultiplier = 0x9E3779B97F4A7C15UL;

    private readonly TSlot[] _slots;
    private readonly uint _mask;
    private readonly int _shift;

    /// <summary>Allocates the table's array, once. It is never replaced, so it lives as long as whatever holds the table.</summary>
    public OpenTable(int capacity)
    {
        if (!Bits.IsPowerOfTwo(capacity))
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be a power of two.");

        _slots = new TSlot[capacity];
        _mask = (uint)capacity - 1;
        _shift = 64 - Bits.Log2((ulong)capacity);
    }

    public readonly int Capacity => (int)_mask + 1;

    public readonly long Bytes => (long)Capacity * Marshal.SizeOf<TSlot>();

    /// <summary>
    /// Finds or creates the slot for <paramref name="key"/>, and returns its index, or -1 when probing is exhausted.
    /// A zero key is not expected; it lands on an empty slot and is simply never marked as created.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly int Claim(long key, out bool created)
    {
        TSlot[] slots = _slots;
        uint index = (uint)(((ulong)key * HashMultiplier) >> _shift);

        for (uint probe = 0; probe < MaxProbes; probe++)
        {
            int at = (int)((index + probe) & _mask);
            ref TSlot slot = ref slots[at];
            long existing = slot.TableKey;

            if (existing == key)
            {
                created = false;
                return at;
            }

            if (existing == 0L)
            {
                slot.TableKey = key;
                created = true;
                return at;
            }
        }

        created = false;
        return -1;
    }

    /// <summary>
    /// <see cref="Claim"/> for a table that many threads write. A slot's key is only ever set once, so a
    /// slot that's been claimed stays the same, and what's in it is up to the caller to add up safely.
    /// </summary>
    public readonly int ClaimShared(long key, out bool created)
    {
        TSlot[] slots = _slots;
        uint index = (uint)(((ulong)key * HashMultiplier) >> _shift);

        for (uint probe = 0; probe < MaxProbes; probe++)
        {
            int at = (int)((index + probe) & _mask);
            ref TSlot slot = ref slots[at];
            long existing = slot.VolatileKey();

            if (existing == 0L)
            {
                existing = slot.CompareExchangeKey(key, 0L);

                if (existing == 0L)
                {
                    created = true;
                    return at;
                }
            }

            if (existing == key)
            {
                created = false;
                return at;
            }
        }

        created = false;
        return -1;
    }

    /// <summary>Finds a key without creating it, and returns its index, or -1 when it isn't there.</summary>
    public readonly int Find(long key)
    {
        TSlot[] slots = _slots;
        uint index = (uint)(((ulong)key * HashMultiplier) >> _shift);

        for (uint probe = 0; probe < MaxProbes; probe++)
        {
            int at = (int)((index + probe) & _mask);
            long existing = slots[at].TableKey;

            if (existing == key)
                return at;

            if (existing == 0L)
                return -1;
        }

        return -1;
    }

    /// <summary>The slot at an index, by reference, so it is read or written in place.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ref TSlot At(int index) => ref _slots[index];

    public readonly void Clear() => Array.Clear(_slots, 0, _slots.Length);

    /// <summary>Clears part of the table, for one too big to clear in a frame.</summary>
    public readonly void ClearSlots(int first, int count) => Array.Clear(_slots, first, count);
}
