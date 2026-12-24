using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

public sealed class MonitorWebhooksTests : IDisposable
{
    private const string Server = "server-1";
    private const string OwnUrl = "https://discord.com/api/webhooks/1/own";
    private const string SharedUrl = "https://discord.com/api/webhooks/2/shared";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime _started = DateTime.UtcNow.AddHours(-1);
    private readonly ScriptedServers _servers = new();
    private readonly FakeDiscord _discord = new();
    private readonly MonitorSettings _settings;
    private readonly HistoryStore _store;
    private readonly MonitorIncidents _incidents;
    private readonly MonitorWebhooks _webhooks;
    private readonly ServiceProvider _provider;
    private readonly HttpClient _http;

    public MonitorWebhooksTests()
    {
        _settings = new MonitorSettings(_directory);
        _store = new HistoryStore(_directory, _settings, NoLog.Instance);
        _incidents = new MonitorIncidents(
            _servers,
            _directory,
            _settings,
            new MonitorBaselines(_store, _settings, NoLog.Instance),
            NoLog.Instance);
        var services = new ServiceCollection();
        services.AddHttpClient(nameof(MonitorWebhooksTests)).ConfigurePrimaryHttpMessageHandler(() => _discord).RemoveAllLoggers();
        _provider = services.BuildServiceProvider();
        // The service borrows its client, so the test owns it and disposes it.
        _http = _provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(MonitorWebhooksTests));
        _webhooks = new MonitorWebhooks(_incidents, _settings, _store, _http, NoLog.Instance);
    }

    public void Dispose()
    {
        _webhooks.Dispose();
        _http.Dispose();
        _provider.Dispose();
        _discord.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private sealed class FakeDiscord : HttpMessageHandler
    {
        private readonly object _gate = new();

        public List<(string Url, string Body)> Posts { get; } = [];

        public Queue<HttpStatusCode> Replies { get; } = new();

        public bool Down { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Down)
                throw new HttpRequestException("Discord is down.");

            string body = await request.Content!.ReadAsStringAsync(cancellationToken);

            lock (_gate)
                Posts.Add((request.RequestUri!.ToString(), body));

            var response = new HttpResponseMessage(Replies.Count > 0 ? Replies.Dequeue() : HttpStatusCode.NoContent);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(1));

            return response;
        }
    }

    private string Open()
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };
        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = TimeSpan.FromSeconds(100).Ticks, Kind = HistoryMarkerKind.LagTripped, Value = 1U });
        _incidents.Apply(Server, batch);

        return _incidents.List(Server)[0].Id;
    }

    private Task SendAsync(WebhookEvent kind, string id) => _webhooks.SendAsync(new WebhookJob(kind, Server, id), CancellationToken.None);

    private static StoredIncident Incident(string closedBy = "Recovered")
    {
        var opened = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);

        return new StoredIncident { Opened = opened, Closed = opened.AddMinutes(2), ClosedBy = closedBy, LowestSim = 0.62d, WorstFrameMs = 240d };
    }

    [Fact]
    public async Task Lag_is_posted_to_the_servers_webhook()
    {
        _settings.SetWebhook(Server, OwnUrl);

        await SendAsync(WebhookEvent.Opened, Open());

        (string url, string body) = Assert.Single(_discord.Posts);
        Assert.Equal(OwnUrl, url);
        Assert.Contains("Lag on " + Server, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_webhook_means_nothing_is_posted()
    {
        await SendAsync(WebhookEvent.Opened, Open());

        Assert.Empty(_discord.Posts);
    }

    [Fact]
    public async Task A_server_without_its_own_uses_the_one_for_all()
    {
        _settings.SetWebhook(null, SharedUrl);

        await SendAsync(WebhookEvent.Opened, Open());

        Assert.Equal(SharedUrl, Assert.Single(_discord.Posts).Url);
    }

    [Fact]
    public async Task A_servers_own_webhook_comes_first()
    {
        _settings.SetWebhook(null, SharedUrl);
        _settings.SetWebhook(Server, OwnUrl);

        await SendAsync(WebhookEvent.Opened, Open());

        Assert.Equal(OwnUrl, Assert.Single(_discord.Posts).Url);
    }

    [Fact]
    public async Task A_server_name_is_used_when_its_known()
    {
        _store.NoteServer(new MonitorServer("node", "Main Server", Server));
        _settings.SetWebhook(Server, OwnUrl);

        await SendAsync(WebhookEvent.Opened, Open());

        Assert.Contains("Lag on Main Server", _discord.Posts[0].Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://discord.com/api/webhooks/1/abc", true)]
    [InlineData("https://ptb.discord.com/api/webhooks/1/abc", true)]
    [InlineData("https://canary.discord.com/api/webhooks/1/abc", true)]
    [InlineData("https://discordapp.com/api/webhooks/1/abc", true)]
    [InlineData("http://discord.com/api/webhooks/1/abc", false)]
    [InlineData("https://discord.com/other/1/abc", false)]
    [InlineData("https://discord.com.example.net/api/webhooks/1/abc", false)]
    [InlineData("https://example.com/api/webhooks/1/abc", false)]
    [InlineData("https://localhost/api/webhooks/1/abc", false)]
    [InlineData("not a url", false)]
    // The shape of the address is checked as a post checks it, so what is saved can be posted to.
    [InlineData("https://discord.com/api/webhooks/x/abc", false)]
    [InlineData("https://discord.com/api/webhooks/1/abc/extra", false)]
    [InlineData("https://discord.com/api/webhooks/1/abc?thread_id=x", false)]
    [InlineData("https://discord.com/api/webhooks/1/abc?thread_id=5", true)]
    public void Only_Discord_webhooks_are_taken(string url, bool taken)
    {
        Assert.Equal(taken, _settings.SetWebhook(Server, url));
        Assert.Equal(taken, _settings.WebhookFor(Server) != null);
    }

    [Fact]
    public void A_null_webhook_in_the_settings_file_is_dropped_and_the_others_still_load()
    {
        Directory.CreateDirectory(_directory);
        StateFiles.Write(Path.Combine(_directory, "settings.json"), "{\"Webhooks\":{\"gone\":null,\"kept\":\"" + OwnUrl + "\"},\"DefaultWebhook\":null}");

        var reopened = new MonitorSettings(_directory);

        Assert.Equal(OwnUrl, reopened.WebhookFor("kept"));
        Assert.Null(reopened.WebhookFor("gone"));
        Assert.Null(reopened.TakeProblem());
    }

    [Fact]
    public void Removing_a_webhook_stops_it()
    {
        _settings.SetWebhook(Server, OwnUrl);

        Assert.True(_settings.SetWebhook(Server, null));

        Assert.Null(_settings.WebhookFor(Server));
    }

    [Fact]
    public void A_webhook_is_still_there_after_a_Quasar_restart()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _settings.SetWebhook(null, SharedUrl);

        var reopened = new MonitorSettings(_directory);

        Assert.Equal(OwnUrl, reopened.WebhookFor(Server));
        Assert.Equal(SharedUrl, reopened.WebhookFor("another"));
    }

    [Fact]
    public void Changing_limits_leaves_webhooks_alone()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _settings.Triggers = new TriggerSettings();

        Assert.Equal(OwnUrl, new MonitorSettings(_directory).WebhookFor(Server));
    }

    [Fact]
    public void Mentions_are_off_because_players_choose_grid_names()
    {
        string json = MonitorWebhooks.Serialize(new WebhookEmbed("Title", "@everyone", 1, []));

        using JsonDocument document = JsonDocument.Parse(json);

        Assert.Equal(0, document.RootElement.GetProperty("allowed_mentions").GetProperty("parse").GetArrayLength());
    }

    [Fact]
    public void Long_text_is_cut_to_what_Discord_takes()
    {
        string json = MonitorWebhooks.Serialize(new WebhookEmbed(new string('a', 500), new string('b', 5000), 1, [new WebhookField("Name", new string('c', 2000))]));

        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement embed = document.RootElement.GetProperty("embeds")[0];

        Assert.Equal(256, embed.GetProperty("title").GetString()!.Length);
        Assert.Equal(4096, embed.GetProperty("description").GetString()!.Length);
        Assert.Equal(1024, embed.GetProperty("fields")[0].GetProperty("value").GetString()!.Length);
    }

    [Fact]
    public void An_embed_over_Discords_total_is_cut_to_it_and_no_field_is_left_empty()
    {
        WebhookField[] fields = Enumerable.Range(0, 5).Select(index => new WebhookField(new string('n', 100), new string('v', 2000))).ToArray();
        string json = MonitorWebhooks.Serialize(new WebhookEmbed(new string('a', 500), new string('b', 5000), 1, fields));

        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement embed = document.RootElement.GetProperty("embeds")[0];
        int total = embed.GetProperty("title").GetString()!.Length + embed.GetProperty("description").GetString()!.Length;

        JsonElement listed = embed.GetProperty("fields");

        for (int index = 0; index < listed.GetArrayLength(); index++)
        {
            string value = listed[index].GetProperty("value").GetString()!;
            Assert.NotEmpty(value);
            total += listed[index].GetProperty("name").GetString()!.Length + value.Length;
        }

        Assert.True(total <= 6000, "The embed is " + total.ToString(System.Globalization.CultureInfo.InvariantCulture) + " characters.");
    }

    [Fact]
    public void The_evidence_post_names_the_cause()
    {
        StoredIncident incident = Incident();
        incident.Evidence.Add(new IncidentEvidence
        {
            Report = new IncidentResultResponse
            {
                Reason = "SimSpeed",
                Value = 0.62d,
                Run = new RunResultResponse { Rows = [new RunRow { List = RunLists.Grids, Name = "Big Ship", MainMsPerFrame = 3d, WorkerMsPerFrame = 1d }] },
                SlowCalls = [new SlowCallRow { Name = "Drill", Ms = 40d }],
            },
        });

        WebhookEmbed embed = MonitorWebhooks.Compose(WebhookEvent.EvidenceReady, "Main", incident);

        Assert.Contains("0.62", embed.Description, StringComparison.Ordinal);
        Assert.Equal("Big Ship: 3.00 (+1.00 on workers)", embed.Fields.Single(field => field.Name == "Grids (game thread ms/f)").Value);
        Assert.Equal("Drill: 40.0 ms", embed.Fields.Single(field => field.Name == "Slowest calls").Value);
    }

    [Fact]
    public void Lists_with_nothing_in_them_arent_posted()
    {
        WebhookEmbed embed = MonitorWebhooks.Compose(WebhookEvent.EvidenceReady, "Main", Incident());

        Assert.Empty(embed.Fields);
    }

    [Fact]
    public void The_recovery_post_says_how_long_and_how_bad()
    {
        WebhookEmbed embed = MonitorWebhooks.Compose(WebhookEvent.Closed, "Main", Incident());

        Assert.Equal("Main recovered", embed.Title);
        Assert.Contains("Main recovered after 2 min.", embed.Description, StringComparison.Ordinal);
        Assert.Contains("0.62", embed.Description, StringComparison.Ordinal);
        Assert.Contains("240 ms", embed.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void A_restart_during_lag_isnt_called_a_recovery()
    {
        WebhookEmbed embed = MonitorWebhooks.Compose(WebhookEvent.Closed, "Main", Incident("Server restarted"));

        Assert.Equal("Main restarted during lag", embed.Title);
        Assert.Equal("Ended by a server restart. Lag ran at least 2 min before that.", embed.Description);
    }

    [Fact]
    public void The_lag_post_uses_what_is_known_when_it_starts()
    {
        StoredIncident incident = Incident();
        incident.Closed = null;
        incident.Opened = new DateTime(2026, 3, 1, 3, 12, 0, DateTimeKind.Utc);
        incident.Trigger = "SimSpeed";
        incident.NoticedValue = 0.7d;
        incident.SimBelow = 0.9d;
        incident.Seconds = 5;
        incident.RunSeconds = 5;
        incident.Unusual = ["Physics: 12.0 ms/f, normally 3.0"];

        WebhookEmbed embed = MonitorWebhooks.Compose(WebhookEvent.Opened, "Main", incident);

        Assert.Equal("Lag on Main: sim speed 0.62", embed.Title);
        Assert.StartsWith("Started 03:12 UTC. Sim speed was under 0.90 for 5 s. Monitor is measuring now, and the cause follows in about a minute.", embed.Description, StringComparison.Ordinal);
        Assert.Contains("Unusual for this server", embed.Description, StringComparison.Ordinal);
        Assert.Equal(incident.Opened, embed.Time);
    }

    [Fact]
    public void Posts_are_stamped_with_when_it_happened()
    {
        StoredIncident incident = Incident();

        using JsonDocument document = JsonDocument.Parse(MonitorWebhooks.Serialize(MonitorWebhooks.Compose(WebhookEvent.Closed, "Main", incident)));

        Assert.Equal(incident.Closed!.Value, document.RootElement.GetProperty("embeds")[0].GetProperty("timestamp").GetDateTime().ToUniversalTime());
    }

    [Fact]
    public void Later_measurements_say_the_lag_is_still_going()
    {
        StoredIncident incident = Incident();
        incident.Evidence.Add(new IncidentEvidence { Time = incident.Opened, Report = new IncidentResultResponse { State = RunState.Finished, Reason = "SimSpeed", Value = 0.6d } });
        incident.Evidence.Add(new IncidentEvidence { Time = incident.Opened.AddMinutes(35), Report = new IncidentResultResponse { State = RunState.Finished, Reason = "SimSpeed", Value = 0.4d } });

        WebhookEmbed embed = MonitorWebhooks.Compose(WebhookEvent.EvidenceReady, "Main", incident, 1);

        Assert.Equal("Lag on Main is still going (35 min): latest measurement", embed.Title);
        Assert.Contains("0.40", embed.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void Failed_and_lost_evidence_say_so()
    {
        StoredIncident incident = Incident();
        incident.Evidence.Add(new IncidentEvidence { Report = new IncidentResultResponse { State = RunState.Failed } });
        incident.Evidence.Add(new IncidentEvidence { Lost = MonitorIncidents.LostToRestart });

        Assert.Equal("Monitor could not gather the evidence for this lag. The error is in the server log.", MonitorWebhooks.Compose(WebhookEvent.EvidenceReady, "Main", incident, 0).Description);
        Assert.Equal("The evidence for this lag was lost because the server restarted before Quasar collected it.", MonitorWebhooks.Compose(WebhookEvent.EvidenceReady, "Main", incident, 1).Description);
    }

    private string OpenFreeze()
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };
        batch.Rollups.Add(new HistoryRollup { UnitsSinceStart = TimeSpan.FromSeconds(99).Ticks, Frames = 60U, SimulatedFrames = 59U, WindowUnits = 10_000_000U, FrameMax = 2140U * 10000U });
        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = TimeSpan.FromSeconds(100).Ticks, Kind = HistoryMarkerKind.LagTripped, Value = 1U });
        _incidents.Apply(Server, batch);

        return _incidents.List(Server)[0].Id;
    }

    [Fact]
    public async Task A_freeze_is_one_post_when_its_evidence_arrives()
    {
        _settings.SetWebhook(Server, OwnUrl);
        string id = OpenFreeze();

        await SendAsync(WebhookEvent.Opened, id);
        Assert.Empty(_discord.Posts);

        _servers.Incidents[1L] = new IncidentResultResponse { State = RunState.Finished, Reason = "Spike", Value = 2140d, SlowCalls = [new SlowCallRow { Name = "Drill", Ms = 2000d }] };
        await _incidents.CollectEvidenceAsync(new MonitorServer(Server, "One", Server), _started.Ticks, CancellationToken.None);
        await _webhooks.SendAsync(new WebhookJob(WebhookEvent.EvidenceReady, Server, id, 0), CancellationToken.None);

        _incidents.Apply(Server, Healthy(101, 61));
        await SendAsync(WebhookEvent.Closed, id);

        (_, string body) = Assert.Single(_discord.Posts);
        Assert.Contains("Freeze on " + Server, body, StringComparison.Ordinal);
        Assert.Contains("One frame took 2140 ms at", body, StringComparison.Ordinal);
        Assert.Contains("Drill", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_held_freeze_whose_evidence_failed_still_says_there_was_a_freeze()
    {
        _settings.SetWebhook(Server, OwnUrl);
        string id = OpenFreeze();

        await SendAsync(WebhookEvent.Opened, id);
        Assert.Empty(_discord.Posts);

        _servers.Incidents[1L] = new IncidentResultResponse { State = RunState.Failed, Reason = "Spike" };
        await _incidents.CollectEvidenceAsync(new MonitorServer(Server, "One", Server), _started.Ticks, CancellationToken.None);
        await _webhooks.SendAsync(new WebhookJob(WebhookEvent.EvidenceReady, Server, id, 0), CancellationToken.None);

        Assert.Equal(2, _discord.Posts.Count);
        Assert.Contains("Freeze on " + Server, _discord.Posts[0].Body, StringComparison.Ordinal);
        Assert.Contains("could not gather the evidence", _discord.Posts[1].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_freeze_whose_evidence_came_in_before_its_post_went_is_still_one_post()
    {
        _settings.SetWebhook(Server, OwnUrl);
        string id = OpenFreeze();

        // The queue was busy, or Quasar caught up after a restart: the evidence is in before the open is sent.
        _servers.Incidents[1L] = new IncidentResultResponse { State = RunState.Finished, Reason = "Spike", Value = 2140d, SlowCalls = [new SlowCallRow { Name = "Drill", Ms = 2000d }] };
        await _incidents.CollectEvidenceAsync(new MonitorServer(Server, "One", Server), _started.Ticks, CancellationToken.None);

        await SendAsync(WebhookEvent.Opened, id);
        await _webhooks.SendAsync(new WebhookJob(WebhookEvent.EvidenceReady, Server, id, 0), CancellationToken.None);

        (_, string body) = Assert.Single(_discord.Posts);
        Assert.Contains("Freeze on " + Server, body, StringComparison.Ordinal);
        Assert.Contains("Drill", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_freeze_whose_evidence_is_slow_is_posted_anyway()
    {
        _settings.SetWebhook(Server, OwnUrl);
        string id = OpenFreeze();

        await SendAsync(WebhookEvent.Opened, id);
        await SendAsync(WebhookEvent.HeldTooLong, id);

        Assert.Contains("Freeze on " + Server, Assert.Single(_discord.Posts).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_held_freeze_that_turned_into_lag_and_ended_is_posted_as_one_story()
    {
        _settings.SetWebhook(Server, OwnUrl);
        string id = OpenFreeze();

        await SendAsync(WebhookEvent.Opened, id);
        _incidents.ServerRestarted(Server, _started.AddMinutes(5).Ticks);
        await SendAsync(WebhookEvent.Closed, id);
        await SendAsync(WebhookEvent.HeldTooLong, id);

        (_, string body) = Assert.Single(_discord.Posts);
        Assert.Contains(Server + " restarted during lag", body, StringComparison.Ordinal);
        Assert.Contains("Started ", body, StringComparison.Ordinal);
        Assert.DoesNotContain("measuring now", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_held_post_whose_lag_ended_before_it_was_due_is_never_sent_as_an_open_alone()
    {
        _settings.SetWebhook(Server, OwnUrl);
        string id = OpenFreeze();

        await SendAsync(WebhookEvent.Opened, id);
        _incidents.ServerRestarted(Server, _started.AddMinutes(5).Ticks);

        // The hold runs out before the close job is sent: the open and close go together, and the close job adds nothing.
        await SendAsync(WebhookEvent.HeldTooLong, id);
        await SendAsync(WebhookEvent.Closed, id);

        (_, string body) = Assert.Single(_discord.Posts);
        Assert.Contains(Server + " restarted during lag", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Lag on", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_held_freeze_that_recovered_is_still_one_freeze_post()
    {
        _settings.SetWebhook(Server, OwnUrl);
        string id = OpenFreeze();

        await SendAsync(WebhookEvent.Opened, id);
        _incidents.Apply(Server, Healthy(101, 61));
        await SendAsync(WebhookEvent.Closed, id);
        Assert.Empty(_discord.Posts);

        await SendAsync(WebhookEvent.HeldTooLong, id);

        (_, string body) = Assert.Single(_discord.Posts);
        Assert.Contains("Freeze on " + Server, body, StringComparison.Ordinal);
        Assert.DoesNotContain("measuring now", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_held_posts_timer_goes_off_while_the_service_runs()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _webhooks.HoldFor = TimeSpan.FromMilliseconds(20);
        string id = OpenFreeze();

        // Opening the incident queued its own job, which this test sends by hand.
        int before = _webhooks.Queued;
        await SendAsync(WebhookEvent.Opened, id);

        for (int i = 0; i < 400 && _webhooks.Queued == before; i++)
            await Task.Delay(5);

        Assert.Equal(before + 1, _webhooks.Queued);
    }

    [Fact]
    public async Task Stopping_the_service_cancels_a_held_posts_timer()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _webhooks.HoldFor = TimeSpan.FromMilliseconds(300);
        await _webhooks.StartAsync(CancellationToken.None);

        // The service sends the freeze's open itself, and holds it with its own token.
        OpenFreeze();

        for (int i = 0; i < 2000 && _webhooks.Held == 0; i++)
            await Task.Delay(5);

        Assert.Equal(1, _webhooks.Held);
        await _webhooks.StopAsync(CancellationToken.None);
        await Task.Delay(600);

        Assert.Equal(0, _webhooks.Queued);
        Assert.Empty(_discord.Posts);
    }

    [Theory]
    [InlineData("https://discord.com/api/webhooks/123/abc-DEF_9", "https://discord.com/api/webhooks/123/abc-DEF_9")]
    [InlineData("https://discordapp.com/api/webhooks/123/abc", "https://discord.com/api/webhooks/123/abc")]
    [InlineData("https://ptb.discord.com/api/webhooks/123/abc", "https://discord.com/api/webhooks/123/abc")]
    [InlineData("https://canary.discord.com/api/webhooks/123/abc/", "https://discord.com/api/webhooks/123/abc")]
    [InlineData("https://discord.com/api/webhooks/123/abc?thread_id=456", "https://discord.com/api/webhooks/123/abc?thread_id=456")]
    [InlineData("https://discord.com/api/webhooks/123/abc?wait=true&thread_id=456", "https://discord.com/api/webhooks/123/abc?thread_id=456")]
    public async Task A_saved_webhook_posts_to_discord_with_only_its_id_token_and_thread(string saved, string posted)
    {
        _settings.SetWebhook(Server, saved);

        await SendAsync(WebhookEvent.Opened, Open());

        Assert.Equal(posted, Assert.Single(_discord.Posts).Url);
    }

    [Theory]
    [InlineData("https://discord.com/api/webhooks/12a/abc")]
    [InlineData("https://discord.com/api/webhooks/123/ab.c")]
    [InlineData("https://discord.com/api/webhooks/123/ab%40c")]
    [InlineData("https://discord.com/api/webhooks/123")]
    [InlineData("https://discord.com/api/webhooks/123/abc/extra")]
    [InlineData("https://discord.com/api/webhooks/123/abc?thread_id=4x")]
    [InlineData("https://discord.com/api/webhooks/123/abc?thread_id=")]
    [InlineData("https://example.com/api/webhooks/123/abc")]
    public void Only_digits_for_the_id_and_thread_and_plain_token_text_make_a_path(string url)
    {
        Assert.False(MonitorSettings.TryGetWebhookPath(url, out _));
    }

    [Fact]
    public async Task A_webhook_in_the_settings_file_that_cant_make_a_path_is_dropped_when_it_loads_and_never_posted()
    {
        // Saving refuses an address like this one, so it can only arrive in a settings file edited by hand or saved before.
        Assert.False(_settings.SetWebhook(Server, "https://discord.com/api/webhooks/123/ab.c"));

        Directory.CreateDirectory(_directory);
        StateFiles.Write(Path.Combine(_directory, "settings.json"), "{\"Webhooks\":{\"" + Server + "\":\"https://discord.com/api/webhooks/123/ab.c\"}}");

        Assert.Null(_settings.WebhookFor(Server));

        await SendAsync(WebhookEvent.Opened, Open());

        Assert.Empty(_discord.Posts);
    }

    private HistoryBatch Healthy(int first, int count)
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };

        for (int second = first; second < first + count; second++)
            batch.Rollups.Add(new HistoryRollup { UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks, Frames = 60U, SimulatedFrames = 60U, WindowUnits = 10_000_000U });

        return batch;
    }

    [Fact]
    public async Task A_post_links_to_its_incident_at_the_address_an_admin_set()
    {
        _settings.SetWebhook(Server, OwnUrl);
        Assert.Null(_settings.SetLinkAddress("https://quasar.example"));

        string id = Open();
        await SendAsync(WebhookEvent.Opened, id);

        Assert.Contains("https://quasar.example/monitor?server=server-1\\u0026tab=Incidents\\u0026incident=" + id, _discord.Posts[0].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removing_the_address_takes_the_link_out_of_posts()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _settings.SetLinkAddress("https://quasar.example/");
        Assert.Null(_settings.SetLinkAddress("  "));

        await SendAsync(WebhookEvent.Opened, Open());

        Assert.Null(_settings.LinkAddress);
        Assert.DoesNotContain("\"url\"", _discord.Posts[0].Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://quasar.example", "https://quasar.example/")]
    [InlineData("http://10.0.0.5:8080", "http://10.0.0.5:8080/")]
    [InlineData(" https://host.example/quasar ", "https://host.example/quasar/")]
    [InlineData("https://host.example/quasar/", "https://host.example/quasar/")]
    public void A_web_address_is_kept_ending_in_a_slash(string address, string kept)
    {
        Assert.Null(_settings.SetLinkAddress(address));
        Assert.Equal(kept, _settings.LinkAddress);
        Assert.Equal(kept, new MonitorSettings(_directory).LinkAddress);
    }

    [Theory]
    [InlineData("quasar.example", AlertLink.NotAWebAddress)]
    [InlineData("/monitor", AlertLink.NotAWebAddress)]
    [InlineData("ftp://quasar.example/", AlertLink.NotAWebAddress)]
    [InlineData("file:///C:/quasar", AlertLink.NotAWebAddress)]
    [InlineData("javascript:alert(1)", AlertLink.NotAWebAddress)]
    [InlineData("https://admin:secret@quasar.example/", AlertLink.NoSignIn)]
    [InlineData("https://discord.com/api/webhooks/1/abc", AlertLink.NotAWebhook)]
    [InlineData("https://ptb.discord.com/api/v10/webhooks/1/abc?thread_id=2", AlertLink.NotAWebhook)]
    [InlineData("https://quasar.example/?a=1", AlertLink.NoQuery)]
    [InlineData("https://quasar.example/#top", AlertLink.NoQuery)]
    public void Anything_but_a_plain_web_address_is_refused_and_the_old_one_kept(string address, string problem)
    {
        _settings.SetLinkAddress("https://kept.example/");

        Assert.Equal(problem, _settings.SetLinkAddress(address));
        Assert.Equal("https://kept.example/", _settings.LinkAddress);
    }

    [Fact]
    public void A_bad_address_written_into_the_file_by_hand_is_dropped()
    {
        Directory.CreateDirectory(_directory);
        StateFiles.Write(Path.Combine(_directory, "settings.json"), "{\"Version\":2,\"RetentionDays\":3,\"LinkAddress\":\"javascript:alert(1)\"}");

        Assert.Null(new MonitorSettings(_directory).LinkAddress);
    }

    [Fact]
    public void An_incident_link_escapes_its_ids()
    {
        Assert.Equal("https://q.example/monitor?server=a%20b&tab=Incidents&incident=x%26y", MonitorWebhooks.IncidentLink("https://q.example/", "a b", "x&y"));
        Assert.Null(MonitorWebhooks.IncidentLink(null, "a", "b"));
    }

    [Fact]
    public async Task A_post_without_Quasars_address_has_no_link()
    {
        _settings.SetWebhook(Server, OwnUrl);

        await SendAsync(WebhookEvent.Opened, Open());

        Assert.DoesNotContain("\"url\"", _discord.Posts[0].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_webhook_that_no_longer_exists_is_named_and_kept_for_the_page()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _discord.Replies.Enqueue(HttpStatusCode.NotFound);

        await SendAsync(WebhookEvent.Opened, Open());

        WebhookFailure failure = _webhooks.LastFailure(Server)!;
        Assert.Equal("the webhook no longer exists", failure.Meaning);
        Assert.Contains("Monitor > Incidents > Discord alerts", failure.Advice, StringComparison.Ordinal);

        await SendAsync(WebhookEvent.Opened, _incidents.List(Server)[0].Id);
        Assert.Null(_webhooks.LastFailure(Server));
    }

    [Fact]
    public async Task A_failed_test_of_the_shared_webhook_isnt_shown_as_this_servers_own()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _settings.SetWebhook(null, SharedUrl);
        _discord.Replies.Enqueue(HttpStatusCode.NotFound);

        WebhookTestResult shared = await _webhooks.SendTestAsync(Server, forAll: true, CancellationToken.None);

        Assert.False(shared.Sent);
        Assert.Null(_webhooks.LastFailure(Server));
    }

    [Theory]
    [InlineData(true, "Monitor's test post to the webhook for all servers failed: the webhook no longer exists.")]
    [InlineData(false, "Monitor's test post to the webhook for server-1 failed: the webhook no longer exists.")]
    public async Task A_failed_test_is_logged_as_a_test_of_the_webhook_it_tried(bool forAll, string logged)
    {
        _settings.SetWebhook(Server, OwnUrl);
        _settings.SetWebhook(null, SharedUrl);
        _discord.Replies.Enqueue(HttpStatusCode.NotFound);
        var lines = new LinesLog();
        using var webhooks = new MonitorWebhooks(_incidents, _settings, _store, _http, lines);

        await webhooks.SendTestAsync(Server, forAll, CancellationToken.None);

        string line = Assert.Single(lines.Lines);
        Assert.StartsWith(logged, line, StringComparison.Ordinal);
        Assert.DoesNotContain("could not post a Discord alert", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_alert_is_still_logged_as_an_alert_for_its_server()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _discord.Replies.Enqueue(HttpStatusCode.NotFound);
        var lines = new LinesLog();
        using var webhooks = new MonitorWebhooks(_incidents, _settings, _store, _http, lines);

        await webhooks.SendAsync(new WebhookJob(WebhookEvent.Opened, Server, Open()), CancellationToken.None);

        Assert.StartsWith("Monitor could not post a Discord alert for server-1: the webhook no longer exists.", Assert.Single(lines.Lines), StringComparison.Ordinal);
    }

    private sealed class LinesLog : IMonitorLogger
    {
        public List<string> Lines { get; } = [];

        public bool IsEnabled(MonitorLogLevel level) => true;

        public void Log(MonitorLogLevel level, Exception? exception, string template, params object?[] values) =>
            Lines.Add(MonitorLogText.Fill(template, values));
    }

    [Fact]
    public async Task Saving_a_new_webhook_clears_the_old_ones_failure()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _discord.Replies.Enqueue(HttpStatusCode.NotFound);
        await SendAsync(WebhookEvent.Opened, Open());
        Assert.NotNull(_webhooks.LastFailure(Server));

        _settings.SetWebhook(Server, "https://discord.com/api/webhooks/3/new");

        Assert.Null(_webhooks.LastFailure(Server));
    }

    [Fact]
    public async Task A_rate_limited_test_says_the_test_was_dropped_not_an_alert()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _discord.Replies.Enqueue(HttpStatusCode.TooManyRequests);
        _discord.Replies.Enqueue(HttpStatusCode.TooManyRequests);

        WebhookTestResult result = await _webhooks.SendTestAsync(Server, forAll: false, CancellationToken.None);

        Assert.Contains("the test was dropped", result.Note, StringComparison.Ordinal);
        Assert.DoesNotContain("alert", result.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void The_alert_client_is_one_shared_client_that_renews_its_connections()
    {
        // One client for as long as Quasar runs, and connections renewed every few minutes, so a change to Discord's
        // addresses is picked up without a restart.
        Assert.Equal(TimeSpan.FromSeconds(10), WebhookHttp.Client.Timeout);
        Assert.True(WebhookHttp.ConnectionLifetime > TimeSpan.Zero);
        Assert.True(WebhookHttp.ConnectionLifetime <= TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task A_test_tests_the_webhook_the_box_is_about()
    {
        _settings.SetWebhook(null, SharedUrl);

        WebhookTestResult own = await _webhooks.SendTestAsync(Server, forAll: false, CancellationToken.None);
        Assert.False(own.Sent);
        Assert.Contains("no webhook of its own", own.Note, StringComparison.Ordinal);

        WebhookTestResult shared = await _webhooks.SendTestAsync(Server, forAll: true, CancellationToken.None);
        Assert.True(shared.Sent);
        Assert.Equal(SharedUrl, Assert.Single(_discord.Posts).Url);
    }

    [Fact]
    public async Task A_failed_test_says_what_went_wrong()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _discord.Replies.Enqueue(HttpStatusCode.Unauthorized);

        WebhookTestResult result = await _webhooks.SendTestAsync(Server, forAll: false, CancellationToken.None);

        Assert.False(result.Sent);
        Assert.StartsWith("That didn't work: the webhook no longer exists.", result.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Being_rate_limited_waits_and_tries_again()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _discord.Replies.Enqueue(HttpStatusCode.TooManyRequests);

        await SendAsync(WebhookEvent.Opened, Open());

        Assert.Equal(2, _discord.Posts.Count);
    }

    [Fact]
    public async Task Staying_rate_limited_gives_up()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _discord.Replies.Enqueue(HttpStatusCode.TooManyRequests);
        _discord.Replies.Enqueue(HttpStatusCode.TooManyRequests);
        _discord.Replies.Enqueue(HttpStatusCode.TooManyRequests);

        await SendAsync(WebhookEvent.Opened, Open());

        Assert.Equal(2, _discord.Posts.Count);
    }

    [Fact]
    public async Task Discord_being_down_isnt_a_fault()
    {
        _settings.SetWebhook(Server, OwnUrl);
        _discord.Down = true;

        await SendAsync(WebhookEvent.Opened, Open());

        Assert.Empty(_discord.Posts);
        Assert.Equal("Monitor can't reach Discord", _webhooks.LastFailure(Server)?.Meaning);
    }

    [Fact]
    public async Task A_test_says_if_Discord_took_it()
    {
        _settings.SetWebhook(Server, OwnUrl);

        Assert.True(await _webhooks.SendTestAsync(Server, CancellationToken.None));

        _discord.Replies.Enqueue(HttpStatusCode.NotFound);
        Assert.False(await _webhooks.SendTestAsync(Server, CancellationToken.None));
    }

    [Fact]
    public async Task A_test_with_no_webhook_says_so()
    {
        Assert.False(await _webhooks.SendTestAsync(Server, CancellationToken.None));
    }

    [Fact]
    public async Task An_incident_reaches_the_queue_by_itself()
    {
        _settings.SetWebhook(Server, OwnUrl);
        await _webhooks.StartAsync(CancellationToken.None);

        Open();

        for (int i = 0; i < 2000 && _discord.Posts.Count == 0; i++)
            await Task.Delay(5);

        await _webhooks.StopAsync(CancellationToken.None);

        Assert.Contains("Lag on", Assert.Single(_discord.Posts).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Evidence_arriving_says_so()
    {
        string? heard = null;
        _incidents.EvidenceArrived += (_, id, _) => heard = id;

        string id = Open();
        _servers.Incidents[1L] = new IncidentResultResponse { State = RunState.Finished, Reason = "SimSpeed", Value = 0.5d };

        await _incidents.CollectEvidenceAsync(new MonitorServer(Server, "One", Server), _started.Ticks, CancellationToken.None);

        Assert.Equal(id, heard);
    }
}
