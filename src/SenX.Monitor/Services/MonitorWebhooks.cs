#nullable enable
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>What happened to an incident that's worth a post.</summary>
public enum WebhookEvent
{
    Opened,
    EvidenceReady,
    Closed,

    /// <summary>A post held back for a freeze's evidence waited long enough, so it goes without it.</summary>
    HeldTooLong,
}

/// <summary>A post waiting to go. Only ids, so the words come from what's true when it's sent.</summary>
internal sealed record WebhookJob(WebhookEvent Event, string ServerId, string IncidentId, int Evidence = -1);

/// <summary>The last post to a webhook that failed, and what that means, such as "the webhook no longer exists".</summary>
public sealed record WebhookFailure(DateTime Time, string Meaning, string Advice);

/// <summary>How a test post went, in words for the page.</summary>
public sealed record WebhookTestResult(bool Sent, string Note);

/// <summary>
/// Posts incidents to a Discord webhook: when lag is noticed, when the evidence is in, and when it
/// ends. A freeze, which is one long frame, gets a single post when its evidence arrives. A webhook only
/// posts, so there's no bot to run and nothing to keep connected. Posts go out on their own queue, so
/// Discord being slow or down can't touch collection, and a failure is logged and shown on the page.
/// Nothing here runs unless a webhook is set.
/// </summary>
public sealed class MonitorWebhooks : BackgroundService
{
    private const int QueuedPosts = 64;
    private const int RowsPerField = 3;
    private const int MaxTitle = 256;
    private const int MaxDescription = 4096;
    private const int MaxFieldValue = 1024;
    private const int MaxFieldName = 256;
    private const int MaxEmbed = 6000;
    private const int AttemptsWhenLimited = 2;

    private const int ColorLag = 0xE5484D;
    private const int ColorEvidence = 0xF76B15;
    private const int ColorRecovered = 0x30A46C;
    private const int ColorEnded = 0x8B8D98;

    private const string Spike = "Spike";

    internal const string GoneMeaning = "the webhook no longer exists";
    internal const string GoneAdvice = "Create a new one and save it under Monitor > Incidents > Discord alerts.";

    private static readonly TimeSpan s_longestWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_defaultWait = TimeSpan.FromSeconds(5);

    private readonly MonitorIncidents _incidents;
    private readonly MonitorSettings _settings;
    private readonly HistoryStore _store;
    private readonly HttpClient _http;
    private readonly IMonitorLogger _logger;
    private readonly ConcurrentDictionary<(string Server, string Incident), byte> _held = new();

    // Held incidents whose open and close went out together, so their own close job has nothing left to say.
    private readonly ConcurrentDictionary<(string Server, string Incident), byte> _told = new();
    // By webhook, not by server: a test of the shared one isn't this server's own failing, and a webhook saved in place of
    // one that failed starts with a clean slate. Only kept in memory, as the settings keep the address itself.
    private readonly ConcurrentDictionary<string, WebhookFailure> _failures = new(StringComparer.Ordinal);
    private readonly Channel<WebhookJob> _queue = Channel.CreateBounded<WebhookJob>(new BoundedChannelOptions(QueuedPosts)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
    });

    /// <summary>
    /// <paramref name="http"/> stays its creator's and is never disposed here: Quasar shares one static client for the
    /// whole process (WebhookHttp), and Torch keeps one for as long as it runs.
    /// </summary>
    public MonitorWebhooks(MonitorIncidents incidents, MonitorSettings settings, HistoryStore store, HttpClient http, IMonitorLogger logger)
    {
        _incidents = incidents;
        _settings = settings;
        _store = store;
        _http = http;
        _logger = logger;

        incidents.Changed += (server, incident) => Queue(new WebhookJob(incident.Closed == null ? WebhookEvent.Opened : WebhookEvent.Closed, server, incident.Id));
        incidents.EvidenceArrived += (server, id, index) => Queue(new WebhookJob(WebhookEvent.EvidenceReady, server, id, index));
        settings.WebhooksChanged += ForgetUnusedFailures;
    }

    // The address is a secret, so one that was replaced or removed isn't kept for its last failure.
    private void ForgetUnusedFailures()
    {
        foreach (string url in _failures.Keys)
        {
            if (!_settings.UsesWebhook(url))
                _failures.TryRemove(url, out _);
        }
    }

    /// <summary>How long a freeze's post waits for its evidence before it goes without. A test shortens it.</summary>
    internal TimeSpan HoldFor { get; set; } = TimeSpan.FromSeconds(60);

