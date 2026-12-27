#nullable enable
using System.Collections.Concurrent;
using System.Globalization;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>One lag trip's evidence. No report yet means the worker is still gathering it.</summary>
public sealed class IncidentEvidence
{
    public long WorkerId { get; set; }

    public long WorkerStartedUtcTicks { get; set; }

    public DateTime Time { get; set; }

    public IncidentResultResponse? Report { get; set; }

    /// <summary>Why this will never have a report.</summary>
    public string? Lost { get; set; }
}

/// <summary>A stretch of lag: when it began, when it ended, how bad it got, and what caused it.</summary>
public sealed class StoredIncident
{
    public string Id { get; set; } = string.Empty;

    public DateTime Opened { get; set; }

    public DateTime? Closed { get; set; }

    /// <summary>Whether it recovered or the server restarted. Empty while it's open.</summary>
    public string ClosedBy { get; set; } = string.Empty;

    public double LowestSim { get; set; } = 1d;

    public double WorstFrameMs { get; set; }

    /// <summary>What looked unusual against this server's normal when it opened.</summary>
    public List<string> Unusual { get; set; } = [];

    /// <summary>
    /// What most likely set it off, from the seconds just before: one of "SimSpeed", "FrameTime" or "Spike", or empty when
    /// that couldn't be told. The evidence says for sure once it arrives.
    /// </summary>
    public string Trigger { get; set; } = string.Empty;

    /// <summary>The sim speed, frame p95 or frame time that set it off, as far as the seconds before it show. Null if unknown.</summary>
    public double? NoticedValue { get; set; }

    /// <summary>What counted as lag when it opened, so its words don't change when the settings do. Zero in incidents saved before these were kept.</summary>
    public double SimBelow { get; set; }

    public double RecoverAbove { get; set; }

    public double FrameP95AboveMs { get; set; }

    public double SpikeMs { get; set; }

    public int Seconds { get; set; }

    public int RunSeconds { get; set; }

    /// <summary>Lag that outlasts the worker's cooldown trips again, so one incident can hold several.</summary>
    public List<IncidentEvidence> Evidence { get; set; } = [];
}

/// <summary>An incident in a list, without its evidence.</summary>
public sealed record IncidentInfo(string Id, DateTime Opened, DateTime? Closed, string ClosedBy, double LowestSim, double WorstFrameMs, string Reason)
{
    public TimeSpan? Length => Closed - Opened;
}

/// <summary>
/// Turns the worker's lag trips into incidents. One opens at a trip, gathers the evidence, and closes
/// once the server has stayed healthy for a while, so a brief recovery in the middle of lag doesn't
/// split it in two. Incidents are kept for as long as the retention setting says. A failure here never
/// stops history being collected.
/// </summary>
public sealed class MonitorIncidents(IMonitorServers servers, string directory, MonitorSettings settings, MonitorBaselines baselines, IMonitorLogger logger)
{
    /// <summary>Raised when an incident opens or closes, with its server. Listeners mustn't wait, because this is under a lock.</summary>
    public event Action<string, IncidentInfo>? Changed;

    /// <summary>
    /// Raised when a piece of an incident's evidence is settled, with its server, its id and which piece: it arrived, it
    /// failed, or it was lost.
    /// </summary>
    public event Action<string, string, int>? EvidenceArrived;

    /// <summary>What an incident Quasar never saw end is closed with, because Quasar was down when it did.</summary>
    public const string EndNotSeen = "End not seen (Quasar was down)";

    public const string Recovered = "Recovered";

    public const string EndedByRestart = "Server restarted";

    /// <summary>What an incident on a cluster node is closed with when the node has no part of the world left to run.</summary>
    public const string EndedIdle = "Node went idle";

    private const string IdFormat = "yyyyMMdd-HHmmss";
    private const int MostEvidence = 32;


    private static readonly TimeSpan s_recovery = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan s_saveOpenEvery = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_giveUp = TimeSpan.FromMinutes(10);

    // The longest hold time is 600 s, so this keeps enough seconds to tell what set off any trip.
    private static readonly TimeSpan s_recentRows = TimeSpan.FromSeconds(660);

    // Seconds that follow each other can be a little apart, by the frame that ended the first.
    private static readonly TimeSpan s_betweenSeconds = TimeSpan.FromSeconds(1);

    private readonly object _gate = new();
    private readonly FailureNotes _saveFailures = new(TimeSpan.FromMinutes(10));
    private readonly Dictionary<string, ServerState> _servers = new(StringComparer.Ordinal);

