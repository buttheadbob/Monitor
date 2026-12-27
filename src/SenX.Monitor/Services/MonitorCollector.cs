#nullable enable
using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Hosting;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// Pulls history from every connected server every 30 seconds, whether or not anyone is watching, so
/// the charts have no holes. A server someone is looking at gets pulled every second. The worker
/// never depends on this: if it stops, the worker's rings overwrite themselves and history shows a gap.
/// </summary>
public sealed class MonitorCollector(
    IMonitorServers servers,
    HistoryStore store,
    MonitorIncidents incidents,
    MonitorRuns runs,
    MonitorSettings settings,
    IMonitorLogger logger) : BackgroundService
{
    private static readonly TimeSpan s_tick = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_period = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_faultLogEvery = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan s_watching = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_quietPruneEvery = TimeSpan.FromHours(1);

    // A backlog comes in pieces. This stops one server taking over if something goes wrong.
    private const int MaxBatchesPerPull = 500;

    // No more history is asked for after this long, so a server that always has more to send can't keep the others waiting.
    // What it hasn't sent yet is asked for at the next pull, from where this one reached. One that has gone silent costs
    // a single unanswered request, which Quasar's adapter gives up on after 10 seconds.
    private static readonly TimeSpan s_mostPullTime = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<string, DateTime> _nextPull = new(StringComparer.Ordinal);
    private DateTime _nextQuietPrune;
    private DateTime _nextFaultLog;
    private readonly ConcurrentDictionary<string, DateTime> _watched = new(StringComparer.Ordinal);

    // Each name, when the server was last asked for it, and whether a restart since means it has to be asked again.
    private readonly ConcurrentDictionary<(string Server, HistoryDimension Kind, long Key), KnownName> _names = new();

    private readonly record struct KnownName(string Name, DateTime Asked, bool AskAgain = false);

    // The server goes on working on a request this side has given up on, for up to 30 seconds. Asking again before that would
    // only pile more on it, and it answers just a few at a time, for all of its plugins.
    private static readonly TimeSpan s_afterNoNames = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, DateTime> _notBefore = new(StringComparer.Ordinal);

    // A name that can change is asked for again and again while history mentions it. One the server hasn't been asked for
    // in this long, while it was asked for others, is forgotten, so names don't pile up.
    private static readonly TimeSpan s_namesLast = TimeSpan.FromDays(1);

    private readonly ConcurrentDictionary<string, string> _problems = new(StringComparer.Ordinal);

    // A healthy server's figures are never older than this, as it's pulled every 30 seconds.
    private static readonly TimeSpan s_figuresLast = TimeSpan.FromSeconds(45);

    // Which process each history's newest figures came from, by the id requests go to, and when. The id is empty once that
    // process has gone.
    private readonly ConcurrentDictionary<string, (string From, DateTime At)> _figuresFrom = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> _startsNoted = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (long Started, long Version)> _triggersSent = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _allocsUnavailable = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _notRunningUnavailable = new(StringComparer.Ordinal);

    /// <summary>Says a page is showing this server, so it should stay fresh.</summary>
    public void Watch(string serverId) => _watched[serverId] = DateTime.UtcNow;

    /// <summary>Why the last pull failed, if it did. Usually the worker isn't installed on that server.</summary>
    public string? Problem(string serverId) => _problems.GetValueOrDefault(serverId);

    /// <summary>
    /// True when a server's newest figures say nothing about now: it's back and hasn't sent any since it went away, or
    /// reading it keeps failing, which <see cref="Problem"/> explains. A cluster gives a lost node's grids to other nodes
    /// at once, so its old figures would count them twice.
    /// </summary>
    public bool OutOfDate(MonitorServer server) =>
        _figuresFrom.TryGetValue(server.HistoryId, out (string From, DateTime At) figures)
            ? !string.Equals(figures.From, server.Id, StringComparison.Ordinal)
                || (_problems.ContainsKey(server.HistoryId) && DateTime.UtcNow - figures.At > s_figuresLast)
            // Never read since this host started, so what there is was read back from disk.
            : _problems.ContainsKey(server.HistoryId);

    internal void NoteFigures(MonitorServer server) => NoteFigures(server, DateTime.UtcNow);

    internal void NoteFigures(MonitorServer server, DateTime at) => _figuresFrom[server.HistoryId] = (server.Id, at);

    internal void NoteGone(IReadOnlyList<MonitorServer> connected)
    {
        foreach (string history in _figuresFrom.Keys)
        {
            if (!connected.Any(server => string.Equals(server.HistoryId, history, StringComparison.Ordinal)))
                _figuresFrom[history] = (string.Empty, default);
        }
    }

    /// <summary>
    /// True when the server's .NET version can't count the bytes each thread allocates, so "Who allocates" shows as
    /// not available there. False until the server has said, and for older workers, which don't say.
    /// </summary>
    public bool AllocationsUnavailable(string serverId) => _allocsUnavailable.GetValueOrDefault(serverId);

    internal void NoteAllocationsUnavailable(string serverId, bool unavailable) => _allocsUnavailable[serverId] = unavailable;

    /// <summary>
    /// True when nothing on the server can read the game thread's CPU time, so "Not running" shows as not available
    /// there. False until the server has said, and for older workers, which don't say.
    /// </summary>
    public bool NotRunningUnavailable(string serverId) => _notRunningUnavailable.GetValueOrDefault(serverId);

    internal void NoteNotRunningUnavailable(string serverId, bool unavailable) => _notRunningUnavailable[serverId] = unavailable;

    /// <summary>The name of something in history, once it's known.</summary>
    public string? NameOf(string serverId, HistoryDimension kind, long key) =>
        _names.TryGetValue((serverId, kind, key), out KnownName known) ? known.Name : null;

    /// <summary>
    /// How old a name gets before the server is asked for it again, because grids, players, factions and scripts can be
    /// renamed. A test shortens it.
    /// </summary>
    internal TimeSpan AskNamesAgainAfter { get; set; } = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The saved runs' list is read once, here, so no page or plugin waits for the disk to list them.
        runs.StartIndexing();

        using var timer = new PeriodicTimer(s_tick);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await CollectDueAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    // A background service that throws stops all of Quasar, and that's far worse than a gap in history.
                    // History not being collected is something an admin needs to know, so this is written whatever the
                    // log setting, and only so often.
                    if (DateTime.UtcNow >= _nextFaultLog)
                    {
                        _nextFaultLog = DateTime.UtcNow + s_faultLogEvery;
                        logger.LogError(exception, "Monitor's collection failed, and it will try again.");
                    }
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
        finally
        {
            // An open incident is only written every so often, and its latest figures shouldn't go with the process.
            incidents.SaveOpen();
        }
    }

    // One pass of the collector: pulls every server that's due. It runs on the host's background service, never on a
    // game thread, and talks to each server over the network.
    private async Task CollectDueAsync(CancellationToken stoppingToken)
    {
        DateTime now = DateTime.UtcNow;

        // Lost settings can turn alerts off, so this is written whatever the log setting.
        if (settings.TakeProblem() is { } problem)
            logger.LogError("{Problem}", problem);

        if (now >= _nextQuietPrune)
        {
            _nextQuietPrune = now + s_quietPruneEvery;
            Prune();
        }

        IReadOnlyList<MonitorServer> connected = servers.Connected();
        NoteGone(connected);

        foreach (MonitorServer server in connected)
        {
            if (!Due(server.HistoryId, now))
                continue;

            try
            {
                await PullAsync(server, stoppingToken).ConfigureAwait(false);
                _problems.TryRemove(server.HistoryId, out _);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                // One server failing must not stop the others being collected.
                _problems[server.HistoryId] = exception.Message;

                if (logger.IsEnabled(MonitorLogLevel.Debug))
                    logger.LogDebug(exception, "Monitor could not pull history from {Server}.", server.Name);
            }
        }
    }

    // Retention can't wait for someone to open a tab, because these hold player names and positions.
    private void Prune()
    {
        foreach (string removed in store.PruneQuietServers())
        {
            incidents.Forget(removed);
            _figuresFrom.TryRemove(removed, out _);
            _notBefore.TryRemove(removed, out _);
            runs.Forget(removed);
            ForgetNames(removed);
        }

        ForgetOldNames(s_namesLast);

        // After that, because a server it removed has nothing left to prune.
        foreach (KnownServer server in store.KnownServers())
        {
            try
            {
                runs.Prune(server.Id);
                incidents.Prune(server.Id);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // One server's folder shouldn't make the rest wait another hour.
                logger.LogWarning(exception, "Monitor could not clear old runs and incidents for {Server}.", server.Name);
            }
        }
    }

    internal bool Due(string serverId, DateTime now)
    {
        if (_notBefore.TryGetValue(serverId, out DateTime notBefore) && now < notBefore)
            return false;

        bool watched = _watched.TryGetValue(serverId, out DateTime seen) && now - seen < s_watching;
        if (!watched && now < _nextPull.GetValueOrDefault(serverId))
            return false;

        _nextPull[serverId] = now + s_period;
        return true;
    }

    internal async Task PullAsync(MonitorServer server, CancellationToken cancellationToken)
    {
        string history = server.HistoryId;
        store.NoteServer(server);

        DateTime pullEnds = DateTime.UtcNow + s_mostPullTime;

        for (int batchNumber = 0; batchNumber < MaxBatchesPerPull; batchNumber++)
        {
            if (batchNumber > 0 && DateTime.UtcNow > pullEnds)
                return;

            CollectorPosition position = store.Position(history);

            var request = new HistoryPullRequest
            {
                FromRollup = position.NextRollup,
                FromCensus = position.NextCensus,
                FromGroups = position.NextGroups,
                FromDetail = position.NextDetail,
                FromMarkers = position.NextMarkers,
                FromBlockTypes = position.NextBlockTypes,
            };

            byte[] bytes = await servers.PullHistoryAsync(server.Id, request, cancellationToken).ConfigureAwait(false);
            HistoryBatch batch = HistoryReader.Read(bytes) ?? throw new InvalidDataException("This server's Monitor is a different version.");

            // The world is still loading, so there's nothing yet, and no start to compare with the last one.
            if (batch.StartedUtcTicks == 0L)
            {
                if (_figuresFrom.ContainsKey(history))
                    _figuresFrom[history] = (string.Empty, default);

                return;
            }

            // A restart or a replaced cluster node. Sequence numbers started again, and type keys now mean something else.
            if (position.StartedUtcTicks != 0L && batch.StartedUtcTicks != position.StartedUtcTicks)
            {
                ForgetProcessKeys(history);
                runs.ForgetRuns(history);
                store.Restart(history, batch.StartedUtcTicks);
                incidents.ServerRestarted(history, batch.StartedUtcTicks);
                continue;
            }

            // Before anything reads a row's time, so one that can't be a time is never turned into one.
            store.DropImpossibleRows(history, batch);
            BatchOrder.HoldEarlyMarkers(batch);

            await ResolveNamesAsync(server, batch, cancellationToken).ConfigureAwait(false);
            // Not stored, so nothing here acts on it, and the next pull asks again from the same place.
            if (!store.Add(history, batch, (kind, key) => NameOf(history, kind, key) ?? key.ToString(CultureInfo.InvariantCulture), (kind, key) => NameOf(history, kind, key)))
                return;

            NoteFigures(server);
            incidents.Apply(history, batch);

            NoteRuns(history, batch);

            await runs.CollectFinishedRunsAsync(server, cancellationToken).ConfigureAwait(false);

            if (_startsNoted.GetValueOrDefault(history) != batch.StartedUtcTicks)
                await NoteStartAsync(server, batch.StartedUtcTicks, cancellationToken).ConfigureAwait(false);

            if (batch.NextRollup >= batch.RollupHead && batch.NextCensus >= batch.CensusHead
                && batch.NextGroups >= batch.GroupHead && batch.NextMarkers >= batch.MarkerHead && batch.NextBlockTypes >= batch.BlockTypeHead)
            {
                await SendTriggersAsync(server, batch.StartedUtcTicks, cancellationToken).ConfigureAwait(false);
                await incidents.CollectEvidenceAsync(server, batch.StartedUtcTicks, cancellationToken, run => runs.SaveLagRun(history, run)).ConfigureAwait(false);
                return;
            }

            // More is said to be waiting, yet this batch carried nothing and moved nothing. Asking again would only repeat
            // until the limit, so the next pull tries instead.
            CollectorPosition moved = store.Position(history);

            if (moved.NextRollup == position.NextRollup && moved.NextCensus == position.NextCensus && moved.NextGroups == position.NextGroups
                && moved.NextMarkers == position.NextMarkers && moved.NextBlockTypes == position.NextBlockTypes && moved.NextDetail == position.NextDetail
                && moved.StartedUtcTicks == position.StartedUtcTicks
                && batch.Rollups.Count + batch.Census.Count + batch.Groups.Count + batch.Markers.Count + batch.BlockTypes.Count == 0)
            {
                return;
            }
        }
    }

    // What the batch's markers say about runs: a lag trip's, then each start, then each finish, in that order.
    private void NoteRuns(string history, HistoryBatch batch)
    {
        List<HistoryMarker> markers = batch.Markers;

        for (int index = 0; index < markers.Count; index++)
        {
            if (markers[index].Kind == HistoryMarkerKind.LagTripped)
            {
                runs.NoteTriggeredRun(history, TimeSpan.FromSeconds(settings.Triggers.RunSeconds));
                break;
            }
        }

        for (int index = 0; index < markers.Count; index++)
        {
            HistoryMarker marker = markers[index];

            if (marker.Kind == HistoryMarkerKind.RunStarted)
                runs.NoteRunStarted(history, new DateTime(batch.StartedUtcTicks + marker.UnitsSinceStart, DateTimeKind.Utc), (int)marker.Value);
        }

        for (int index = 0; index < markers.Count; index++)
        {
            HistoryMarker marker = markers[index];

            if (marker.Kind == HistoryMarkerKind.RunFinished)
                runs.NoteRunFinished(history, marker.Value);
        }
    }

    // A restarted worker goes back to its defaults, so it needs telling again as well as when they change.
    private async Task SendTriggersAsync(MonitorServer server, long startedUtcTicks, CancellationToken cancellationToken)
    {
        (long, long) wanted = (startedUtcTicks, settings.TriggersVersion);

        if (_triggersSent.TryGetValue(server.HistoryId, out (long, long) sent) && sent == wanted)
            return;

        await servers.SetTriggersAsync(server.Id, settings.Triggers, cancellationToken).ConfigureAwait(false);
        _triggersSent[server.HistoryId] = wanted;
    }

    // A server only knows what it's running, so saying what changed takes comparing it with last time.
    private async Task NoteStartAsync(MonitorServer server, long startedUtcTicks, CancellationToken cancellationToken)
    {
        RuntimeInfoResponse info = await servers.RuntimeInfoAsync(server.Id, cancellationToken).ConfigureAwait(false);
        NoteAllocationsUnavailable(server.HistoryId, info.AllocationsUnavailable);
        NoteNotRunningUnavailable(server.HistoryId, info.NotRunningUnavailable);

        // A server still starting up hasn't read them yet, and the next pull asks again.
        if (info.Plugins == null || info.Mods == null)
            return;

        // An older worker, or a preview, sends no latency mode, and a trailing comma would look like a cut-off word.
        string gcMode = (info.ServerGc ? "Server" : "Workstation") + (string.IsNullOrEmpty(info.GcLatencyMode) ? string.Empty : ", " + info.GcLatencyMode);
        store.ServerStarted(server.HistoryId, startedUtcTicks, info.Plugins, info.Mods, gcMode);
        _startsNoted[server.HistoryId] = startedUtcTicks;
    }

    // These keep their ids through a restart, and can be renamed. Any other key means something only to its own process, and
    // its name never changes there.
    private static bool CanBeRenamed(HistoryDimension kind) =>
        kind is HistoryDimension.Grids or HistoryDimension.Owners or HistoryDimension.Factions or HistoryDimension.Scripts;

    // After a restart. A name that may have changed meanwhile is asked for again the next time history mentions it, and is
    // kept until then.
    private void ForgetProcessKeys(string serverId)
    {
        foreach (KeyValuePair<(string Server, HistoryDimension Kind, long Key), KnownName> known in _names)
        {
            if (known.Key.Server != serverId)
                continue;

            if (CanBeRenamed(known.Key.Kind))
                _names[known.Key] = known.Value with { AskAgain = true };
            else
                _names.TryRemove(known.Key, out _);
        }
    }

    private void ForgetNames(string serverId)
    {
        foreach ((string Server, HistoryDimension Kind, long Key) key in _names.Keys)
        {
            if (key.Server == serverId)
                _names.TryRemove(key, out _);
        }
    }

    // Measured from the last time each server was asked for any name, so a server that's away keeps its names.
    internal void ForgetOldNames(TimeSpan after)
    {
        var lastAsked = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        foreach (KeyValuePair<(string Server, HistoryDimension Kind, long Key), KnownName> known in _names)
        {
            if (!lastAsked.TryGetValue(known.Key.Server, out DateTime last) || known.Value.Asked > last)
                lastAsked[known.Key.Server] = known.Value.Asked;
        }

        foreach (KeyValuePair<(string Server, HistoryDimension Kind, long Key), KnownName> known in _names)
        {
            if (CanBeRenamed(known.Key.Kind) && lastAsked.TryGetValue(known.Key.Server, out DateTime last) && last - known.Value.Asked > after)
                _names.TryRemove(known.Key, out _);
        }
    }

    private async Task ResolveNamesAsync(MonitorServer server, HistoryBatch batch, CancellationToken cancellationToken)
    {
        string history = server.HistoryId;
        DateTime now = DateTime.UtcNow;
        var missing = new Dictionary<(HistoryDimension Kind, long Key), IdentityQuery>();
        var old = new Dictionary<(HistoryDimension Kind, long Key), IdentityQuery>();

        void Need(HistoryDimension kind, long key, long representative)
        {
            if (!_names.TryGetValue((history, kind, key), out KnownName known))
                missing[(kind, key)] = new IdentityQuery { Kind = kind, Key = key, Representative = representative };
            else if (CanBeRenamed(kind) && (known.AskAgain || now - known.Asked >= AskNamesAgainAfter))
                old[(kind, key)] = new IdentityQuery { Kind = kind, Key = key, Representative = representative };
        }

        // Thread jumps aren't asked about. They cover every object, and the server answers on its game thread, so
        // they take names already known, from this total's own rows or before, and the store fills the rest in later.
        // The rest of a list has a name of its own, and so do the census's shared block type rows.
        foreach (HistoryGroup row in batch.Groups)
        {
            if (row.Dimension != HistoryDimension.ThreadJumps && !row.IsAllOther)
                Need(row.Dimension, row.Key, row.Representative);
        }

        foreach (HistoryBlockType row in batch.BlockTypes)
        {
            if (!row.IsShared)
                Need(HistoryDimension.BlockCounts, row.Key, 0L);
        }

        foreach (HistoryPlayer player in batch.Players)
        {
            Need(HistoryDimension.Owners, player.IdentityId, 0L);
            Need(HistoryDimension.Factions, player.FactionId, 0L);
        }

        foreach (HistoryFaction faction in batch.Factions)
            Need(HistoryDimension.Factions, faction.FactionId, 0L);

        await AskNamesAsync(server, missing.Values, now, cancellationToken).ConfigureAwait(false);

        if (old.Count == 0)
            return;

        // Marked before asking, so a server that can't answer is asked again after the usual wait, not at every pull.
        foreach ((HistoryDimension kind, long key) in old.Keys)
        {
            if (_names.TryGetValue((history, kind, key), out KnownName known))
                _names[(history, kind, key)] = known with { Asked = now, AskAgain = false };
        }

        try
        {
            await AskNamesAsync(server, old.Values, now, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // These all have a name already, so history is stored under it and nothing is lost.
            if (logger.IsEnabled(MonitorLogLevel.Debug))
                logger.LogDebug(exception, "Monitor could not check for new names on {Server}.", server.Name);
        }
    }

    private async Task AskNamesAsync(MonitorServer server, IEnumerable<IdentityQuery> wanted, DateTime now, CancellationToken cancellationToken)
    {
        string history = server.HistoryId;

        foreach (IdentityQuery[] queries in wanted.Chunk(MonitorProtocol.MaxIdentityQueries))
        {
            IdentityResponse response;

            try
            {
                response = await servers.LookUpAsync(server.Id, new IdentityRequest { Queries = [.. queries] }, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is TimeoutException or InvalidOperationException)
            {
                _notBefore[history] = DateTime.UtcNow + s_afterNoNames;
                throw;
            }

            foreach (IdentityAnswer answer in response.Answers)
            {
                // Something removed since has no name any more, and the one it had says more. That goes for one its owner
                // named just like that too, because nothing tells the two apart.
                if (_names.TryGetValue((history, answer.Kind, answer.Key), out KnownName had) && IsPlaceholder(answer, had.Name))
                {
                    _names[(history, answer.Kind, answer.Key)] = had with { Asked = now };
                    continue;
                }

                // A block type's name goes without the game's prefix, worked out once here, so every row of that type shares the one string.
                string name = answer.Kind == HistoryDimension.BlockCounts && answer.Name is { } typeName ? BlockTypeNames.Plain(typeName) : answer.Name;
                _names[(history, answer.Kind, answer.Key)] = new KnownName(CanBeRenamed(answer.Kind) ? GameNames.Short(name) : name, now);
            }
        }
    }

    // What a server answers for something it can't find any more. The words are LagReport.NameFor's, in the worker.
    internal static bool IsPlaceholder(IdentityAnswer answer, string had)
    {
        string id = answer.Key.ToString(CultureInfo.InvariantCulture);

        return answer.Kind switch
        {
            HistoryDimension.Grids => answer.Name == "(removed grid " + id + ")" || answer.Name == had + " (removed)",
            HistoryDimension.Owners => answer.Name == "(identity " + id + ")",
            HistoryDimension.Factions => answer.Name == "(faction " + id + ")",
            HistoryDimension.Scripts => answer.Name == "(removed programmable block)",
            _ => false,
        };
    }
}
