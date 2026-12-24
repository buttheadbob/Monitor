#nullable enable
using System;
using System.Collections.Generic;
using SenX.Monitor.Api;

namespace SenX.Monitor.Contracts;

/// <summary>One second of timings. Times are in 100 ns units.</summary>
public sealed class HistoryRollup
{
    public long Sequence { get; set; }

    public long UnitsSinceStart { get; set; }

    public uint Frames { get; set; }

    public uint SimulatedFrames { get; set; }

    public uint WindowUnits { get; set; }

    public uint FrameP50 { get; set; }

    public uint FrameP95 { get; set; }

    public uint FrameP99 { get; set; }

    public uint FrameMax { get; set; }

    public uint Gen0 { get; set; }

    public uint Gen1 { get; set; }

    public uint Gen2 { get; set; }

    public uint AllocatedKb { get; set; }

    /// <summary>True when the server was paused just before this row, so charts should show a gap.</summary>
    public bool AfterGap { get; set; }

    /// <summary>True when the game thread's not-running time was measured in this second.</summary>
    public bool NotRunningMeasured { get; set; }

    /// <summary>True when its wait for a core was measured in this second.</summary>
    public bool QueueWaitMeasured { get; set; }

    /// <summary>Sent in this second, of every kind.</summary>
    public uint SentKb { get; set; }

    public uint ReceivedKb { get; set; }

    public uint StateSyncKb { get; set; }

    public uint EventsKb { get; set; }

    public uint ReplicationKb { get; set; }

    /// <summary>RPCs received from clients in this second.</summary>
    public uint RpcsIn { get; set; }

    /// <summary>Time per tree scope in this second, indexed by scope id.</summary>
    public uint[] ScopeUnits { get; set; } = Array.Empty<uint>();

    /// <summary>Simulated frames against the 60 per second the game aims for.</summary>
    public double SimSpeed => WindowUnits == 0U ? 0d : SimulatedFrames / (WindowUnits / 10_000_000d * 60d);
}

/// <summary>One census pass.</summary>
public sealed class HistoryCensus
{
    public long Sequence { get; set; }

    public long UnitsSinceStart { get; set; }

    public uint Entities { get; set; }

    public uint Grids { get; set; }

    public uint Blocks { get; set; }

    public uint Pcu { get; set; }

    public uint Characters { get; set; }

    public uint FloatingObjects { get; set; }

    public uint Voxels { get; set; }

    public uint OnlinePlayers { get; set; }

    public uint Factions { get; set; }

    /// <summary>The mean of player pings, which is what the old Server Ping gauge showed.</summary>
    public double PingMean { get; set; }

    public uint PingWorst { get; set; }

    public uint PassUnits { get; set; }

    public uint WorkingSetMb { get; set; }

    public uint ManagedMb { get; set; }

    /// <summary>Grids a concealment plugin has stopped. These are in <see cref="Grids"/> too.</summary>
    public uint ConcealedGrids { get; set; }

    /// <summary>Blocks on those grids. These are in <see cref="Blocks"/> too.</summary>
    public uint ConcealedBlocks { get; set; }

    /// <summary>Grids that can't move. These are in <see cref="Grids"/> too.</summary>
    public uint StaticGrids { get; set; }

    /// <summary>These are in <see cref="Voxels"/> too.</summary>
    public uint Asteroids { get; set; }

    /// <summary>These are in <see cref="Voxels"/> too.</summary>
    public uint Planets { get; set; }

    /// <summary>The server's share of the whole machine's CPU, since the pass before.</summary>
    public double CpuPercent { get; set; }

    /// <summary>Whether copies of other cluster nodes' things were left out of the counts.</summary>
    public HistoryOwnership Ownership { get; set; }

    /// <summary>In a cluster, how many parts of the world this node runs. Null when the cluster didn't say.</summary>
    public uint? Partitions { get; set; }

