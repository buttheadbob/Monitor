#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using SenX.Monitor.Api;

namespace SenX.Monitor.Magnetar.Reporting;

/// <summary>
/// The answers behind Monitor's topics on PluginSdk's plugin message channel, which is how other server plugins on
/// Magnetar reach Monitor: one topic per tool, with JSON in and a <see cref="MonitorMessageReply{T}"/> out. These are the
/// same tools, with the same replies, as <see cref="IMonitorServerApi"/>, so nothing of Monitor's has to load into the
/// plugin asking. This only reads and writes JSON. <see cref="MessageApi"/> puts it on the channel.
/// </summary>
internal sealed class ApiTopics
{
    /// <summary>The most a reply can carry, which is the channel's limit for one message.</summary>
    internal const int MaxReplyBytes = 64 * 1024;

    // Below the channel's 30 second limit, so the caller hears that a run is still going rather than timing out.
    private static readonly TimeSpan s_longestWait = TimeSpan.FromSeconds(25);

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    // Never TypeNameHandling: what arrives comes from another plugin, and only these records are ever made from it.
    private static readonly JsonSerializerSettings s_json = new()
    {
        Converters = { new StringEnumConverter() },
        DateTimeZoneHandling = DateTimeZoneHandling.Utc,
        TypeNameHandling = TypeNameHandling.None,
        MaxDepth = 32,
    };

    private const int RunsKept = 32;

    // Looks inside and audits whose reply said they were still going, so asking the same again gets their result.
    private const int PendingKept = 16;

    // How long a finished one waits to be asked for. Older, it reads as stale, and asking the same starts a new one.
    private static readonly TimeSpan s_keptFor = TimeSpan.FromMinutes(2);

    private readonly Func<IMonitorServerApi?> _api;
    private readonly object _runsGate = new();
    private readonly Queue<(long Cursor, MonitorRunFinished Run)> _runs = new();
    private long _runCursor;
    private IMonitorServerApi? _listeningTo;
    private readonly object _pendingGate = new();
    private readonly Dictionary<string, Kept> _pending = new(StringComparer.Ordinal);

    public ApiTopics(Func<IMonitorServerApi?> api) => _api = api;

    /// <summary>How long a run, a look inside or an audit is waited for before the reply says it's still going.</summary>
    internal TimeSpan LongestWait { get; set; } = s_longestWait;

    /// <summary>How long a finished look inside or audit is kept for whoever asked to collect it.</summary>
    internal TimeSpan KeptFor { get; set; } = s_keptFor;

    /// <summary>Every topic there's an answer for.</summary>
    public static IReadOnlyList<string> Topics { get; } =
    [
        MonitorTopics.Latest, MonitorTopics.Status, MonitorTopics.Request, MonitorTopics.Players, MonitorTopics.Factions,
        MonitorTopics.Top, MonitorTopics.Samples, MonitorTopics.History, MonitorTopics.Costs, MonitorTopics.CostHistory,
        MonitorTopics.ChartImage, MonitorTopics.Events, MonitorTopics.Compare, MonitorTopics.Measure, MonitorTopics.CurrentRun,
        MonitorTopics.SavedRuns, MonitorTopics.SavedRun, MonitorTopics.Incidents, MonitorTopics.FindMethods,
        MonitorTopics.LookInside, MonitorTopics.Patches, MonitorTopics.Audit, MonitorTopics.RunsFinished,
    ];

    /// <summary>
    /// Starts keeping the runs that finish, for <see cref="MonitorTopics.RunsFinished"/>. <see cref="MessageApi"/> calls it
    /// every frame, so the list follows whichever API Monitor has registered, also one registered after the topics went
    /// on. Nothing has changed costs one reference compare.
    /// </summary>
    public void Listen()
    {
        IMonitorServerApi? api = _api();

        if (ReferenceEquals(api, _listeningTo))
            return;

        if (_listeningTo != null)
            _listeningTo.RunFinished -= OnRunFinished;

        _listeningTo = api;

        if (api != null)
            api.RunFinished += OnRunFinished;
    }

    public void StopListening()
    {
        if (_listeningTo != null)
            _listeningTo.RunFinished -= OnRunFinished;

        _listeningTo = null;
    }

    private void OnRunFinished(MonitorRunFinished run)
    {
        lock (_runsGate)
        {
            _runs.Enqueue((++_runCursor, run));

            while (_runs.Count > RunsKept)
                _runs.Dequeue();
        }
    }

