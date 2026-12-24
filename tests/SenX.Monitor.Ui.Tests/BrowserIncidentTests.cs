using System.Text.Json;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What the worker side answers the Incidents tab in the browser with, and what it lets it change.</summary>
public sealed class BrowserIncidentTests : IDisposable
{
    private const string Online = "cluster/slot-1";
    private const string Webhook = "https://discord.com/api/webhooks/123/abcDEF";

    private static readonly HttpClient s_http = new();

    // What Quasar's browser SDK writes and reads with.
    private static readonly JsonSerializerOptions s_wire = new(JsonSerializerDefaults.Web);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly ScriptedServers _servers = new();
    private readonly HistoryStore _store;
    private readonly MonitorSettings _settings;
    private readonly MonitorIncidents _incidents;
    private readonly MonitorCollector _collector;
    private readonly MonitorWebhooks _webhooks;
    private readonly MonitorIncidentReads _reads;
    private readonly MonitorSettingsPage _page;

    public BrowserIncidentTests()
    {
        _settings = new MonitorSettings(_directory);
        _store = new HistoryStore(_directory, _settings, NoLog.Instance);
        var runs = new MonitorRuns(_servers, _directory, _settings, new NoLifetime(), NoLog.Instance);
        _incidents = new MonitorIncidents(_servers, _directory, _settings, new MonitorBaselines(_store, _settings, NoLog.Instance), NoLog.Instance);
        _collector = new MonitorCollector(_servers, _store, _incidents, runs, _settings, NoLog.Instance);
        _webhooks = new MonitorWebhooks(_incidents, _settings, _store, s_http, NoLog.Instance);
        _reads = new MonitorIncidentReads(_servers, _store, _incidents);
        _page = new MonitorSettingsPage(_servers, _store, _collector, _settings, _webhooks);
        _servers.Servers.Add(new MonitorServer("node-1", "One", Online));
        _store.NoteServer(_servers.Servers[0]);
    }

