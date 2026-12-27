#nullable enable
using System.Collections.Concurrent;
using System.Globalization;
using SenX.Monitor.Api;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>A moment on a chart. Times are ms per frame.</summary>
public sealed class HistoryPoint
{
    public DateTime Time { get; set; }

    public float SimSpeed { get; set; }

    public float FrameP50 { get; set; }

    public float FrameP95 { get; set; }

    public float FrameP99 { get; set; }

    public float FrameMax { get; set; }

    public int Gen0 { get; set; }

    public int Gen1 { get; set; }

    public int Gen2 { get; set; }

    /// <summary>What the main thread allocated, in KB.</summary>
    public uint AllocatedKb { get; set; }

    /// <summary>True when the server was paused just before this, so a chart breaks its line here.</summary>
    public bool AfterGap { get; set; }

    /// <summary>KB sent a second, of every kind.</summary>
    public float SentKb { get; set; }

    /// <summary>KB received a second.</summary>
    public float ReceivedKb { get; set; }

    public float StateSyncKb { get; set; }

    public float EventsKb { get; set; }

    public float ReplicationKb { get; set; }

    /// <summary>RPCs from clients a second.</summary>
    public float RpcsIn { get; set; }

    /// <summary>Time per tree scope, indexed as in <see cref="HistoryScopes"/>.</summary>
    public float[] Scopes { get; set; } = [];

    /// <summary>How long this point covers. A minute with a gap in it covers less than a minute.</summary>
    public float Seconds { get; set; }

    /// <summary>The frames simulated across it.</summary>
    public uint SimulatedFrames { get; set; }
}

/// <summary>A line of a background total, with its name resolved.</summary>
public sealed record StoredGroup(DateTime Time, HistoryDimension Dimension, string Name, float MainMs, float WorkerMs, float CallsPerFrame, float PeakMs)
{
    /// <summary>A grid, player, faction or script id. Zero elsewhere, because other keys don't outlast a restart.</summary>
    public long Key { get; init; }

    /// <summary>For rows that count traffic. Zero for the rest.</summary>
    public float BytesPerSecond { get; init; }

    /// <summary>For grids, owners and factions, the blocks the last census found. Zero for the rest.</summary>
    public uint Blocks { get; init; }

    /// <summary>For owners and factions, the grids the last census found. Zero for the rest.</summary>
    public uint Grids { get; init; }

    /// <summary>KB allocated per frame, when the Advanced "Who allocates" setting was on for this total. Null when it wasn't.</summary>
    public float? AllocKb { get; init; }

    /// <summary>What tells this row apart from another with the same name: its id if it has one, or else its name.</summary>
    public string Identity => Key != 0L ? "#" + Key.ToString(System.Globalization.CultureInfo.InvariantCulture) : Name;

    /// <summary>Which threads its time went on, as one word, or empty with no time. For tables.</summary>
    public string Thread => ThreadTags.Name(MonitorThreads.Of(MainMs, WorkerMs));

    /// <summary>The game thread's share of its time, for a bar.</summary>
    public double MainPercent => ThreadTags.MainPercent(MainMs, WorkerMs);
}

/// <summary>
/// What tells one row of a list from another, the same way <see cref="StoredGroup.Identity"/> does, but without building a
/// string for each row. A row with an id is told apart by it, and any other by its name.
/// </summary>
internal readonly record struct GroupIdentity(long Key, string? Name)
{
    public GroupIdentity(StoredGroup row)
        : this(row.Key, row.Key != 0L ? null : row.Name)
    {
    }
}

/// <summary>
/// A player online at a moment. A row with no name marks a moment when nobody was, so a chart can
/// tell an empty server from one it has no data for.
/// </summary>
public sealed record StoredPlayer(DateTime Time, string Name, string Faction, uint PingMs)
{
    /// <summary>Which player it is, whatever their name was then. Not there on a row kept before 1.0.0.1.</summary>
    public long? IdentityId { get; init; }

    /// <summary>Which faction they were in, whatever its tag was then. Not there on a row kept before 1.0.0.1.</summary>
    public long? FactionId { get; init; }

    public uint SentBytesPerSecond { get; init; }

    public uint ReceivedBytesPerSecond { get; init; }

    public uint RpcsPerSecond { get; init; }

    public uint QueuedBytes { get; init; }
}

/// <summary>A faction at a moment.</summary>
public sealed record StoredFaction(DateTime Time, string Name, uint Blocks, uint Pcu, uint Grids, uint OnlineMembers)
{
    /// <summary>Which faction it is, whatever its tag was then. Not there on a row kept before 1.0.0.1.</summary>
    public long? FactionId { get; init; }
}

/// <summary>A census pass, with the time worked out.</summary>
public sealed record StoredCensus(DateTime Time, HistoryCensus Row);

/// <summary>How many blocks of one type a census pass found, by name, so a type's line carries on across restarts.</summary>
public sealed record StoredBlockType(DateTime Time, string Name, uint Blocks);

/// <summary>What a marker on the charts stands for.</summary>
public enum StoredMarkerKind
{
    Save,
    Restart,
    Change,
    Lag,

    /// <summary>Something that changes what timing costs, so a bump on a chart has a reason.</summary>
    Measuring,

    /// <summary>One long frame just after a character spawned. Recorded, but not lag that sets anything off.</summary>
    JoinHitch,

    /// <summary>Something's time moved between the game thread and worker threads, and stayed. Never sets anything off.</summary>
    ThreadJump,
}

/// <summary>A moment worth a line on the charts, in words.</summary>
public sealed record StoredMarker(DateTime Time, StoredMarkerKind Kind, string Text)
{
    /// <summary>For a thread jump, the list the thing is in, so its name can be filled in once it's known. None for the rest.</summary>
    public HistoryDimension JumpList { get; init; }

    public long JumpKey { get; init; }

    public MonitorThread JumpFrom { get; init; }

    public MonitorThread JumpTo { get; init; }
}

/// <summary>What a server last started with.</summary>
internal sealed class ServerRuntime
{
    public long StartedUtcTicks { get; set; }

    public List<RuntimeItem> Plugins { get; set; } = [];

    public List<RuntimeItem> Mods { get; set; } = [];
}

/// <summary>Says what differs between two starts of a server.</summary>
public static class RuntimeChanges
{
    /// <summary>One line per difference. Ids say what's the same thing, because names can change.</summary>
    public static List<string> Between(string label, IReadOnlyList<RuntimeItem> before, IReadOnlyList<RuntimeItem> after)
    {
        Dictionary<string, string> was = before.DistinctBy(item => item.Id, StringComparer.Ordinal).ToDictionary(item => item.Id, item => item.Name, StringComparer.Ordinal);
        Dictionary<string, string> now = after.DistinctBy(item => item.Id, StringComparer.Ordinal).ToDictionary(item => item.Id, item => item.Name, StringComparer.Ordinal);
        var changes = new List<string>();

        foreach ((string id, string name) in now.OrderBy(item => item.Value, StringComparer.Ordinal))
        {
            if (!was.TryGetValue(id, out string? previous))
                changes.Add(label + " added: " + name);
            else if (previous != name)
                changes.Add(label + " changed: " + previous + " to " + name);
        }

        foreach ((string id, string name) in was.OrderBy(item => item.Value, StringComparer.Ordinal))
        {
            if (!now.ContainsKey(id))
                changes.Add(label + " removed: " + name);
        }

        return changes;
    }
}

/// <summary>A server with history here, connected or not. Names are kept so one that's gone can still be listed.</summary>
public sealed record KnownServer(string Id, string Name, string Cluster, DateTime LastSeen);

/// <summary>The players and factions from the latest pass.</summary>
public sealed record WorldNow(IReadOnlyList<HistoryPlayer> Players, IReadOnlyList<HistoryFaction> Factions)
{
    /// <summary>The same players with their names, and when they were counted.</summary>
    public IReadOnlyList<StoredPlayer> Online { get; init; } = [];
}

/// <summary>How far the collector has got with one server. Sequences restart when the server does.</summary>
public sealed class CollectorPosition
{
    public long StartedUtcTicks { get; set; }

    public long NextRollup { get; set; }

    public long NextCensus { get; set; }

    public long NextGroups { get; set; }

    public long NextDetail { get; set; }

    public long NextMarkers { get; set; }

    public long NextBlockTypes { get; set; }

    /// <summary>The latest sample kept, as UTC ticks. This and the next few let a restart of Quasar carry on the same.</summary>
    public long LastSample { get; set; }

    public long SampleBefore { get; set; }

    public long LagUntil { get; set; }

    /// <summary>A sample kept that nobody has been told about yet.</summary>
    public long PendingSample { get; set; }
}

