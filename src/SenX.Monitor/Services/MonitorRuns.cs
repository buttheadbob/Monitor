#nullable enable
using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Hosting;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>A saved run in a list, without its rows.</summary>
public sealed record SavedRunInfo(string Id, DateTime Time, double Seconds, double SimSpeed, double AverageFrameMs)
{
    public string RequestedBy { get; init; } = string.Empty;

    /// <summary>True for a run Monitor started by itself, which shouldn't take over the page when it arrives.</summary>
    public bool ByLagTrip => RequestedBy == RunLists.LagTrip;
}

/// <summary>One row compared between two runs. No value means it wasn't in that run's top rows, which isn't zero.</summary>
public sealed record ComparedRow(string Name, double? Before, double? After)
{
    public double? Change => Before.HasValue && After.HasValue ? After - Before : null;
}

/// <summary>Compares what two runs found.</summary>
public static class RunComparison
{
    /// <summary>One list from both runs, biggest change first. Rows only one run has come last.</summary>
    public static List<ComparedRow> Compare(RunResultResponse before, RunResultResponse after, string list)
    {
        Dictionary<string, double> Totals(RunResultResponse run) => run.Rows
            .Where(row => row.List == list)
            .GroupBy(row => row.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.MainMsPerFrame + row.WorkerMsPerFrame), StringComparer.Ordinal);

        return Join(Totals(before), Totals(after));
    }

    /// <summary>
    /// Lines up two sets of figures, biggest change first. Rows only one set has come last. Sets are keyed by
    /// name unless <paramref name="nameOf"/> says what a key's name is.
    /// </summary>
    public static List<ComparedRow> Join(Dictionary<string, double> first, Dictionary<string, double> second, Func<string, string>? nameOf = null)
    {
        return first.Keys.Union(second.Keys, StringComparer.Ordinal)
            .Select(key => new ComparedRow(
                nameOf == null ? key : nameOf(key),
                first.TryGetValue(key, out double was) ? was : null,
                second.TryGetValue(key, out double now) ? now : null))
            .OrderByDescending(row => row.Change.HasValue)
            .ThenByDescending(row => Math.Abs(row.Change ?? 0d))
            .ThenByDescending(row => row.After ?? row.Before ?? 0d)
            .ToList();
    }
}

/// <summary>How a run asked for by a plugin turned out. A refusal says why, and a failure has no result.</summary>
public sealed record RunOutcome(RunResultResponse? Result, string? RunId, string? Refused, TimeSpan? RetryAfter, string? Problem);