    // A copy of what's open, because saving happens under the lock and this gets read from places that mustn't wait.
    private readonly ConcurrentDictionary<string, DateTime?> _openSince = new(StringComparer.Ordinal);

    private sealed class ServerState(string folder)
    {
        public string Folder { get; } = folder;

        public List<StoredIncident> Incidents { get; } = [];

        public StoredIncident? Open { get; set; }

        public DateTime? FirstGood { get; set; }

        public DateTime NextSave { get; set; }

        /// <summary>The latest seconds, to tell what a trip was. A pull can end just before the trip it brings.</summary>
        public List<RecentSecond> Recent { get; } = [];

        /// <summary>
        /// What has come and waits for something from before it. Only in memory: a trip is never here while it can still be
        /// asked for again (see <see cref="BatchOrder"/>), and a Quasar that restarts loses only seconds, which it has stored.
        /// </summary>
        public List<Happening> Waiting { get; } = [];
    }

    // In the order they count in at the same time: a trip comes from the second just before it.
    private enum Happened
    {
        Second,
        Trip,
        Idle,
    }

    private readonly record struct Happening(DateTime Time, Happened What, RecentSecond Second = default, uint WorkerId = 0U, long WorkerStartedUtcTicks = 0L);

    /// <summary>What an incident needs of a second, which is far less than the whole row. Seconds are kept for 11 minutes, so the rest would add up.</summary>
    internal readonly record struct RecentSecond(DateTime Time, TimeSpan Length, double SimSpeed, uint FrameP95, uint FrameMax)
    {
        public RecentSecond(DateTime time, HistoryRollup row)
            : this(time, TimeSpan.FromTicks(row.WindowUnits), row.SimSpeed, row.FrameP95, row.FrameMax)
        {
        }
    }

    /// <summary>
    /// Takes a batch of history: trips open incidents, and healthy seconds close them. Everything counts in the order it
    /// happened, whatever order it came in. A backlog brings its seconds first and its trips last, and two stretches of
    /// lag with a healthy hour between them would otherwise look like one.
    /// </summary>
    public void Apply(string serverId, HistoryBatch batch)
    {
        var started = new DateTime(batch.StartedUtcTicks, DateTimeKind.Utc);
        TriggerSettings limits = settings.Triggers;

        lock (_gate)
        {
            ServerState state = StateOf(serverId);

            foreach (HistoryRollup row in batch.Rollups)
            {
                DateTime time = started.AddTicks(row.UnitsSinceStart);
                state.Waiting.Add(new Happening(time, Happened.Second, new RecentSecond(time, row)));
            }

            foreach (HistoryMarker marker in batch.Markers)
            {
                if (marker.Kind == HistoryMarkerKind.LagTripped)
                    state.Waiting.Add(new Happening(started.AddTicks(marker.UnitsSinceStart), Happened.Trip, WorkerId: marker.Value, WorkerStartedUtcTicks: batch.StartedUtcTicks));
            }

            // An idle node sends no seconds, so it would never be seen to recover.
            foreach (HistoryCensus census in batch.Census)
            {
                if (census.NothingToRun)
                    state.Waiting.Add(new Happening(started.AddTicks(census.UnitsSinceStart), Happened.Idle));
            }

            long whole = BatchOrder.WholeUntil(batch);
            bool changed = Take(serverId, state, whole == long.MaxValue ? DateTime.MaxValue : started.AddTicks(whole), limits, out bool tripped);

            // Every row counts as a change while one's open, and writing all of it each pull would cost the most
            // during the worst lag, which on Torch is in the game's own process.
            DateTime now = DateTime.UtcNow;

            if (changed && state.Open != null && (tripped || now >= state.NextSave))
            {
                state.NextSave = now + s_saveOpenEvery;
                Save(state, state.Open);
            }
        }
    }

