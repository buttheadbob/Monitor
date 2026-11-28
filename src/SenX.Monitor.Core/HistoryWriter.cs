#nullable enable
using System;
using System.Runtime.InteropServices;

namespace SenX.Monitor.Core;

/// <summary>
/// Packs history for Quasar: rollup rows, census rows, block type counts and the latest players and factions. Quasar
/// pulls these on its own schedule and says where it got to, so it can be away for up to an hour and
/// miss nothing. Reads only the rings, so it works from any thread and never touches the game.
/// A batch is complete in itself, and stays small enough to pass through every JSON layer without
/// reaching the large object heap. What doesn't fit comes in the next pull.
/// </summary>
public static class HistoryWriter
{
    /// <summary>The largest batch. As base64 inside JSON it stays under the large object heap threshold.</summary>
    public const int MaxBytes = 16 * 1024;

    /// <summary>
    /// "MNH5" in little-endian order. Changes if the format does, and a reader reads nothing from a batch with another
    /// magic: a Quasar plugin and a server's Monitor exchange history only when both write and read the same one. MNH5
    /// came with Who allocates and Not running (two more group columns and two more scopes than MNH4), so a Quasar plugin
    /// from before it gets no history from this server, and this one none from an older server, until both are updated.
    /// </summary>
    public const uint Magic = 0x35484E4DU;

    /// <summary>Size of the fixed header at the start of every batch. A test checks it against the header's real layout.</summary>
    public const int HeaderSize = 168;

    // Counted by hand, because a rollup's size includes padding at the end that isn't a column.
    private const int RollupColumns = 20 + Scope.Count;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Header
    {
        public uint FileMagic;
        public int RollupColumnCount;
        public int CensusColumns;
        public int Reserved;
        public long StartedUtc;
        public long RollupFirst;
        public long RollupHead;
        public int RollupCount;
        public int RollupBytes;
        public long CensusFirst;
        public long CensusHead;
        public int CensusCount;
        public int CensusBytes;
        public long DetailSequence;
        public int Players;
        public int Factions;
        public int DetailBytes;
        public int Dropped;
        public long GroupFirst;
        public long GroupHead;
        public int GroupCount;
        public int GroupBytes;
        public long MarkerFirst;
        public long MarkerHead;
        public int MarkerCount;
        public int MarkerBytes;
        public long BlockTypeFirst;
        public long BlockTypeHead;
        public int BlockTypeCount;
        public int BlockTypeBytes;
    }

    /// <summary>Size of the fixed header at the start of every batch.</summary>
    public static int HeaderBytes => HeaderSize;

    /// <summary>The header's size as the runtime lays it out, so a test can hold <see cref="HeaderSize"/> to it.</summary>
    internal static int MeasuredHeaderBytes => Marshal.SizeOf<Header>();

    /// <summary>When this server started, as UTC ticks. A new value tells Quasar that sequence numbers restarted.</summary>
    public static long StartedUtcTicks { get; set; }