/// <summary>
/// Starts runs and keeps their results. Quasar follows a run itself, so closing the page doesn't lose
/// it, and results stay for as long as the retention setting says. The worker keeps only the latest few.
/// </summary>
public sealed class MonitorRuns(
    IMonitorServers servers,
    string directory,
    MonitorSettings settings,
    IHostApplicationLifetime lifetime,
    IMonitorLogger logger)
{
    private const string IdFormat = "yyyyMMdd-HHmmss";

    // Long enough for the worker to total a big world after the measuring ends.
    private static readonly TimeSpan s_grace = TimeSpan.FromMinutes(2);

    // Timing every call costs the server, so plugins can't keep asking. A trip counts too.
    private static readonly TimeSpan s_pluginGap = TimeSpan.FromSeconds(60);

    // Starts the request and waits for its answer, but not past the limit. The wait's timer is cancelled once the answer is
    // in, so it doesn't stay for the whole limit.
    private static async Task<T> AnswerWithinAsync<T>(Func<Task<T>> ask, TimeSpan limit, CancellationToken cancellationToken)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task<T> asking = ask();

        if (await Task.WhenAny(asking, Task.Delay(limit, wait.Token)).ConfigureAwait(false) != asking)
            throw new TimeoutException("The server didn't answer.");

#if NETCOREAPP
        await wait.CancelAsync().ConfigureAwait(false);
#else
        wait.Cancel();
#endif

        return await asking.ConfigureAwait(false);
    }

    // Over the channel's own limit, so this is for a server that took the request and never answered it.
    private static readonly TimeSpan s_startLimit = TimeSpan.FromSeconds(45);

    // A result that can't be read this many times never will be, and it mustn't keep the runs after it waiting.
    private const int MostTries = 10;

    /// <summary>How long a result that couldn't be read is left before it's asked for again.</summary>
    internal TimeSpan TryAgainAfter { get; init; } = TimeSpan.FromSeconds(30);

    // The finished run each server couldn't send, how often it was asked, and when to ask again.
    private readonly ConcurrentDictionary<string, (long RunId, int Tries, DateTime Next)> _unread = new(StringComparer.Ordinal);

    // What the page was told of a run nobody here started and that couldn't be read, so the next run that's kept can take it back.
    private readonly ConcurrentDictionary<string, string> _unreadTold = new(StringComparer.Ordinal);

    private const string RestartedDuringRun = "The server restarted, so the run may have no result.";

    // More than the worker keeps, so a run it can still send is always recognised.
    private const int LatestSaved = 16;

    private readonly object _saveGate = new();

    // The latest runs saved for each server, by when they ended. Run numbers start again when a server restarts, and a run
    // can start before the restart is noticed, so a number alone doesn't say whether a run is saved already.
    private readonly Dictionary<string, List<(long Ended, string Id)>> _latestSaved = new(StringComparer.Ordinal);
    private readonly FailureNotes _saveFailures = new(TimeSpan.FromMinutes(10));
    private readonly ConcurrentDictionary<string, ActiveRun> _running = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _problems = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTime> _nextPluginRun = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTime> _otherRuns = new(StringComparer.Ordinal);

    // Runs followed here. A follower and the collector both hear that a run finished, in either order, and it's saved once.
    private readonly object _followGate = new();
    private readonly Dictionary<(string Server, long RunId), FollowedRun> _followed = [];

    // The last run on each server whose follower gave up, until its result turns up or another run starts.
    private readonly ConcurrentDictionary<string, long> _lost = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConcurrentQueue<long>> _finished = new(StringComparer.Ordinal);

    // What's saved, by each server's folder name and then run id, so listing runs reads no files. It's filled once off
    // the request path, and saving, deleting and pruning keep it up to date.
    private readonly object _indexGate = new();
    private readonly Dictionary<string, Dictionary<string, SavedRunInfo>> _index = new(StringComparer.Ordinal);
    private readonly HashSet<(string Folder, string Id)> _deletedWhileIndexing = [];
    private int _indexStarted;
    private volatile bool _indexed;

    private enum FollowedRun
    {
        /// <summary>Its follower is still asking for the result.</summary>
        Going,

        /// <summary>The collector has heard that it finished, and left it to its follower.</summary>
        FinishHeard,

        /// <summary>Its follower has its answer, and the collector hasn't heard yet that it finished.</summary>
        Answered,
    }

    // A run going on a server, and everyone waiting to hear how it turns out. Each waiter is one of their own, so one
    // giving up never touches the run or anyone else's wait.
    private sealed class ActiveRun(RunStartRequest request, string requestedBy, DateTime ends)
    {
        private readonly object _gate = new();
        private readonly List<TaskCompletionSource<RunOutcome>> _waiters = [];
        private RunOutcome? _outcome;

        public RunStartRequest Request { get; } = request;

        public string RequestedBy { get; } = requestedBy;

        public DateTime Ends { get; } = ends;

        /// <summary>True once the run is over, whichever way it went.</summary>
        public bool Ended
        {
            get
            {
                lock (_gate)
                {
                    return _outcome != null;
                }
            }
        }

        /// <summary>Adds someone waiting. A run that's already over tells them straight away.</summary>
        public void Join(TaskCompletionSource<RunOutcome> waiter)
        {
            RunOutcome? outcome;

            lock (_gate)
            {
                outcome = _outcome;

                if (outcome == null)
                    _waiters.Add(waiter);
            }

            if (outcome != null)
                waiter.TrySetResult(outcome);
        }

        /// <summary>Someone stopped waiting. The run carries on, and so does everyone else's wait.</summary>
        public void Leave(TaskCompletionSource<RunOutcome> waiter)
        {
            lock (_gate)
            {
                _waiters.Remove(waiter);
            }
        }

        /// <summary>The run is over. The first outcome is the one everyone hears, and later ones are ignored.</summary>
        public void End(RunOutcome outcome)
        {
            TaskCompletionSource<RunOutcome>[] waiting;

            lock (_gate)
            {
                if (_outcome != null)
                    return;

                _outcome = outcome;
                waiting = _waiters.ToArray();
                _waiters.Clear();
            }

            foreach (TaskCompletionSource<RunOutcome> waiter in waiting)
                waiter.TrySetResult(outcome);
        }
    }

    /// <summary>Raised when a run starts or ends, on whatever thread it happened.</summary>
    public event Action? Changed;

    /// <summary>Raised when a run has been saved, with its server and id.</summary>
    public event Action<string, string>? Saved;

    /// <summary>How often this checks on a run. A test shortens it.</summary>
    internal TimeSpan PollEvery { get; set; } = TimeSpan.FromSeconds(1);

    public bool Running(string serverId) => _running.ContainsKey(serverId);

    /// <summary>Who started the run going on this server and when its measuring ends, if one is going. Nobody's name is known for a run started elsewhere.</summary>
    public (string RequestedBy, DateTime Ends)? Current(string serverId)
    {
        if (_running.TryGetValue(serverId, out ActiveRun? run))
            return (run.RequestedBy, run.Ends);

        return _otherRuns.TryGetValue(serverId, out DateTime ends) && ends > DateTime.UtcNow ? (string.Empty, ends) : null;
    }

    /// <summary>
    /// Says the worker began a run. One started here is already known. A chat command's or a lag trip's is
    /// only heard of at the next pull, so a short one can be over by then.
    /// </summary>
    public void NoteRunStarted(string serverId, DateTime time, int seconds)
    {
        DateTime ends = time.AddSeconds(seconds);
        DateTime next = ends + s_pluginGap;

        _otherRuns[serverId] = ends;

        // Keeps the later of the two, without a closure.
        while (true)
        {
            if (_nextPluginRun.TryGetValue(serverId, out DateTime was))
            {
                if (was >= next || _nextPluginRun.TryUpdate(serverId, next, was))
                    break;
            }
            else if (_nextPluginRun.TryAdd(serverId, next))
            {
                break;
            }
        }
    }

    /// <summary>Why the last run on this server has no result, if it hasn't.</summary>
    public string? Problem(string serverId) => _problems.GetValueOrDefault(serverId);

    /// <summary>Starts a run and follows it in the background. Returns a note for the admin, if there is one.</summary>
    public Task<string?> StartAsync(MonitorServer server, RunStartRequest request, CancellationToken cancellationToken, string requestedBy = "Monitor's page") =>
        BeginAndWaitAsync(server, new ActiveRun(request, requestedBy, DateTime.UtcNow + TimeSpan.FromSeconds(request.Seconds)), forPlugin: false, cancellationToken);

    // Starts a run and waits for its note until the caller gives up. Giving up ends only this wait. The start goes on,
    // so the run is still found out about and followed.
    private async Task<string?> BeginAndWaitAsync(MonitorServer server, ActiveRun active, bool forPlugin, CancellationToken cancellationToken)
    {
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = AnswerAsync(server, active, forPlugin, answer);

#if NETCOREAPP
        await using (cancellationToken.Register(() => answer.TrySetCanceled(cancellationToken)).ConfigureAwait(false))
#else
        using (cancellationToken.Register(() => answer.TrySetCanceled(cancellationToken)))
#endif
        {
            return await answer.Task.ConfigureAwait(false);
        }
    }

    // Starts a run and hands its note, or why it failed, to whoever's waiting. Nothing escapes, because nobody awaits this.
    private async Task AnswerAsync(MonitorServer server, ActiveRun active, bool forPlugin, TaskCompletionSource<string?> answer)
    {
        try
        {
            answer.TrySetResult(await BeginAsync(server, active, forPlugin).ConfigureAwait(false));
        }
        catch (OperationCanceledException cancelled)
        {
            answer.TrySetCanceled(cancelled.CancellationToken);
        }
        catch (Exception exception)
        {
            answer.TrySetException(exception);
        }
    }

    // This doesn't take the caller's token. Once the request has gone the worker can start, so this has to stay to find out and follow the run.
    private async Task<string?> BeginAsync(MonitorServer server, ActiveRun active, bool forPlugin)
    {
        string history = server.HistoryId;

        if (!_running.TryAdd(history, active))
            return "A run is already going on this server.";

        active.Request.RequestedBy = active.RequestedBy;
        // Who started a run on a live server is always written, so as a note, which the Debug logs setting never hides.
        logger.LogNote("Monitor is measuring {Server} for {Seconds} s, for {RequestedBy}.", server.Name, active.Request.Seconds, active.RequestedBy);

        try
        {
            RunStartResponse started = await AnswerWithinAsync(() => servers.StartRunAsync(server.Id, active.Request, lifetime.ApplicationStopping), s_startLimit, lifetime.ApplicationStopping).ConfigureAwait(false);

            if (!started.Started)
            {
                string message = started.Message ?? "The run didn't start.";
                _running.TryRemove(history, out _);
                active.End(new RunOutcome(null, null, message, started.RetrySeconds > 0 ? TimeSpan.FromSeconds(started.RetrySeconds) : null, null));
                return message;
            }

            // Only now, because a refused start leaves the last run's story as it was.
            _problems.TryRemove(history, out _);
            _lost.TryRemove(history, out _);

            if (forPlugin)
                _nextPluginRun[history] = active.Ends + s_pluginGap;

            lock (_followGate)
            {
                _followed[(history, started.RunId)] = FollowedRun.Going;
            }

            Changed?.Invoke();

            // Not tied to the page's token, because this must outlive the page. Only Quasar stopping ends it.
            _ = Task.Run(() => FollowAsync(server, active, started.RunId), lifetime.ApplicationStopping);

            return started.Message == null ? null : "Clusters won't be timed, because " + started.Message + ".";
        }
        catch (Exception exception)
        {
            // Whoever asked gets the exception and says what went wrong, so it isn't logged here as well.
            Forget(history, active, exception);
            throw;
        }
    }

    // A run that never started: it's no longer going, and anyone waiting on it hears why.
    private void Forget(string history, ActiveRun active, Exception exception)
    {
        _running.TryRemove(history, out _);
        active.End(new RunOutcome(null, null, null, null, exception.Message));
    }

    /// <summary>
    /// Runs on a plugin's behalf and waits for the result. Every run measures everything, so a request
    /// joins one already going when that gives it what it wants. A normal "no" comes back as an outcome.
    /// </summary>
    public async Task<RunOutcome> RunAsync(MonitorServer server, RunStartRequest request, string requestedBy, CancellationToken cancellationToken)
    {
        string history = server.HistoryId;
        DateTime now = DateTime.UtcNow;

        if (_running.TryGetValue(history, out ActiveRun? going))
        {
            if (CanShare(going.Request, request))
                return await OutcomeOfAsync(going, cancellationToken).ConfigureAwait(false);

            return new RunOutcome(null, null, "A run that can't be shared is going on this server.", ToolBuilder.RetryAfter(going.Ends, now), null);
        }

        if (_nextPluginRun.TryGetValue(history, out DateTime next) && now < next)
            return new RunOutcome(null, null, "Runs from plugins are limited, because each one costs the server.", next - now, null);

        var mine = new ActiveRun(request, requestedBy, now + TimeSpan.FromSeconds(request.Seconds));
        string? note = await BeginAndWaitAsync(server, mine, forPlugin: true, cancellationToken).ConfigureAwait(false);

        if (_running.TryGetValue(history, out ActiveRun? started))
        {
            // Another request can get in between the check above and this one starting.
            if (!ReferenceEquals(started, mine) && !CanShare(started.Request, request))
                return new RunOutcome(null, null, "A run that can't be shared is going on this server.", ToolBuilder.RetryAfter(started.Ends, DateTime.UtcNow), null);

            return await OutcomeOfAsync(started, cancellationToken).ConfigureAwait(false);
        }

        // Refused, or already over. A trip or chat command having the worker busy says how long it has left.
        return mine.Ended
            ? await OutcomeOfAsync(mine, CancellationToken.None).ConfigureAwait(false)
            : new RunOutcome(null, null, note ?? "The run didn't start.", null, null);
    }

    // A run's outcome, or the caller giving up on waiting for it. The waiter is this call's own, so giving up takes only
    // it off the run, and the run goes on for everyone else.
    private static async Task<RunOutcome> OutcomeOfAsync(ActiveRun run, CancellationToken cancellationToken)
    {
        var waiter = new TaskCompletionSource<RunOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);

        run.Join(waiter);