    /// <summary>
    /// True when a cluster node had nothing to run: no part of the world, and no grid or known player of its own either,
    /// in case the cluster stops listing parts.
    /// </summary>
    public bool NothingToRun => Ownership == HistoryOwnership.Known && Partitions == 0U && Grids == 0U && KnownPlayers is null or 0U;

    /// <summary>Copies of other nodes' grids. These aren't in <see cref="Grids"/>.</summary>
    public uint CopiedGrids { get; set; }

    /// <summary>Blocks on those copies. These aren't in <see cref="Blocks"/>.</summary>
    public uint CopiedBlocks { get; set; }

    /// <summary>PCU of those copies. This isn't in <see cref="Pcu"/>.</summary>
    public uint CopiedPcu { get; set; }

    /// <summary>
    /// Players this node knows of who are on another node. These aren't in <see cref="OnlinePlayers"/>. Null when the
    /// cluster didn't say, and then some of those counted can be elsewhere.
    /// </summary>
    public uint? PlayersElsewhere { get; set; } = 0U;

    /// <summary>The players on this server, or null when some of <see cref="OnlinePlayers"/> can be on another cluster node.</summary>
    public uint? KnownPlayers => PlayersElsewhere == null ? null : OnlinePlayers;
}

/// <summary>Whether a census could tell a server's own grids from copies of other cluster nodes'. Numbers match the worker's.</summary>
public enum HistoryOwnership : uint
{
    /// <summary>Not in a cluster, or a worker or saved history from before Monitor could tell.</summary>
    NotSaid = 0,

    /// <summary>A cluster node whose counts leave copies of grids out, so nodes can be added up.</summary>
    Known = 1,

    /// <summary>A cluster node that couldn't tell, so its counts may hold copies.</summary>
    Unknown = 2,

    /// <summary>The cluster's World Authority, which runs no grids.</summary>
    WorldAuthority = 3,
}

public sealed class HistoryPlayer
{
    public long IdentityId { get; set; }

    public long FactionId { get; set; }

    public uint PingMs { get; set; }

    /// <summary>What the server sends them, averaged since the last pass.</summary>
    public uint SentBytesPerSecond { get; set; }

    /// <summary>What they send the server, averaged since the last pass.</summary>
    public uint ReceivedBytesPerSecond { get; set; }

    public uint RpcsPerSecond { get; set; }

    /// <summary>Waiting to go to them. Growing means they can't take what the server's sending.</summary>
    public uint QueuedBytes { get; set; }

    /// <summary>Packets the network refused since the last pass.</summary>
    public uint FailedSends { get; set; }
}

public sealed class HistoryFaction
{
    public long FactionId { get; set; }

    public uint Grids { get; set; }

    public uint Blocks { get; set; }

    public uint Pcu { get; set; }

    public uint OnlineMembers { get; set; }
}

/// <summary>What a <see cref="HistoryGroup"/> totals by. Numbers match the worker's.</summary>
public enum HistoryDimension : uint
{
    None = 0,
    Grids = 1,
    BlockTypes = 2,
    Definitions = 3,
    Owners = 4,
    EntityTypes = 5,
    Session = 6,
    Logic = 7,
    Callbacks = 8,
    Scripts = 9,

    /// <summary>Time by mod or plugin.</summary>
    Mods = 10,

    /// <summary>What's inside each mod. <see cref="HistoryGroup.Representative"/> is the mod.</summary>
    ModParts = 11,

    /// <summary>RPCs from clients, by the method they run.</summary>
    Rpcs = 12,

    /// <summary>RPCs the server sent. These rows hold <see cref="HistoryGroup.BytesPerSecond"/> and no time.</summary>
    RpcsSent = 13,

    /// <summary>
    /// Not a list of costs. Each row is one thing whose time moved between the game thread and worker threads,
    /// with its own key and figures. See <see cref="HistoryGroup.JumpedList"/>.
    /// </summary>
    ThreadJumps = 14,

    /// <summary>Not a list of its own on the worker. Factions in history are looked up by this.</summary>
    Factions = 100,