    /// <summary>
    /// The reply to one message, as UTF-8 JSON. It never throws: a request that can't be read, a Monitor that has shut
    /// itself down and a reply too big for the channel all come back as a reply that says so.
    /// </summary>
    public async Task<byte[]> AnswerAsync(string topic, byte[]? payload, CancellationToken cancellationToken)
    {
        string json;

        try
        {
            json = await ReplyAsync(topic, payload == null || payload.Length == 0 ? "{}" : s_utf8.GetString(payload), cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            json = Failed("The request couldn't be read as JSON for topic " + topic + ": " + exception.Message);
        }
        catch (OperationCanceledException)
        {
            json = Failed("Monitor is shutting down.");
        }
        catch (Exception exception)
        {
            // An error, so it's written whatever Debug logs says: the reply sends whoever asked to read it.
            MonitorLog.Error("A plugin's request to Monitor on " + topic + " failed.", exception);
            json = Failed("Monitor couldn't answer that request. The server log says why.");
        }

        byte[] reply = s_utf8.GetBytes(json);

        return reply.Length <= MaxReplyBytes
            ? reply
            : s_utf8.GetBytes(Failed("The reply is larger than the 64 KB one message can carry. Ask for a shorter range, fewer lists or fewer rows."));
    }

    private async Task<string> ReplyAsync(string topic, string body, CancellationToken token)
    {
        if (topic == MonitorTopics.RunsFinished)
            return RunsSince(Read<MonitorRunsFinishedRequest>(body)?.After ?? 0L);

        if (_api() is not { } api)
            return Failed("Monitor isn't ready yet, or it has shut itself down. The server log says which.");

        switch (topic)
        {
            case MonitorTopics.Latest:
                return Done(api.Latest());
            case MonitorTopics.Status:
                return Done(api.Status());
            case MonitorTopics.Request:
                MonitorRequest request = Read<MonitorRequest>(body) ?? new MonitorRequest();
                return await WaitedAsync(() => api.RequestAsync(request with { Lists = request.Lists ?? [], RequestedBy = Label(request.RequestedBy) }, token)).ConfigureAwait(false);
            case MonitorTopics.Players:
                return Done(await api.PlayersAsync(token).ConfigureAwait(false));
            case MonitorTopics.Factions:
                return Done(await api.FactionsAsync(token).ConfigureAwait(false));
            case MonitorTopics.Top:
                MonitorTopRequest top = Required<MonitorTopRequest>(body);
                return Done(await api.TopAsync(top.List, Math.Max(1, Math.Min(50, top.Count)), token).ConfigureAwait(false));
            case MonitorTopics.Samples:
                MonitorSamplesRequest samples = Required<MonitorSamplesRequest>(body);
                return Done(await api.SamplesAsync(samples.From, samples.To, samples.Lists ?? [], samples.Top, token).ConfigureAwait(false));
            case MonitorTopics.History:
                MonitorRange history = Required<MonitorRange>(body);
                return Done(await api.HistoryAsync(history.From, history.To, token).ConfigureAwait(false));
            case MonitorTopics.Costs:
                MonitorCostsRequest costs = Required<MonitorCostsRequest>(body);
                return Done(await api.CostsAsync(costs.From, costs.To, costs.Lists ?? [], token).ConfigureAwait(false));
            case MonitorTopics.CostHistory:
                MonitorCostHistoryRequest cost = Required<MonitorCostHistoryRequest>(body);
                return Done(cost.Id is { } id
                    ? await api.CostHistoryAsync(cost.List, id, cost.From, cost.To, token).ConfigureAwait(false)
                    : await api.CostHistoryAsync(cost.List, cost.Name ?? string.Empty, cost.From, cost.To, token).ConfigureAwait(false));
            case MonitorTopics.ChartImage:
                MonitorChartRequest chart = Required<MonitorChartRequest>(body);
                return Done(await api.ChartImageAsync(chart.Chart, chart.From, chart.To, chart.Width, chart.Height, token).ConfigureAwait(false));
            case MonitorTopics.Events:
                MonitorRange events = Required<MonitorRange>(body);
                return Done(await api.EventsAsync(events.From, events.To, token).ConfigureAwait(false));
            case MonitorTopics.Compare:
                MonitorCompareRequest compare = Required<MonitorCompareRequest>(body);
                return Done(await api.CompareAsync(compare.Before, compare.After, compare.Lists ?? [], token).ConfigureAwait(false));
            case MonitorTopics.Measure:
                MonitorRunOptions options = Read<MonitorRunOptions>(body) ?? new MonitorRunOptions();
                return await WaitedAsync(() => api.MeasureAsync(options with { Lists = options.Lists ?? [], RequestedBy = Label(options.RequestedBy) }, token)).ConfigureAwait(false);
            case MonitorTopics.CurrentRun:
                return Done(api.CurrentRun());
            case MonitorTopics.SavedRuns:
                return Done(await api.SavedRunsAsync(token).ConfigureAwait(false));
            case MonitorTopics.SavedRun:
                MonitorSavedRunRequest saved = Read<MonitorSavedRunRequest>(body) ?? new MonitorSavedRunRequest(null, []);
                return Done(await api.SavedRunAsync(saved.Id, saved.Lists ?? [], token).ConfigureAwait(false));
            case MonitorTopics.Incidents:
                return Done(await api.IncidentsAsync(token).ConfigureAwait(false));
            case MonitorTopics.FindMethods:
                MonitorFindMethodsRequest find = Required<MonitorFindMethodsRequest>(body);
                return Done(await api.FindMethodsAsync(find.Text ?? string.Empty, token).ConfigureAwait(false));
            case MonitorTopics.LookInside:
                MonitorLookInsideRequest inside = Required<MonitorLookInsideRequest>(body);
                inside = inside with { RequestedBy = Label(inside.RequestedBy) };
                string insideKey = PendingKey(topic, inside.RequestedBy, inside.MethodId);
                return await KeptReplyAsync<MonitorInside>(insideKey).ConfigureAwait(false)
                       ?? await WaitedAsync(() => api.LookInsideAsync(inside.MethodId ?? string.Empty, inside.Seconds, inside.RequestedBy ?? string.Empty, token), insideKey).ConfigureAwait(false);
            case MonitorTopics.Patches:
                return Done(await api.PatchesAsync(token).ConfigureAwait(false));
            case MonitorTopics.Audit:
                MonitorAuditRequest audit = Required<MonitorAuditRequest>(body);
                audit = audit with { RequestedBy = Label(audit.RequestedBy) };
                string auditKey = PendingKey(topic, audit.RequestedBy, audit.Methods == null ? null : JoinKeys(audit.Methods));
                return await KeptReplyAsync<MonitorAudit>(auditKey).ConfigureAwait(false)
                       ?? await WaitedAsync(() => api.AuditAsync(audit.Methods ?? [], audit.Seconds, audit.RequestedBy ?? string.Empty, token), auditKey).ConfigureAwait(false);
            default:
                return Failed("Monitor has no topic called " + topic + ".");
        }
    }

    private const int LabelLimit = 64;

    /// <summary>
    /// What a plugin calls itself in a request. It is the plugin's own word, and it goes into the log, the saved run and the
    /// page's "Started by", so it is made one short line first: a line break could start a line of the log that nothing wrote.
    /// </summary>
    internal static string Label(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var label = new System.Text.StringBuilder(Math.Min(text!.Length, LabelLimit));

        foreach (char letter in text)
        {
            if (label.Length >= LabelLimit)
                break;

            label.Append(char.IsControl(letter) || letter == '\u2028' || letter == '\u2029' ? ' ' : letter);
        }

        return label.ToString().Trim();
    }

    // The same plugin asking for the same methods is the same request, whatever the seconds.
    // A character no topic, plugin name or method id holds, so two different requests can't make the same key.
    private const string KeySeparator = "\u0001";

    private static string PendingKey(string topic, string? requestedBy, string? methods) =>
        topic + KeySeparator + (requestedBy ?? string.Empty) + KeySeparator + (methods ?? string.Empty);

    private static string JoinKeys(IEnumerable<string> methods) =>
#if NETCOREAPP
        string.Join('\u0001', methods);
#else
        string.Join(KeySeparator, methods);
#endif

    /// <summary>
    /// The reply for a look inside or an audit asked for again after its first reply said it was still going: its result
    /// once it's done, given once, or still going. Null when nothing is kept for it, or what's kept finished longer ago
    /// than <see cref="KeptFor"/>, so it starts as a new one.
    /// </summary>
    private async Task<string?> KeptReplyAsync<T>(string key)
    {
        Task kept;
        lock (_pendingGate)
        {
            if (!_pending.TryGetValue(key, out Kept? entry))
                return null;

            kept = entry.Work;

            if (kept.IsCompleted)
            {
                _pending.Remove(key);

                if (entry.Stale(Stopwatch.GetTimestamp(), KeptFor))
                    return null;
            }
        }

        if (!kept.IsCompleted)
            return Serialize(new MonitorMessageReply<T> { Version = MonitorTopics.Version, Ok = true, Pending = true });

        // A failure was logged when it happened, by the continuation WaitedAsync left. The work is done, so this await
        // only takes its result and never waits.
        if (kept.Status == TaskStatus.RanToCompletion && kept is Task<T> done)
            return Done(await done.ConfigureAwait(false));

        return Failed("It failed after its first reply. The server log says why.");
    }

    // A run, a look inside or an audit can take longer than the channel waits, so after a while the reply says it's going.
    // Work given a key is kept when it outlasts the wait, so asking the same again gets its result (see KeptReplyAsync).
    private async Task<string> WaitedAsync<T>(Func<Task<T>> start, string? keep = null)
    {
        Task<T> work = start();

        // The timer stops when this returns, whichever finished first.
        using var timeout = new CancellationTokenSource(LongestWait);
        var timedOut = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

#if NETCOREAPP
        await using (timeout.Token.Register(() => timedOut.TrySetResult(true)).ConfigureAwait(false))
#else
        using (timeout.Token.Register(() => timedOut.TrySetResult(true)))
#endif
        {
            if (await Task.WhenAny(work, timedOut.Task).ConfigureAwait(false) == work)
                return Done(await work.ConfigureAwait(false));
        }

        // Nobody waits for work that outlived its reply, so a failure is logged here rather than lost. An error, so it's
        // written whatever Debug logs says.
        _ = work.ContinueWith(
            finished => MonitorLog.Error("A plugin's Monitor run failed after its reply had gone.", finished.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);

        if (keep != null)
            Keep(keep, work);

        return Serialize(new MonitorMessageReply<T> { Version = MonitorTopics.Version, Ok = true, Pending = true });
    }

    private void Keep(string key, Task work)
    {
        var kept = new Kept(work);
        _ = work.ContinueWith(
            static (_, state) => ((Kept)state!).Finish(Stopwatch.GetTimestamp()),
            kept,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        lock (_pendingGate)
        {
            // Plugins get one look inside or audit a minute, so this stays small. Finished ones nobody collected in time
            // go whenever one is added, and should it fill, every finished one goes first.
            long now = Stopwatch.GetTimestamp();
            bool full = _pending.Count >= PendingKept && !_pending.ContainsKey(key);

            foreach (KeyValuePair<string, Kept> entry in new List<KeyValuePair<string, Kept>>(_pending))
            {
                if (entry.Value.Work.IsCompleted && (full || entry.Value.Stale(now, KeptFor)))
                    _pending.Remove(entry.Key);
            }

            if (_pending.Count >= PendingKept && !_pending.ContainsKey(key))
                return;

            _pending[key] = kept;
        }
    }

    /// <summary>Kept work, and when it finished, so a result nobody collected for a while isn't given as new.</summary>
    private sealed class Kept(Task work)
    {
        // Zero until the work's continuation stamps it. Work that has finished but isn't stamped yet just finished.
        private long _finishedAt;

        public Task Work { get; } = work;

        public void Finish(long at) => Volatile.Write(ref _finishedAt, at == 0L ? 1L : at);

        public bool Stale(long now, TimeSpan keptFor)
        {
            long finishedAt = Volatile.Read(ref _finishedAt);
            return finishedAt != 0L && now - finishedAt > (long)(keptFor.TotalSeconds * Stopwatch.Frequency);
        }
    }

    private string RunsSince(long after)
    {
        var runs = new List<MonitorRunFinished>();
        long cursor;
        bool missed;

        lock (_runsGate)
        {
            cursor = _runCursor;
            long oldest = _runs.Count > 0 ? _runs.Peek().Cursor : cursor + 1L;

            // A cursor from before Monitor started, or from a later one, starts again from what's kept.
            if (after > cursor)
                after = 0L;

            missed = after > 0L && after < oldest - 1L;

            foreach ((long Cursor, MonitorRunFinished Run) kept in _runs)
            {
                if (kept.Cursor > after)
                    runs.Add(kept.Run);
            }
        }

        return Done(new MonitorRunsFinished(cursor, runs, missed));
    }

    private static T? Read<T>(string body)
        where T : class =>
        JsonConvert.DeserializeObject<T>(body, s_json);

    private static T Required<T>(string body)
        where T : class =>
        Read<T>(body) ?? throw new JsonSerializationException("The request is empty.");

    private static string Done<T>(T result) =>
        Serialize(new MonitorMessageReply<T> { Version = MonitorTopics.Version, Ok = true, Result = result });

    internal static string Failed(string error) =>
        Serialize(new MonitorMessageReply<object> { Version = MonitorTopics.Version, Ok = false, Error = error });

    internal static string Serialize<T>(T value) => JsonConvert.SerializeObject(value, s_json);

    internal static T? Deserialize<T>(byte[] json) => JsonConvert.DeserializeObject<T>(s_utf8.GetString(json), s_json);
}