    // Everything up to a time, in the order it happened. True when the open incident may have changed.
    private bool Take(string serverId, ServerState state, DateTime until, TriggerSettings limits, out bool tripped)
    {
        bool changed = false;
        tripped = false;

        if (state.Waiting.Count == 0)
            return false;

        List<Happening> due = state.Waiting.Where(happening => happening.Time <= until).OrderBy(happening => happening.Time).ThenBy(happening => happening.What).ToList();
        state.Waiting.RemoveAll(happening => happening.Time <= until);

        foreach (Happening happening in due)
        {
            switch (happening.What)
            {
                case Happened.Second:
                    state.Recent.Add(happening.Second);
                    changed |= Second(serverId, state, happening.Second, limits);
                    break;
                case Happened.Trip:
                    Trip(serverId, state, happening.Time, happening.WorkerId, happening.WorkerStartedUtcTicks, limits);
                    changed = true;
                    tripped = true;
                    break;
                case Happened.Idle when state.Open is { } open && happening.Time >= open.Opened:
                    Close(serverId, state, open, happening.Time, EndedIdle);
                    break;
            }
        }

        if (state.Recent.Count > 0)
        {
            DateTime oldest = state.Recent[state.Recent.Count - 1].Time - s_recentRows;
            state.Recent.RemoveAll(second => second.Time < oldest);
        }

        return changed;
    }

    /// <summary>A restarted server's incident is over, whatever state it was in.</summary>
    public void ServerRestarted(string serverId, long startedUtcTicks)
    {
        lock (_gate)
        {
            ServerState state = StateOf(serverId);
            var started = new DateTime(startedUtcTicks, DateTimeKind.Utc);

            // What it still waited for can't come any more.
            Take(serverId, state, DateTime.MaxValue, settings.Triggers, out _);

            // A replacement can have started before the lag did, and lag can't end before it begins.
            if (state.Open is { } open)
                Close(serverId, state, open, started > open.Opened ? started : open.Opened, EndedByRestart);
        }
    }

    /// <summary>Lets go of a server whose history was deleted, so nothing of it is written again.</summary>
    public void Forget(string serverId)
    {
        lock (_gate)
        {
            _servers.Remove(serverId);
            _openSince.TryRemove(serverId, out _);
        }
    }

    /// <summary>
    /// Asks the worker for any evidence still missing. Failing just means asking again next pull.
    /// <paramref name="runFound"/> hears of each run as it arrives, so one failing later doesn't lose it.
    /// </summary>
    public async Task CollectEvidenceAsync(MonitorServer server, long startedUtcTicks, CancellationToken cancellationToken, Action<RunResultResponse>? runFound = null)
    {
        foreach ((StoredIncident incident, IncidentEvidence evidence, int index) in Waiting(server.HistoryId))
        {
            IncidentResultResponse? report = null;
            string? lost = null;

            if (evidence.WorkerStartedUtcTicks != startedUtcTicks)
            {
                lost = LostToRestart;
            }
            else
            {
                report = await servers.IncidentResultAsync(server.Id, new IncidentResultRequest { Id = evidence.WorkerId }, cancellationToken).ConfigureAwait(false);

                if (report.State == RunState.Running || (report.State == RunState.Unknown && DateTime.UtcNow - evidence.Time < s_giveUp))
                    continue;

                if (report.State == RunState.Unknown)
                {
                    lost = LostByWorker;
                    report = null;
                }
            }

            if (report != null)
            {
                GameNames.Shorten(report.SlowCalls);

                if (report.Run != null)
                    GameNames.Shorten(report.Run);
            }

            lock (_gate)
            {
                evidence.Report = report;
                evidence.Lost = lost;
                Save(StateOf(server.HistoryId), incident);
            }

            EvidenceArrived?.Invoke(server.HistoryId, incident.Id, index);

            if (report?.Run != null)
                runFound?.Invoke(report.Run);
        }
    }

    /// <summary>Why evidence was lost when the server restarted before Quasar collected it.</summary>
    public const string LostToRestart = "The evidence for this lag was lost because the server restarted before Quasar collected it.";

    /// <summary>Why evidence was lost when the server no longer had it.</summary>
    public const string LostByWorker = "The evidence for this lag was lost because the server no longer had it when Quasar asked.";

    /// <summary>Writes out what's open, as the host stops.</summary>
    public void SaveOpen()
    {
        lock (_gate)
        {
            foreach (ServerState state in _servers.Values)
            {
                if (state.Open is { } open)
                    Save(state, open);
            }
        }
    }

    /// <summary>Deletes incidents past the retention setting.</summary>
    public void Prune(string serverId)
    {
        lock (_gate)
            Prune(StateOf(serverId));
    }

    /// <summary>This server's incidents, newest first. Ones past the retention setting are deleted on the way.</summary>
    public List<IncidentInfo> List(string serverId)
    {
        lock (_gate)
        {
            ServerState state = StateOf(serverId);
            Prune(state);
            return state.Incidents.OrderByDescending(incident => incident.Opened).Select(Summarize).ToList();
        }
    }