    /// <summary>
    /// Not a list of costs. The block types the census counts, by the game's type id, are looked up by this. Their
    /// keys only last until the server restarts.
    /// </summary>
    BlockCounts = 101,
}

/// <summary>One line of a background total, for the "what is costing time" charts. Times are per frame.</summary>
public sealed class HistoryGroup
{
    /// <summary>
    /// The key of the row each list ends with, which holds the time of every row the total left out. The worker's
    /// tables keep this key for that row alone, so it is never a real grid, type or player.
    /// </summary>
    public const long AllOtherKey = long.MinValue;

    public long Sequence { get; set; }

    public long UnitsSinceStart { get; set; }

    public HistoryDimension Dimension { get; set; }

    /// <summary>A grid or identity id, or a number standing for a type. See <see cref="Representative"/>.</summary>
    public long Key { get; set; }

    /// <summary>The heaviest entity in this row, which is how a type gets a name.</summary>
    public long Representative { get; set; }

    public uint MainUnits { get; set; }

    public uint WorkerUnits { get; set; }

    public float CallsPerFrame { get; set; }

    public uint MaxUnits { get; set; }

    /// <summary>For rows that count traffic. Zero for the rest.</summary>
    public uint BytesPerSecond { get; set; }

    /// <summary>For grids, owners and factions, the blocks the last census found. Zero for the rest.</summary>
    public uint Blocks { get; set; }

    /// <summary>For owners and factions, the grids the last census found. Zero for the rest.</summary>
    public uint Grids { get; set; }

    /// <summary>Bytes allocated per frame, when the Advanced "Who allocates" setting was on for this total. Null when it wasn't.</summary>
    public uint? AllocBytesPerFrame { get; set; }

    /// <summary>For a thread jump, the list the thing is in. The worker keeps it in <see cref="Blocks"/>, which jumps don't use.</summary>
    public HistoryDimension JumpedList => Dimension == HistoryDimension.ThreadJumps ? (HistoryDimension)Blocks : HistoryDimension.None;

    /// <summary>For a thread jump, where its time was. Kept in <see cref="Grids"/>, which jumps don't use.</summary>
    public MonitorThread JumpFrom => Dimension == HistoryDimension.ThreadJumps ? (MonitorThread)(Grids >> 8) : MonitorThread.Unknown;

    /// <summary>For a thread jump, where its time is now.</summary>
    public MonitorThread JumpTo => Dimension == HistoryDimension.ThreadJumps ? (MonitorThread)(Grids & 0xFFU) : MonitorThread.Unknown;

    /// <summary>For the one thread jump row with no list, how many more jumps its total found than it lists. Zero for the rest.</summary>
    public uint JumpsNotListed => Dimension == HistoryDimension.ThreadJumps && Blocks == 0U ? MaxUnits : 0U;

    /// <summary>True for the row with the rest of a list's time. It isn't a thing of its own, so lists leave it out.</summary>
    public bool IsAllOther => Key == AllOtherKey && Dimension != HistoryDimension.ThreadJumps;
}

/// <summary>How many blocks of one type a census pass found, across every grid.</summary>
public sealed class HistoryBlockType
{
    /// <summary>The row for armor and other blocks with no logic, which the game doesn't count by type.</summary>
    public const long SimpleBlocksKey = 1L;

    /// <summary>The row for types found after the worker's table of 256 types was full.</summary>
    public const long OtherTypesKey = 2L;

    public long Sequence { get; set; }

    public long UnitsSinceStart { get; set; }

    /// <summary>A number for the type, which only lasts until the server restarts. Look it up as <see cref="HistoryDimension.BlockCounts"/>.</summary>
    public long Key { get; set; }

    public uint Blocks { get; set; }

    /// <summary>True for the two rows that aren't one type, which have names of their own and are never looked up.</summary>
    public bool IsShared => Key == SimpleBlocksKey || Key == OtherTypesKey;
}