#if NETCOREAPP
    /// <summary>How many posts are waiting to go. A test reads it.</summary>
    internal int Queued => _queue.Reader.Count;
#endif

    /// <summary>How many freezes' posts are held for their evidence. A test reads it.</summary>
    internal int Held => _held.Count;

    /// <summary>How many webhooks have a failure kept. A test reads it.</summary>
    internal int FailuresKept => _failures.Count;

    /// <summary>The last failed post to the webhook this server's alerts use now, if the last post to it failed.</summary>
    public WebhookFailure? LastFailure(string serverId) =>
        _settings.WebhookFor(serverId) is { } url ? _failures.GetValueOrDefault(url) : null;

    // These are raised under a lock, so this mustn't wait, and a server with no webhook costs nothing.
    private void Queue(WebhookJob job)
    {
        if (_settings.WebhookFor(job.ServerId) != null)
            _queue.Writer.TryWrite(job);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (WebhookJob job in _queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await SendAsync(job, stoppingToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                {
                    // A background service that throws stops all of Quasar, and one lost alert doesn't matter that much.
                    // The URL is a secret, so only the kind of failure goes in the log.
                    _logger.LogError("Monitor could not send a Discord alert for {Server}: {Failure}.", ServerLabel(job.ServerId), exception.GetType().Name);
                }
            }
        }
        catch (Exception) when (stoppingToken.IsCancellationRequested)
        {
            // Quasar is shutting down, and whatever that interrupted doesn't matter now.
        }
    }

    internal async Task SendAsync(WebhookJob job, CancellationToken cancellationToken)
    {
        string? url = _settings.WebhookFor(job.ServerId);
        StoredIncident? incident = _incidents.Load(job.ServerId, job.IncidentId);

        if (url == null || incident == null)
            return;

        var key = (job.ServerId, job.IncidentId);
        // Names are typed by admins and players, and this goes into a Discord channel, so it is made plain text first.
        string server = ChatReport.SafeForDiscord(ServerLabel(job.ServerId));
        string? link = IncidentLink(_settings.LinkAddress, job.ServerId, job.IncidentId);

        foreach (WebhookEmbed embed in Plan(job, server, incident, key, cancellationToken))
            await PostAsync(job.ServerId, url, Serialize(embed with { Url = link }), testOf: null, cancellationToken).ConfigureAwait(false);
    }

    // What to post for a job, which can be nothing, or two posts when a held one goes with its evidence. A held post
    // that never went out is never sent alone once its incident has closed: the open and the close go out together as
    // one story, so no post says lag is going on after it ended, and no close goes out without its open.
    // The service's own token stops a held post's timer when the service stops, so nothing is queued after that.
    private List<WebhookEmbed> Plan(WebhookJob job, string server, StoredIncident incident, (string, string) key, CancellationToken serviceToken)
    {
        switch (job.Event)
        {
            case WebhookEvent.Opened:
                // A freeze whose evidence came in before this was sent, as when the queue was busy or Quasar caught up after
                // a restart, gets its one post from the evidence's own job, so this says nothing.
                if (incident.Trigger == Spike && FirstSettled(incident) is { Report: { Reason: Spike, State: not RunState.Failed } })
                    return [];

                // The marker doesn't say what tripped. When the seconds before say it was a freeze, the post waits for the evidence.
                if (incident.Trigger == Spike && incident.Evidence.TrueForAll(evidence => evidence.Report == null && evidence.Lost == null))
                {
                    _held[key] = 0;
                    _ = Task.Delay(HoldFor, serviceToken).ContinueWith(
                        _ => Queue(job with { Event = WebhookEvent.HeldTooLong }),
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnRanToCompletion,
                        TaskScheduler.Default);
                    return [];
                }

                return [Compose(WebhookEvent.Opened, server, incident)];

            case WebhookEvent.HeldTooLong:
                if (!_held.TryRemove(key, out _))
                    return [];

                return incident.Closed == null ? [Compose(WebhookEvent.Opened, server, incident)] : [Told(key, server, incident)];

            case WebhookEvent.EvidenceReady:
                bool held = _held.TryRemove(key, out _);
                IncidentEvidence? evidence = job.Evidence >= 0 && job.Evidence < incident.Evidence.Count ? incident.Evidence[job.Evidence] : null;

                // A freeze's measured evidence is its one post. Evidence that failed doesn't say a freeze happened, so a held
                // post still goes first, as the open branch above treats it.
                if (!held || evidence?.Report is { Reason: Spike, State: not RunState.Failed })
                    return [Compose(WebhookEvent.EvidenceReady, server, incident, job.Evidence)];

                return incident.Closed == null
                    ? [Compose(WebhookEvent.Opened, server, incident), Compose(WebhookEvent.EvidenceReady, server, incident, job.Evidence)]
                    : [Told(key, server, incident), Compose(WebhookEvent.EvidenceReady, server, incident, job.Evidence)];

            default:
                if (_told.TryRemove(key, out _))
                    return [];

                // A freeze is one frame, and its one post has said all there is. Its post still waits for the evidence.
                if (IsLoneFreeze(incident))
                    return [];

                // A held open that never went out goes with its close, as one story.
                return _held.TryRemove(key, out _) ? [Story(server, incident)] : [Compose(WebhookEvent.Closed, server, incident)];
        }
    }

    // The first piece of evidence that came in, measured or lost, which is the one a freeze's post is made from.
    private static IncidentEvidence? FirstSettled(StoredIncident incident) => incident.Evidence.Find(evidence => evidence.Report != null || evidence.Lost != null);

    // The open and close of a held incident as one post, remembered so its close job doesn't post the close again.
    private WebhookEmbed Told((string Server, string Incident) key, string server, StoredIncident incident)
    {
        if (!IsLoneFreeze(incident))
            _told[key] = 0;

        return Story(server, incident);
    }

    /// <summary>
    /// One post for lag that had already ended before its first post went out: how it started and how it ended. A lone
    /// freeze is one frame, so its own post is the whole story.
    /// </summary>
    internal static WebhookEmbed Story(string server, StoredIncident incident)
    {
        WebhookEmbed started = Started(server, incident, over: true);

        if (IsLoneFreeze(incident))
            return started;

        WebhookEmbed ended = Ended(server, incident);
        return ended with { Description = started.Description + "\n" + ended.Description };
    }

    /// <summary>
    /// The page with an incident open on the Incidents tab, under the address an admin set under Discord alerts, or
    /// null when none is set.
    /// </summary>
    internal static string? IncidentLink(string? linkAddress, string serverId, string incidentId) =>
        linkAddress == null
            ? null
            : linkAddress + "monitor?server=" + Uri.EscapeDataString(serverId) + "&tab=Incidents&incident=" + Uri.EscapeDataString(incidentId);

    private static bool IsLoneFreeze(StoredIncident incident) =>
        incident.Evidence.Count <= 1 && MonitorIncidents.KindOf(incident) == Spike && incident.ClosedBy == MonitorIncidents.Recovered;

    /// <summary>
    /// Sends a harmless message to the webhook the page's box is about: the one for all servers, or this server's own.
    /// The note says how it went, with what a failure means.
    /// </summary>
    public async Task<WebhookTestResult> SendTestAsync(string serverId, bool forAll, CancellationToken cancellationToken)
    {
        string? url = forAll ? _settings.DefaultWebhookUrl : _settings.OwnWebhookUrl(serverId);

        if (url == null)
        {
            return new WebhookTestResult(false, forAll
                ? "There's no webhook for all servers yet. Paste one, tick For all servers, and save it first."
                : "This server has no webhook of its own. Paste one and save it, or tick For all servers to test the shared one.");
        }

        const string Title = "Monitor can post here";
        string description = forAll
            ? "Lag on every server without a webhook of its own will be reported in this channel."
            : "Lag on " + ChatReport.SafeForDiscord(ServerLabel(serverId)) + " will be reported in this channel.";

        string testOf = forAll ? "the webhook for all servers" : "the webhook for " + ServerLabel(serverId);
        (bool sent, WebhookFailure? failure) = await PostAsync(serverId, url, Serialize(new WebhookEmbed(Title, description, ColorRecovered, [])), testOf, cancellationToken).ConfigureAwait(false);

        if (sent)
            return new WebhookTestResult(true, forAll ? "Sent to the webhook for all servers. Check the channel." : "Sent to this server's webhook. Check the channel.");

        return new WebhookTestResult(false, "That didn't work: " + failure!.Meaning + ". " + failure.Advice);
    }

    /// <summary>Sends a test to whichever webhook this server's alerts would use. True when Discord took it.</summary>
    public async Task<bool> SendTestAsync(string serverId, CancellationToken cancellationToken)
    {
        WebhookTestResult result = await SendTestAsync(serverId, !_settings.HasOwnWebhook(serverId), cancellationToken).ConfigureAwait(false);
        return result.Sent;
    }

    // A title begins with the server, and the cluster when it's in one.
    private string ServerLabel(string serverId)
    {
        KnownServer? known = _store.KnownServers().Find(server => server.Id == serverId);

        if (known == null)
            return serverId;

        return known.Cluster.Length > 0 ? known.Name + " (" + known.Cluster + ")" : known.Name;
    }

    // A test names the webhook it tested in testOf, and an alert leaves it null, so a failure is logged as what it was.
    private async Task<(bool Sent, WebhookFailure? Failure)> PostAsync(string serverId, string url, string json, string? testOf, CancellationToken cancellationToken)
    {
        WebhookFailure failure;

        // The host is fixed here: only the webhook's id, token and thread come from the settings, so a post can only go to Discord.
        if (!MonitorSettings.TryGetWebhookPath(url, out string path))
            return (false, Failed(serverId, url, (GoneMeaning, GoneAdvice), testOf));

        try
        {
            for (int attempt = 0; attempt < AttemptsWhenLimited; attempt++)
            {
                using var content = new StringContent(json, Encoding.UTF8, "application/json");
                using HttpResponseMessage response = await _http.PostAsync("https://discord.com/api/webhooks/" + path, content, cancellationToken).ConfigureAwait(false);

                if (response.StatusCode != HttpStatusCode.TooManyRequests)
                {
                    if (response.IsSuccessStatusCode)
                    {
                        _failures.TryRemove(url, out _);
                        return (true, null);
                    }

                    return (false, Failed(serverId, url, MeaningOf(response.StatusCode), testOf));
                }

                // Nothing is left to try after the last one, so there is nothing to wait for. The worker has other alerts queued.
                if (attempt == AttemptsWhenLimited - 1)
                    break;

                TimeSpan wait = response.Headers.RetryAfter?.Delta ?? s_defaultWait;
                await Task.Delay(wait < s_longestWait ? wait : s_longestWait, cancellationToken).ConfigureAwait(false);
            }

            failure = Failed(serverId, url, testOf != null
                ? ("Discord is limiting posts, so the test was dropped", "It passes by itself. Try again in a minute.")
                : ("Discord is limiting posts, so one alert was dropped", "It passes by itself. Many alerts close together cause this."), testOf);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // The URL is a secret, so only the kind of failure goes in the log.
            failure = Failed(serverId, url, ("Monitor can't reach Discord", "Check this machine's internet connection or the firewall."), testOf);
        }

        return (false, failure);
    }

    internal static (string Meaning, string Advice) MeaningOf(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound => (GoneMeaning, GoneAdvice),
        _ => ("Discord refused the post, with status " + ((int)status).ToString(CultureInfo.InvariantCulture), "Try Send a test. If that fails too, create a new webhook."),
    };

    private WebhookFailure Failed(string serverId, string url, (string Meaning, string Advice) why, string? testOf)
    {
        var failure = new WebhookFailure(DateTime.UtcNow, why.Meaning, why.Advice);
        _failures[url] = failure;

        // It can have been replaced while the post was on its way.
        ForgetUnusedFailures();

        // An alert that didn't arrive is something an admin needs to know, so this is written whatever the log setting. A
        // test says it was one, and which webhook, as the shared one isn't any one server's.
        if (testOf != null)
            _logger.LogError("Monitor's test post to {Webhook} failed: {Meaning}. {Advice}", testOf, why.Meaning, why.Advice);
        else
            _logger.LogError("Monitor could not post a Discord alert for {Server}: {Meaning}. {Advice}", ServerLabel(serverId), why.Meaning, why.Advice);

        return failure;
    }

    /// <summary>
    /// The post for an event. For evidence, <paramref name="evidence"/> says which piece, and with none it's the latest
    /// that's settled. The text and the lists always come from the same piece.
    /// </summary>
    internal static WebhookEmbed Compose(WebhookEvent kind, string server, StoredIncident incident, int evidence = -1)
    {
        switch (kind)
        {
            case WebhookEvent.Opened:
            case WebhookEvent.HeldTooLong:
                return Started(server, incident);

            case WebhookEvent.EvidenceReady:
                int index = evidence >= 0 && evidence < incident.Evidence.Count
                    ? evidence
                    : incident.Evidence.FindLastIndex(item => item.Report != null || item.Lost != null);

                return index < 0
                    ? new WebhookEmbed("What's behind the lag on " + server, MonitorIncidents.ReasonOf(incident) + ".", ColorEvidence, []) { Time = incident.Opened }
                    : Evidence(server, incident, index);

            default:
                return Ended(server, incident);
        }
    }

    private static WebhookEmbed Started(string server, StoredIncident incident, bool over = false)
    {
        string kind = MonitorIncidents.KindOf(incident);
        var text = new StringBuilder("Started " + Clock(incident.Opened) + ".");
        string title;

        switch (kind)
        {
            case Spike:
                title = "Freeze on " + server;
                text.Append(incident.NoticedValue is { } ms ? Invariant($" One frame took {ms:0} ms.") : " One frame took far too long.");
                text.Append(Invariant($" Sim speed stayed {incident.LowestSim:0.00}."));
                break;
            case "FrameTime":
                title = "Lag on " + server + (incident.NoticedValue is { } p95 ? Invariant($": frame p95 {p95:0.0} ms") : string.Empty);
                text.Append(Invariant($" Frame p95 was over {incident.FrameP95AboveMs:0} ms for {incident.Seconds} s."));
                break;
            default:
                // The lowest seen so far, which is the sim speed at the trip until the next seconds arrive.
                double? sim = incident.LowestSim < 1d ? Math.Min(incident.LowestSim, incident.NoticedValue ?? 1d) : incident.NoticedValue;
                title = "Lag on " + server + (sim is { } low ? Invariant($": sim speed {low:0.00}") : string.Empty);

                if (incident.SimBelow > 0d)
                    text.Append(Invariant($" Sim speed was under {incident.SimBelow:0.00} for {incident.Seconds} s."));

                break;
        }

        if (kind != Spike && !over)
            text.Append(incident.RunSeconds > 0 || incident.Seconds == 0 ? " Monitor is measuring now, and the cause follows in about a minute." : " Monitor is gathering the evidence now, and it follows in about a minute.");

        return new WebhookEmbed(title, Join(text.ToString(), Unusual(incident)), ColorLag, []) { Time = incident.Opened };
    }

    private static WebhookEmbed Evidence(string server, StoredIncident incident, int index)
    {
        IncidentEvidence evidence = incident.Evidence[index];
        IncidentResultResponse? report = evidence.Report;
        bool later = incident.Evidence.Take(index).Any(item => item.Report != null || item.Lost != null);
        string title = later
            ? "Lag on " + server + " is still going (" + Minutes(evidence.Time - incident.Opened) + "): latest measurement"
            : "What's behind the lag on " + server;

        if (report == null)
            return new WebhookEmbed(title, evidence.Lost ?? MonitorIncidents.LostByWorker, ColorEnded, []) { Time = evidence.Time };

        if (report.State == RunState.Failed)
            return new WebhookEmbed(title, "Monitor could not gather the evidence for this lag. The error is in the server log.", ColorEnded, []) { Time = evidence.Time };

        // A freeze has one post, with everything in it.
        if (report.Reason == Spike && !later)
        {
            string freeze = Invariant($"One frame took {report.Value:0} ms at {Clock(evidence.Time)}. Sim speed stayed {incident.LowestSim:0.00}.");
            return new WebhookEmbed("Freeze on " + server, Join(freeze, Unusual(incident)), ColorEvidence, Fields(report)) { Time = incident.Opened };
        }

        string description = MonitorIncidents.ReasonOf(incident, report) + ". Measured at " + Clock(evidence.Time) + "."
            + (report.NoRun != null ? " No run, because " + report.NoRun + "." : string.Empty);

        return new WebhookEmbed(title, description, ColorEvidence, Fields(report)) { Time = evidence.Time };
    }

    private static WebhookEmbed Ended(string server, StoredIncident incident)
    {
        DateTime closed = incident.Closed ?? DateTime.UtcNow;
        string length = Minutes(closed - incident.Opened);

        return incident.ClosedBy switch
        {
            MonitorIncidents.Recovered => new WebhookEmbed(
                server + " recovered",
                Invariant($"{server} recovered after {length}. Lowest sim speed {incident.LowestSim:0.00}, worst frame {incident.WorstFrameMs:0} ms."),
                ColorRecovered,
                []) { Time = closed },
            MonitorIncidents.EndNotSeen => new WebhookEmbed(
                server + ": lag ended while Quasar was down",
                "Quasar was down when this lag ended, so how long it lasted isn't known.",
                ColorEnded,
                []) { Time = closed },
            MonitorIncidents.EndedIdle => new WebhookEmbed(
                server + ": lag ended, the node is idle",
                Invariant($"{server} has no part of the world left to run, after {length} of lag. Lowest sim speed {incident.LowestSim:0.00}, worst frame {incident.WorstFrameMs:0} ms."),
                ColorEnded,
                []) { Time = closed },
            _ => new WebhookEmbed(
                server + " restarted during lag",
                "Ended by a server restart. Lag ran at least " + length + " before that.",
                ColorEnded,
                []) { Time = closed },
        };
    }

    private static string? Unusual(StoredIncident incident) =>
        incident.Unusual.Count == 0 ? null : "Unusual for this server: " + string.Join("; ", incident.Unusual.Select(ChatReport.SafeForDiscord)) + ".";

    private static string Join(string first, string? second) => second == null ? first : first + "\n" + second;

    /// <summary>A time in a post, such as "03:12 UTC". Discord shows the post's own time in each reader's zone beside it.</summary>
    private static string Clock(DateTime time) => time.ToString("HH:mm", CultureInfo.InvariantCulture) + " UTC";

    /// <summary>How long, such as "45 s", "12 min" or "17 h 41 min": the same as the page shows.</summary>
    internal static string Minutes(TimeSpan length) => SenX.Monitor.Components.Lengths.Text(length);

    private static List<WebhookField> Fields(IncidentResultResponse report)
    {
        var fields = new List<WebhookField>();

        if (report.Run is { } run)
        {
            AddList(fields, "Grids", run, RunLists.Grids);
            AddList(fields, "Mods and plugins", run, RunLists.Mods);
            AddList(fields, "Scripts", run, RunLists.Scripts);
            AddList(fields, "Session components", run, RunLists.Session);
        }

        if (report.SlowCalls.Count > 0)
        {
            fields.Add(new WebhookField("Slowest calls", Lines(report.SlowCalls.Take(RowsPerField)
                .Select(call => Invariant($"{ChatReport.SafeForDiscord(call.Name)}: {call.Ms:0.0} ms")))));
        }

        return fields;
    }

    // Game thread time is what holds a frame up, so it leads, and worker time follows in brackets when there is any.
    private static void AddList(List<WebhookField> fields, string title, RunResultResponse run, string list)
    {
        List<RunRow> rows = run.Rows.Where(row => row.List == list).Take(RowsPerField).ToList();

        if (rows.Count > 0)
            fields.Add(new WebhookField(title + " (game thread ms/f)", Lines(rows.Select(Row))));
    }

    // A field's lines, one under the other.
    private static string Lines(IEnumerable<string> lines) =>