#if NETCOREAPP
        await using (cancellationToken.Register(() => GiveUp(run, waiter, cancellationToken)).ConfigureAwait(false))
#else
        using (cancellationToken.Register(() => GiveUp(run, waiter, cancellationToken)))
#endif
        {
            return await waiter.Task.ConfigureAwait(false);
        }
    }

    private static void GiveUp(ActiveRun run, TaskCompletionSource<RunOutcome> waiter, CancellationToken cancellationToken)
    {
        run.Leave(waiter);
        waiter.TrySetCanceled(cancellationToken);
    }

    /// <summary>Keeps the run a lag trip made, so it's on the page with the others and other plugins hear of it.</summary>
    public void SaveLagRun(string serverId, RunResultResponse run)
    {
        if (Save(serverId, run) != null)
            Changed?.Invoke();
    }

    /// <summary>Says Monitor just ran something by itself, so plugins wait their turn after it too.</summary>
    public void NoteTriggeredRun(string serverId, TimeSpan length) => _nextPluginRun[serverId] = DateTime.UtcNow + length + s_pluginGap;

    private static bool CanShare(RunStartRequest going, RunStartRequest wanted) =>
        !going.Narrows && !wanted.Narrows && (going.Clusters || !wanted.Clusters);

    /// <summary>Says the worker finished a run. It says so for every run, wherever it came from.</summary>
    public void NoteRunFinished(string serverId, long runId) =>
        _finished.GetOrAdd(serverId, _ => new ConcurrentQueue<long>()).Enqueue(runId);

    /// <summary>
    /// Saves the finished runs nobody here was following, so a chat command's run is on the page with the others, and
    /// so is one whose start timed out. One that can't be read is asked for again later, and never fails the pull, because
    /// lag evidence and settings come after it.
    /// </summary>
    public async Task CollectFinishedRunsAsync(MonitorServer server, CancellationToken cancellationToken)
    {
        string history = server.HistoryId;

        if (!_finished.TryGetValue(history, out ConcurrentQueue<long>? waiting))
            return;

        while (waiting.TryPeek(out long runId))
        {
            if (!LeftToFollower(history, runId))
            {
                (long RunId, int Tries, DateTime Next) unread = _unread.TryGetValue(history, out var before) && before.RunId == runId ? before : (runId, 0, default);

                if (DateTime.UtcNow < unread.Next)
                    return;

                RunResultResponse result;
                bool gaveUp = false;

                try
                {
                    result = await servers.RunResultAsync(server.Id, new RunResultRequest { RunId = runId }, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    if (unread.Tries + 1 < MostTries)
                    {
                        _unread[history] = (runId, unread.Tries + 1, DateTime.UtcNow + TryAgainAfter);
                        return;
                    }

                    gaveUp = true;
                    logger.LogWarning(exception, "Monitor could not read a finished run from {Server}, so it isn't kept.", server.Name);
                    result = new RunResultResponse { State = RunState.Failed, Problem = "The server finished the run, but its result couldn't be read. (" + exception.Message + ")" };
                }

                _unread.TryRemove(history, out _);

                // The page says its follower gave up on it, and here is how it went after all.
                bool wasLost = _lost.TryGetValue(history, out long lost) && lost == runId;

                if (result.State == RunState.Finished)
                {
                    bool saved = Save(history, result) != null;

                    if (wasLost)
                    {
                        _lost.TryRemove(history, out _);

                        if (saved)
                            _problems.TryRemove(history, out _);
                    }

                    if (saved && _unreadTold.TryRemove(history, out string? told))
                        ((ICollection<KeyValuePair<string, string>>)_problems).Remove(new KeyValuePair<string, string>(history, told));

                    Changed?.Invoke();
                }
                else if (wasLost || (gaveUp && !_running.ContainsKey(history)))
                {
                    // Nobody here waited for a chat command's run, but it's told too when it can't be read. A run going now comes first.
                    if (wasLost)
                        _lost.TryRemove(history, out _);
                    else
                        _unreadTold[history] = result.Problem ?? NoLongerThere;

                    _problems[history] = result.Problem ?? NoLongerThere;
                    Changed?.Invoke();
                }
            }

            waiting.TryDequeue(out _);
        }
    }

    // True when a finished run's own follower is getting its result, or already has it.
    private bool LeftToFollower(string history, long runId)
    {
        lock (_followGate)
        {
            if (!_followed.TryGetValue((history, runId), out FollowedRun state))
                return false;

            if (state == FollowedRun.Answered)
                _followed.Remove((history, runId));
            else
                _followed[(history, runId)] = FollowedRun.FinishHeard;

            return true;
        }
    }

    // A follower that got no answer leaves the run to the collector, which reads it once it hears that it finished. If it
    // has heard already, it's told again.
    private void StopFollowing(string history, long runId, bool answered)
    {
        lock (_followGate)
        {
            // Forgotten, because the server restarted.
            if (!_followed.TryGetValue((history, runId), out FollowedRun state))
            {
                // If it was the new process's run after all, the collector finds it and clears this.
                if (!answered)
                {
                    _problems[history] = RestartedDuringRun;
                    _lost[history] = runId;
                }

                return;
            }

            if (answered && state == FollowedRun.Going)
            {
                _followed[(history, runId)] = FollowedRun.Answered;
                return;
            }

            _followed.Remove((history, runId));

            if (answered)
                return;

            _lost[history] = runId;

            if (state == FollowedRun.FinishHeard)
                NoteRunFinished(history, runId);
        }
    }

    /// <summary>Forgets a restarted server's runs, because its run numbers have started again.</summary>
    public void ForgetRuns(string serverId)
    {
        bool wasLost;

        lock (_followGate)
        {
            _finished.TryRemove(serverId, out _);
            _unread.TryRemove(serverId, out _);
            wasLost = _lost.TryRemove(serverId, out _);

            if (wasLost)
                _problems[serverId] = RestartedDuringRun;

            foreach ((string Server, long RunId) key in _followed.Keys.Where(key => key.Server == serverId).ToList())
                _followed.Remove(key);
        }

        if (wasLost)
            Changed?.Invoke();
    }

    /// <summary>Forgets a server that's gone, once its history has been cleared.</summary>
    public void Forget(string serverId)
    {
        ForgetRuns(serverId);
        _problems.TryRemove(serverId, out _);
        _unreadTold.TryRemove(serverId, out _);

        lock (_saveGate)
            _latestSaved.Remove(serverId);
    }

    private const string NoLongerThere = "The server no longer has that run's result.";

    private async Task FollowAsync(MonitorServer server, ActiveRun active, long runId)
    {
        string history = server.HistoryId;
        CancellationToken stopping = lifetime.ApplicationStopping;
        DateTime giveUp = active.Ends + s_grace;
        RunOutcome outcome = new(null, null, null, null, "The server never finished that run.");
        bool answered = false;

        try
        {
            while (DateTime.UtcNow < giveUp)
            {
                await Task.Delay(PollEvery, stopping).ConfigureAwait(false);

                RunResultResponse result = await servers.RunResultAsync(server.Id, new RunResultRequest { RunId = runId }, stopping).ConfigureAwait(false);

                if (result.State == RunState.Running)
                    continue;

                answered = true;

                if (result.State == RunState.Finished)
                {
                    result.RequestedBy = active.RequestedBy;
                    string? id = Save(history, result);
                    outcome = new RunOutcome(result, id, null, null, null);
                }
                else
                {
                    _problems[history] = result.Problem ?? (result.State == RunState.Unknown ? NoLongerThere : "The run failed. The details are in the server log.");
                    outcome = new RunOutcome(null, null, null, null, _problems[history]);
                }

                return;
            }

            _problems[history] = "The server never finished that run.";
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // Quasar is shutting down.
        }
        catch (Exception exception)
        {
            if (logger.IsEnabled(MonitorLogLevel.Debug))
                logger.LogDebug(exception, "Monitor lost touch with a run on {Server}.", server.Name);

            // A server restarting mid-run ends up here, and so does one that's only out of reach for a moment.
            _problems[history] = "The server stopped answering, so the run has no result yet. If the server still has it, it's added once the server answers. (" + exception.Message + ")";
            outcome = new RunOutcome(null, null, null, null, _problems[history]);
        }
        finally
        {
            StopFollowing(history, runId, answered);
            _running.TryRemove(history, out _);
            active.End(outcome);
            Changed?.Invoke();
        }
    }

    /// <summary>True once the saved runs on disk have all been read into the list, which happens once, at start-up.</summary>
    public bool Indexed => _indexed;

    /// <summary>
    /// Reads what's saved into the list, on the thread pool, the first time it's called. The collector calls it when it
    /// starts, before any page or plugin asks, so none of them ever waits for the disk.
    /// </summary>
    public void StartIndexing()
    {
        if (Interlocked.Exchange(ref _indexStarted, 1) == 0)
        {
            StateFiles.AdoptLegacyFolders(directory);
            _ = Task.Run(() => IndexAsync(lifetime.ApplicationStopping), CancellationToken.None);
        }
    }

    private async Task IndexAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!Directory.Exists(directory))
                return;

            foreach (string serverFolder in Directory.GetDirectories(directory))
            {
                // One server's folder that can't be read mustn't hide every other server's runs.
                try
                {
                    await IndexFolderAsync(serverFolder, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    logger.LogError(exception, "Monitor could not read the saved runs in {Folder}, so they're missing from the Runs tab until Monitor starts again.", serverFolder);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Quasar is shutting down.
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogError(exception, "Monitor could not read the list of saved runs, so they're missing from the Runs tab until Monitor starts again.");
        }
        finally
        {
            lock (_indexGate)
            {
                _indexed = true;
                _deletedWhileIndexing.Clear();
            }

            Changed?.Invoke();
        }
    }

    private async Task IndexFolderAsync(string serverFolder, CancellationToken cancellationToken)
    {
        string runs = Path.Combine(serverFolder, "runs");

        if (!Directory.Exists(runs))
            return;

        string key = Path.GetFileName(serverFolder);

        foreach (string path in Directory.GetFiles(runs, "*.json"))
        {
            string id = Path.GetFileNameWithoutExtension(path);

            if (TryTimeOf(id, out DateTime time) && await ReadAsync(path, cancellationToken).ConfigureAwait(false) is { } run)
                Remember(key, InfoOf(id, time, run), fromDisk: true);
        }
    }

    private static SavedRunInfo InfoOf(string id, DateTime time, RunResultResponse run) =>
        new(id, time, run.Seconds, run.SimSpeed, run.AverageFrameMs) { RequestedBy = run.RequestedBy };

    // A run the start-up read finds never replaces one saved since, or comes back after it was deleted.
    private void Remember(string folder, SavedRunInfo run, bool fromDisk)
    {
        lock (_indexGate)
        {
            if (fromDisk && _deletedWhileIndexing.Contains((folder, run.Id)))
                return;

            if (!_index.TryGetValue(folder, out Dictionary<string, SavedRunInfo>? runs))
                _index[folder] = runs = new Dictionary<string, SavedRunInfo>(StringComparer.Ordinal);

            if (!fromDisk || !runs.ContainsKey(run.Id))
                runs[run.Id] = run;
        }
    }

    private void ForgetSaved(string folder, string id)
    {
        lock (_indexGate)
        {
            if (_index.TryGetValue(folder, out Dictionary<string, SavedRunInfo>? runs))
                runs.Remove(id);

            if (!_indexed)
                _deletedWhileIndexing.Add((folder, id));
        }
    }

    /// <summary>
    /// This server's saved runs, newest first, from the list kept in memory, so it reads no files. Runs past the
    /// retention setting are left out, and <see cref="Prune"/> deletes them.
    /// </summary>
    public List<SavedRunInfo> List(string serverId)
    {
        DateTime oldest = DateTime.UtcNow - settings.Retention;
        var list = new List<SavedRunInfo>();

        lock (_indexGate)
        {
            if (_index.TryGetValue(StateFiles.FolderFor(serverId), out Dictionary<string, SavedRunInfo>? runs))
            {
                foreach (SavedRunInfo run in runs.Values)
                {
                    if (run.Time >= oldest)
                        list.Add(run);
                }
            }
        }

        list.Sort((first, second) => second.Time.CompareTo(first.Time));
        return list;
    }

    /// <summary>Deletes runs past the retention setting, going only by their names, so it reads nothing.</summary>
    public void Prune(string serverId)
    {
        string folder = Folder(serverId);

        if (!Directory.Exists(folder))
            return;

        DateTime oldest = DateTime.UtcNow - settings.Retention;
        string key = StateFiles.FolderFor(serverId);

        foreach (string path in Directory.GetFiles(folder, "*.json"))
        {
            string id = Path.GetFileNameWithoutExtension(path);

            if (TryTimeOf(id, out DateTime time) && time < oldest)
            {
                TryDelete(path);
                ForgetSaved(key, id);
            }
        }

        // What a crash left half written. Each run's name is new, so nothing would ever replace these.
        foreach (string path in Directory.GetFiles(folder, "*" + StateFiles.Unfinished))
        {
            if (File.GetLastWriteTimeUtc(path) < oldest)
                TryDelete(path);
        }
    }

    private static bool TryTimeOf(string id, out DateTime time) =>
        DateTime.TryParseExact(id, IdFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time);

    /// <summary>A saved run in full, read from its file, or null when there's no run with that id.</summary>
    public async Task<RunResultResponse?> LoadAsync(string serverId, string id, CancellationToken cancellationToken)
    {
        string? path = PathOf(serverId, id);
        return path != null && File.Exists(path) ? await ReadAsync(path, cancellationToken).ConfigureAwait(false) : null;
    }

    public void Delete(string serverId, string id)
    {
        string? path = PathOf(serverId, id);

        if (path != null)
        {
            TryDelete(path);
            ForgetSaved(StateFiles.FolderFor(serverId), id);
        }
    }

    private string Folder(string serverId) =>
        Path.Combine(directory, StateFiles.FolderFor(serverId), "runs");

    // Ids reach this from the page, so anything that isn't an id never touches a path.
    private string? PathOf(string serverId, string id) =>
        DateTime.TryParseExact(id, IdFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            ? Path.Combine(Folder(serverId), id + ".json")
            : null;

    private string? Save(string serverId, RunResultResponse result)
    {
        GameNames.Shorten(result);

        try
        {
            string folder = Folder(serverId);
            Directory.CreateDirectory(folder);
            string id;

            // A page's run and a lag run are saved from different threads, and either could take the other's name.
            lock (_saveGate)
            {
                if (!_latestSaved.TryGetValue(serverId, out List<(long Ended, string Id)>? latest))
                    _latestSaved[serverId] = latest = LatestOnDisk(folder);

                int already = result.EndedUtcTicks == 0L ? -1 : latest.FindIndex(run => run.Ended == result.EndedUtcTicks);

                if (already >= 0)
                    return latest[already].Id;

                DateTime time = DateTime.UtcNow;
                id = time.ToString(IdFormat, CultureInfo.InvariantCulture);

                // Ids go by the second, and several lag runs can arrive together after Quasar has been away.
                while (File.Exists(Path.Combine(folder, id + ".json")))
                {
                    time = time.AddSeconds(1d);
                    id = time.ToString(IdFormat, CultureInfo.InvariantCulture);
                }

                StateFiles.Write(Path.Combine(folder, id + ".json"), StateJson.Serialize(result));
                latest.Add((result.EndedUtcTicks, id));

                if (latest.Count > LatestSaved)
                    latest.RemoveAt(0);
            }

            if (TryTimeOf(id, out DateTime saved))
                Remember(StateFiles.FolderFor(serverId), InfoOf(id, saved, result), fromDisk: false);

            Saved?.Invoke(serverId, id);
            return id;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A run that's lost is something an admin needs to fix, so this is written whatever the log setting.
            if (_saveFailures.Due(serverId))
                logger.LogError(exception, "Monitor could not save a run for {Server}. It says so again in 10 minutes if it still can't.", NameOf(serverId));
            _problems[serverId] = "The run finished, but it couldn't be saved.";
            return null;
        }
    }

    // Quasar can restart between saving a run and hearing from the server that it finished.
    private static List<(long Ended, string Id)> LatestOnDisk(string folder)
    {
        var latest = new List<(long Ended, string Id)>();

        foreach (string path in Directory.GetFiles(folder, "*.json").OrderByDescending(path => path, StringComparer.Ordinal).Take(LatestSaved).Reverse())
        {
            try
            {
                if (StateJson.Deserialize<RunResultResponse>(File.ReadAllText(path)) is { } run)
                    latest.Add((run.EndedUtcTicks, Path.GetFileNameWithoutExtension(path)));
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                // The list of runs says so already when it reads this one.
            }
        }

        return latest;
    }

    // A server's name for the log, as the other services write it, or its history id once it isn't connected.
    private string NameOf(string serverId) =>
        servers.Connected().FirstOrDefault(server => server.HistoryId == serverId)?.Name ?? serverId;

    private async Task<RunResultResponse?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
#if NETCOREAPP
            string text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
#else
            string text;

            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true))
            using (var reader = new StreamReader(stream))
                text = await reader.ReadToEndAsync().ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
#endif
            return StateJson.Deserialize<RunResultResponse>(text);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Monitor could not read a saved run.");
            return null;
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Monitor could not delete a saved run.");
        }
    }
}