/// <summary>What block type rows are called.</summary>
public static class BlockTypeNames
{
    public const string SimpleBlocks = "Armor and other simple blocks";

    public const string OtherTypes = "Other types";

    // The game's type ids all start with this, and it means nothing to an admin.
    private const string Prefix = "MyObjectBuilder_";

    /// <summary>The name for one of the shared rows, or null for a real type.</summary>
    public static string? Shared(long key)
    {
        if (key == HistoryBlockType.SimpleBlocksKey)
            return SimpleBlocks;

        return key == HistoryBlockType.OtherTypesKey ? OtherTypes : null;
    }

    /// <summary>A type id as an admin would say it, so "MyObjectBuilder_Assembler" is "Assembler".</summary>
    public static string Plain(string typeName) =>
        typeName.StartsWith(Prefix, StringComparison.Ordinal) && typeName.Length > Prefix.Length ? typeName.Substring(Prefix.Length) : typeName;
}

/// <summary>What a <see cref="HistoryMarker"/> says happened. Numbers match the worker's.</summary>
public enum HistoryMarkerKind : uint
{
    Saved = 1,
    SaveFailed = 2,
    LagTripped = 3,
    RunStarted = 4,
    RunFinished = 5,
    DetailChanged = 6,
    JoinHitch = 7,
}

/// <summary>A moment worth a line on the charts.</summary>
public sealed class HistoryMarker
{
    public long Sequence { get; set; }

    public long UnitsSinceStart { get; set; }

    public HistoryMarkerKind Kind { get; set; }

    /// <summary>For a lag trip, the report that holds its evidence.</summary>
    public uint Value { get; set; }
}

/// <summary>One decoded pull.</summary>
public sealed class HistoryBatch
{
    /// <summary>When the server started, as UTC ticks. If this changes, it restarted, and pulls start again from zero.</summary>
    public long StartedUtcTicks { get; set; }

    public long RollupFirst { get; set; }

    /// <summary>The sequence the next rollup will get on the server.</summary>
    public long RollupHead { get; set; }

    public long CensusFirst { get; set; }

    public long CensusHead { get; set; }

    /// <summary>The last pass whose players and factions have been sent. Pass it back on the next pull.</summary>
    public long DetailSequence { get; set; }

    /// <summary>True when this batch has fresh players and factions.</summary>
    public bool HasDetail { get; set; }

    /// <summary>Players or factions left out because there were too many.</summary>
    public int Dropped { get; set; }

    public List<HistoryRollup> Rollups { get; } = new List<HistoryRollup>();

    public List<HistoryCensus> Census { get; } = new List<HistoryCensus>();

    public long GroupFirst { get; set; }

    public long GroupHead { get; set; }

    public List<HistoryGroup> Groups { get; } = new List<HistoryGroup>();

    public long MarkerFirst { get; set; }

    public long MarkerHead { get; set; }

    public List<HistoryMarker> Markers { get; } = new List<HistoryMarker>();

    public long BlockTypeFirst { get; set; }

    public long BlockTypeHead { get; set; }

    /// <summary>Every block type each census pass found, a row per type, in the order of the passes.</summary>
    public List<HistoryBlockType> BlockTypes { get; } = new List<HistoryBlockType>();

    public List<HistoryPlayer> Players { get; } = new List<HistoryPlayer>();

    public List<HistoryFaction> Factions { get; } = new List<HistoryFaction>();

    /// <summary>
    /// How many rows of each kind were read and then taken out of the lists, because their times can't be right. They
    /// were passed over, so the next pull starts after them: counting only the rows left would start it at the first
    /// one taken out, which is pulled again and again, or, for one in the middle, start it early and store rows twice.
    /// </summary>
    public int RollupsSkipped { get; set; }

    /// <summary>See <see cref="RollupsSkipped"/>.</summary>
    public int CensusSkipped { get; set; }

    /// <summary>See <see cref="RollupsSkipped"/>.</summary>
    public int GroupsSkipped { get; set; }

