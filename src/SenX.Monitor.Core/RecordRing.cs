#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace SenX.Monitor.Core;

/// <summary>
/// Fixed ring of records of one struct type, over one managed array, with one writer and any number of readers. Backs
/// the flight recorder and the per-second rollups. Sequence numbers let a reader catch up after a gap, and a
/// reader that falls too far behind gets a clean refusal rather than a torn record.
/// </summary>
public sealed class RecordRing<T> where T : struct
{
    // Records this close to being overwritten are refused, so a copy can't race the writer.
    private const long SafetyMargin = 2;

    private readonly T[] _data;
    private readonly long _capacity;
    private readonly long _mask;
    private long _head;

    /// <summary>Allocates the ring's array, once. It lives as long as the ring.</summary>
    public RecordRing(int capacity)
    {
        if (!Bits.IsPowerOfTwo(capacity))
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be a power of two.");

        _capacity = capacity;
        _mask = capacity - 1L;
        _data = new T[capacity];
        RecordBytes = Marshal.SizeOf<T>();
    }

    /// <summary>Bytes in one record.</summary>
    public int RecordBytes { get; }

    public long Capacity => _capacity;

    /// <summary>Sequence number the next record will get.</summary>
    public long Head => Volatile.Read(ref _head);

    /// <summary>Oldest sequence number still safe to read.</summary>
    public long Oldest
    {
        get
        {
            long oldest = Head - _capacity + SafetyMargin;
            return oldest < 0L ? 0L : oldest;
        }
    }

    /// <summary>The record to fill next, by reference, so it is written in place. Writer only.</summary>
    public ref T Reserve() => ref _data[_head & _mask];

    /// <summary>Publishes the reserved record. Writer only.</summary>
    public void Commit() => Volatile.Write(ref _head, _head + 1L);

    /// <summary>Copies one record. Returns false if it isn't written yet or has been overwritten.</summary>
    public bool TryCopy(long sequence, out T record)
    {
        if (sequence < 0L || sequence >= Head || sequence < Oldest)
        {
            record = default;
            return false;
        }

        record = _data[sequence & _mask];
        Thread.MemoryBarrier();

        // The writer may have lapped us during the copy.
        return sequence >= Oldest;
    }
}
