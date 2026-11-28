#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace SenX.Monitor.Core;

/// <summary>A total for one thing, such as a grid, a block type or an owner. Times are in 100 ns units.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct RollupRow : ITableSlot
{
    /// <summary>Table key, must stay first. Zero means empty.</summary>
    public long Key;
    public long MainUnits;
    public long WorkerUnits;
    public long Calls;

    /// <summary>The heaviest entity in this row, used to name it later. Zero when the row has no entity.</summary>
    public long Representative;
    public long RepresentativeUnits;
    public uint MaxUnits;
    private readonly uint _padding;

    /// <summary>Bytes allocated, with the Advanced "Who allocates" setting. Zero otherwise.</summary>
    public long AllocBytes;

    public readonly long TotalUnits => MainUnits + WorkerUnits;

    long ITableSlot.TableKey { readonly get => Key; set => Key = value; }

    long ITableSlot.CompareExchangeKey(long value, long comparand) => Interlocked.CompareExchange(ref Key, value, comparand);

#if NETCOREAPP
    // .NET 10's Volatile.Read takes a read-only reference, so this can be a readonly member there.
    readonly long ITableSlot.VolatileKey() => Volatile.Read(in Key);
#else
    long ITableSlot.VolatileKey() => Volatile.Read(ref Key);
#endif
}

/// <summary>
/// Sums rows by key in one array allocated up front, so a measuring run makes no garbage however many
/// entities it saw. Written by one thread at a time, and read only once writing has finished.
/// </summary>
public sealed class RollupTable
{
    /// <summary>Stands in for a zero key, such as an entity with no owner, because zero marks an empty slot.</summary>
    public const long NoKey = -1L;

    /// <summary>
    /// The key of the one row a background total adds to each list, for the time of every row it leaves out. No real
    /// row can have it, because <see cref="Add"/> moves a key that matches it aside.
    /// </summary>
    public const long AllOtherKey = long.MinValue;

    private readonly OpenTable<RollupRow> _table;

    public RollupTable(int capacity)
    {
        _table = new OpenTable<RollupRow>(capacity);
    }

    /// <summary>Rows in the table.</summary>
    public int Count { get; private set; }

    /// <summary>The most rows it can hold.</summary>
    public int Capacity => _table.Capacity;

    /// <summary>Time that found no row. Shown as lost coverage, so a full table can't quietly hide anything.</summary>
    public long LostUnits { get; private set; }

    /// <summary>Everything added, with what found no row, so a list's rows and the rest of it add up to its real total.</summary>
    public long TotalMainUnits { get; private set; }

    public long TotalWorkerUnits { get; private set; }

    public long TotalCalls { get; private set; }

    public long TotalAllocBytes { get; private set; }

    public void Add(long key, long mainUnits, long workerUnits, long calls, uint maxUnits, long representative, long allocBytes = 0L)
    {
        TotalMainUnits += mainUnits;
        TotalWorkerUnits += workerUnits;
        TotalCalls += calls;
        TotalAllocBytes += allocBytes;

        int index = _table.Claim(KeyFor(key), out bool created);
        if (index < 0)
        {
            LostUnits += mainUnits + workerUnits;
            return;
        }

        if (created)
            Count++;

        ref RollupRow row = ref _table.At(index);
        row.MainUnits += mainUnits;
        row.WorkerUnits += workerUnits;
        row.Calls += calls;
        row.AllocBytes += allocBytes;

        long units = mainUnits + workerUnits;
        if (units > row.RepresentativeUnits || row.Representative == 0L)
        {
            row.RepresentativeUnits = units;
            row.Representative = representative;
        }

        if (maxUnits > row.MaxUnits)
            row.MaxUnits = maxUnits;
    }

    /// <summary>The largest rows by total time, or by <paramref name="score"/> if given, largest first.</summary>
    public RollupRow[] Top(int count, Func<RollupRow, double>? score = null)
    {
        var top = new RollupRow[Math.Min(count, Count)];
        if (top.Length == 0)
            return top;

        var scores = new double[top.Length];
        int filled = 0;
        int capacity = _table.Capacity;

        for (int i = 0; i < capacity; i++)
        {
            ref RollupRow row = ref _table.At(i);
            if (row.Key == 0L)
                continue;

            double value = score != null ? score(row) : row.TotalUnits;
            if (filled == top.Length && value <= scores[filled - 1])
                continue;

            int at = filled < top.Length ? filled++ : filled - 1;
            while (at > 0 && scores[at - 1] < value)
            {
                top[at] = top[at - 1];
                scores[at] = scores[at - 1];
                at--;
            }

            top[at] = row;
            scores[at] = value;
        }

        return top;
    }

    /// <summary>Copies the rows that allocated most, largest first, into caller-owned memory. Rows that allocated nothing are left out. Allocates nothing.</summary>
    public int CopyTopAllocators(Span<RollupRow> rows)
    {
        int capacity = rows.Length;
        if (capacity == 0)
            return 0;

        int filled = 0;
        int slots = _table.Capacity;

        for (int i = 0; i < slots; i++)
        {
            ref RollupRow row = ref _table.At(i);
            long bytes = row.AllocBytes;
            if (row.Key == 0L || bytes <= 0L)
                continue;

            if (filled == capacity && bytes <= rows[filled - 1].AllocBytes)
                continue;

            int at = filled < capacity ? filled++ : filled - 1;
            while (at > 0 && rows[at - 1].AllocBytes < bytes)
            {
                rows[at] = rows[at - 1];
                at--;
            }

            rows[at] = row;
        }

        return filled;
    }

    /// <summary>Copies the largest rows by total time, largest first, into caller-owned memory. Allocates nothing.</summary>
    public int CopyTop(Span<RollupRow> rows)
    {
        int capacity = rows.Length;
        if (capacity == 0)
            return 0;

        int filled = 0;
        int slots = _table.Capacity;

        for (int i = 0; i < slots; i++)
        {
            ref RollupRow row = ref _table.At(i);
            if (row.Key == 0L)
                continue;

            long total = row.TotalUnits;
            if (filled == capacity && total <= rows[filled - 1].TotalUnits)
                continue;

            int at = filled < capacity ? filled++ : filled - 1;
            while (at > 0 && rows[at - 1].TotalUnits < total)
            {
                rows[at] = rows[at - 1];
                at--;
            }

            rows[at] = row;
        }

        return filled;
    }

    /// <summary>Finds one row by key.</summary>
    public bool TryFind(long key, out RollupRow row)
    {
        int found = _table.Find(KeyFor(key));
        row = found >= 0 ? _table.At(found) : default;
        return found >= 0;
    }

    /// <summary>Calls <paramref name="visitor"/> for every row, in no particular order.</summary>
    public void Visit(Action<RollupRow> visitor)
    {
        int capacity = _table.Capacity;

        for (int i = 0; i < capacity; i++)
        {
            ref RollupRow row = ref _table.At(i);
            if (row.Key != 0L)
                visitor(row);
        }
    }

    // Zero marks an empty slot, and the key for the rest of a list belongs to that row alone.
    private static long KeyFor(long key)
    {
        if (key == 0L)
            return NoKey;

        return key == AllOtherKey ? AllOtherKey + 1L : key;
    }

    internal void Clear()
    {
        _table.Clear();
        Count = 0;
        LostUnits = 0L;
        TotalMainUnits = 0L;
        TotalWorkerUnits = 0L;
        TotalCalls = 0L;
        TotalAllocBytes = 0L;
    }
}