    /// <summary>See <see cref="RollupsSkipped"/>.</summary>
    public int MarkersSkipped { get; set; }

    /// <summary>See <see cref="RollupsSkipped"/>.</summary>
    public int BlockTypesSkipped { get; set; }

    /// <summary>Where the next pull should start.</summary>
    public long NextRollup => RollupFirst + Rollups.Count + RollupsSkipped;

    /// <summary>Where the next pull should start.</summary>
    public long NextCensus => CensusFirst + Census.Count + CensusSkipped;

    /// <summary>Where the next pull should start.</summary>
    public long NextGroups => GroupFirst + Groups.Count + GroupsSkipped;

    /// <summary>Where the next pull should start.</summary>
    public long NextMarkers => MarkerFirst + Markers.Count + MarkersSkipped;

    /// <summary>Where the next pull should start.</summary>
    public long NextBlockTypes => BlockTypeFirst + BlockTypes.Count + BlockTypesSkipped;
}

/// <summary>
/// Decodes the bytes the worker packs. Plain managed code, like the rest of Monitor, and no reference to Monitor's core.
/// Only rollup and census rows take their column counts from the header; every other part has a fixed layout. The magic
/// number changes whenever any other part of the format changes, and a batch with a different magic reads as nothing
/// (<see cref="Read"/> returns null), even one from the version just before, so the worker and the Quasar plugin must
/// come from the same version. Batches only cross from a running worker to the pages,
/// and are never kept on disk, so there is nothing older to read.
/// </summary>
public static class HistoryReader
{
    private const uint Magic = 0x35484E4DU;

    /// <summary>Size of the fixed header. Offsets below follow the worker's header exactly.</summary>
    public const int HeaderBytes = 168;

    // Columns before the per-scope times in a rollup row.
    private const int RollupFixedColumns = 20;
    private const int MinCensusColumns = 14;

    // Far past anything real. A damaged header could otherwise ask for any amount of memory with no rows to pay for it.
    private const int MaxColumns = 1024;
    private const int CensusColumnsWithMemory = 16;
    private const int CensusColumnsWithConcealed = 18;
    private const int CensusColumnsWithWorldKinds = 22;
    private const int CensusColumnsWithOwnership = 28;

    // The worker's own mark for a node whose cluster didn't say how many parts of the world it runs.
    private const uint PartitionsUnknown = uint.MaxValue;
    private const uint PlayersUnknown = uint.MaxValue;
    private const int PlayerColumns = 10;
    private const int FactionColumns = 6;
    private const int GroupColumns = 16;
    private const int MarkerColumns = 4;
    private const int BlockTypeColumns = 6;
    private const uint AfterGapFlag = 1U;
    private const uint NotRunningFlag = 2U;
    private const uint QueueWaitFlag = 4U;

    /// <summary>
    /// The most a batch can hold and still be read. The worker fills a batch to 16 KB at most, so this is eight times that,
    /// room to grow while refusing something made to use up memory and time: every row becomes an object and a file write.
    /// </summary>
    public const int MaxBatchBytes = 128 * 1024;