    /// <summary>An incident with its evidence. This is a copy, so the collector can carry on changing the original.</summary>
    public StoredIncident? Load(string serverId, string id)
    {
        lock (_gate)
        {
            StoredIncident? incident = StateOf(serverId).Incidents.Find(row => row.Id == id);
            return incident == null ? null : StateJson.Deserialize<StoredIncident>(StateJson.Serialize(incident));
        }
    }

    /// <summary>When the server's open incident began, if it has one. This only waits the first time a server's asked about.</summary>
    public DateTime? OpenSince(string serverId)
    {
        if (_openSince.TryGetValue(serverId, out DateTime? opened))
            return opened;

        lock (_gate)
            return StateOf(serverId).Open?.Opened;
    }

    private static IncidentInfo Summarize(StoredIncident incident) => new(
        incident.Id,
        incident.Opened,
        incident.Closed,
        incident.ClosedBy,
        incident.LowestSim,
        incident.WorstFrameMs,
        ReasonOf(incident));

    /// <summary>
    /// What set an incident off, in words, such as "Sim speed under 0.90 (0.53 when noticed)". The evidence says for sure.
    /// Before it arrives, the seconds before the trip usually show it, and "Lag noticed" is all there is when they don't.
    /// </summary>
    public static string ReasonOf(StoredIncident incident)
    {
        IncidentResultResponse? report = incident.Evidence.Find(evidence => evidence.Report is { Reason.Length: > 0 })?.Report;

        return report != null ? ReasonOf(incident, report.Reason, report.Value) : ReasonOf(incident, incident.Trigger, incident.NoticedValue);
    }

    /// <summary>What one piece of evidence says set it off, in the same words.</summary>
    public static string ReasonOf(StoredIncident incident, IncidentResultResponse report) =>
        report.Reason.Length > 0 ? ReasonOf(incident, report.Reason, report.Value) : ReasonOf(incident);

    /// <summary>What kind of lag this was, as the evidence or the seconds before it say: "SimSpeed", "FrameTime", "Spike", or empty.</summary>
    public static string KindOf(StoredIncident incident) =>
        incident.Evidence.Find(evidence => evidence.Report is { Reason.Length: > 0 })?.Report?.Reason ?? incident.Trigger;

    private static string ReasonOf(StoredIncident incident, string reason, double? value)
    {
        static string Num(double number, string format) => number.ToString(format, CultureInfo.InvariantCulture);

        switch (reason)
        {
            case "SimSpeed" when incident.SimBelow > 0d:
                return "Sim speed under " + Num(incident.SimBelow, "0.00") + (value is { } sim ? " (" + Num(sim, "0.00") + " when noticed)" : string.Empty);
            case "SimSpeed":
                return value is { } fell ? "Sim speed fell to " + Num(fell, "0.00") : "Sim speed fell";
            case "FrameTime" when incident.FrameP95AboveMs > 0d:
                return "Frame p95 over " + Num(incident.FrameP95AboveMs, "0") + " ms" + (value is { } p95 ? " (" + Num(p95, "0.0") + " ms when noticed)" : string.Empty);
            case "FrameTime":
                return value is { } reached ? "Frames reached " + Num(reached, "0.0") + " ms" : "Frames slowed";
            case "Spike":
                string took = value is { } ms ? "One frame took " + Num(ms, "0") + " ms" : "One frame took too long";
                return incident.SpikeMs > 0d ? took + " (limit " + Num(incident.SpikeMs, "0") + " ms)" : took;
            default:
                return "Lag noticed";
        }
    }

    private void Trip(string serverId, ServerState state, DateTime time, uint workerId, long workerStartedUtcTicks, TriggerSettings limits)
    {
        var evidence = new IncidentEvidence { WorkerId = workerId, WorkerStartedUtcTicks = workerStartedUtcTicks, Time = time };

        if (state.Open is { } open)
        {
            if (open.Evidence.Count < MostEvidence)
                open.Evidence.Add(evidence);

            state.FirstGood = null;
            return;
        }

        (string trigger, double? noticed) = Guess(state.Recent, time, limits);

        string id = time.ToString(IdFormat, CultureInfo.InvariantCulture);

        // A batch that is read twice must not open the same incident twice, or post it twice.
        if (state.Incidents.Exists(known => string.Equals(known.Id, id, StringComparison.Ordinal)))
            return;

        var incident = new StoredIncident
        {
            Id = id,
            Opened = time,
            Unusual = baselines.UnusualNow(serverId),
            Evidence = [evidence],
            Trigger = trigger,
            NoticedValue = noticed,
            SimBelow = limits.SimBelow,
            RecoverAbove = limits.RecoverAbove,
            FrameP95AboveMs = limits.FrameP95AboveMs,
            SpikeMs = limits.SpikeMs,
            Seconds = limits.Seconds,
            RunSeconds = limits.RunSeconds,
        };

        // The seconds that set it off are part of the lag, or the lowest sim speed could be higher than the one that was noticed.
        foreach (RecentSecond row in SetOff(state.Recent, time, limits))
            Worsen(incident, row.SimSpeed, row.FrameMax);

        state.Incidents.Add(incident);
        state.Open = incident;
        state.FirstGood = null;
        _openSince[serverId] = incident.Opened;
        Changed?.Invoke(serverId, Summarize(incident));
    }