    public void Dispose()
    {
        _webhooks.Dispose();
        _collector.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static T Travel<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, s_wire), s_wire)!;

    // Lag a few minutes ago, with the evidence the server has for it.
    private async Task<IncidentRow> LagAsync(IncidentResultResponse? report)
    {
        DateTime started = DateTime.UtcNow.AddMinutes(-5);
        var batch = new HistoryBatch { StartedUtcTicks = started.Ticks };
        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = TimeSpan.FromSeconds(1).Ticks, Kind = HistoryMarkerKind.LagTripped, Value = 1U });

        if (report != null)
            _servers.Incidents[1L] = report;

        _incidents.Apply(Online, batch);
        await _incidents.CollectEvidenceAsync(_servers.Servers[0], started.Ticks, CancellationToken.None);
        return Assert.Single(_reads.List(new ServerRequest(Online))!);
    }

    [Fact]
    public async Task An_incident_reaches_the_browser_with_its_run()
    {
        RunResultResponse run = _servers.Result;
        run.Rows.Add(new RunRow { List = RunLists.Clusters, Name = "Cluster 1", MainMsPerFrame = 2d, Members = ["Miner", "Rover"], Gps = "GPS:Cluster 1:1:2:3:" });
        run.Rows.Add(new RunRow { List = RunLists.RpcsSent, Name = "OnMove", BytesPerSecond = 2048d, CallsPerFrame = 3d });

        IncidentRow row = await LagAsync(new IncidentResultResponse
        {
            State = RunState.Finished,
            Reason = "SimSpeed",
            Value = 0.5d,
            Run = run,
            Frames = [new IncidentFrame { Ms = 80d, Collection = 2, ScopeUnits = new uint[HistoryScopes.WaitingForCore + 1] }],
        });

        IncidentView incident = Travel(_reads.Read(new IncidentRequest(Online, row.Id))!);
        EvidenceView evidence = Assert.Single(incident.Evidence);
        RunView shown = evidence.Run!;

        Assert.Equal("Still going", row.Lasted);
        Assert.Null(row.Seconds);
        Assert.Equal(row.Reason, incident.Reason);
        Assert.Contains("(0.50 when noticed)", incident.Reason, StringComparison.Ordinal);
        Assert.Equal(DateTimeKind.Utc, incident.Opened.Kind);
        Assert.Equal(0, incident.Worst);
        Assert.False(evidence.Waiting);
        Assert.Null(evidence.Problem);
        Assert.Equal("Gen 2", Assert.Single(evidence.Frames).Collection);

        // The run holds the slow calls, so they aren't listed twice.
        Assert.Empty(evidence.SlowCalls);
        Assert.Equal("Drill on 'Big Ship'", Assert.Single(shown.SlowCalls).Name);

        RunList clusters = shown.Lists.Single(list => list.Kind == RunListKind.Clusters);
        Assert.Equal(["Miner", "Rover"], clusters.Rows[0].Members);
        Assert.Equal(string.Empty, clusters.Rows[0].Thread);
        Assert.Equal(2d, shown.Lists.Single(list => list.Kind == RunListKind.Sent).Rows[0].KbPerSecond);

        CostRow grid = shown.Lists.Single(list => list.Title == "Grids").Rows[0];
        Assert.Equal("Mixed", grid.Thread);
        Assert.Equal(75d, grid.MainPercent);
        Assert.Null(grid.AllocKb);
        Assert.Equal(100d, shown.CoveragePercent);
        Assert.StartsWith("```text", incident.CopyText, StringComparison.Ordinal);
    }

    [Fact]
    public void A_figure_that_is_not_a_number_does_not_stop_the_answer()
    {
        RunView run = Travel(RunViews.Of(new RunResultResponse { Seconds = double.NaN, Coverage = double.PositiveInfinity, NotRunningMsPerFrame = double.NaN }, "One"));

        Assert.Equal(0d, run.CoveragePercent);
        Assert.Null(run.NotRunningMs);
        Assert.Null(run.Started);
    }

    [Fact]
    public async Task Evidence_still_on_its_way_says_so()
    {
        IncidentRow row = await LagAsync(null);
        EvidenceView evidence = Assert.Single(_reads.Read(new IncidentRequest(Online, row.Id))!.Evidence);

        Assert.True(evidence.Waiting);
        Assert.Equal("still gathering", evidence.Found);
        Assert.Null(evidence.Run);
    }

    [Fact]
    public async Task Evidence_that_failed_says_why_there_is_none()
    {
        IncidentRow row = await LagAsync(new IncidentResultResponse { State = RunState.Failed });
        EvidenceView evidence = Assert.Single(_reads.Read(new IncidentRequest(Online, row.Id))!.Evidence);

        Assert.False(evidence.Waiting);
        Assert.Contains("could not gather", evidence.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_is_answered_for_a_server_or_incident_monitor_does_not_know()
    {
        IncidentRow row = await LagAsync(null);

        Assert.Null(_reads.List(new ServerRequest("made up")));
        Assert.Null(_reads.Read(new IncidentRequest("made up", row.Id)));
        Assert.Null(_reads.Read(new IncidentRequest(Online, "../settings")));
        Assert.Null(_page.Read(new ServerRequest("made up")));
        Assert.Null(_page.Save(new SettingsSaveRequest("made up") { DebugLogs = true }));
        Assert.Null(_page.KeepFor(new RetentionRequest("made up", 1, true)));
        Assert.Null(_page.SaveWebhook(new WebhookSaveRequest("made up", true, Webhook)));
        Assert.False(_settings.Triggers.DebugLogs);
        Assert.False(_settings.HasDefaultWebhook);
        Assert.Equal(MonitorSettings.DefaultRetentionDays, _settings.RetentionDays);
    }

    [Fact]
    public void Saving_one_part_leaves_the_others_as_another_admin_left_them()
    {
        SettingsView opened = Travel(_page.Read(new ServerRequest(Online))!);
        _page.Save(new SettingsSaveRequest(Online) { Players = opened.Players with { TestSeconds = 9 } });

        opened.Lag.SimBelow = 0.7d;
        SettingsSaved saved = Travel(_page.Save(Travel(new SettingsSaveRequest(Online) { Lag = opened.Lag }))!);

        Assert.Equal(["Saved."], saved.Notes);
        Assert.Equal(0.7d, _settings.Triggers.SimBelow);
        Assert.Equal(9, _settings.Triggers.PlayerTestSeconds);
        Assert.Equal(opened.Lag, saved.Now.Lag);
    }

    [Fact]
    public void Every_setting_comes_back_as_it_was_saved()
    {
        var lag = new LagLimits
        {
            Enabled = false, SimBelow = 0.5d, Seconds = 7, FrameP95AboveMs = 30d, SpikeMs = 400d, JoinGraceSeconds = 3,
            RecoverAbove = 0.8d, RunSeconds = 11, CooldownSeconds = 120, TimeClusters = true, TellAdmins = false,
        };
        var players = new PlayerLimits { Mine = false, Test = false, TestSeconds = 6, TestCooldownSeconds = 90, TestLowestSim = 0.4d };
        var advanced = new AdvancedLimits { NotRunning = true, Allocations = true };

        SettingsView now = _page.Save(new SettingsSaveRequest(Online) { Lag = lag, Players = players, Advanced = advanced, DebugLogs = true })!.Now;

        Assert.Equal(lag, now.Lag);
        Assert.Equal(players, now.Players);
        Assert.Equal(advanced, now.Advanced);
        Assert.True(now.DebugLogs);
        _page.Save(new SettingsSaveRequest(Online) { DebugLogs = false });
    }

    [Fact]
    public void A_value_outside_its_limits_is_moved_and_said()
    {
        SettingsSaved saved = _page.Save(new SettingsSaveRequest(Online) { Lag = new LagLimits { SimBelow = -4d, Seconds = int.MaxValue, RecoverAbove = 0.9d, CooldownSeconds = 300 } })!;

        Assert.Equal(0.1d, saved.Now.Lag.SimBelow);
        Assert.Equal(600, saved.Now.Lag.Seconds);
        Assert.Contains("Sim speed was set to 0.10, the lowest allowed.", saved.Notes, StringComparer.Ordinal);
    }

    [Fact]
    public void Keeping_less_history_needs_a_yes()
    {
        _settings.RetentionDays = 5;

        SettingsSaved refused = _page.KeepFor(new RetentionRequest(Online, 2, false))!;
        Assert.Equal(5, _settings.RetentionDays);
        Assert.Equal(5, refused.Now.RetentionDays);

        Assert.Equal(2, _page.KeepFor(new RetentionRequest(Online, 2, true))!.Now.RetentionDays);
        Assert.Equal(MonitorSettings.MaxRetentionDays, _page.KeepFor(new RetentionRequest(Online, int.MaxValue, false))!.Now.RetentionDays);
    }

    [Fact]
    public void A_saved_webhook_never_comes_back_to_the_page()
    {
        DiscordSaved saved = _page.SaveWebhook(new WebhookSaveRequest(Online, false, Webhook))!;

        Assert.True(saved.Done);
        Assert.True(saved.Now.HasOwnWebhook);
        Assert.False(saved.Now.HasSharedWebhook);
        Assert.Equal(Webhook, _settings.WebhookFor(Online));
        Assert.DoesNotContain("abcDEF", JsonSerializer.Serialize(saved, s_wire), StringComparison.Ordinal);
        Assert.DoesNotContain("abcDEF", JsonSerializer.Serialize(_page.ReadDiscord(new ServerRequest(Online)), s_wire), StringComparison.Ordinal);

        // Quasar's audit log blanks a value whose name holds this word.
        Assert.Contains("secret", JsonSerializer.Serialize(new WebhookSaveRequest(Online, false, Webhook), s_wire), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://example.com/api/webhooks/123/abc")]
    public void Only_a_discord_webhook_is_saved(string address)
    {
        Assert.False(_page.SaveWebhook(new WebhookSaveRequest(Online, true, address))!.Done);
        Assert.False(_settings.HasDefaultWebhook);
    }

    [Fact]
    public void Removing_a_webhook_only_removes_the_one_asked_for()
    {
        _page.SaveWebhook(new WebhookSaveRequest(Online, true, Webhook));

        Assert.False(_page.RemoveWebhook(new WebhookRequest(Online, false))!.Done);
        Assert.True(_settings.HasDefaultWebhook);
        Assert.True(_page.RemoveWebhook(new WebhookRequest(Online, true))!.Done);
        Assert.False(_settings.HasDefaultWebhook);
    }

    [Fact]
    public void The_link_address_is_checked_before_it_is_saved()
    {
        Assert.False(_page.SaveLink(new LinkSaveRequest(Online, "javascript:alert(1)"))!.Done);
        Assert.Equal("https://quasar.example.com/", _page.SaveLink(new LinkSaveRequest(Online, "https://quasar.example.com"))!.Now.LinkAddress);
        Assert.Equal(string.Empty, _page.SaveLink(new LinkSaveRequest(Online, " "))!.Now.LinkAddress);
    }
}