    /// <summary>Decodes a batch. Returns null if it isn't a batch this version can read, or is damaged.</summary>
    public static HistoryBatch? Read(byte[] data)
    {
        if (data == null || data.Length < HeaderBytes || data.Length > MaxBatchBytes || BitConverter.ToUInt32(data, 0) != Magic)
            return null;

        // The start becomes a DateTime, and one outside what a DateTime holds would throw part way through storing the batch.
        long startedTicks = BitConverter.ToInt64(data, 16);

        if (startedTicks < DateTime.MinValue.Ticks || startedTicks > DateTime.MaxValue.Ticks)
            return null;

        int rollupColumns = BitConverter.ToInt32(data, 4);
        int censusColumns = BitConverter.ToInt32(data, 8);
        int rollupCount = BitConverter.ToInt32(data, 40);
        int rollupBytes = BitConverter.ToInt32(data, 44);
        int censusCount = BitConverter.ToInt32(data, 64);
        int censusBytes = BitConverter.ToInt32(data, 68);
        int players = BitConverter.ToInt32(data, 80);
        int factions = BitConverter.ToInt32(data, 84);
        int detailBytes = BitConverter.ToInt32(data, 88);
        int groupCount = BitConverter.ToInt32(data, 112);
        int groupBytes = BitConverter.ToInt32(data, 116);
        int markerCount = BitConverter.ToInt32(data, 136);
        int markerBytes = BitConverter.ToInt32(data, 140);
        int blockTypeCount = BitConverter.ToInt32(data, 160);
        int blockTypeBytes = BitConverter.ToInt32(data, 164);

        if (rollupColumns < RollupFixedColumns || censusColumns < MinCensusColumns || rollupColumns > MaxColumns || censusColumns > MaxColumns)
            return null;

        if (rollupCount < 0 || censusCount < 0 || groupCount < 0 || markerCount < 0 || blockTypeCount < 0 || players < 0 || factions < 0
            || rollupBytes < 0 || censusBytes < 0 || groupBytes < 0 || markerBytes < 0 || blockTypeBytes < 0 || detailBytes < 0
            || (long)HeaderBytes + rollupBytes + censusBytes + groupBytes + markerBytes + blockTypeBytes + detailBytes > data.Length)
        {
            return null;
        }

        var batch = new HistoryBatch
        {
            StartedUtcTicks = BitConverter.ToInt64(data, 16),
            RollupFirst = BitConverter.ToInt64(data, 24),
            RollupHead = BitConverter.ToInt64(data, 32),
            CensusFirst = BitConverter.ToInt64(data, 48),
            CensusHead = BitConverter.ToInt64(data, 56),
            DetailSequence = BitConverter.ToInt64(data, 72),
            HasDetail = detailBytes > 0,
            Dropped = BitConverter.ToInt32(data, 92),
            GroupFirst = BitConverter.ToInt64(data, 96),
            GroupHead = BitConverter.ToInt64(data, 104),
            MarkerFirst = BitConverter.ToInt64(data, 120),
            MarkerHead = BitConverter.ToInt64(data, 128),
            BlockTypeFirst = BitConverter.ToInt64(data, 144),
            BlockTypeHead = BitConverter.ToInt64(data, 152),
        };

        int position = HeaderBytes;

        return ReadRollups(data, ref position, position + rollupBytes, rollupCount, rollupColumns, batch)
               && ReadCensus(data, ref position, position + censusBytes, censusCount, censusColumns, batch)
               && ReadGroups(data, ref position, position + groupBytes, groupCount, batch)
               && ReadMarkers(data, ref position, position + markerBytes, markerCount, batch)
               && ReadBlockTypes(data, ref position, position + blockTypeBytes, blockTypeCount, batch)
               && ReadDetail(data, ref position, position + detailBytes, players, factions, batch)
            ? batch
            : null;
    }

    private static bool ReadRollups(byte[] data, ref int position, int end, int rows, int columns, HistoryBatch batch)
    {
        if (!Decode(data, ref position, end, rows, columns, out uint[] values))
            return false;

        for (int row = 0; row < rows; row++)
        {
            int at = row * columns;
            var scopes = new uint[columns - RollupFixedColumns];
            Array.Copy(values, at + RollupFixedColumns, scopes, 0, scopes.Length);

            batch.Rollups.Add(new HistoryRollup
            {
                Sequence = batch.RollupFirst + row,
                UnitsSinceStart = Long(values, at),
                Frames = values[at + 2],
                SimulatedFrames = values[at + 3],
                WindowUnits = values[at + 4],
                FrameP50 = values[at + 5],
                FrameP95 = values[at + 6],
                FrameP99 = values[at + 7],
                FrameMax = values[at + 8],
                Gen0 = values[at + 9],
                Gen1 = values[at + 10],
                Gen2 = values[at + 11],
                AllocatedKb = values[at + 12],
                AfterGap = (values[at + 13] & AfterGapFlag) != 0U,
                NotRunningMeasured = (values[at + 13] & NotRunningFlag) != 0U,
                QueueWaitMeasured = (values[at + 13] & QueueWaitFlag) != 0U,
                SentKb = values[at + 14],
                ReceivedKb = values[at + 15],
                StateSyncKb = values[at + 16],
                EventsKb = values[at + 17],
                ReplicationKb = values[at + 18],
                RpcsIn = values[at + 19],
                ScopeUnits = scopes,
            });
        }

        return true;
    }