    /// <summary>
    /// What most likely set off a trip, from the seconds before it, the same way the worker decides. The marker doesn't
    /// say, and the evidence takes a while, so this is what an alert can say straight away.
    /// </summary>
    private static (string Trigger, double? Value) Guess(IReadOnlyList<RecentSecond> recent, DateTime time, TriggerSettings limits)
    {
        List<RecentSecond> seconds = SetOff(recent, time, limits);

        if (seconds.Count == 0)
            return (string.Empty, null);

        RecentSecond last = seconds[0];

        if (IsSpike(last, limits) && (seconds.Count < limits.Seconds || !IsSlow(last, limits)))
            return ("Spike", last.FrameMax / 10000d);

        if (last.SimSpeed < limits.SimBelow)
            return ("SimSpeed", last.SimSpeed);

        return IsSlow(last, limits) ? ("FrameTime", last.FrameP95 / 10000d) : (string.Empty, null);
    }

    private static bool IsSlow(RecentSecond row, TriggerSettings limits) =>
        row.SimSpeed < limits.SimBelow || (limits.FrameP95AboveMs > 0d && row.FrameP95 / 10000d > limits.FrameP95AboveMs);

    private static bool IsSpike(RecentSecond row, TriggerSettings limits) => limits.SpikeMs > 0d && row.FrameMax / 10000d > limits.SpikeMs;

    /// <summary>
    /// The seconds a trip was decided on, newest first. The worker writes the marker right after the second that set it off.
    /// Before that one, only the slow ones in a row count, up to as many as it takes, and none before a spike do.
    /// </summary>
    private static List<RecentSecond> SetOff(IReadOnlyList<RecentSecond> recent, DateTime time, TriggerSettings limits)
    {
        var seconds = new List<RecentSecond>();

        for (int index = recent.Count - 1; index >= 0; index--)
        {
            RecentSecond row = recent[index];

            if (row.Time > time)
                continue;

            // A second can be long, when a frame in it was, so it's how long it lasted that says which came right before it.
            DateTime next = seconds.Count == 0 ? time : seconds[seconds.Count - 1].Time - seconds[seconds.Count - 1].Length;

            if (next - row.Time > s_betweenSeconds || (seconds.Count > 0 && !IsSlow(row, limits)))
                break;

            seconds.Add(row);

            if (seconds.Count >= limits.Seconds || !IsSlow(row, limits))
                break;
        }

        // Too few slow ones in a row to set it off, so the long frame in the last did.
        if (seconds.Count > 1 && seconds.Count < limits.Seconds && IsSpike(seconds[0], limits))
            seconds.RemoveRange(1, seconds.Count - 1);

        return seconds;
    }

    private static void Worsen(StoredIncident incident, double simSpeed, uint frameMax)
    {
        incident.LowestSim = Math.Min(incident.LowestSim, simSpeed);
        incident.WorstFrameMs = Math.Max(incident.WorstFrameMs, frameMax / 10000d);
    }

    private bool Second(string serverId, ServerState state, RecentSecond row, TriggerSettings limits)
    {
        DateTime time = row.Time;

        if (state.Open is not { } open || time < open.Opened)
            return false;

        Worsen(open, row.SimSpeed, row.FrameMax);

        // The same recovery the worker waits for before it can trip again, so an incident ends where the next one can begin.
        double recoverAbove = open.RecoverAbove > 0d ? open.RecoverAbove : limits.RecoverAbove;
        bool healthy = row.SimSpeed > recoverAbove && (limits.FrameP95AboveMs <= 0d || row.FrameP95 / 10000d <= limits.FrameP95AboveMs);

        if (!healthy)
        {
            state.FirstGood = null;
            return true;
        }

        state.FirstGood ??= time;

        if (time - state.FirstGood.Value >= s_recovery)
            Close(serverId, state, open, state.FirstGood.Value, Recovered);

        return true;
    }

