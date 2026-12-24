#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace SenX.Monitor.Core;

/// <summary>One census pass: facts about the world, not timings. Quasar charts these over time.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct CensusRecord
{
    public long UnitsSinceStart;
    public uint Entities;
    public uint Grids;
    public uint Blocks;
    public uint Pcu;
    public uint Characters;
    public uint FloatingObjects;
    public uint Voxels;
    public uint OnlinePlayers;
    public uint Factions;

    /// <summary>Mean of player pings in tenths of a millisecond, because a mean rarely lands on a whole number.</summary>
    public uint PingMeanTenths;
    public uint PingWorst;

    /// <summary>The game-thread time this pass took, so its cost is visible.</summary>
    public uint PassUnits;

    public uint WorkingSetMb;
    public uint ManagedMb;

    /// <summary>Grids hidden by a concealment plugin, which are also counted in <see cref="Grids"/>.</summary>
    public uint ConcealedGrids;

    /// <summary>Blocks on those grids, which are also counted in <see cref="Blocks"/>.</summary>
    public uint ConcealedBlocks;

    /// <summary>Grids that can't move, which are also counted in <see cref="Grids"/>.</summary>
    public uint StaticGrids;

    /// <summary>These are also counted in <see cref="Voxels"/>.</summary>
    public uint Asteroids;

    /// <summary>These are also counted in <see cref="Voxels"/>.</summary>
    public uint Planets;

    /// <summary>The server's share of the whole machine's CPU since the last pass, in tenths of a percent.</summary>
    public uint CpuTenths;

    /// <summary>What this server knows about which things are its own, as a <see cref="CensusOwnership"/>.</summary>
    public uint Ownership;

    /// <summary>
    /// In a cluster, how many parts of the world this node runs. Zero on a node that's waiting to be needed, and
    /// <see cref="Census.PartitionsUnknown"/> when the cluster didn't say.
    /// </summary>
    public uint Partitions;

    /// <summary>Copies of other nodes' grids, which aren't counted in <see cref="Grids"/>.</summary>
    public uint CopiedGrids;

    /// <summary>Blocks on those copies, which aren't counted in <see cref="Blocks"/>.</summary>
    public uint CopiedBlocks;

    /// <summary>PCU of those copies, which isn't counted in <see cref="Pcu"/>.</summary>
    public uint CopiedPcu;

    /// <summary>
    /// Players this node knows of who are on another node, and aren't counted in <see cref="OnlinePlayers"/>.
    /// <see cref="Census.PlayersUnknown"/> when the cluster didn't say, and then some of those counted can be elsewhere.
    /// </summary>
    public uint PlayersElsewhere;
}

/// <summary>
/// Whether a pass could tell a server's own grids from copies of another node's. In a cluster every node holds copies of
/// what's near its edges, so counts can only be added up when each one leaves them out. Players are told apart by
/// themselves: see <see cref="CensusRecord.PlayersElsewhere"/>.
/// </summary>
public enum CensusOwnership : uint
{
    /// <summary>Not in a cluster, so everything here is the server's own.</summary>
    Alone = 0,

    /// <summary>A cluster node, and copies of grids were left out of the counts.</summary>
    Known = 1,

    /// <summary>A cluster node that couldn't tell, so copies are in the counts too.</summary>
    Unknown = 2,

    /// <summary>The cluster's World Authority, which keeps what the nodes share and runs no grids.</summary>
    WorldAuthority = 3,
}

/// <summary>A player online at the last pass. Ids only: Quasar looks up names.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct CensusPlayer
{
    public long IdentityId;
    public long FactionId;
    public uint PingMs;

    /// <summary>Averages since the last pass, counted where packets enter and leave the game.</summary>
    public uint SentBytesPerSecond;
    public uint ReceivedBytesPerSecond;
    public uint RpcsPerSecond;

    /// <summary>Waiting to go to this player. Growing means they can't take what the server's sending.</summary>
    public uint QueuedBytes;

    /// <summary>Packets the network refused since the last pass.</summary>
    public uint FailedSends;
}