    private static bool ReadCensus(byte[] data, ref int position, int end, int rows, int columns, HistoryBatch batch)
    {
        if (!Decode(data, ref position, end, rows, columns, out uint[] values))
            return false;

        for (int row = 0; row < rows; row++)
        {
            int at = row * columns;

            batch.Census.Add(new HistoryCensus
            {
                Sequence = batch.CensusFirst + row,
                UnitsSinceStart = Long(values, at),
                Entities = values[at + 2],
                Grids = values[at + 3],
                Blocks = values[at + 4],
                Pcu = values[at + 5],
                Characters = values[at + 6],
                FloatingObjects = values[at + 7],
                Voxels = values[at + 8],
                OnlinePlayers = values[at + 9],
                Factions = values[at + 10],
                PingMean = values[at + 11] / 10d,
                PingWorst = values[at + 12],
                PassUnits = values[at + 13],
                WorkingSetMb = columns >= CensusColumnsWithMemory ? values[at + 14] : 0U,
                ManagedMb = columns >= CensusColumnsWithMemory ? values[at + 15] : 0U,
                ConcealedGrids = columns >= CensusColumnsWithConcealed ? values[at + 16] : 0U,
                ConcealedBlocks = columns >= CensusColumnsWithConcealed ? values[at + 17] : 0U,
                StaticGrids = columns >= CensusColumnsWithWorldKinds ? values[at + 18] : 0U,
                Asteroids = columns >= CensusColumnsWithWorldKinds ? values[at + 19] : 0U,
                Planets = columns >= CensusColumnsWithWorldKinds ? values[at + 20] : 0U,
                CpuPercent = columns >= CensusColumnsWithWorldKinds ? values[at + 21] / 10d : 0d,
                Ownership = columns >= CensusColumnsWithOwnership ? (HistoryOwnership)values[at + 22] : HistoryOwnership.NotSaid,
                Partitions = columns >= CensusColumnsWithOwnership && values[at + 23] != PartitionsUnknown ? values[at + 23] : null,
                CopiedGrids = columns >= CensusColumnsWithOwnership ? values[at + 24] : 0U,
                CopiedBlocks = columns >= CensusColumnsWithOwnership ? values[at + 25] : 0U,
                CopiedPcu = columns >= CensusColumnsWithOwnership ? values[at + 26] : 0U,
                PlayersElsewhere = columns >= CensusColumnsWithOwnership ? PlayersOrUnknown(values[at + 27]) : 0U,
            });
        }

        return true;
    }

    private static uint? PlayersOrUnknown(uint value) => value == PlayersUnknown ? null : value;

    private static bool ReadGroups(byte[] data, ref int position, int end, int rows, HistoryBatch batch)
    {
        if (!Decode(data, ref position, end, rows, GroupColumns, out uint[] values))
            return false;

        for (int row = 0; row < rows; row++)
        {
            int at = row * GroupColumns;

            batch.Groups.Add(new HistoryGroup
            {
                Sequence = batch.GroupFirst + row,
                UnitsSinceStart = Long(values, at),
                Key = Long(values, at + 2),
                Representative = Long(values, at + 4),
                Dimension = (HistoryDimension)values[at + 6],
                MainUnits = values[at + 7],
                WorkerUnits = values[at + 8],
                CallsPerFrame = values[at + 9] / 100f,
                MaxUnits = values[at + 10],
                BytesPerSecond = values[at + 11],
                Blocks = values[at + 12],
                Grids = values[at + 13],
                AllocBytesPerFrame = values[at + 14] == 0U ? null : values[at + 14] - 1U,
            });
        }

        return true;
    }