    private void Close(string serverId, ServerState state, StoredIncident incident, DateTime time, string how)
    {
        incident.Closed = time;
        incident.ClosedBy = how;
        state.Open = null;
        state.FirstGood = null;
        _openSince[serverId] = null;
        Save(state, incident);
        Changed?.Invoke(serverId, Summarize(incident));
    }

    private List<(StoredIncident Incident, IncidentEvidence Evidence, int Index)> Waiting(string serverId)
    {
        lock (_gate)
        {
            return StateOf(serverId).Incidents
                .SelectMany(incident => incident.Evidence
                    .Select((evidence, index) => (incident, evidence, index))
                    .Where(item => item.evidence.Report == null && item.evidence.Lost == null))
                .ToList();
        }
    }

    private ServerState StateOf(string serverId)
    {
        if (_servers.TryGetValue(serverId, out ServerState? state))
            return state;

        // An earlier version named some server folders differently. They are renamed first, once, so none looks like history nobody owns.
        StateFiles.AdoptLegacyFolders(directory);
        state = new ServerState(Path.Combine(directory, StateFiles.FolderFor(serverId), "incidents"));

        // Not kept when the folder couldn't be listed, or a failure now would be remembered as no incidents at all.
        if (!LoadAll(state))
            return state;

        Prune(state);
        _servers[serverId] = state;
        _openSince[serverId] = state.Open?.Opened;
        return state;
    }

    // Only called from StateOf, with the lock held, because it fills a server's state. Taking it again here keeps
    // that true on its own.
    private bool LoadAll(ServerState state)
    {
        if (!Directory.Exists(state.Folder))
            return true;

        lock (_gate)
        {
            string[] files;

            try
            {
                files = Directory.GetFiles(state.Folder, "*.json");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "Monitor could not list the saved incidents.");
                return false;
            }

            foreach (string path in files)
            {
                try
                {
                    StoredIncident? incident = StateJson.Deserialize<StoredIncident>(File.ReadAllText(path));

                    // The id names the file it is saved to and deleted from, so only a file named by its own id is taken. One
                    // that says another id, such as a path, would send a save or a prune somewhere else.
                    if (incident != null && string.Equals(incident.Id, Path.GetFileNameWithoutExtension(path), StringComparison.Ordinal))
                        state.Incidents.Add(incident);
                    else if (incident != null)
                        logger.LogWarning("Monitor skipped a saved incident whose file name isn't its id.");
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    logger.LogWarning(exception, "Monitor could not read a saved incident.");
                }
            }
        }

        // Only the newest can still be going. Any older one ended while Quasar was down, at the latest when the next began.
        List<StoredIncident> unclosed = state.Incidents.Where(incident => incident.Closed == null).OrderBy(incident => incident.Opened).ToList();

        for (int i = 0; i < unclosed.Count - 1; i++)
        {
            StoredIncident incident = unclosed[i];
            DateTime next = state.Incidents.Where(other => other.Opened > incident.Opened).Select(other => other.Opened).DefaultIfEmpty(incident.Opened).Min();

            incident.Closed = next;
            incident.ClosedBy = EndNotSeen;
            Save(state, incident);
        }

        state.Open = unclosed.Count > 0 ? unclosed[unclosed.Count - 1] : null;
        return true;
    }

    private void Save(ServerState state, StoredIncident incident)
    {
        try
        {
            Directory.CreateDirectory(state.Folder);
            StateFiles.Write(Path.Combine(state.Folder, incident.Id + ".json"), StateJson.Serialize(incident));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A lost incident is something an admin needs to fix, so this is written whatever the log setting.
            if (_saveFailures.Due(state.Folder))
                logger.LogError(exception, "Monitor could not save an incident in {Folder}. It says so again in 10 minutes if it still can't.", state.Folder);
        }
    }

    private void Prune(ServerState state)
    {
        DateTime oldest = DateTime.UtcNow - settings.Retention;

        foreach (StoredIncident incident in state.Incidents.Where(row => row.Opened < oldest && row.Closed != null).ToList())
        {
            state.Incidents.Remove(incident);

            try
            {
                File.Delete(Path.Combine(state.Folder, incident.Id + ".json"));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "Monitor could not delete an old incident.");
            }
        }
    }
}