    /// <summary>
    /// Writes one batch, starting at the given sequence numbers. Rows older than the ring holds are
    /// skipped, and the batch's first sequence shows the gap. Returns the bytes written.
    /// </summary>
    public static int Write(long fromRollup, long fromCensus, long fromDetail, Span<byte> output, long fromGroups = 0L, long fromMarkers = 0L, long fromBlockTypes = 0L)
    {
        if (output.Length < HeaderSize)
            throw new ArgumentOutOfRangeException(nameof(output));

        var header = default(Header);
        header.FileMagic = Magic;
        header.RollupColumnCount = RollupColumns;
        header.CensusColumns = ColumnsOf<CensusRecord>();
        header.StartedUtc = StartedUtcTicks;

        int used = HeaderSize;

        // Timings first, because everything else can wait a pull if a batch fills up.
        header.RollupBytes = WriteRing(FrameEngine.Rollups, header.RollupColumnCount, fromRollup, output.Slice(used), out header.RollupFirst, out header.RollupHead, out header.RollupCount);
        used += header.RollupBytes;

        header.CensusBytes = WriteRing(Census.Rows, header.CensusColumns, fromCensus, output.Slice(used), out header.CensusFirst, out header.CensusHead, out header.CensusCount);
        used += header.CensusBytes;

        // Only whole totals, so a batch that reaches the head has everything of the last one. Thread jumps ride here
        // as rows of list 14. The group rows are wider in this format (see Magic), so a reader of another version
        // refuses the whole batch by its magic, and never reads these rows with the old width.
        header.GroupBytes = WriteRing(Sweep.Rows, ColumnsOf<GroupRecord>(), fromGroups, output.Slice(used), out header.GroupFirst, out header.GroupHead, out header.GroupCount, Sweep.WholeRows);
        used += header.GroupBytes;

        header.MarkerBytes = WriteRing(Markers.Rows, ColumnsOf<MarkerRecord>(), fromMarkers, output.Slice(used), out header.MarkerFirst, out header.MarkerHead, out header.MarkerCount);
        used += header.MarkerBytes;

        // Only whole passes, so a batch that reaches the head has every type of the last one.
        header.BlockTypeBytes = WriteRing(Census.TypeRows, ColumnsOf<BlockTypeRecord>(), fromBlockTypes, output.Slice(used), out header.BlockTypeFirst, out header.BlockTypeHead, out header.BlockTypeCount, Census.WholeTypeRows);
        used += header.BlockTypeBytes;

        used += WriteDetail(fromDetail, output.Slice(used), ref header);

        MemoryMarshal.Cast<byte, Header>(output.Slice(0, HeaderSize))[0] = header;
        return used;
    }

    /// <summary>The uint columns in one record of a ring, padding included.</summary>
    internal static int ColumnsOf<T>() where T : struct => Marshal.SizeOf<T>() / sizeof(uint);

    private static int WriteRing<T>(RecordRing<T> ring, int columns, long from, Span<byte> output, out long first, out long head, out int count, long upTo = long.MaxValue)
        where T : unmanaged
    {
        Span<uint> previous = stackalloc uint[columns];
        previous.Clear();

        Span<T> row = stackalloc T[1];
        ReadOnlySpan<uint> values = MemoryMarshal.Cast<T, uint>(row);

        head = Math.Min(ring.Head, upTo);
        first = Math.Max(Math.Max(from, ring.Oldest), 0L);
        count = 0;

        int used = 0;

        for (long sequence = first; sequence < head; sequence++)
        {
            if (!ring.TryCopy(sequence, out row[0]))
                break;

            int bytes = DeltaCodec.Encode(values, 1, columns, previous, output.Slice(used));
            if (bytes < 0)
                break;

            used += bytes;
            count++;
        }

        return used;
    }

    private static int WriteDetail(long from, Span<byte> output, ref Header header)
    {
        // Nothing new since the last pull, so don't send it again.
        if (Census.DetailSequence <= from)
        {
            header.DetailSequence = from;
            return 0;
        }

        int playerColumns = ColumnsOf<CensusPlayer>();
        int factionColumns = ColumnsOf<CensusFaction>();
        Span<CensusPlayer> players = stackalloc CensusPlayer[Census.MaxPlayers];
        Span<CensusFaction> factions = stackalloc CensusFaction[Census.MaxFactions];

        if (!Census.TryCopyDetail(players, factions, out int playerCount, out int factionCount, out int dropped, out long sequence))
        {
            header.DetailSequence = from;
            return 0;
        }

        Span<uint> previous = stackalloc uint[Math.Max(playerColumns, factionColumns)];
        previous.Slice(0, playerColumns).Clear();

        int playerBytes = DeltaCodec.Encode(MemoryMarshal.Cast<CensusPlayer, uint>(players.Slice(0, playerCount)), playerCount, playerColumns, previous, output);
        previous.Slice(0, factionColumns).Clear();

        int factionBytes = playerBytes < 0
            ? -1
            : DeltaCodec.Encode(MemoryMarshal.Cast<CensusFaction, uint>(factions.Slice(0, factionCount)), factionCount, factionColumns, previous, output.Slice(playerBytes));

        if (factionBytes < 0)
        {
            // It doesn't fit behind this batch's rows. Leaving the sequence alone brings it next pull.
            header.DetailSequence = from;
            return 0;
        }

        header.DetailSequence = sequence;
        header.Players = playerCount;
        header.Factions = factionCount;
        header.Dropped = dropped;
        header.DetailBytes = playerBytes + factionBytes;
        return header.DetailBytes;
    }
}