/// <summary>A faction at the last pass. Must keep the id first, because this is also a table slot.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct CensusFaction : ITableSlot
{
    public long FactionId;
    public uint Grids;
    public uint Blocks;
    public uint Pcu;
    public uint OnlineMembers;

    long ITableSlot.TableKey { readonly get => FactionId; set => FactionId = value; }

    long ITableSlot.CompareExchangeKey(long value, long comparand) => Interlocked.CompareExchange(ref FactionId, value, comparand);

#if NETCOREAPP
    // .NET 10's Volatile.Read takes a read-only reference, so this can be a readonly member there.
    readonly long ITableSlot.VolatileKey() => Volatile.Read(in FactionId);
#else
    long ITableSlot.VolatileKey() => Volatile.Read(ref FactionId);
#endif
}

/// <summary>What the last pass counted for a grid, an owner or a faction. Must keep the key first, because this is a table slot.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct CensusCount : ITableSlot
{
    public long Key;

    /// <summary>For an owner or a faction, the grids that are mostly theirs. Zero for a grid.</summary>
    public uint Grids;

    /// <summary>The blocks on a grid, or on all of an owner's or faction's grids.</summary>
    public uint Blocks;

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
/// How many blocks of one type a census pass found, across every grid. A type is the game's block type id, such as
/// every assembler whatever its size or mod. <see cref="Census.SimpleBlocksKey"/> and <see cref="Census.OtherTypesKey"/>
/// stand for rows that aren't one type.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct BlockTypeRecord
{
    public long UnitsSinceStart;

    /// <summary>A number for the type, which stays the same until the server restarts.</summary>
    public long Key;
    public uint Blocks;

    /// <summary>The row holds longs, so it is padded to a whole 8 bytes anyway. Named, so the reader knows the column is there.</summary>
    public uint Unused;
}

/// <summary>A block type's count during a pass. Must keep the key first, because this is a table slot.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BlockTypeCount : ITableSlot
{
    public long Key;
    public uint Blocks;
    public uint Unused;

    long ITableSlot.TableKey { readonly get => Key; set => Key = value; }

    long ITableSlot.CompareExchangeKey(long value, long comparand) => Interlocked.CompareExchange(ref Key, value, comparand);

#if NETCOREAPP
    // .NET 10's Volatile.Read takes a read-only reference, so this can be a readonly member there.
    readonly long ITableSlot.VolatileKey() => Volatile.Read(in Key);
#else
    long ITableSlot.VolatileKey() => Volatile.Read(ref Key);
#endif
}

/// <summary>Who belongs to which faction, for totals made off the game thread. Must keep the owner first.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct OwnerFaction : ITableSlot
{
    public long OwnerId;
    public long FactionId;
    public long Pass;

    long ITableSlot.TableKey { readonly get => OwnerId; set => OwnerId = value; }

    long ITableSlot.CompareExchangeKey(long value, long comparand) => Interlocked.CompareExchange(ref OwnerId, value, comparand);

#if NETCOREAPP
    // .NET 10's Volatile.Read takes a read-only reference, so this can be a readonly member there.
    readonly long ITableSlot.VolatileKey() => Volatile.Read(in OwnerId);
#else
    long ITableSlot.VolatileKey() => Volatile.Read(ref OwnerId);
#endif
}

/// <summary>Where a census gets its facts from. A struct, so walking allocates nothing.</summary>
public interface ICensusSource
{
    /// <summary>Takes a snapshot of the world's top-level entities, and returns how many.</summary>
    int Snapshot();

    /// <summary>Looks at one entity from the snapshot, and reports it to <see cref="Census"/>.</summary>
    void Visit(int index);

    /// <summary>Reports what isn't per entity: players, pings and the faction count.</summary>
    void Finish();
}

/// <summary>
/// Counts what's in the world every 30 seconds, for charts of blocks, PCU, players and ping. Grids
/// carry their own totals, so a pass walks grids and not blocks. It still walks in small timed slices
/// across frames, so a huge world can't cause a hitch. Game thread only, except reading results.
/// </summary>
public static class Census
{
    public const int PeriodSeconds = 30;

    /// <summary>In <see cref="CensusRecord.Partitions"/>, when the cluster didn't say how many. Zero would read as an idle node.</summary>
    public const uint PartitionsUnknown = uint.MaxValue;

    /// <summary>In <see cref="CensusRecord.PlayersElsewhere"/>, that a cluster node couldn't tell who is on another node.</summary>
    public const uint PlayersUnknown = uint.MaxValue;

    public const int MaxPlayers = 256;
    public const int MaxFactions = 512;

    /// <summary>A little over eight hours of passes.</summary>
    public const int RingRows = 1 << 10;

    /// <summary>The most a pass spends in one frame, in 100 ns units: 30 µs.</summary>
    internal const long SliceUnits = 300L;

    /// <summary>Stands in for "no faction", because a zero key marks an empty table slot.</summary>
    public const long NoFaction = -1L;

    /// <summary>Stands in for "nobody" in the counts, where it can't be mistaken for <see cref="NoFaction"/>.</summary>
    public const long NoOwner = -2L;

    /// <summary>The most block types counted one by one. Any found after the table is full share the <see cref="OtherTypesKey"/> row.</summary>
    public const int MaxBlockTypes = 256;

    /// <summary>
    /// The row for armor and other blocks with no logic, which the game doesn't count by type. It's the grids' blocks
    /// less the ones counted by type. A type's key is where its type is in memory, so it can't be this small.
    /// </summary>
    public const long SimpleBlocksKey = 1L;

    /// <summary>The row for block types found after <see cref="MaxBlockTypes"/> were already being counted.</summary>
    public const long OtherTypesKey = 2L;

    /// <summary>Every type a pass found, for over an hour on a server with a lot of mods, and far longer on most.</summary>
    public const int BlockTypeRingRows = 1 << 15;

    private const int FactionSlots = 1 << 12;

    // Four times the types counted, so finding a slot stays quick and a full table is the only reason one isn't found.
    private const int TypeSlots = MaxBlockTypes * 4;
    private const int OwnerSlots = 1 << 14;
    private const int CountSlots = 1 << 15;
    private const int CountSlotsClearedPerFrame = 1 << 10;
    private const int VisitsPerClockRead = 32;

    // A grid with many block types is more work than one visit, so each type counts for an eighth of a visit
    // towards the next clock read. That keeps a slice near its cap on worlds of grids with many types.
    private const int WorkPerVisit = 8;
    private const int WorkPerClockRead = VisitsPerClockRead * WorkPerVisit;
    private static int s_workSinceRead;

    private sealed class Detail
    {
        public int Players;
        public int Factions;
        public int Dropped;
        public readonly CensusPlayer[] PlayerRows = new CensusPlayer[MaxPlayers];
        public readonly CensusFaction[] FactionRows = new CensusFaction[MaxFactions];
        public readonly OpenTable<CensusCount> Counts = new OpenTable<CensusCount>(CountSlots);
    }

    private static RecordRing<CensusRecord>? s_rows;
    private static Detail[]? s_details;
    private static OpenTable<CensusFaction> s_tally;
    private static OpenTable<OwnerFaction> s_owners;
    private static int s_active;
    private static long s_nextPass;
    private static bool s_walking;
    private static int s_count;
    private static int s_cursor;
    private static long s_walkTicks;
    private static long s_pingTotal;
    private static uint s_pingCount;
    private static int s_dropped;
    private static long s_sequence;
    private static long s_lastBegin;
    private static double s_passSeconds = PeriodSeconds;
    private static long s_lastCpuClock;
    private static long s_lastCpuUnits;
    private static int s_countsCleared = CountSlots;
    private static CensusRecord s_row;

    // Block types keep their slot for as long as the server runs, so a type is new only once, and only counts start
    // again each pass. Only the slots in use are visited, through the list of where they are.
    private static RecordRing<BlockTypeRecord>? s_typeRows;
    private static OpenTable<BlockTypeCount> s_types;
    private static int[] s_typesInUse = Array.Empty<int>();
    private static int s_typeCount;
    private static long s_typedBlocks;
    private static long s_otherTypeBlocks;
    private static long s_wholeTypeRows;

    public static RecordRing<CensusRecord> Rows => s_rows!;

    /// <summary>Each pass's count of every block type it found, written all at once when the pass ends.</summary>
    public static RecordRing<BlockTypeRecord> TypeRows => s_typeRows!;

    /// <summary>Where finished passes end in <see cref="TypeRows"/>. Past this a pass is still being written. Safe from any thread.</summary>
    public static long WholeTypeRows => Volatile.Read(ref s_wholeTypeRows);

    /// <summary>Counts passes. Changes when <see cref="TryCopyDetail"/> has something new.</summary>
    public static long DetailSequence => Volatile.Read(ref s_sequence);

    internal static void Initialize()
    {
        if (s_rows != null)
            return;

        s_tally = new OpenTable<CensusFaction>(FactionSlots);
        s_owners = new OpenTable<OwnerFaction>(OwnerSlots);
        s_details = new[] { new Detail(), new Detail() };
        s_typeRows = new RecordRing<BlockTypeRecord>(BlockTypeRingRows);
        s_types = new OpenTable<BlockTypeCount>(TypeSlots);
        s_typesInUse = new int[MaxBlockTypes];

        // Last, because it says the rest is ready.
        s_rows = new RecordRing<CensusRecord>(RingRows);
    }

    /// <summary>Called once per frame. Starts a pass when one is due, or carries on with the current one.</summary>
    public static void Step<T>(ref T source, bool paused) where T : struct, ICensusSource
    {
        long now = Clock.Now();

        if (!s_walking)
        {
            ClearCounts(CountSlotsClearedPerFrame);

            // A paused server isn't changing, so there's nothing to count.
            if (paused || now < s_nextPass)
                return;

            Begin();
            s_count = source.Snapshot();
        }

        long deadline = now + (SliceUnits * Clock.Frequency / Clock.UnitsPerSecond);

        while (s_cursor < s_count)
        {
            source.Visit(s_cursor++);
            s_row.Entities++;
            s_workSinceRead += WorkPerVisit;

            if (s_workSinceRead < WorkPerClockRead)
                continue;

            s_workSinceRead = 0;

            if (Clock.Now() >= deadline)
            {
                s_walkTicks += Clock.Now() - now;
                return;
            }
        }

        source.Finish();

        long end = Clock.Now();
        s_walkTicks += end - now;
        Commit(end);
    }

    /// <summary>
    /// A grid in the world. Pass <see cref="NoFaction"/> for one with no faction. <paramref name="ownerId"/> is who
    /// mostly owns it, or zero for nobody. A row in a total can then say how big it is, without touching the game.
    /// </summary>
    public static void AddGrid(long factionId, int blocks, int pcu, bool concealed = false, long gridId = 0L, long ownerId = 0L, bool isStatic = false)
    {
        s_row.Grids++;
        s_row.Blocks += (uint)blocks;
        s_row.Pcu += (uint)pcu;

        if (concealed)
        {
            s_row.ConcealedGrids++;
            s_row.ConcealedBlocks += (uint)blocks;
        }

        if (isStatic)
            s_row.StaticGrids++;

        Count(gridId, 0U, blocks);
        Count(ownerId == 0L ? NoOwner : ownerId, 1U, blocks);
        Count(factionId == 0L ? NoFaction : factionId, 1U, blocks);

        int faction = Tally(factionId);
        if (faction < 0)
            return;

        ref CensusFaction tally = ref s_tally.At(faction);
        tally.Grids++;
        tally.Blocks += (uint)blocks;
        tally.Pcu += (uint)pcu;
    }

    /// <summary>
    /// Says how this pass told a cluster node's own grids from copies, whether it could tell who is on another node, and
    /// how many parts of the world the node runs, or null when that isn't known.
    /// </summary>
    public static void SetOwnership(CensusOwnership ownership, bool playersKnown, int? partitions)
    {
        if (!playersKnown)
            s_row.PlayersElsewhere = PlayersUnknown;

        s_row.Ownership = (uint)ownership;
        s_row.Partitions = partitions is { } known ? (uint)Math.Max(known, 0) : PartitionsUnknown;
    }

    /// <summary>
    /// A copy of a grid another cluster node runs. Its size is kept, because the copy can still cost time here and its
    /// row then says how big it is, but it's nobody's grid in this node's counts.
    /// </summary>
    public static void AddCopiedGrid(long gridId, int blocks, int pcu)
    {
        s_row.CopiedGrids++;
        s_row.CopiedBlocks += (uint)blocks;
        s_row.CopiedPcu += (uint)pcu;
        Count(gridId, 0U, blocks);
    }

    /// <summary>
    /// For a visit that asked something else about the entity, which can take as long as the visit itself. It brings the
    /// next look at the clock nearer, so a slice still ends near its cap.
    /// </summary>
    public static void AddLookup() => s_workSinceRead += WorkPerVisit;

    /// <summary>A player this node knows of who is on another cluster node.</summary>
    public static void AddPlayerElsewhere() => s_row.PlayersElsewhere++;

    /// <summary>
    /// Blocks of one type on the grid just added, from the counts the grid keeps for itself. Armor and other blocks with
    /// no logic aren't given here: they're what's left of the grid's blocks. Returns true the first time a type is seen
    /// since the server started, which is when the caller notes its name. Allocates nothing.
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static bool AddBlockType(long typeKey, int blocks)
    {
        if (blocks <= 0)
            return false;

        s_typedBlocks += blocks;
        s_workSinceRead++;

        int slot = s_types.Find(typeKey);
        if (slot >= 0)
        {
            s_types.At(slot).Blocks += (uint)blocks;
            return false;
        }

        return AddNewBlockType(typeKey, blocks);
    }

    // Once per type for as long as the server runs, so it's kept out of the way of the usual case.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool AddNewBlockType(long typeKey, int blocks)
    {
        int slot = s_typeCount < MaxBlockTypes && typeKey > OtherTypesKey ? s_types.Claim(typeKey, out bool _) : -1;

        if (slot < 0)
        {
            s_otherTypeBlocks += blocks;
            return false;
        }

        s_typesInUse[s_typeCount++] = slot;
        s_types.At(slot).Blocks = (uint)blocks;
        return true;
    }

    public static void AddCharacter() => s_row.Characters++;

    public static void AddFloatingObject() => s_row.FloatingObjects++;

    public static void AddVoxel() => s_row.Voxels++;

    public static void AddAsteroid()
    {
        s_row.Voxels++;
        s_row.Asteroids++;
    }

    public static void AddPlanet()
    {
        s_row.Voxels++;
        s_row.Planets++;
    }

    /// <summary>
    /// A player online. Pass a negative ping when the game has none for them yet. <paramref name="peer"/>
    /// is who they are to the network, which is how their traffic is found.
    /// </summary>
    public static void AddPlayer(long identityId, long factionId, int pingMs, ulong peer = 0UL, int queuedBytes = 0)
    {
        s_row.OnlinePlayers++;

        int faction = Tally(factionId);
        if (faction >= 0)
            s_tally.At(faction).OnlineMembers++;

        Detail detail = s_details![1 - s_active];
        uint ping = pingMs > 0 ? (uint)pingMs : 0U;

        if (pingMs >= 0)
        {
            s_pingTotal += ping;
            s_pingCount++;
            if (ping > s_row.PingWorst)
                s_row.PingWorst = ping;
        }

        if (detail.Players >= MaxPlayers)
        {
            s_dropped++;
            return;
        }

        ref CensusPlayer row = ref detail.PlayerRows[detail.Players++];
        row.IdentityId = identityId;
        row.FactionId = factionId;
        row.PingMs = ping;

        PeerDelta traffic = NetTraffic.TakeDelta(peer);
        row.SentBytesPerSecond = PerSecond(traffic.SentBytes);
        row.ReceivedBytesPerSecond = PerSecond(traffic.ReceivedBytes);
        row.RpcsPerSecond = PerSecond(traffic.Rpcs);
        row.FailedSends = (uint)traffic.FailedSends;
        row.QueuedBytes = queuedBytes > 0 ? (uint)queuedBytes : 0U;
    }

    private static uint PerSecond(long count) => (uint)Math.Round(count / s_passSeconds, MidpointRounding.ToEven);

    public static void SetFactionCount(int count) => s_row.Factions = (uint)count;

    /// <summary>What the server's using, in bytes. A slow climb over days is a leak, which no frame time shows.</summary>
    public static void SetMemory(long workingSet, long managed)
    {
        s_row.WorkingSetMb = (uint)(workingSet >> 20);
        s_row.ManagedMb = (uint)(managed >> 20);
    }

    /// <summary>The CPU time the server has used since it started, in 100 ns units. Each pass turns the change into a share of the machine.</summary>
    public static void SetCpuTime(long units)
    {
        long now = Clock.Now();

        if (s_lastCpuClock != 0L && now > s_lastCpuClock)
        {
            double seconds = (now - s_lastCpuClock) / (double)Clock.Frequency;
            double share = (units - s_lastCpuUnits) / (seconds * Clock.UnitsPerSecond * Environment.ProcessorCount);
            s_row.CpuTenths = (uint)Math.Round(Math.Min(Math.Max(share, 0d), 1d) * 1000d, MidpointRounding.ToEven);
        }

        s_lastCpuClock = now;
        s_lastCpuUnits = units;
    }

    /// <summary>Notes a faction member during a pass. A table that's full just leaves them factionless.</summary>
    public static void NoteMember(long ownerId, long factionId)
    {
        int index = s_owners.Claim(ownerId, out bool _);
        if (index < 0)
            return;

        ref OwnerFaction slot = ref s_owners.At(index);
        slot.FactionId = factionId;
        slot.Pass = Volatile.Read(ref s_sequence);
    }

    /// <summary>
    /// The faction an owner belonged to at the last pass. Safe from any thread. Someone not seen in the
    /// last two passes has left, so entries go stale by themselves and the table never needs clearing,
    /// which could otherwise empty it under a reader.
    /// </summary>
    public static long FactionOf(long ownerId)
    {
        int index = s_owners.Find(ownerId);
        if (index < 0)
            return NoFaction;

        ref OwnerFaction slot = ref s_owners.At(index);
        return slot.Pass + 1L >= Volatile.Read(ref s_sequence) ? slot.FactionId : NoFaction;
    }

    /// <summary>
    /// What the last pass counted for a grid, owner or faction. Safe from any thread. Anything not counted reads as
    /// zero, and so can a read still going when the next pass finishes and this table starts clearing. Its memory is
    /// never replaced, so that's the worst that can happen.
    /// </summary>
    public static CensusCount CountOf(long key)
    {
        Detail[]? details = s_details;
        if (details == null)
            return default;

        OpenTable<CensusCount> counts = details[Volatile.Read(ref s_active)].Counts;
        int index = counts.Find(key);
        return index < 0 ? default : counts.At(index);
    }

    /// <summary>The same for an owner, by the key a total's row has, where nobody is <see cref="RollupTable.NoKey"/>.</summary>
    public static CensusCount CountOfOwner(long owner) => CountOf(owner == RollupTable.NoKey ? NoOwner : owner);

    /// <summary>Copies the last pass's players and factions. Safe from any thread. Returns false until a pass has finished.</summary>
    public static bool TryCopyDetail(Span<CensusPlayer> players, Span<CensusFaction> factions, out int playerCount, out int factionCount, out int dropped, out long sequence)
    {
        playerCount = 0;
        factionCount = 0;
        dropped = 0;

        do
        {
            sequence = Volatile.Read(ref s_sequence);
            if (sequence == 0L)
                return false;

            Detail detail = s_details![Volatile.Read(ref s_active)];
            playerCount = detail.Players;
            factionCount = detail.Factions;
            dropped = detail.Dropped;

            detail.PlayerRows.AsSpan(0, playerCount).CopyTo(players);
            detail.FactionRows.AsSpan(0, factionCount).CopyTo(factions);
            Thread.MemoryBarrier();
        }
        while (sequence != Volatile.Read(ref s_sequence));

        return true;
    }

    private static void Begin()
    {
        long now = Clock.Now();
        s_passSeconds = s_lastBegin == 0L ? PeriodSeconds : Math.Max((now - s_lastBegin) / (double)Clock.Frequency, 1d);
        s_lastBegin = now;
        s_walking = true;
        s_cursor = 0;
        s_count = 0;
        s_walkTicks = 0L;
        s_pingTotal = 0L;
        s_pingCount = 0U;
        s_dropped = 0;
        s_row = default;
        s_tally.Clear();
        s_typedBlocks = 0L;
        s_otherTypeBlocks = 0L;

        for (int i = 0; i < s_typeCount; i++)
            s_types.At(s_typesInUse[i]).Blocks = 0U;

        Detail spare = s_details![1 - s_active];
        spare.Players = 0;
        spare.Factions = 0;
        ClearCounts(CountSlots);
    }

    // The table is too big to clear inside a pass's slice, so this happens a little at a time between passes.
    private static void ClearCounts(int slots)
    {
        if (s_countsCleared >= CountSlots)
            return;

        int count = Math.Min(slots, CountSlots - s_countsCleared);
        s_details![1 - s_active].Counts.ClearSlots(s_countsCleared, count);
        s_countsCleared += count;
    }

    // A full table just leaves these reading zero.
    private static void Count(long key, uint grids, int blocks)
    {
        if (key == 0L)
            return;

        OpenTable<CensusCount> counts = s_details![1 - s_active].Counts;
        int index = counts.Claim(key, out bool _);
        if (index < 0)
            return;

        ref CensusCount slot = ref counts.At(index);
        slot.Grids += grids;
        slot.Blocks += (uint)blocks;
    }

    private static int Tally(long factionId)
    {
        int slot = s_tally.Claim(factionId == 0L ? NoFaction : factionId, out bool _);
        if (slot < 0)
            s_dropped++;

        return slot;
    }

    private static void Commit(long now)
    {
        int spare = 1 - s_active;
        Detail detail = s_details![spare];

        for (int i = 0; i < FactionSlots; i++)
        {
            ref CensusFaction slot = ref s_tally.At(i);
            if (slot.FactionId == 0L)
                continue;

            if (detail.Factions >= MaxFactions)
            {
                s_dropped++;
                continue;
            }

            detail.FactionRows[detail.Factions++] = slot;
        }

        detail.Dropped = s_dropped;

        s_row.UnitsSinceStart = FrameEngine.UnitsSinceStart(now);
        s_row.PassUnits = (uint)Clock.ToUnits(s_walkTicks);
        s_row.PingMeanTenths = s_pingCount == 0U ? 0U : (uint)((s_pingTotal * 10L) / s_pingCount);

        s_rows!.Reserve() = s_row;
        s_rows.Commit();
        CommitTypes(s_row.UnitsSinceStart);

        // Readers see the finished copy, and the old one becomes next pass's spare.
        Volatile.Write(ref s_active, spare);
        Interlocked.Increment(ref s_sequence);
        s_countsCleared = 0;

        s_walking = false;
        s_nextPass = now + (PeriodSeconds * Clock.Frequency);
    }

    // One row per type found, then one for what isn't counted by type, then the ones over the limit. Readers stop at the
    // last whole pass, so they never see part of one.
    private static void CommitTypes(long unitsSinceStart)
    {
        for (int i = 0; i < s_typeCount; i++)
        {
            ref BlockTypeCount slot = ref s_types.At(s_typesInUse[i]);
            if (slot.Blocks != 0U)
                WriteType(unitsSinceStart, slot.Key, slot.Blocks);
        }

        // A grid can say it has more of its types than blocks while it changes, so this never goes below zero.
        long simple = s_row.Blocks - s_typedBlocks;
        if (simple > 0L)
            WriteType(unitsSinceStart, SimpleBlocksKey, (uint)simple);

        if (s_otherTypeBlocks > 0L)
            WriteType(unitsSinceStart, OtherTypesKey, (uint)s_otherTypeBlocks);

        Volatile.Write(ref s_wholeTypeRows, s_typeRows!.Head);
    }

    private static void WriteType(long unitsSinceStart, long key, uint blocks)
    {
        ref BlockTypeRecord row = ref s_typeRows!.Reserve();
        row.UnitsSinceStart = unitsSinceStart;
        row.Key = key;
        row.Blocks = blocks;
        row.Unused = 0U;
        s_typeRows.Commit();
    }

    /// <summary>How many block types have their own row. Past <see cref="MaxBlockTypes"/>, new ones go in the shared row.</summary>
    internal static int BlockTypesCounted => s_typeCount;

    /// <summary>Has the next pass start at the next step, for when the last one is known to be out of date.</summary>
    public static void MakeDue() => s_nextPass = 0L;

    internal static bool Walking => s_walking;

    /// <summary>Lets tests have the last pass start a known time ago, so a rate has a known divisor.</summary>
    internal static void SetLastBeginForTests(long ticks) => s_lastBegin = ticks;

    internal static void ResetForTests()
    {
        s_lastBegin = 0L;
        s_workSinceRead = 0;
        s_walking = false;
        s_nextPass = 0L;
        s_sequence = 0L;
        s_lastCpuClock = 0L;
        s_countsCleared = 0;

        // A server never forgets a type, but each test starts with none.
        if (s_typeRows != null)
        {
            s_types.Clear();
            s_typeCount = 0;
        }
    }
}