/// <summary>
/// Quasar's copy of each server's history, in files under its install directory: seconds for 6 hours,
/// then minutes, census passes, block types and players each minute, two-minute background totals and markers for as long as the
/// admin's retention setting says, which is 3 days unless changed and 7 at most. Old files are deleted, so
/// storage stays small. Recent rows stay in memory too, so a page refreshing every second never reads a
/// file. A storage failure is logged and never stops collection.
/// </summary>
public sealed class HistoryStore(string directory, MonitorSettings settings, IMonitorLogger logger) : IHistoryReads
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _damagedFiles = new(StringComparer.Ordinal);

    // A full disk fails every write, every second, so each server's failure is written once in this long.
    private readonly FailureNotes _failures = new(TimeSpan.FromMinutes(10));

    private const int MaxScopesInRow = 4096;

    private static readonly TimeSpan s_seconds = TimeSpan.FromHours(6);
    private static readonly TimeSpan s_playerStep = TimeSpan.FromMinutes(1);

    // Passes are 30 seconds apart and never exactly, so a minute's step ends a little early rather than slipping a pass.
    private static readonly TimeSpan s_blockTypeStep = TimeSpan.FromSeconds(50);

    // Enough passes for any chart's width. A long range keeps the first pass in each stretch.
    private const int MostBlockTypePasses = 600;

    /// <summary>What the rest of a list is called, where a list is shown with it.</summary>
    public const string AllOtherName = "All other";
    private static readonly TimeSpan s_recent = TimeSpan.FromHours(1);
    private static readonly TimeSpan s_recentCensus = TimeSpan.FromHours(24);
    private static readonly TimeSpan s_pruneEvery = TimeSpan.FromHours(1);

    // File names sort in time order, so they must use the same calendar whatever the culture: a Thai or Persian
    // year would sort after or before every other file, and pruning would delete them all.
    private const string DayFiles = "yyyyMMdd";
    private const string HourFiles = "yyyyMMddHH";

    // A name is the same for every row in its day or hour, and rows come one after another, so the last of each is kept.
    private sealed record NamedPeriod(long From, long To, string Name);

    private static NamedPeriod? s_dayName;
    private static NamedPeriod? s_hourName;

    private static string FileName(DateTime time, string format)
    {
        bool day = string.Equals(format, DayFiles, StringComparison.Ordinal);

        if (!day && !string.Equals(format, HourFiles, StringComparison.Ordinal))
            return time.ToString(format, CultureInfo.InvariantCulture);

        long ticks = time.Ticks;
        NamedPeriod? kept = Volatile.Read(ref day ? ref s_dayName : ref s_hourName);

        if (kept != null && ticks >= kept.From && ticks < kept.To)
            return kept.Name;

        long period = day ? TimeSpan.TicksPerDay : TimeSpan.TicksPerHour;
        long from = ticks - (ticks % period);
        var named = new NamedPeriod(from, from + period, time.ToString(format, CultureInfo.InvariantCulture));

        if (day)
            Volatile.Write(ref s_dayName, named);
        else
            Volatile.Write(ref s_hourName, named);

        return named.Name;
    }

    private static readonly TimeSpan s_noteLastSeenEvery = TimeSpan.FromHours(1);

    // Bytes in a stored group row after its name: four times, its key, its traffic and its two counts.
    private const int GroupBytesAfterName = (4 * sizeof(float)) + sizeof(long) + sizeof(float) + (2 * sizeof(uint));

    // Stands for a row that wasn't asked for. Its time is outside any range, so it's never kept.
    private static readonly StoredGroup s_skippedGroup = new(DateTime.MinValue, HistoryDimension.None, string.Empty, 0f, 0f, 0f, 0f);

    private readonly object _gate = new();
    private readonly Dictionary<string, ServerHistory> _servers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Newest> _newest = new(StringComparer.Ordinal);
    private Dictionary<string, KnownServer>? _known;

    /// <summary>Raised when a server gets a new marker, with its server. Listeners mustn't wait, because this is under the store's lock.</summary>
    public event Action<string, StoredMarker>? MarkerAdded;

    /// <summary>
    /// A background total was kept as a sample and all of it is here, with its server, its time and the sample
    /// before it, which is default if there wasn't one. Raised under the store's lock, so nothing here may wait.
    /// </summary>
    public event Action<string, DateTime, DateTime>? SampleKept;

    // What the newest figures are, for reads that mustn't wait for a batch to be written.
    private sealed record Newest(HistoryPoint? Point, StoredCensus? Census, long StartedUtcTicks)
    {
        public bool CensusStopped { get; init; }
    }

    private sealed class ServerHistory(string id, string directory)
    {
        public string Id { get; } = id;

        public string Directory { get; } = directory;

        public CollectorPosition Position { get; set; } = new();

        /// <summary>True when the file that says where collection got to couldn't be read, so this isn't kept.</summary>
        public bool PositionUnreadable { get; set; }

        public List<HistoryPoint> Recent { get; } = [];

        public List<StoredGroup> RecentGroups { get; } = [];

        public List<StoredCensus> RecentCensus { get; } = [];

        public List<StoredPlayer> RecentPlayers { get; } = [];

        public List<StoredFaction> RecentFactions { get; } = [];

        /// <summary>Every pass's block types for the last hour, kept or not, so a short range has every pass.</summary>
        public List<StoredBlockType> RecentBlockTypes { get; } = [];

        /// <summary>The latest whole pass's block types, for the table of what's there now.</summary>
        public List<StoredBlockType> LatestBlockTypes { get; set; } = [];

        /// <summary>The pass whose rows are arriving, which is whole once a later one starts or the pull catches up.</summary>
        public List<StoredBlockType> BlockTypePass { get; set; } = [];

        public DateTime BlockTypePassTime { get; set; }

        public bool KeepBlockTypePass { get; set; }

        public DateTime LastStoredBlockTypes { get; set; }

        /// <summary>The rest of each list for the last hour: the row a total adds for the time of every row it leaves out.</summary>
        public List<StoredGroup> RecentOthers { get; } = [];

        public string GcMode { get; set; } = string.Empty;

        /// <summary>Every marker kept, as they're few and each chart refresh wants them.</summary>
        public List<StoredMarker> Markers { get; } = [];

        /// <summary>Thread jumps still showing an id, newest last, until a normal row brings the name.</summary>
        public List<StoredMarker> UnnamedJumps { get; } = [];

        public DateTime LastStoredPlayers { get; set; }

        public SampleRate Rate { get; } = new();

        /// <summary>A sample nobody has been told about yet, because more of its rows could still arrive.</summary>
        public DateTime PendingSample { get; set; }

        /// <summary>The total whose rows are still arriving, if a batch filled up partway through one.</summary>
        public DateTime OpenTotal { get; set; }

        /// <summary>The latest sweep's grids by id, because an entity table asks for every row it draws.</summary>
        public Dictionary<long, StoredGroup> LatestGrids { get; } = [];

        public DateTime LatestGridsTime { get; set; }

        public WorldNow World { get; set; } = new([], []);

        public Bucket Minute { get; } = new();

        public DateTime LastPrune { get; set; }

        /// <summary>Where each tier's rows are going, so a row doesn't work its file's path out again.</summary>
        public Dictionary<string, TierFile> Tiers { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>One tier's folder, and the path of the file its rows are going in now.</summary>
    private sealed class TierFile(string folder)
    {
        private string _file = string.Empty;

        public string Folder { get; } = folder;

        /// <summary>True once the folder has been made, so a row doesn't ask again.</summary>
        public bool Created { get; set; }

        public string Path { get; private set; } = string.Empty;

        public void Use(string file)
        {
            if (string.Equals(file, _file, StringComparison.Ordinal))
                return;

            _file = file;
            Path = System.IO.Path.Combine(Folder, file + ".bin");
        }
    }

    /// <summary>Adds points up until their minute or hour ends.</summary>
    private sealed class Bucket
    {
        public DateTime Start;
        public int Count;
        public float Sim;
        public float P50;
        public float P95;
        public float P99;
        public float Max;
        public int Gen0;
        public int Gen1;
        public int Gen2;
        public uint AllocatedKb;
        public float SentKb;
        public float ReceivedKb;
        public float StateSyncKb;
        public float EventsKb;
        public float ReplicationKb;
        public float RpcsIn;
        public float Seconds;
        public uint SimulatedFrames;
        public float[] Scopes = [];

        // Seconds that measured each scope. An Advanced scope that wasn't measured is NaN, and only measured seconds count.
        public int[] Measured = [];

        public void Add(HistoryPoint point)
        {
            if (Scopes.Length != point.Scopes.Length)
            {
                Scopes = new float[point.Scopes.Length];
                Measured = new int[point.Scopes.Length];
            }

            Count++;
            Sim += point.SimSpeed;
            P50 += point.FrameP50;
            P95 += point.FrameP95;
            P99 = Math.Max(P99, point.FrameP99);
            Max = Math.Max(Max, point.FrameMax);
            Gen0 += point.Gen0;
            Gen1 += point.Gen1;
            Gen2 += point.Gen2;
            AllocatedKb += point.AllocatedKb;
            SentKb += point.SentKb;
            ReceivedKb += point.ReceivedKb;
            StateSyncKb += point.StateSyncKb;
            EventsKb += point.EventsKb;
            ReplicationKb += point.ReplicationKb;
            RpcsIn += point.RpcsIn;
            Seconds += point.Seconds;
            SimulatedFrames += point.SimulatedFrames;

            for (int i = 0; i < Scopes.Length; i++)
            {
                if (float.IsNaN(point.Scopes[i]))
                    continue;

                Scopes[i] += point.Scopes[i];
                Measured[i]++;
            }
        }

        public HistoryPoint Finish()
        {
            var point = new HistoryPoint
            {
                Time = Start,
                SimSpeed = Sim / Count,
                FrameP50 = P50 / Count,
                FrameP95 = P95 / Count,
                FrameP99 = P99,
                FrameMax = Max,
                Gen0 = Gen0,
                Gen1 = Gen1,
                Gen2 = Gen2,
                AllocatedKb = AllocatedKb,
                SentKb = SentKb / Count,
                ReceivedKb = ReceivedKb / Count,
                StateSyncKb = StateSyncKb / Count,
                EventsKb = EventsKb / Count,
                ReplicationKb = ReplicationKb / Count,
                RpcsIn = RpcsIn / Count,
                Seconds = Seconds,
                SimulatedFrames = SimulatedFrames,
                Scopes = new float[Scopes.Length],
            };

            for (int i = 0; i < Scopes.Length; i++)
                point.Scopes[i] = Measured[i] == 0 ? float.NaN : Scopes[i] / Measured[i];

            Count = 0;
            Sim = P50 = P95 = P99 = Max = 0f;
            Gen0 = Gen1 = Gen2 = 0;
            AllocatedKb = 0U;
            SentKb = ReceivedKb = StateSyncKb = EventsKb = ReplicationKb = RpcsIn = Seconds = 0f;
            SimulatedFrames = 0U;
            Array.Clear(Scopes);
            Array.Clear(Measured);
            return point;
        }
    }

    /// <summary>Says a server is here, which is what lets it be listed after it's gone.</summary>
    public void NoteServer(MonitorServer server)
    {
        lock (_gate)
        {
            Dictionary<string, KnownServer> known = Known();
            DateTime now = DateTime.UtcNow;

            if (known.TryGetValue(server.HistoryId, out KnownServer? last)
                && last.Name == server.Name
                && last.Cluster == server.Cluster
                && now - last.LastSeen < s_noteLastSeenEvery)
            {
                return;
            }

            var noted = new KnownServer(server.HistoryId, server.Name, server.Cluster, now);
            known[server.HistoryId] = noted;

            ServerHistory history = Server(server.HistoryId);

            Guarded(history, () =>
            {
                Directory.CreateDirectory(history.Directory);
                StateFiles.Write(Path.Combine(history.Directory, "server.json"), StateJson.Serialize(noted));
            });
        }
    }

    /// <summary>Every server there's history for, connected or not.</summary>
    public List<KnownServer> KnownServers()
    {
        lock (_gate)
            return Known().Values.OrderBy(server => server.Name, StringComparer.Ordinal).ToList();
    }

    // The lock guards _known. Every caller already holds it, and taking it again here keeps that true on its own.
    private Dictionary<string, KnownServer> Known()
    {
        lock (_gate)
        {
            if (_known != null)
                return _known;

            var loaded = new Dictionary<string, KnownServer>(StringComparer.Ordinal);

            if (!Directory.Exists(directory))
                return _known = loaded;

            string[] folders;

            try
            {
                folders = Directory.GetDirectories(directory);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Kept only once the folders have been listed, or a failure now would be remembered as no servers at all.
                ReadFailed(exception);
                return loaded;
            }

            foreach (string folder in folders)
            {
                string path = Path.Combine(folder, "server.json");

                try
                {
                    if (File.Exists(path) && StateJson.Deserialize<KnownServer>(File.ReadAllText(path)) is { Id: not null } server)
                        loaded[server.Id] = server;
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    logger.LogWarning(exception, "Monitor could not read which server a folder of history belongs to.");
                }
            }

            return _known = loaded;
        }
    }

    /// <summary>
    /// Keeps a server's files in check when no new data is arriving to do it, and removes a server
    /// nothing has been heard from for longer than history is kept. Without this, one that's gone
    /// would keep its files forever. Returns the servers it removed.
    /// </summary>
    public List<string> PruneQuietServers()
    {
        var removed = new List<string>();

        lock (_gate)
        {
            DateTime oldest = DateTime.UtcNow - settings.Retention;

            foreach (KnownServer known in Known().Values.ToList())
            {
                ServerHistory server = Server(known.Id);

                if (known.LastSeen >= oldest)
                {
                    PruneIfDue(server);
                    continue;
                }

                bool gone = false;

                Guarded(server, HistoryWork.Delete, () =>
                {
                    if (Directory.Exists(server.Directory))
                        Directory.Delete(server.Directory, recursive: true);

                    gone = true;
                });

                // Forgetting it now would leave its files, with players' names in them, for good. It's tried again next time.
                if (!gone)
                    continue;

                _known!.Remove(known.Id);
                _servers.Remove(known.Id);
                _newest.TryRemove(known.Id, out _);
                removed.Add(known.Id);
            }

            PruneOrphans(oldest);
        }

        return removed;
    }

    // A folder whose server.json is gone or damaged belongs to no known server, so nothing else would ever clear it.
    // It's only touched if it has Monitor's own position file, and nothing in it is newer than the retention setting.
    private void PruneOrphans(DateTime oldest)
    {
        if (!Directory.Exists(directory))
            return;

        StateFiles.AdoptLegacyFolders(directory);

        var owned = new HashSet<string>(Known().Keys.Select(id => Path.Combine(directory, StateFiles.FolderFor(id))), StringComparer.OrdinalIgnoreCase);

        foreach (string folder in Directory.GetDirectories(directory))
        {
            if (owned.Contains(folder) || !File.Exists(Path.Combine(folder, "position.json")))
                continue;

            // One folder that can't even be looked through keeps neither the others nor the rest of the pull waiting.
            Guarded(folder, folder, HistoryWork.DeleteFolder, () =>
            {
                if (Directory.GetFiles(folder, "*", SearchOption.AllDirectories).All(file => File.GetLastWriteTimeUtc(file) < oldest))
                    Directory.Delete(folder, recursive: true);
            });
        }
    }

    /// <summary>Applies a shorter retention on the next batch, not up to an hour later.</summary>
    public void PruneSoon()
    {
        lock (_gate)
        {
            foreach (ServerHistory server in _servers.Values)
                server.LastPrune = default;
        }
    }

    public CollectorPosition Position(string serverId)
    {
        lock (_gate)
            return Server(serverId).Position;
    }

    /// <summary>Starts again from the first row, because a restarted server's sequence numbers did too.</summary>
    public void Restart(string serverId, long startedUtcTicks)
    {
        lock (_gate)
        {
            ServerHistory server = Server(serverId);
            server.Position = new CollectorPosition { StartedUtcTicks = startedUtcTicks };
            SavePosition(server);
            ForgetRowsFrom(server, TimeOf(startedUtcTicks));

            _newest[serverId] = new Newest(
                server.Recent.Count > 0 ? server.Recent[server.Recent.Count - 1] : null,
                server.RecentCensus.Count > 0 ? server.RecentCensus[server.RecentCensus.Count - 1] : null,
                startedUtcTicks);
        }
    }

    // The process before can have sent rows from after this one's start: a cluster can run both for a while, and two
    // machines' clocks can differ. Memory is searched as if it's in time order, so those rows are left to the files, which
    // are put in order as they're read.
    private static void ForgetRowsFrom(ServerHistory server, DateTime start)
    {
        // Not a time, and nothing is stored from a server that says so.
        if (start == default)
            return;

        server.Recent.RemoveAll(row => row.Time >= start);
        server.RecentGroups.RemoveAll(row => row.Time >= start);
        server.RecentOthers.RemoveAll(row => row.Time >= start);
        server.RecentCensus.RemoveAll(row => row.Time >= start);
        server.RecentPlayers.RemoveAll(row => row.Time >= start);
        server.RecentFactions.RemoveAll(row => row.Time >= start);
        server.RecentBlockTypes.RemoveAll(row => row.Time >= start);

        // Each of these waits for a time after the last one kept, so the new process's rows would be left out until then.
        if (server.LastStoredPlayers >= start)
            server.LastStoredPlayers = default;

        if (server.LastStoredBlockTypes >= start)
            server.LastStoredBlockTypes = default;

        if (server.Rate.Last >= start)
            server.Rate.Restore(default, default, server.Rate.LagUntil);
    }

    /// <summary>
    /// Stores a batch and remembers how far it went. Names must already be resolved, apart from thread jumps', which
    /// take a name only if <paramref name="knownName"/> already has it. Without that, a name that is just the key counts as unknown.
    /// </summary>
    public bool Add(string serverId, HistoryBatch batch, Func<HistoryDimension, long, string> nameOf, Func<HistoryDimension, long, string?>? knownName = null)
    {
        string? Known(HistoryDimension list, long key)
        {
            if (knownName != null)
                return knownName(list, key);

            string name = nameOf(list, key);
            return name == key.ToString(System.Globalization.CultureInfo.InvariantCulture) ? null : name;
        }

        // A batch whose start can't be a date is refused whole. Its rows would all be dated from it.
        if (batch.StartedUtcTicks < DateTime.MinValue.Ticks || batch.StartedUtcTicks > DateTime.MaxValue.Ticks)
            return false;

        DropImpossibleRows(serverId, batch);

        DateTime started = new(batch.StartedUtcTicks, DateTimeKind.Utc);

        lock (_gate)
        {
            ServerHistory server = Server(serverId);

            // Where it got to couldn't be read, so nothing is stored: it would be stored again from the start, and the
            // true position would be overwritten with the start. The next pull tries again.
            if (server.PositionUnreadable)
                return false;

            foreach (HistoryRollup row in batch.Rollups)
                AddPoint(server, ToPoint(row, started));

            foreach (HistoryCensus row in batch.Census)
                AddCensus(server, new StoredCensus(started.AddTicks(row.UnitsSinceStart), row));

            foreach (HistoryGroup row in batch.Groups)
            {
                if (row.Dimension == HistoryDimension.ThreadJumps)
                    continue;

                // The rest of a list goes in a file of its own, so it can never turn up as a row of the list.
                if (row.IsAllOther)
                    AddOther(server, ToGroup(row, started, AllOtherName) with { Key = HistoryGroup.AllOtherKey });
                else
                    AddGroup(server, ToGroup(row, started, nameOf(row.Dimension, row.Key)));
            }

            foreach (HistoryBlockType row in batch.BlockTypes)
                AddBlockType(server, new StoredBlockType(started.AddTicks(row.UnitsSinceStart), BlockTypeName(row, nameOf), row.Blocks));

            // Passes are only sent whole, so a batch that reaches the head has all of the last one.
            if (batch.NextBlockTypes >= batch.BlockTypeHead && server.BlockTypePass.Count > 0)
                server.LatestBlockTypes = server.BlockTypePass;

            // After the costs, whose names may be the ones a jump needs. A jump isn't a cost, so it's a marker.
            foreach (HistoryGroup row in batch.Groups)
            {
                if (row.Dimension == HistoryDimension.ThreadJumps)
                    AddJump(server, row, started, Known(row.JumpedList, row.Key));
            }

            NameJumps(server, Known);

            foreach (HistoryMarker row in batch.Markers)
            {
                // That one only says a chat run is ready to collect, and the run's own start is already marked.
                if (row.Kind != HistoryMarkerKind.RunFinished)
                    AddMarker(server, ToMarker(row, started));
            }

            // Totals are only sent whole, so a batch that reaches the head has everything of the last one.
            bool caughtUp = batch.NextGroups >= batch.GroupHead;

            if (batch.Groups.Count > 0)
                server.OpenTotal = caughtUp ? default : started.AddTicks(batch.Groups[batch.Groups.Count - 1].UnitsSinceStart);

            if (caughtUp && server.PendingSample != default)
                TellOfSample(server);

            if (batch.HasDetail)
            {
                // Players come from the same pass as its census row, which says when that was.
                DateTime time = batch.Census.Count > 0 ? started.AddTicks(batch.Census[batch.Census.Count - 1].UnitsSinceStart) : DateTime.UtcNow;

                List<StoredPlayer> online = batch.Players.ConvertAll(player =>
                    new StoredPlayer(time, nameOf(HistoryDimension.Owners, player.IdentityId), nameOf(HistoryDimension.Factions, player.FactionId), player.PingMs)
                    {
                        IdentityId = player.IdentityId,
                        FactionId = player.FactionId,
                        SentBytesPerSecond = player.SentBytesPerSecond,
                        ReceivedBytesPerSecond = player.ReceivedBytesPerSecond,
                        RpcsPerSecond = player.RpcsPerSecond,
                        QueuedBytes = player.QueuedBytes,
                    });

                server.World = new WorldNow(batch.Players, batch.Factions) { Online = online };
                AddPlayers(server, time, online, batch.Factions, nameOf);
            }

            server.Position = new CollectorPosition
            {
                StartedUtcTicks = batch.StartedUtcTicks,
                NextRollup = batch.NextRollup,
                NextCensus = batch.NextCensus,
                NextGroups = batch.NextGroups,
                NextDetail = batch.DetailSequence,
                NextMarkers = batch.NextMarkers,
                NextBlockTypes = batch.NextBlockTypes,
                LastSample = server.Rate.Last.Ticks,
                SampleBefore = server.Rate.Before.Ticks,
                LagUntil = server.Rate.LagUntil.Ticks,
                PendingSample = server.PendingSample.Ticks,
            };

            _newest[serverId] = new Newest(
                server.Recent.Count > 0 ? server.Recent[server.Recent.Count - 1] : null,
                server.RecentCensus.Count > 0 ? server.RecentCensus[server.RecentCensus.Count - 1] : null,
                batch.StartedUtcTicks)
            {
                CensusStopped = HasStoppedCounting(server, started),
            };

            SavePosition(server);
            PruneIfDue(server);
        }

        return true;
    }

    // A count comes every 30 seconds, so this many seconds without one means the worker's census failed. A paused server
    // and an idle node send no seconds, so neither ever looks like that.
    private const int MostSecondsWithoutCensus = 120;

    private static bool HasStoppedCounting(ServerHistory server, DateTime started)
    {
        DateTime counted = server.RecentCensus.Count > 0 ? server.RecentCensus[server.RecentCensus.Count - 1].Time : started;

        if (counted < started)
            counted = started;

        return server.Recent.Count >= MostSecondsWithoutCensus && server.Recent[server.Recent.Count - MostSecondsWithoutCensus].Time > counted;
    }

    // A row more than a day ahead of this machine could never be shown and, being named for its day, would never be pruned.
    private static readonly TimeSpan s_mostAhead = TimeSpan.FromDays(1);

    /// <summary>
    /// Takes out the rows whose time is outside what a date holds, or more than a day ahead of now: a server's clock that
    /// far out would otherwise throw part way through storing a batch, which is then stored again at every pull, or write
    /// files that nothing prunes. Says so, at most once in ten minutes for a server.
    /// </summary>
    internal int DropImpossibleRows(string serverId, HistoryBatch batch)
    {
        long started = batch.StartedUtcTicks;
        long latest = DateTime.UtcNow.Add(s_mostAhead).Ticks;

        // Counted as passed over, so the position moves on past them whatever their place in the batch.
        int rollups = DropUnusable(batch.Rollups, started, latest, static row => row.UnitsSinceStart);
        int census = DropUnusable(batch.Census, started, latest, static row => row.UnitsSinceStart);
        int groups = DropUnusable(batch.Groups, started, latest, static row => row.UnitsSinceStart);
        int blockTypes = DropUnusable(batch.BlockTypes, started, latest, static row => row.UnitsSinceStart);
        int markers = DropUnusable(batch.Markers, started, latest, static row => row.UnitsSinceStart);

        batch.RollupsSkipped += rollups;
        batch.CensusSkipped += census;
        batch.GroupsSkipped += groups;
        batch.BlockTypesSkipped += blockTypes;
        batch.MarkersSkipped += markers;

        int dropped = rollups + census + groups + blockTypes + markers;

        if (dropped > 0 && _failures.Due("clock:" + serverId))
        {
            logger.LogWarning(
                "Monitor skipped {Count} rows from {Server} whose times can't be right, so that server's clock may be far ahead. It says so again in 10 minutes if it still happens.",
                dropped,
                serverId);
        }

        return dropped;
    }

    // Takes out the rows that can't be dated, keeping the others in order. No closure, because this runs for every batch.
    private static int DropUnusable<T>(List<T> rows, long started, long latest, Func<T, long> unitsOf)
    {
        int kept = 0;

        for (int at = 0; at < rows.Count; at++)
        {
            T row = rows[at];
            long units = unitsOf(row);

            bool usable = started >= DateTime.MinValue.Ticks && started <= DateTime.MaxValue.Ticks
                && (units < 0 ? units >= DateTime.MinValue.Ticks - started : units <= latest - started);

            if (!usable)
                continue;

            if (kept != at)
                rows[kept] = row;

            kept++;
        }

        int removed = rows.Count - kept;

        if (removed > 0)
            rows.RemoveRange(kept, removed);

        return removed;
    }

    private void TellOfSample(ServerHistory server)
    {
        DateTime time = server.PendingSample;

        server.PendingSample = default;
        SampleKept?.Invoke(server.Id, time, server.Rate.Last == time ? server.Rate.Before : default);
    }

    /// <summary>
    /// Notes what a server started with. A new start gets a marker, and so does each plugin or mod that
    /// differs from the start before. Quasar restarting asks again, and that changes nothing.
    /// </summary>
    public void ServerStarted(string serverId, long startedUtcTicks, IReadOnlyList<RuntimeItem> plugins, IReadOnlyList<RuntimeItem> mods, string gcMode = "")
    {
        lock (_gate)
        {
            ServerHistory server = Server(serverId);
            ServerRuntime? last = LoadRuntime(server);

            server.GcMode = gcMode;

            if (last?.StartedUtcTicks == startedUtcTicks)
                return;

            var time = new DateTime(startedUtcTicks, DateTimeKind.Utc);
            AddMarker(server, new StoredMarker(time, StoredMarkerKind.Restart, "Server started"));

            if (last != null)
            {
                foreach (string change in RuntimeChanges.Between("Plugin", last.Plugins, plugins).Concat(RuntimeChanges.Between("Mod", last.Mods, mods)))
                    AddMarker(server, new StoredMarker(time, StoredMarkerKind.Change, change));
            }

            SaveRuntime(server, new ServerRuntime { StartedUtcTicks = startedUtcTicks, Plugins = [.. plugins], Mods = [.. mods] });
        }
    }

    /// <summary>What happened in a range, newest first.</summary>
    public List<StoredMarker> Markers(string serverId, DateTime from, DateTime to)
    {
        lock (_gate)
            return Server(serverId).Markers.Where(marker => marker.Time >= from && marker.Time <= to).OrderByDescending(marker => marker.Time).ToList();
    }

    /// <summary>
    /// Points for a chart, from the finest history that covers the range, thinned to fit. Files are read
    /// outside the lock, so a long range can't hold up collection or anyone else's page.
    /// </summary>
    public List<HistoryPoint> Points(string serverId, DateTime from, DateTime to, int maxPoints)
    {
        ServerHistory server;

        lock (_gate)
        {
            server = Server(serverId);

            // After a Quasar restart memory is empty until it fills, and the files have what it's missing.
            if (to - from <= s_recent && Covers(server.Recent, from, point => point.Time))
                return Thin(server.Recent.Where(point => point.Time >= from && point.Time <= to).ToList(), maxPoints);
        }

        // Seconds are only kept so long, so an old range needs minutes however short it is.
        bool seconds = to - from <= s_seconds && DateTime.UtcNow - from <= s_seconds;

        List<HistoryPoint> points = seconds
            ? ReadPoints(server, "seconds", from, to, HourFiles)
            : ReadPoints(server, "minutes", from, to, DayFiles);

        return Thin(points, maxPoints);
    }

    public List<StoredCensus> Census(string serverId, DateTime from, DateTime to)
    {
        ServerHistory server;

        lock (_gate)
        {
            server = Server(serverId);

            if (to - from <= s_recentCensus && Covers(server.RecentCensus, from, row => row.Time))
                return server.RecentCensus.Where(row => row.Time >= from && row.Time <= to).ToList();
        }

        return ReadDays(server, "census", from, to, ReadCensus, row => row.Time);
    }

    /// <summary>
    /// Every block type of each census pass in a range, a row per type. A range too long for a chart to show every
    /// pass keeps the first pass of each stretch, so a long range reads no more than a chart can draw.
    /// </summary>
    public List<StoredBlockType> BlockTypes(string serverId, DateTime from, DateTime to)
    {
        ServerHistory server;
        double step = (to - from).TotalSeconds / MostBlockTypePasses;

        lock (_gate)
        {
            server = Server(serverId);

            if (to - from <= s_recent && Covers(server.RecentBlockTypes, from, row => row.Time))
                return ThinPasses(server.RecentBlockTypes.Where(row => row.Time >= from && row.Time <= to), from, step);
        }

        return ReadBlockTypes(server, from, to, step);
    }

    /// <summary>The block types of the latest whole pass, biggest first.</summary>
    public List<StoredBlockType> LatestBlockTypes(string serverId)
    {
        lock (_gate)
            return Server(serverId).LatestBlockTypes.OrderByDescending(row => row.Blocks).ToList();
    }

    /// <summary>The block types of the first pass in a range, which is where a change over the range starts. It stops reading at that pass.</summary>
    public List<StoredBlockType> FirstBlockTypes(string serverId, DateTime from, DateTime to)
    {
        ServerHistory server;

        lock (_gate)
        {
            server = Server(serverId);

            if (Covers(server.RecentBlockTypes, from, row => row.Time))
                return FirstPass(server.RecentBlockTypes.Where(row => row.Time >= from && row.Time <= to));
        }

        foreach (string path in DayFilesFrom(server, "blocktypes", from, to))
        {
            List<StoredBlockType> first = ReadFirstPass(path, from, to);
            if (first.Count > 0)
                return first;
        }

        return [];
    }

    /// <summary>
    /// The rest of one list over time: a row per total with the time of every row it left out, named "All other". It's
    /// kept apart from the list, so nothing that lists rows ever gets it, and only the charts that add a list up ask.
    /// </summary>
    public List<StoredGroup> Remainders(string serverId, HistoryDimension list, DateTime from, DateTime to)
    {
        ServerHistory server;
        var recent = new List<StoredGroup>();
        DateTime lastInFiles = to;

        lock (_gate)
        {
            server = Server(serverId);

            if (to - from <= s_recent && server.RecentOthers.Count > 0)
            {
                recent.AddRange(server.RecentOthers.Where(row => row.Time >= from && row.Time <= to && row.Dimension == list));

                DateTime beforeMemory = server.RecentOthers[0].Time.AddTicks(-1L);

                if (beforeMemory < to)
                    lastInFiles = beforeMemory;
            }
        }

        if (lastInFiles < from)
            return recent;

        List<StoredGroup> rows = ReadDays(server, "others", from, lastInFiles, ReadOther, row => row.Time).Where(row => row.Dimension == list).ToList();
        rows.AddRange(recent);
        return rows;
    }

    /// <summary>The latest whole total for one list.</summary>
    public List<StoredGroup> LatestGroups(string serverId, HistoryDimension list)
    {
        lock (_gate)
        {
            ServerHistory server = Server(serverId);
            List<StoredGroup> rows = server.RecentGroups;
            int last = rows.Count - 1;

            while (last >= 0 && rows[last].Time == server.OpenTotal)
                last--;

            if (last < 0)
                return [];

            // A total's rows are together at the end, so it's found by walking back to where it starts, not by reading every row there is.
            DateTime latest = rows[last].Time;
            var matching = new List<StoredGroup>();

            for (int at = last; at >= 0 && rows[at].Time == latest; at--)
            {
                if (rows[at].Dimension == list)
                    matching.Add(rows[at]);
            }

            // Walked backwards, so the rows are turned the right way round before ties are kept in the order they came in.
            matching.Reverse();
            return matching.OrderByDescending(static row => row.MainMs + row.WorkerMs).ThenByDescending(static row => row.BytesPerSecond).ToList();
        }
    }

    /// <summary>A grid's cost in the latest total, if it was in that total's top 20.</summary>
    public StoredGroup? LatestGridCost(string serverId, long gridId)
    {
        lock (_gate)
            return Server(serverId).LatestGrids.GetValueOrDefault(gridId);
    }

    /// <summary>Who was online, a row per player per minute.</summary>
    public List<StoredPlayer> Players(string serverId, DateTime from, DateTime to)
    {
        ServerHistory server;

        lock (_gate)
        {
            server = Server(serverId);

            if (to - from <= s_recent && Covers(server.RecentPlayers, from, row => row.Time))
                return server.RecentPlayers.Where(row => row.Time >= from && row.Time <= to).ToList();
        }

        var names = new Names();

        List<StoredPlayer> before = ReadDays(server, "players", from, to, reader => ReadPlayer(reader, names), row => row.Time);
        List<StoredPlayer> rows = ReadDays(server, PlayersById, from, to, reader => ReadPlayerById(reader, names), row => row.Time);

        return before.Count == 0 ? rows : InTimeOrder([.. WithIds(before, rows), .. rows], row => row.Time);
    }

    /// <summary>Each faction's size over time, a row per faction per minute.</summary>
    public List<StoredFaction> Factions(string serverId, DateTime from, DateTime to)
    {
        ServerHistory server;

        lock (_gate)
        {
            server = Server(serverId);

            if (to - from <= s_recent && Covers(server.RecentFactions, from, row => row.Time))
                return server.RecentFactions.Where(row => row.Time >= from && row.Time <= to).ToList();
        }

        var names = new Names();

        List<StoredFaction> before = ReadDays(server, "factions", from, to, reader => ReadFaction(reader, names), row => row.Time);
        List<StoredFaction> rows = ReadDays(server, FactionsById, from, to, reader => ReadFactionById(reader, names), row => row.Time);

        if (before.Count == 0)
            return rows;

        Dictionary<string, long> ids = FirstIds(rows, row => row.Name, row => row.FactionId);

        return InTimeOrder([.. before.Select(row => row with { FactionId = IdOf(ids, row.Name) }), .. rows], row => row.Time);
    }

    // Rows were kept by name alone before 1.0.0.1, in "players" and "factions", and those files are still read. Rows with
    // ids go in files of their own, because a row of one kind can't be told from a row of the other in the same file.
    private const string PlayersById = "playersbyid";
    private const string FactionsById = "factionsbyid";

    // An older row belongs to whoever had its name when ids were first kept, so nobody's line breaks at the update.
    private static IEnumerable<StoredPlayer> WithIds(List<StoredPlayer> before, List<StoredPlayer> rows)
    {
        Dictionary<string, long> players = FirstIds(rows, row => row.Name, row => row.IdentityId);
        Dictionary<string, long> factions = FirstIds(rows, row => row.Faction, row => row.FactionId);

        return before.Select(row => row with { IdentityId = IdOf(players, row.Name), FactionId = IdOf(factions, row.Faction) });
    }

    private static long? IdOf(Dictionary<string, long> ids, string name) => ids.TryGetValue(name, out long id) ? id : null;

    private static Dictionary<string, long> FirstIds<T>(List<T> rows, Func<T, string> nameOf, Func<T, long?> idOf)
    {
        var ids = new Dictionary<string, long>(StringComparer.Ordinal);
        var named = new HashSet<long>();

        // Only the first name of each: a name it took later may have been someone else's before.
        foreach (T row in rows)
        {
            if (idOf(row) is { } id && named.Add(id) && !ids.ContainsKey(nameOf(row)))
                ids[nameOf(row)] = id;
        }

        return ids;
    }

    /// <summary>How the server's garbage collector is set up, once it has said.</summary>
    public string GcMode(string serverId)
    {
        lock (_gate)
            return Server(serverId).GcMode;
    }

    /// <summary>One list over time, for its line charts.</summary>
    public List<StoredGroup> Groups(string serverId, HistoryDimension list, DateTime from, DateTime to) =>
        GroupsOf(serverId, [list], from, to);

    /// <summary>
    /// Several lists over time. A short range gets every total memory has, which is the last hour's, and
    /// files fill in what's older. That covers a restart of Quasar, when memory only has what's come since.
    /// </summary>
    public List<StoredGroup> GroupsOf(string serverId, IReadOnlyCollection<HistoryDimension> lists, DateTime from, DateTime to)
    {
        ServerHistory server;
        var recent = new List<StoredGroup>();
        DateTime lastInFiles = to;

        lock (_gate)
        {
            server = Server(serverId);

            if (to - from <= s_recent && server.RecentGroups.Count > 0)
            {
                // The rows are in time order, so the ones in range are found by where they start and end, not by testing every row.
                HashSet<HistoryDimension> wanted = [.. lists];
                List<StoredGroup> held = server.RecentGroups;

                for (int at = FirstAtOrAfter(held, from); at < held.Count && held[at].Time <= to; at++)
                {
                    if (wanted.Contains(held[at].Dimension))
                        recent.Add(held[at]);
                }

                DateTime beforeMemory = server.RecentGroups[0].Time.AddTicks(-1L);

                if (beforeMemory < to)
                    lastInFiles = beforeMemory;
            }
        }

        if (lastInFiles < from)
            return recent;

        List<StoredGroup> rows = ReadGroups(server, lists, from, lastInFiles);
        rows.AddRange(recent);
        return rows;
    }

    // The first row at or after a time, in rows that are in time order.
    private static int FirstAtOrAfter(List<StoredGroup> rows, DateTime time)
    {
        int low = 0;
        int high = rows.Count;

        while (low < high)
        {
            int middle = low + ((high - low) / 2);

            if (rows[middle].Time < time)
                low = middle + 1;
            else
                high = middle;
        }

        return low;
    }

    /// <summary>Every list over a long stretch, which always comes from files.</summary>
    public List<StoredGroup> AllGroups(string serverId, DateTime from, DateTime to)
    {
        ServerHistory server;

        lock (_gate)
            server = Server(serverId);

        return ReadGroups(server, null, from, to);
    }

    /// <summary>
    /// The samples kept across a range, which are the totals in the files, without one still arriving. Every
    /// sample has at least a row with no list, so one with nothing in these lists still shows up.
    /// </summary>
    public List<StoredGroup> SampleGroups(string serverId, IReadOnlyCollection<HistoryDimension> lists, DateTime from, DateTime to)
    {
        ServerHistory server;
        DateTime open;

        lock (_gate)
        {
            server = Server(serverId);
            open = server.OpenTotal;
        }

        List<StoredGroup> rows = ReadGroups(server, lists, from, to, markTotals: true);

        return open == default ? rows : rows.Where(row => row.Time != open).ToList();
    }

    // Rows nobody asked for are skipped unread, because building every row of a long range would be a lot of garbage inside a game server.
    private List<StoredGroup> ReadGroups(ServerHistory server, IReadOnlyCollection<HistoryDimension>? lists, DateTime from, DateTime to, bool markTotals = false)
    {
        HashSet<HistoryDimension>? wanted = lists == null ? null : [.. lists];
        long marked = 0L;

        if (from <= s_skippedGroup.Time)
            from = s_skippedGroup.Time.AddTicks(1L);

        var names = new Names();

        StoredGroup Read(BinaryReader reader)
        {
            var time = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
            var dimension = (HistoryDimension)reader.ReadUInt32();
            bool inRange = time >= from && time <= to;

            if (inRange && (wanted == null || wanted.Contains(dimension)))
                return ReadGroup(reader, time, dimension, names);

            SkipGroup(reader);

            if (!markTotals || !inRange || time.Ticks == marked)
                return s_skippedGroup;

            marked = time.Ticks;
            return new StoredGroup(time, HistoryDimension.None, string.Empty, 0f, 0f, 0f, 0f);
        }

        List<StoredGroup> groups = ReadDays(server, "groups", from, to, Read, row => row.Time, wanted == null ? GroupBytes : GroupBytes * ListsInHistory / Math.Max(1, wanted.Count));
        return groups.Count == 0 ? groups : JoinAllocs(server, groups, from, to);
    }

    // Days with "Who allocates" off have no allocs file, so most ranges read nothing here.
    private List<StoredGroup> JoinAllocs(ServerHistory server, List<StoredGroup> groups, DateTime from, DateTime to)
    {
        List<StoredAlloc> allocs = ReadDays(server, "allocs", from, to, ReadAlloc, row => row.Time);
        if (allocs.Count == 0)
            return groups;

        var byRow = new Dictionary<(long, HistoryDimension, string), float>(allocs.Count);
        foreach (StoredAlloc alloc in allocs)
            byRow[(alloc.Time.Ticks, alloc.Dimension, alloc.Identity)] = alloc.Kb;

        for (int i = 0; i < groups.Count; i++)
        {
            StoredGroup row = groups[i];
            if (byRow.TryGetValue((row.Time.Ticks, row.Dimension, row.Identity), out float kb))
                groups[i] = row with { AllocKb = kb };
        }

        return groups;
    }

    private readonly record struct StoredAlloc(DateTime Time, HistoryDimension Dimension, string Identity, float Kb);

    private static void WriteAlloc(BinaryWriter writer, StoredGroup row)
    {
        writer.Write(row.Time.Ticks);
        writer.Write((uint)row.Dimension);
        writer.Write(row.Identity);
        writer.Write(row.AllocKb!.Value);
    }

    private static StoredAlloc ReadAlloc(BinaryReader reader) => new(
        new DateTime(reader.ReadInt64(), DateTimeKind.Utc),
        (HistoryDimension)reader.ReadUInt32(),
        reader.ReadString(),
        reader.ReadSingle());

    public WorldNow World(string serverId)
    {
        lock (_gate)
            return Server(serverId).World;
    }

    /// <summary>The newest second. This doesn't wait for a batch being written, so it's safe to call from anywhere.</summary>
    public HistoryPoint? Latest(string serverId) => _newest.GetValueOrDefault(serverId)?.Point;

    /// <summary>The newest census. This doesn't wait either.</summary>
    public HistoryCensus? LatestCensus(string serverId) => _newest.GetValueOrDefault(serverId)?.Census?.Row;

    /// <summary>The same with its time.</summary>
    public StoredCensus? LatestCensusRow(string serverId) => _newest.GetValueOrDefault(serverId)?.Census;

    /// <summary>
    /// True when a server's newest news is that it's a cluster node with no part of the world to run. It then steps a few
    /// times a second on purpose and sends no seconds, so its last ones say nothing about now.
    /// </summary>
    public bool Idle(string serverId) =>
        LatestCensusRow(serverId) is { Row.NothingToRun: true } census
        && census.Time >= StartedUtc(serverId)
        && !(Latest(serverId)?.Time > census.Time);

    /// <summary>True when a server's seconds keep arriving without the count of grids and players that comes with them.</summary>
    public bool CensusStopped(string serverId) => _newest.GetValueOrDefault(serverId)?.CensusStopped == true;

    /// <summary>The newest second, or null when it's from before the server last started, or the server has gone idle since.</summary>
    public HistoryPoint? CurrentPoint(string serverId) =>
        Latest(serverId) is { } point && point.Time >= StartedUtc(serverId) && !Idle(serverId) ? point : null;

    /// <summary>The newest census, or null when it's from before the server last started, or the server has stopped counting.</summary>
    public HistoryCensus? CurrentCensus(string serverId) =>
        LatestCensusRow(serverId) is { } census && census.Time >= StartedUtc(serverId) && !CensusStopped(serverId) ? census.Row : null;

    /// <summary>The latest whole total for one list, or nothing when it's from before the server last started, or the server has gone idle since.</summary>
    public List<StoredGroup> CurrentGroups(string serverId, HistoryDimension list)
    {
        DateTime started = StartedUtc(serverId);

        return Idle(serverId) ? [] : LatestGroups(serverId, list).FindAll(row => row.Time >= started);
    }

    /// <summary>When a server last started, in UTC, or zero ticks if that isn't known. This only waits the first time a server's asked about.</summary>
    public DateTime StartedUtc(string serverId)
    {
        if (_newest.TryGetValue(serverId, out Newest? newest))
            return TimeOf(newest.StartedUtcTicks);

        long started = Position(serverId).StartedUtcTicks;
        _newest.TryAdd(serverId, new Newest(null, null, started));
        return TimeOf(started);
    }

    private static bool Covers<T>(List<T> rows, DateTime from, Func<T, DateTime> timeOf) =>
        rows.Count > 0 && timeOf(rows[0]) <= from;

    private static HistoryPoint ToPoint(HistoryRollup row, DateTime started)
    {
        float frames = Math.Max(row.Frames, 1U);

        return new HistoryPoint
        {
            Time = started.AddTicks(row.UnitsSinceStart),
            SimSpeed = (float)row.SimSpeed,
            FrameP50 = row.FrameP50 / 10000f,
            FrameP95 = row.FrameP95 / 10000f,
            FrameP99 = row.FrameP99 / 10000f,
            FrameMax = row.FrameMax / 10000f,
            Gen0 = (int)row.Gen0,
            Gen1 = (int)row.Gen1,
            Gen2 = (int)row.Gen2,
            AllocatedKb = row.AllocatedKb,
            AfterGap = row.AfterGap,
            SentKb = row.SentKb,
            ReceivedKb = row.ReceivedKb,
            StateSyncKb = row.StateSyncKb,
            EventsKb = row.EventsKb,
            ReplicationKb = row.ReplicationKb,
            RpcsIn = row.RpcsIn,
            Seconds = row.WindowUnits / 10_000_000f,
            SimulatedFrames = row.SimulatedFrames,
            Scopes = Advanced(row, ScopesOf(row.ScopeUnits, frames)),
        };
    }

    private static float[] ScopesOf(uint[] units, float frames)
    {
        var scopes = new float[units.Length];

        for (int i = 0; i < scopes.Length; i++)
            scopes[i] = units[i] / frames / 10000f;

        return scopes;
    }

    // A second that didn't measure an Advanced scope holds NaN, so charts show a gap and it is never read as zero.
    private static float[] Advanced(HistoryRollup row, float[] scopes)
    {
        if (HistoryScopes.NotRunning < scopes.Length && !row.NotRunningMeasured)
            scopes[HistoryScopes.NotRunning] = float.NaN;

        if (HistoryScopes.WaitingForCore < scopes.Length && !(row.NotRunningMeasured && row.QueueWaitMeasured))
            scopes[HistoryScopes.WaitingForCore] = float.NaN;

        return scopes;
    }

    private static StoredGroup ToGroup(HistoryGroup row, DateTime started, string name) => new(
        started.AddTicks(row.UnitsSinceStart),
        row.Dimension,
        name,
        row.MainUnits / 10000f,
        row.WorkerUnits / 10000f,
        row.CallsPerFrame,
        row.MaxUnits / 10000f)
    {
        Key = row.Dimension is HistoryDimension.Grids or HistoryDimension.Owners or HistoryDimension.Factions or HistoryDimension.Scripts ? row.Key : 0L,
        BytesPerSecond = row.BytesPerSecond,
        Blocks = row.Blocks,
        Grids = row.Grids,
        AllocKb = row.AllocBytesPerFrame is { } bytes ? bytes / 1024f : null,
    };

    private const int MostUnnamedJumps = 256;

    private void AddJump(ServerHistory server, HistoryGroup row, DateTime started, string? name)
    {
        DateTime time = started.AddTicks(row.UnitsSinceStart);

        if (row.JumpsNotListed > 0U)
        {
            AddMarker(server, new StoredMarker(time, StoredMarkerKind.ThreadJump, ThreadTags.NotListedText(row.JumpsNotListed)));
            return;
        }

        var marker = new StoredMarker(time, StoredMarkerKind.ThreadJump, JumpText(row.JumpedList, row.Key, name, row.JumpFrom, row.JumpTo))
        {
            JumpList = row.JumpedList,
            JumpKey = row.Key,
            JumpFrom = row.JumpFrom,
            JumpTo = row.JumpTo,
        };

        AddMarker(server, marker);

        if (name != null)
            return;

        server.UnnamedJumps.Add(marker);
        if (server.UnnamedJumps.Count > MostUnnamedJumps)
            server.UnnamedJumps.RemoveAt(0);
    }

    // Fills in names that have turned up since, in memory. The file keeps the id, which a restart shows.
    private static void NameJumps(ServerHistory server, Func<HistoryDimension, long, string?> known)
    {
        for (int i = server.UnnamedJumps.Count - 1; i >= 0; i--)
        {
            StoredMarker marker = server.UnnamedJumps[i];
            if (known(marker.JumpList, marker.JumpKey) is not { } name)
                continue;

            server.UnnamedJumps.RemoveAt(i);

            // It's the marker that was added, and a recent one, so it's looked for from the end by identity, not by comparing every field of every marker.
            int at = server.Markers.Count - 1;

            while (at >= 0 && !ReferenceEquals(server.Markers[at], marker))
                at--;

            if (at >= 0)
                server.Markers[at] = marker with { Text = JumpText(marker.JumpList, marker.JumpKey, name, marker.JumpFrom, marker.JumpTo) };
        }
    }

    private static string JumpText(HistoryDimension list, long key, string? name, MonitorThread from, MonitorThread to) =>
        ThreadTags.JumpText(list, name ?? "#" + key.ToString(System.Globalization.CultureInfo.InvariantCulture), from, to);

    private static string DetailName(uint mode) => mode switch
    {
        0U => "off",
        1U => "grouped",
        _ => "everything",
    };

    private static StoredMarker ToMarker(HistoryMarker row, DateTime started)
    {
        DateTime time = started.AddTicks(row.UnitsSinceStart);

        return row.Kind switch
        {
            HistoryMarkerKind.LagTripped => new StoredMarker(time, StoredMarkerKind.Lag, "Lag noticed"),
            HistoryMarkerKind.SaveFailed => new StoredMarker(time, StoredMarkerKind.Save, "World save failed"),
            HistoryMarkerKind.RunStarted => new StoredMarker(time, StoredMarkerKind.Measuring, "Run for " + row.Value + " s"),
            HistoryMarkerKind.DetailChanged => new StoredMarker(time, StoredMarkerKind.Measuring, "Detail set to " + DetailName(row.Value)),
            HistoryMarkerKind.JoinHitch => new StoredMarker(time, StoredMarkerKind.JoinHitch, "Join hitch (" + row.Value + " ms)"),
            _ => new StoredMarker(time, StoredMarkerKind.Save, row.Value > 0U ? "World saved (" + row.Value + " ms)" : "World saved"),
        };
    }

    private void AddPoint(ServerHistory server, HistoryPoint point)
    {
        server.Rate.NoteSimSpeed(point.Time, point.SimSpeed);

        server.Recent.Add(point);
        Trim(server.Recent, point.Time - s_recent, row => row.Time);

        Append(server, "seconds", FileName(point.Time, HourFiles), point, WritePoint);

        Roll(server, server.Minute, point, new DateTime(point.Time.Ticks - (point.Time.Ticks % TimeSpan.TicksPerMinute), DateTimeKind.Utc));
    }

    private void Roll(ServerHistory server, Bucket bucket, HistoryPoint point, DateTime start)
    {
        if (bucket.Count > 0 && start != bucket.Start)
        {
            HistoryPoint finished = bucket.Finish();
            Append(server, "minutes", FileName(finished.Time, DayFiles), finished, WritePoint);
        }

        bucket.Start = start;
        bucket.Add(point);
    }

    private void AddCensus(ServerHistory server, StoredCensus row)
    {
        server.RecentCensus.Add(row);
        Trim(server.RecentCensus, row.Time - s_recentCensus, stored => stored.Time);
        Append(server, "census", FileName(row.Time, DayFiles), row, WriteCensus);
    }

    // Shared rows have names of their own. A type's name comes from the server without the game's prefix, so "Assembler".
    private static string BlockTypeName(HistoryBlockType row, Func<HistoryDimension, long, string> nameOf) =>
        BlockTypeNames.Shared(row.Key) ?? BlockTypeNames.Plain(nameOf(HistoryDimension.BlockCounts, row.Key));

    private void AddBlockType(ServerHistory server, StoredBlockType row)
    {
        // A new pass means the last one is whole. A file keeps one a minute, like players.
        if (row.Time != server.BlockTypePassTime)
        {
            if (server.BlockTypePass.Count > 0)
                server.LatestBlockTypes = server.BlockTypePass;

            server.BlockTypePass = [];
            server.BlockTypePassTime = row.Time;
            server.KeepBlockTypePass = row.Time - server.LastStoredBlockTypes >= s_blockTypeStep;

            if (server.KeepBlockTypePass)
                server.LastStoredBlockTypes = row.Time;
        }

        server.BlockTypePass.Add(row);
        server.RecentBlockTypes.Add(row);
        Trim(server.RecentBlockTypes, row.Time - s_recent, stored => stored.Time);

        if (server.KeepBlockTypePass)
            Append(server, "blocktypes", FileName(row.Time, DayFiles), row, WriteBlockType);
    }

    // Kept as samples at the same times as the lists, so a chart of a list and its rest line up.
    private void AddOther(ServerHistory server, StoredGroup row)
    {
        server.RecentOthers.Add(row);
        Trim(server.RecentOthers, row.Time - s_recent, stored => stored.Time);

        if (server.Rate.Keep(row.Time))
            Append(server, "others", FileName(row.Time, DayFiles), row, WriteOther);
    }

    // The first pass in each stretch of a long range, and every pass in a short one.
    private static List<StoredBlockType> ThinPasses(IEnumerable<StoredBlockType> rows, DateTime from, double step)
    {
        var kept = new List<StoredBlockType>();
        long lastStretch = long.MinValue;
        DateTime keptTime = default;

        foreach (StoredBlockType row in rows)
        {
            if (row.Time != keptTime)
            {
                long stretch = step <= 0d ? row.Time.Ticks : (long)Math.Floor((row.Time - from).TotalSeconds / step);
                if (stretch == lastStretch)
                    continue;

                lastStretch = stretch;
                keptTime = row.Time;
            }

            kept.Add(row);
        }

        return kept;
    }

    private static List<StoredBlockType> FirstPass(IEnumerable<StoredBlockType> rows)
    {
        var first = new List<StoredBlockType>();

        foreach (StoredBlockType row in rows)
        {
            if (first.Count > 0 && row.Time != first[0].Time)
                break;

            first.Add(row);
        }

        return first;
    }

    // Rows of a pass that isn't kept are skipped unread, because a week holds a lot of them.
    private List<StoredBlockType> ReadBlockTypes(ServerHistory server, DateTime from, DateTime to, double step)
    {
        long lastStretch = long.MinValue;
        long keptTicks = 0L;

        if (from <= s_skippedBlockType.Time)
            from = s_skippedBlockType.Time.AddTicks(1L);

        var names = new Names();

        StoredBlockType Read(BinaryReader reader)
        {
            var time = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);

            if (time >= from && time <= to)
            {
                if (time.Ticks == keptTicks)
                    return ReadBlockTypeAfterTime(reader, time, names);

                long stretch = step <= 0d ? time.Ticks : (long)Math.Floor((time - from).TotalSeconds / step);

                if (stretch != lastStretch)
                {
                    lastStretch = stretch;
                    keptTicks = time.Ticks;
                    return ReadBlockTypeAfterTime(reader, time, names);
                }
            }

            SkipString(reader);
            reader.BaseStream.Seek(sizeof(uint), SeekOrigin.Current);
            return s_skippedBlockType;
        }

        return ReadDays(server, "blocktypes", from, to, Read, row => row.Time);
    }

    // Stands for a row that wasn't wanted. Its time is outside any range, so it's never kept.
    private static readonly StoredBlockType s_skippedBlockType = new(DateTime.MinValue, string.Empty, 0U);

    // The day files from a time onwards, in order.
    private List<string> DayFilesFrom(ServerHistory server, string tier, DateTime from, DateTime to)
    {
        var days = new List<string>();
        string folder = Path.Combine(server.Directory, tier);
        if (!Directory.Exists(folder))
            return days;

        string first = FileName(from, DayFiles);
        string last = FileName(to, DayFiles);

        foreach (string path in SortedFiles(folder))
        {
            string name = Path.GetFileNameWithoutExtension(path);

            if (string.CompareOrdinal(name, first) >= 0 && string.CompareOrdinal(name, last) <= 0)
                days.Add(path);
        }

        return days;
    }

    // A folder's history files, in name order, which is time order.
    private string[] SortedFiles(string folder)
    {
        string[] files;

        try
        {
            files = Directory.GetFiles(folder, "*.bin");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A folder that is gone or can't be listed is a gap in the charts, as an unreadable file is.
            ReadFailed(exception);
            return [];
        }

        Array.Sort(files, StringComparer.Ordinal);
        return files;
    }

    private List<StoredBlockType> ReadFirstPass(string path, DateTime from, DateTime to)
    {
        var first = new List<StoredBlockType>();
        var names = new Names();

        try
        {
            // Read synchronously, like every read here, and the reader owns the file and closes it.
            using var reader = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            Stream stream = reader.BaseStream;

            while (stream.Position < stream.Length)
            {
                StoredBlockType row = ReadBlockType(reader, names);

                if (row.Time < from)
                    continue;

                if (row.Time > to || (first.Count > 0 && row.Time != first[0].Time))
                    break;

                first.Add(row);
            }
        }
        catch (EndOfStreamException) when (BeingWritten(path))
        {
            // The newest file is the one being appended to, and a row longer than a buffer can be seen half written.
            // What came before it is good, and the row is there on the next read, so this is neither damage nor news.
        }
        catch (Exception exception) when (exception is EndOfStreamException or InvalidDataException or ArgumentOutOfRangeException or FormatException or OverflowException)
        {
            // A row cut short by a crash. What came before it is still good.
            if (_damagedFiles.TryAdd(path, 0))
                logger.LogWarning("Part of a Monitor history file couldn't be read, so charts have a gap there: {File}.", Path.GetFileName(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ReadFailed(exception);
        }

        return first;
    }

    private void AddGroup(ServerHistory server, StoredGroup row)
    {
        if (row.Dimension == HistoryDimension.Grids)
        {
            if (row.Time != server.LatestGridsTime)
            {
                server.LatestGrids.Clear();
                server.LatestGridsTime = row.Time;
            }

            server.LatestGrids[row.Key] = row;
        }

        // A later total means the last one is whole, which happens when a backlog comes in one batch.
        if (server.PendingSample != default && row.Time != server.PendingSample)
            TellOfSample(server);

        server.RecentGroups.Add(row);
        Trim(server.RecentGroups, row.Time - s_recent, stored => stored.Time);

        if (!server.Rate.Keep(row.Time))
            return;

        server.PendingSample = row.Time;
        Append(server, "groups", FileName(row.Time, DayFiles), row, WriteGroup);

        // In a file of their own, so group files keep the one format they have always had.
        if (row.AllocKb.HasValue)
            Append(server, "allocs", FileName(row.Time, DayFiles), row, WriteAlloc);
    }

    private void AddMarker(ServerHistory server, StoredMarker row)
    {
        server.Markers.Add(row);
        Append(server, "markers", FileName(row.Time, DayFiles), row, WriteMarker);
        MarkerAdded?.Invoke(server.Id, row);
    }

    private void AddPlayers(ServerHistory server, DateTime time, List<StoredPlayer> online, List<HistoryFaction> factions, Func<HistoryDimension, long, string> nameOf)
    {
        if (time - server.LastStoredPlayers < s_playerStep)
            return;

        server.LastStoredPlayers = time;

        // A row without a name says nobody was on.
        List<StoredPlayer> rows = online.Count > 0 ? online : [new StoredPlayer(time, string.Empty, string.Empty, 0U)];

        server.RecentPlayers.AddRange(rows);
        Trim(server.RecentPlayers, time - s_recent, row => row.Time);

        Append(server, PlayersById, FileName(time, DayFiles), rows, static (writer, stored) =>
        {
            foreach (StoredPlayer row in stored)
                WritePlayer(writer, row);
        });

        List<StoredFaction> factionRows = factions
            .ConvertAll(row => new StoredFaction(time, nameOf(HistoryDimension.Factions, row.FactionId), row.Blocks, row.Pcu, row.Grids, row.OnlineMembers) { FactionId = row.FactionId });

        server.RecentFactions.AddRange(factionRows);
        Trim(server.RecentFactions, time - s_recent, row => row.Time);

        Append(server, FactionsById, FileName(time, DayFiles), factionRows, static (writer, stored) =>
        {
            foreach (StoredFaction row in stored)
                WriteFaction(writer, row);
        });
    }

    // The most any list of recent rows holds. A server gives a row a second at most, and a day of those is 86,400, so this is
    // only reached by rows whose times keep them from ever being old, which it keeps from filling the memory.
    private const int MostRecentRows = 250_000;

    internal static void Trim<T>(List<T> rows, DateTime oldest, Func<T, DateTime> timeOf)
    {
        if (rows.Count > MostRecentRows)
            rows.RemoveRange(0, rows.Count - MostRecentRows);

        // Trimming a block at a time keeps this from shifting the whole list on every row.
        if (rows.Count < 2 || timeOf(rows[0]) >= oldest - s_trimSlack)
            return;

        int stale = 0;

        while (stale < rows.Count && timeOf(rows[stale]) < oldest)
            stale++;

        rows.RemoveRange(0, stale);
    }

    private static readonly TimeSpan s_trimSlack = TimeSpan.FromMinutes(5);

    private static List<HistoryPoint> Thin(List<HistoryPoint> points, int maxPoints)
    {
        if (points.Count <= maxPoints)
            return points;

        int stride = (int)Math.Ceiling(points.Count / (double)maxPoints);
        var thinned = new List<HistoryPoint>(maxPoints + 1);

        // Keeps the worst of each stretch, because a dip is what someone is looking for.
        for (int i = 0; i < points.Count; i += stride)
        {
            int end = Math.Min(i + stride, points.Count);
            HistoryPoint worst = points[i];

            for (int j = i + 1; j < end; j++)
            {
                if (points[j].SimSpeed < worst.SimSpeed)
                    worst = points[j];
            }

            thinned.Add(worst);
        }

        return thinned;
    }

    private ServerHistory Server(string serverId)
    {
        if (_servers.TryGetValue(serverId, out ServerHistory? server))
            return server;

        // An earlier version named some server folders differently. They are renamed first, once, so none looks like history nobody owns.
        StateFiles.AdoptLegacyFolders(directory);
        server = new ServerHistory(serverId, Path.Combine(directory, StateFiles.FolderFor(serverId)));
        CollectorPosition? loadedPosition = LoadPosition(server);

        if (loadedPosition == null)
        {
            // Not remembered, so the next call reads it again, and Add stores nothing meanwhile.
            server.PositionUnreadable = true;
            return server;
        }

        server.Position = loadedPosition;
        server.PendingSample = TimeOf(server.Position.PendingSample);
        server.Rate.Restore(TimeOf(server.Position.LastSample), TimeOf(server.Position.SampleBefore), TimeOf(server.Position.LagUntil));

        DateTime now = DateTime.UtcNow;
        server.Markers.AddRange(ReadDays(server, "markers", now - settings.Retention, now, ReadMarker, row => row.Time));

        _servers[serverId] = server;
        return server;
    }

    // These come from a file, and a value that isn't a time must not stop collection.
    private static DateTime TimeOf(long ticks) =>
        ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks ? new DateTime(ticks, DateTimeKind.Utc) : default;

    // Only ever called with the lock held, from Server. Taking it again here keeps that true on its own.
    private CollectorPosition? LoadPosition(ServerHistory server)
    {
        lock (_gate)
        {
            try
            {
                string path = Path.Combine(server.Directory, "position.json");
                return File.Exists(path)
                    ? StateJson.Deserialize<CollectorPosition>(File.ReadAllText(path)) ?? new CollectorPosition()
                    : new CollectorPosition();
            }
            catch (InvalidDataException exception)
            {
                // A file that isn't a position can't ever be read, so it's started over.
                logger.LogWarning(exception, "Monitor could not read where it got to, so it will collect again from the start.");
                return new CollectorPosition();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Might be a moment's lock by another program. Starting over would store everything a second time and write
                // over the true position, so nothing is stored until it can be read.
                if (_failures.Due("position:" + server.Id))
                    logger.LogWarning(exception, "Monitor could not read where it got to, so it keeps its history as it is until it can.");

                return null;
            }
        }
    }

    private void SavePosition(ServerHistory server)
    {
        Guarded(server, () =>
        {
            Directory.CreateDirectory(server.Directory);
            StateFiles.Write(Path.Combine(server.Directory, "position.json"), StateJson.Serialize(server.Position));
        });
    }

    // Only ever called with the lock held, from ServerStarted. Taking it again here keeps that true on its own.
    private ServerRuntime? LoadRuntime(ServerHistory server)
    {
        lock (_gate)
        {
            try
            {
                string path = Path.Combine(server.Directory, "runtime.json");
                return File.Exists(path) ? StateJson.Deserialize<ServerRuntime>(File.ReadAllText(path)) : null;
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "Monitor could not read what this server last started with, so it can't say what changed.");
                return null;
            }
        }
    }

    private void SaveRuntime(ServerHistory server, ServerRuntime runtime)
    {
        Guarded(server, () =>
        {
            Directory.CreateDirectory(server.Directory);
            StateFiles.Write(Path.Combine(server.Directory, "runtime.json"), StateJson.Serialize(runtime));
        });
    }

    // Every write happens with the lock held, so two can't interleave in one file. The callers already hold it, and
    // taking it again here keeps that true on its own.
    // Whether a file was written to a moment ago, so a row cut short in it is more likely still arriving than lost.
    private static bool BeingWritten(string path) => DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < s_beingWritten;

    private static readonly TimeSpan s_beingWritten = TimeSpan.FromSeconds(5);

    // A name with half a character in it is written with a stand-in for that half, so it can't cost the server its row.
    private static readonly System.Text.UTF8Encoding s_rowEncoding = new(false);

    // One row is built here at a time, and every write holds the lock, so a thread's own copy is never used by two rows at once.
    [ThreadStatic]
    private static MemoryStream? t_row;

    [ThreadStatic]
    private static BinaryWriter? t_rowWriter;

    // The row to write is passed in, not captured, so a row costs no closure.
    private void Append<TRow>(ServerHistory server, string tier, string file, TRow row, Action<BinaryWriter, TRow> write)
    {
        try
        {
            lock (_gate)
            {
                if (!server.Tiers.TryGetValue(tier, out TierFile? where))
                {
                    where = new TierFile(Path.Combine(server.Directory, tier));
                    server.Tiers[tier] = where;
                }

                where.Use(file);

                // The row is built first and goes out in one write, so a reader sees all of it or none of it.
                MemoryStream buffer = RowBuffer(out BinaryWriter writer);

                buffer.SetLength(0L);
                write(writer, row);
                writer.Flush();

                if (!where.Created)
                {
                    Directory.CreateDirectory(where.Folder);
                    where.Created = true;
                }

                // No buffer of its own, because the row is already whole and goes to the file in the one call.
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        using var stream = new FileStream(where.Path, FileMode.Append, FileAccess.Write, FileShare.Read, bufferSize: 1);
                        WriteWhole(stream, buffer);
                        break;
                    }
                    catch (DirectoryNotFoundException) when (attempt == 0)
                    {
                        // Taken away since the last row, so it's made again.
                        Directory.CreateDirectory(where.Folder);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            WriteFailed(server.Id, server.Directory, HistoryWork.Write, exception);
        }
    }

    /// <summary>
    /// Writes a row at the end of a file, or none of it. A disk that fills up can take the start of a row, and the next
    /// row would then be read from the middle of this one, and every row after it too.
    /// </summary>
    internal static void WriteWhole(Stream stream, MemoryStream row)
    {
        long end = stream.Length;

        try
        {
            row.WriteTo(stream);
        }
        catch (IOException)
        {
            stream.SetLength(end);
            throw;
        }
    }

    // The buffer each thread builds its row in, made once for the thread.
    private static MemoryStream RowBuffer(out BinaryWriter writer)
    {
        MemoryStream buffer = t_row ??= new MemoryStream();
        writer = t_rowWriter ??= new BinaryWriter(buffer, s_rowEncoding, leaveOpen: true);
        return buffer;
    }



    // What a guarded step was doing, so its error says so.
    private enum HistoryWork
    {
        Write,
        Delete,
        DeleteFolder,
    }

    private void Guarded(ServerHistory server, Action action) => Guarded(server.Id, server.Directory, HistoryWork.Write, action);

    private void Guarded(ServerHistory server, HistoryWork work, Action action) => Guarded(server.Id, server.Directory, work, action);

    private void Guarded(string serverId, string folder, HistoryWork work, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            WriteFailed(serverId, folder, work, exception);
        }
    }

    private void WriteFailed(string serverId, string folder, HistoryWork work, Exception exception)
    {
        // Charts can live without a file. Collection must not stop because a disk filled up.
        if (!_failures.Due(work + ":" + serverId))
            return;

        string name;

        lock (_gate)
            name = _known != null && _known.TryGetValue(serverId, out KnownServer? known) ? known.Name : serverId;

        // Missing history, or old history that stays, is something an admin needs to fix, so this is written whatever
        // the log setting.
        switch (work)
        {
            case HistoryWork.DeleteFolder:
                logger.LogError(exception, "Monitor could not delete an old folder of history, {Folder}. It tries again, and says so again in 10 minutes if it still can't.", folder);
                break;
            case HistoryWork.Delete:
                logger.LogError(exception, "Monitor could not delete old history for {Server} in {Folder}. It tries again, and says so again in 10 minutes if it still can't.", name, folder);
                break;
            default:
                logger.LogError(exception, "Monitor could not write history for {Server} in {Folder}. It tries again, and says so again in 10 minutes if it still can't.", name, folder);
                break;
        }
    }

    // A history file that can't be read leaves a gap in the charts, which an admin needs to know about whatever the log
    // setting, but a disk that fails keeps failing, so it is said only so often.
    private void ReadFailed(Exception exception)
    {
        if (_failures.Due("read"))
            logger.LogError(exception, "Monitor could not read history, so charts have a gap. It says so again in 10 minutes if it still can't.");
    }

    private static void WritePoint(BinaryWriter writer, HistoryPoint point)
    {
        writer.Write(point.Time.Ticks);
        writer.Write(point.SimSpeed);
        writer.Write(point.FrameP50);
        writer.Write(point.FrameP95);
        writer.Write(point.FrameP99);
        writer.Write(point.FrameMax);
        writer.Write(point.Gen0);
        writer.Write(point.Gen1);
        writer.Write(point.Gen2);
        writer.Write(point.AllocatedKb);
        writer.Write(point.AfterGap);
        writer.Write(point.SentKb);
        writer.Write(point.ReceivedKb);
        writer.Write(point.StateSyncKb);
        writer.Write(point.EventsKb);
        writer.Write(point.ReplicationKb);
        writer.Write(point.RpcsIn);
        writer.Write(point.Seconds);
        writer.Write(point.SimulatedFrames);
        writer.Write(point.Scopes.Length);

        foreach (float scope in point.Scopes)
            writer.Write(scope);
    }

    private static HistoryPoint ReadPoint(BinaryReader reader)
    {
        var point = new HistoryPoint
        {
            Time = new DateTime(reader.ReadInt64(), DateTimeKind.Utc),
            SimSpeed = reader.ReadSingle(),
            FrameP50 = reader.ReadSingle(),
            FrameP95 = reader.ReadSingle(),
            FrameP99 = reader.ReadSingle(),
            FrameMax = reader.ReadSingle(),
            Gen0 = reader.ReadInt32(),
            Gen1 = reader.ReadInt32(),
            Gen2 = reader.ReadInt32(),
            AllocatedKb = reader.ReadUInt32(),
            AfterGap = reader.ReadBoolean(),
            SentKb = reader.ReadSingle(),
            ReceivedKb = reader.ReadSingle(),
            StateSyncKb = reader.ReadSingle(),
            EventsKb = reader.ReadSingle(),
            ReplicationKb = reader.ReadSingle(),
            RpcsIn = reader.ReadSingle(),
            Seconds = reader.ReadSingle(),
            SimulatedFrames = reader.ReadUInt32(),
        };

        // Read from a damaged file this could be any number, and it's about to size an array.
        int scopeCount = reader.ReadInt32();
        if (scopeCount is < 0 or > MaxScopesInRow)
            throw new InvalidDataException("This row's length can't be right.");

        var scopes = new float[scopeCount];
        for (int i = 0; i < scopes.Length; i++)
            scopes[i] = reader.ReadSingle();

        point.Scopes = scopes;
        return point;
    }

    private static void WriteCensus(BinaryWriter writer, StoredCensus stored)
    {
        HistoryCensus row = stored.Row;

        writer.Write(stored.Time.Ticks);
        writer.Write(row.Entities);
        writer.Write(row.Grids);
        writer.Write(row.Blocks);
        writer.Write(row.Pcu);
        writer.Write(row.Characters);
        writer.Write(row.FloatingObjects);
        writer.Write(row.Voxels);
        writer.Write(row.KnownPlayers ?? (row.OnlinePlayers | PlayersNotKnown));
        writer.Write(row.Factions);
        writer.Write(row.PingMean);
        writer.Write(row.PingWorst);
        writer.Write(row.PassUnits);
        writer.Write(row.WorkingSetMb);
        writer.Write(row.ManagedMb);
        writer.Write(row.ConcealedGrids);
        writer.Write(row.ConcealedBlocks);
        writer.Write(row.StaticGrids);
        writer.Write(row.Asteroids);
        writer.Write(row.Planets);
        writer.Write(row.CpuPercent);
        writer.Write(row.UnitsSinceStart);
    }

    // Marks a count a cluster node couldn't tell its own part of. No server has this many players.
    private const uint PlayersNotKnown = 0x8000_0000U;

    private static StoredCensus ReadCensus(BinaryReader reader)
    {
        var time = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);

        var row = new HistoryCensus
        {
            Entities = reader.ReadUInt32(),
            Grids = reader.ReadUInt32(),
            Blocks = reader.ReadUInt32(),
            Pcu = reader.ReadUInt32(),
            Characters = reader.ReadUInt32(),
            FloatingObjects = reader.ReadUInt32(),
            Voxels = reader.ReadUInt32(),
            OnlinePlayers = reader.ReadUInt32(),
            Factions = reader.ReadUInt32(),
            PingMean = reader.ReadDouble(),
            PingWorst = reader.ReadUInt32(),
            PassUnits = reader.ReadUInt32(),
            WorkingSetMb = reader.ReadUInt32(),
            ManagedMb = reader.ReadUInt32(),
            ConcealedGrids = reader.ReadUInt32(),
            ConcealedBlocks = reader.ReadUInt32(),
            StaticGrids = reader.ReadUInt32(),
            Asteroids = reader.ReadUInt32(),
            Planets = reader.ReadUInt32(),
            CpuPercent = reader.ReadDouble(),
            UnitsSinceStart = reader.ReadInt64(),
        };

        if ((row.OnlinePlayers & PlayersNotKnown) != 0U)
        {
            row.OnlinePlayers &= ~PlayersNotKnown;
            row.PlayersElsewhere = null;
        }

        return new StoredCensus(time, row);
    }

    private static void WriteBlockType(BinaryWriter writer, StoredBlockType row)
    {
        writer.Write(row.Time.Ticks);
        writer.Write(row.Name);
        writer.Write(row.Blocks);
    }

    private static StoredBlockType ReadBlockType(BinaryReader reader, Names names) =>
        ReadBlockTypeAfterTime(reader, new DateTime(reader.ReadInt64(), DateTimeKind.Utc), names);

    private static StoredBlockType ReadBlockTypeAfterTime(BinaryReader reader, DateTime time, Names names) =>
        new(time, names.Of(reader.ReadString()), reader.ReadUInt32());

    // A row of the rest of a list: its time, its list and its figures. An allocation that wasn't measured is NaN.
    private static void WriteOther(BinaryWriter writer, StoredGroup row)
    {
        writer.Write(row.Time.Ticks);
        writer.Write((uint)row.Dimension);
        writer.Write(row.MainMs);
        writer.Write(row.WorkerMs);
        writer.Write(row.CallsPerFrame);
        writer.Write(row.BytesPerSecond);
        writer.Write(row.AllocKb ?? float.NaN);
    }

    private static StoredGroup ReadOther(BinaryReader reader)
    {
        var time = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
        var dimension = (HistoryDimension)reader.ReadUInt32();
        float main = reader.ReadSingle();
        float worker = reader.ReadSingle();
        float calls = reader.ReadSingle();
        float bytes = reader.ReadSingle();
        float alloc = reader.ReadSingle();

        return new StoredGroup(time, dimension, AllOtherName, main, worker, calls, 0f)
        {
            Key = HistoryGroup.AllOtherKey,
            BytesPerSecond = bytes,
            AllocKb = float.IsNaN(alloc) ? null : alloc,
        };
    }

    private static void WritePlayer(BinaryWriter writer, StoredPlayer row)
    {
        writer.Write(row.Time.Ticks);
        writer.Write(row.Name);
        writer.Write(row.Faction);
        writer.Write(row.PingMs);
        writer.Write(row.SentBytesPerSecond);
        writer.Write(row.ReceivedBytesPerSecond);
        writer.Write(row.RpcsPerSecond);
        writer.Write(row.QueuedBytes);
        WriteId(writer, row.IdentityId);
        WriteId(writer, row.FactionId);
    }

    // An id can be any number, so whether there is one is written too.
    private static void WriteId(BinaryWriter writer, long? id)
    {
        writer.Write(id.HasValue);
        writer.Write(id ?? 0L);
    }

    private static long? ReadId(BinaryReader reader)
    {
        bool known = reader.ReadBoolean();
        long id = reader.ReadInt64();
        return known ? id : null;
    }

    private static StoredPlayer ReadPlayerById(BinaryReader reader, Names names) =>
        ReadPlayer(reader, names) with { IdentityId = ReadId(reader), FactionId = ReadId(reader) };

    private static StoredPlayer ReadPlayer(BinaryReader reader, Names names) => new(
        new DateTime(reader.ReadInt64(), DateTimeKind.Utc),
        names.Of(reader.ReadString()),
        names.Of(reader.ReadString()),
        reader.ReadUInt32())
    {
        SentBytesPerSecond = reader.ReadUInt32(),
        ReceivedBytesPerSecond = reader.ReadUInt32(),
        RpcsPerSecond = reader.ReadUInt32(),
        QueuedBytes = reader.ReadUInt32(),
    };

    private static void WriteFaction(BinaryWriter writer, StoredFaction row)
    {
        writer.Write(row.Time.Ticks);
        writer.Write(row.Name);
        writer.Write(row.Blocks);
        writer.Write(row.Pcu);
        writer.Write(row.Grids);
        writer.Write(row.OnlineMembers);
        WriteId(writer, row.FactionId);
    }

    private static StoredFaction ReadFactionById(BinaryReader reader, Names names) =>
        ReadFaction(reader, names) with { FactionId = ReadId(reader) };

    private static StoredFaction ReadFaction(BinaryReader reader, Names names) => new(
        new DateTime(reader.ReadInt64(), DateTimeKind.Utc),
        names.Of(reader.ReadString()),
        reader.ReadUInt32(),
        reader.ReadUInt32(),
        reader.ReadUInt32(),
        reader.ReadUInt32());

    private static void WriteGroup(BinaryWriter writer, StoredGroup row)
    {
        writer.Write(row.Time.Ticks);
        writer.Write((uint)row.Dimension);
        writer.Write(row.Name);
        writer.Write(row.MainMs);
        writer.Write(row.WorkerMs);
        writer.Write(row.CallsPerFrame);
        writer.Write(row.PeakMs);
        writer.Write(row.Key);
        writer.Write(row.BytesPerSecond);
        writer.Write(row.Blocks);
        writer.Write(row.Grids);
    }

    // A group row carries on after its name with a fixed size.
    private static void SkipGroup(BinaryReader reader)
    {
        SkipString(reader);
        reader.BaseStream.Seek(GroupBytesAfterName, SeekOrigin.Current);
    }

    // A string starts with its length, seven bits at a time.
    private static void SkipString(BinaryReader reader)
    {
        int length = 0;
        int shift = 0;
        byte part;

        do
        {
            // A damaged file can say anything, and a seek backwards would read the same rows for ever.
            if (shift >= 35)
                throw new InvalidDataException("This row's name can't be that long.");

            part = reader.ReadByte();
            length |= (part & 0x7F) << shift;
            shift += 7;
        }
        while ((part & 0x80) != 0);

        if (length < 0)
            throw new InvalidDataException("This row's name can't be that long.");

        reader.BaseStream.Seek(length, SeekOrigin.Current);
    }

    private static StoredGroup ReadGroup(BinaryReader reader, DateTime time, HistoryDimension dimension, Names names) => new(
        time,
        dimension,
        names.Of(reader.ReadString()),
        reader.ReadSingle(),
        reader.ReadSingle(),
        reader.ReadSingle(),
        reader.ReadSingle())
    {
        Key = reader.ReadInt64(),
        BytesPerSecond = reader.ReadSingle(),
        Blocks = reader.ReadUInt32(),
        Grids = reader.ReadUInt32(),
    };

    private static void WriteMarker(BinaryWriter writer, StoredMarker row)
    {
        writer.Write(row.Time.Ticks);
        writer.Write((int)row.Kind);
        writer.Write(row.Text);
    }

    private static StoredMarker ReadMarker(BinaryReader reader) => new(
        new DateTime(reader.ReadInt64(), DateTimeKind.Utc),
        (StoredMarkerKind)reader.ReadInt32(),
        reader.ReadString());

    // What a row of each file takes, to size the list it is read into. A point is its fixed fields and its scopes, and a group is its figures and a name.
    private const int PointBytesBeforeScopes = sizeof(long) + (5 * sizeof(float)) + (3 * sizeof(int)) + sizeof(uint) + sizeof(bool) + (6 * sizeof(float)) + sizeof(float) + sizeof(uint) + sizeof(int);
    private const int TypicalScopesInPoint = HistoryScopes.WaitingForCore + 1;
    private const int PointBytes = PointBytesBeforeScopes + (TypicalScopesInPoint * sizeof(float));
    private const int GroupBytes = sizeof(long) + sizeof(uint) + 1 + 12 + GroupBytesAfterName;

    // Roughly how many lists a total has rows for, so a read of a few of them is not sized for all of them.
    private const int ListsInHistory = 8;

    // The most rows a list is given room for before it has read any, so a file that is wrong can't ask for a lot of memory.
    private const long MostRowsToSizeFor = 4_000_000L;

    private List<HistoryPoint> ReadPoints(ServerHistory server, string tier, DateTime from, DateTime to, string fileFormat) =>
        ReadFiles(server, tier, FileName(from, fileFormat), FileName(to, fileFormat), from, to, ReadPoint, point => point.Time, PointBytes);

    private List<T> ReadDays<T>(ServerHistory server, string tier, DateTime from, DateTime to, Func<BinaryReader, T> read, Func<T, DateTime> timeOf, int rowBytes = 0) =>
        ReadFiles(server, tier, FileName(from, DayFiles), FileName(to, DayFiles), from, to, read, timeOf, rowBytes);

    // The files of a tier that hold a stretch of time, in order. Their names are their times.
    private List<string> FilesBetween(ServerHistory server, string tier, string first, string last)
    {
        var paths = new List<string>();
        string folder = Path.Combine(server.Directory, tier);

        if (!Directory.Exists(folder))
            return paths;

        foreach (string path in SortedFiles(folder))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (string.CompareOrdinal(name, first) >= 0 && string.CompareOrdinal(name, last) <= 0)
                paths.Add(path);
        }

        return paths;
    }

    // Room for about as many rows as the files hold, so a long range doesn't grow its list by doubling, which copies it
    // each time and leaves every smaller copy behind. Rows outside the range, or skipped, only leave some of it unused.
    private static int RoomFor(List<string> paths, int rowBytes)
    {
        if (rowBytes <= 0)
            return 0;

        long bytes = 0L;

        foreach (string path in paths)
        {
            try
            {
                bytes += new FileInfo(path).Length;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Gone since it was listed. It has nothing to add.
            }
        }

        return (int)Math.Min(bytes / rowBytes, MostRowsToSizeFor);
    }

    private List<T> ReadFiles<T>(ServerHistory server, string tier, string first, string last, DateTime from, DateTime to, Func<BinaryReader, T> read, Func<T, DateTime> timeOf, int rowBytes = 0)
    {
        List<string> paths = FilesBetween(server, tier, first, last);
        var rows = new List<T>(RoomFor(paths, rowBytes));

        foreach (string path in paths)
            ReadFile(path, rows, from, to, read, timeOf);

        return InTimeOrder(rows, timeOf);
    }

    // A restarted server's rows can begin before the last of the process it replaced. See ForgetRowsFrom.
    private static List<T> InTimeOrder<T>(List<T> rows, Func<T, DateTime> timeOf)
    {
        for (int at = 1; at < rows.Count; at++)
        {
            if (timeOf(rows[at]) < timeOf(rows[at - 1]))
                return rows.OrderBy(timeOf).ToList();
        }

        return rows;
    }

    private void ReadFile<T>(string path, List<T> rows, DateTime from, DateTime to, Func<BinaryReader, T> read, Func<T, DateTime> timeOf) =>
        ScanFile(path, reader =>
        {
            T row = read(reader);
            DateTime time = timeOf(row);

            if (time >= from && time <= to)
                rows.Add(row);
        });

    // Reads a file a row at a time: the row reader is asked for one row after another until the file ends.
    private void ScanFile(string path, Action<BinaryReader> readRow)
    {
        try
        {
            // Read synchronously, like every read here, and the reader owns the file and closes it.
            using var reader = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            Stream stream = reader.BaseStream;

            while (stream.Position < stream.Length)
                readRow(reader);
        }
        catch (EndOfStreamException) when (BeingWritten(path))
        {
            // The newest file is the one being appended to, and a row longer than a buffer can be seen half written.
            // What came before it is good, and the row is there on the next read, so this is neither damage nor news.
        }
        catch (Exception exception) when (exception is EndOfStreamException or InvalidDataException or ArgumentOutOfRangeException or FormatException or OverflowException)
        {
            // A row cut short by a crash. Everything before it is still good, but anything appended
            // after it no longer lines up, so reading it gives nonsense that fails in any of these ways.
            if (_damagedFiles.TryAdd(path, 0))
                logger.LogWarning("Part of a Monitor history file couldn't be read, so charts have a gap there: {File}.", Path.GetFileName(path));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // Pruned between listing it and opening it. It was old, so there's nothing to show.
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ReadFailed(exception);
        }
    }

    /// <summary>
    /// Every row of every list over a stretch of history, one at a time from the files, with none kept. A long range holds
    /// hundreds of thousands of rows, which nothing that only adds them up needs in memory all at once.
    /// </summary>
    internal void ForEachGroup(string serverId, DateTime from, DateTime to, Action<DateTime, HistoryDimension, long, string, float, float> visit)
    {
        ServerHistory server;

        lock (_gate)
            server = Server(serverId);

        var names = new Names();

        foreach (string path in FilesBetween(server, "groups", FileName(from, DayFiles), FileName(to, DayFiles)))
        {
            ScanFile(path, reader =>
            {
                // The same row as ReadGroup reads, and only what is asked for is passed on.
                var time = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
                var dimension = (HistoryDimension)reader.ReadUInt32();
                string name = names.Of(reader.ReadString());
                float main = reader.ReadSingle();
                float worker = reader.ReadSingle();
                _ = reader.ReadSingle();
                _ = reader.ReadSingle();
                long key = reader.ReadInt64();
                _ = reader.ReadSingle();
                _ = reader.ReadUInt32();
                _ = reader.ReadUInt32();

                if (time >= from && time <= to)
                    visit(time, dimension, key, name, main, worker);
            });
        }
    }

    /// <summary>Names that turn up again and again in a file's rows, held once, so the rows that are kept share one string and the copies read are let go at once.</summary>
    private sealed class Names
    {
        // A file that is all different names can't fill the memory with them.
        private const int Most = 4096;

        private readonly Dictionary<string, string> _held = new(StringComparer.Ordinal);

        public string Of(string name)
        {
            if (_held.TryGetValue(name, out string? held))
                return held;

            if (_held.Count < Most)
                _held[name] = name;

            return name;
        }
    }

    private void PruneIfDue(ServerHistory server)
    {
        DateTime now = DateTime.UtcNow;
        if (now - server.LastPrune < s_pruneEvery)
            return;

        server.LastPrune = now;

        DateTime oldest = now - settings.Retention;
        server.Markers.RemoveAll(marker => marker.Time < oldest);

        Guarded(server, HistoryWork.Delete, () =>
        {
            string oldestDay = FileName(now - settings.Retention, DayFiles);

            Prune(server, "seconds", FileName(now - s_seconds, HourFiles));
            Prune(server, "minutes", oldestDay);
            Prune(server, "census", oldestDay);
            Prune(server, "groups", oldestDay);
            Prune(server, "allocs", oldestDay);
            Prune(server, "others", oldestDay);
            Prune(server, "blocktypes", oldestDay);
            Prune(server, "players", oldestDay);
            Prune(server, "markers", oldestDay);
            Prune(server, "factions", oldestDay);
            Prune(server, PlayersById, oldestDay);
            Prune(server, FactionsById, oldestDay);
        });
    }

    private static void Prune(ServerHistory server, string tier, string oldestToKeep)
    {
        string folder = Path.Combine(server.Directory, tier);
        if (!Directory.Exists(folder))
            return;

        foreach (string path in Directory.GetFiles(folder, "*.bin"))
        {
            if (string.CompareOrdinal(Path.GetFileNameWithoutExtension(path), oldestToKeep) < 0)
                File.Delete(path);
        }
    }
}