#if NETCOREAPP
        string.Join('\n', lines);
#else
        string.Join("\n", lines);
#endif

    internal static string Row(RunRow row) =>
        ChatReport.SafeForDiscord(row.Name) + ": " + row.MainMsPerFrame.ToString("0.00", CultureInfo.InvariantCulture)
        + (row.WorkerMsPerFrame >= 0.005d ? " (+" + row.WorkerMsPerFrame.ToString("0.00", CultureInfo.InvariantCulture) + " on workers)" : string.Empty);

    /// <summary>The JSON Discord takes. Mentions are off, because grid names are chosen by players, and one could be "@everyone".</summary>
    internal static string Serialize(WebhookEmbed embed)
    {
        string title = Cut(embed.Title, MaxTitle);
        string description = Cut(embed.Description, MaxDescription);
        List<WebhookField> kept = FitToEmbed(title, ref description, embed.Fields);
        var fields = kept.ConvertAll(field => new { name = field.Name, value = field.Value, inline = false });
        string timestamp = (embed.Time ?? DateTime.UtcNow).ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

        object post = embed.Url == null
            ? new { title, description, color = embed.Color, timestamp, fields }
            : new { title, description, color = embed.Color, timestamp, fields, url = embed.Url };

        return StateJson.Serialize(new
        {
            username = "Monitor",
            allowed_mentions = new { parse = Array.Empty<string>() },
            embeds = new[] { post },
        });
    }

    /// <summary>
    /// Discord refuses a whole embed whose title, description and fields come to more than 6000 characters, and a refused
    /// alert is never sent again. So the later fields give up text first, then the description, and every field keeps
    /// at least a mark, because an empty one is refused too.
    /// </summary>
    internal static List<WebhookField> FitToEmbed(string title, ref string description, IReadOnlyList<WebhookField> given)
    {
        var fields = given.Select(field => new WebhookField(Cut(field.Name, MaxFieldName), Cut(field.Value, MaxFieldValue))).ToList();
        int total = title.Length + description.Length + fields.Sum(field => field.Name.Length + field.Value.Length);

        for (int index = fields.Count - 1; index >= 0 && total > MaxEmbed; index--)
        {
            string value = fields[index].Value;
            int keep = Math.Max(1, value.Length - (total - MaxEmbed));
            string shorter = Cut(value, keep);
            total -= value.Length - shorter.Length;
            fields[index] = fields[index] with { Value = shorter };
        }

        if (total > MaxEmbed)
            description = Cut(description, Math.Max(1, description.Length - (total - MaxEmbed)));

        return fields;
    }

#if NETCOREAPP
    private static string Cut(string text, int most) => text.Length <= most ? text : $"{text.AsSpan(0, most - 1)}…";
#else
    private static string Cut(string text, int most) => text.Length <= most ? text : text.Substring(0, most - 1) + "…";
#endif

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// One post's content, before it becomes Discord's JSON. <see cref="Time"/> stamps it with when it happened, not when
/// it was sent, and <see cref="Url"/> links the title to the incident's page.
/// </summary>
internal sealed record WebhookEmbed(string Title, string Description, int Color, IReadOnlyList<WebhookField> Fields)
{
    public DateTime? Time { get; init; }

    public string? Url { get; init; }
}

internal sealed record WebhookField(string Name, string Value);