    private static bool ReadMarkers(byte[] data, ref int position, int end, int rows, HistoryBatch batch)
    {
        if (!Decode(data, ref position, end, rows, MarkerColumns, out uint[] values))
            return false;

        for (int row = 0; row < rows; row++)
        {
            int at = row * MarkerColumns;

            batch.Markers.Add(new HistoryMarker
            {
                Sequence = batch.MarkerFirst + row,
                UnitsSinceStart = Long(values, at),
                Kind = (HistoryMarkerKind)values[at + 2],
                Value = values[at + 3],
            });
        }

        return true;
    }

    private static bool ReadBlockTypes(byte[] data, ref int position, int end, int rows, HistoryBatch batch)
    {
        if (!Decode(data, ref position, end, rows, BlockTypeColumns, out uint[] values))
            return false;

        for (int row = 0; row < rows; row++)
        {
            int at = row * BlockTypeColumns;

            batch.BlockTypes.Add(new HistoryBlockType
            {
                Sequence = batch.BlockTypeFirst + row,
                UnitsSinceStart = Long(values, at),
                Key = Long(values, at + 2),
                Blocks = values[at + 4],
            });
        }

        return true;
    }

    private static bool ReadDetail(byte[] data, ref int position, int end, int players, int factions, HistoryBatch batch)
    {
        if (!Decode(data, ref position, end, players, PlayerColumns, out uint[] playerValues)
            || !Decode(data, ref position, end, factions, FactionColumns, out uint[] factionValues))
        {
            return false;
        }

        for (int row = 0; row < players; row++)
        {
            int at = row * PlayerColumns;

            batch.Players.Add(new HistoryPlayer
            {
                IdentityId = Long(playerValues, at),
                FactionId = Long(playerValues, at + 2),
                PingMs = playerValues[at + 4],
                SentBytesPerSecond = playerValues[at + 5],
                ReceivedBytesPerSecond = playerValues[at + 6],
                RpcsPerSecond = playerValues[at + 7],
                QueuedBytes = playerValues[at + 8],
                FailedSends = playerValues[at + 9],
            });
        }

        for (int row = 0; row < factions; row++)
        {
            int at = row * FactionColumns;

            batch.Factions.Add(new HistoryFaction
            {
                FactionId = Long(factionValues, at),
                Grids = factionValues[at + 2],
                Blocks = factionValues[at + 3],
                Pcu = factionValues[at + 4],
                OnlineMembers = factionValues[at + 5],
            });
        }

        return true;
    }

    private static long Long(uint[] values, int at) => (long)(values[at] | ((ulong)values[at + 1] << 32));

    // Rows are column deltas in zigzag varints. Every value takes at least one byte, which bounds the allocation.
    private static bool Decode(byte[] input, ref int position, int end, int rows, int columns, out uint[] output)
    {
        if ((long)rows * columns > end - position)
        {
            output = Array.Empty<uint>();
            return false;
        }

        output = new uint[rows * columns];
        var previous = new uint[columns];

        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                ulong zigzag = 0UL;
                int shift = 0;

                while (true)
                {
                    if (position >= end || shift >= 35)
                        return false;

                    byte value = input[position++];
                    zigzag |= (ulong)(value & 0x7F) << shift;
                    if (value < 0x80)
                        break;

                    shift += 7;
                }

                long delta = (long)(zigzag >> 1) ^ -(long)(zigzag & 1UL);
                uint decoded = (uint)(previous[column] + delta);
                previous[column] = decoded;
                output[(row * columns) + column] = decoded;
            }
        }

        return true;
    }
}
