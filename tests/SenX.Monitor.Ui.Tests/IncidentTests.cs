using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

public sealed class IncidentTests : IDisposable
{
    private const string Server = "server-1";

    private static readonly MonitorServer s_server = new(Server, "One", Server);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime _started = DateTime.UtcNow.AddHours(-1);
    private readonly ScriptedServers _servers = new();
    private readonly MonitorSettings _settings;
    private readonly HistoryStore _store;
    private MonitorIncidents _incidents;

    public IncidentTests()
    {
        _settings = new MonitorSettings(_directory);
        _store = new HistoryStore(_directory, _settings, NoLog.Instance);
        _incidents = NewIncidents();
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private MonitorIncidents NewIncidents() => new(
        _servers,
        _directory,
        _settings,
        new MonitorBaselines(_store, _settings, NoLog.Instance),
        NoLog.Instance);

    private HistoryBatch Trip(int second, uint id = 1U)
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };
        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks, Kind = HistoryMarkerKind.LagTripped, Value = id });
        return batch;
    }

    private HistoryBatch Seconds(int first, int count, uint simulatedFrames)
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };

        for (int second = first; second < first + count; second++)
        {
            batch.Rollups.Add(new HistoryRollup
            {
                UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks,
                Frames = simulatedFrames,
                SimulatedFrames = simulatedFrames,
                WindowUnits = 10_000_000U,
                FrameMax = 300000U,
            });
        }

        return batch;
    }

    private void Open(int second = 100)
    {
        _incidents.Apply(Server, Trip(second));
    }

    private IncidentInfo Only() => Assert.Single(_incidents.List(Server));

    [Fact]
    public void A_trip_opens_an_incident()
    {
        Open();

        IncidentInfo incident = Only();
        Assert.Equal(_started.AddSeconds(100), incident.Opened);
        Assert.Null(incident.Closed);
        Assert.Equal(incident.Opened, _incidents.OpenSince(Server));
    }

    [Theory]
    [InlineData(HistoryOwnership.Known, 0U, 120, true)]
    [InlineData(HistoryOwnership.Known, 3U, 120, false)]
    [InlineData(HistoryOwnership.Known, 0U, 120, false, 4U)]
    [InlineData(HistoryOwnership.WorldAuthority, 0U, 120, false)]
    [InlineData(HistoryOwnership.NotSaid, 0U, 120, false)]
    [InlineData(HistoryOwnership.Known, 0U, 90, false)]
    public void It_closes_when_the_node_has_nothing_left_to_run(HistoryOwnership ownership, uint parts, int second, bool closed, uint grids = 0U)
    {
        Open();
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };
        batch.Census.Add(new HistoryCensus { UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks, Ownership = ownership, Partitions = parts, Grids = grids });

        _incidents.Apply(Server, batch);

        Assert.Equal(closed ? _started.AddSeconds(second) : null, Only().Closed);
        Assert.Equal(closed ? "Node went idle" : string.Empty, Only().ClosedBy);
        Assert.Equal(closed, _incidents.OpenSince(Server) == null);
    }

    [Fact]
    public void Other_markers_dont()
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };
        batch.Markers.Add(new HistoryMarker { Kind = HistoryMarkerKind.Saved });

        _incidents.Apply(Server, batch);

        Assert.Empty(_incidents.List(Server));
    }

    [Fact]
    public void An_incident_tracks_how_bad_it_got()
    {
        Open();

        _incidents.Apply(Server, Seconds(100, 5, 30U));

        Assert.Equal(0.5d, Only().LowestSim, 6);
        Assert.Equal(30d, Only().WorstFrameMs, 6);
    }

    [Fact]
    public void The_seconds_that_set_it_off_count_and_the_ones_before_them_dont()
    {
        HistoryBatch batch = Trip(100);
        batch.Rollups.AddRange(Seconds(50, 1, 6U).Rollups);
        batch.Rollups.AddRange(Seconds(99, 1, 30U).Rollups);

        _incidents.Apply(Server, batch);

        Assert.Equal(0.5d, Only().LowestSim, 6);
        Assert.Equal(30d, Only().WorstFrameMs, 6);
    }

    [Fact]
    public void Seconds_from_before_it_opened_dont_count()
    {
        Open();

        _incidents.Apply(Server, Seconds(50, 5, 6U));

        Assert.Equal(1d, Only().LowestSim, 6);
    }

    [Fact]
    public void It_closes_after_a_healthy_minute_at_the_first_healthy_second()
    {
        Open();

        _incidents.Apply(Server, Seconds(100, 10, 30U));
        _incidents.Apply(Server, Seconds(110, 61, 60U));

        IncidentInfo incident = Only();
        Assert.Equal(_started.AddSeconds(110), incident.Closed);
        Assert.Equal("Recovered", incident.ClosedBy);
        Assert.Null(_incidents.OpenSince(Server));
    }

    [Fact]
    public void Sim_speed_between_the_trip_and_recovery_limits_isnt_recovery()
    {
        Open();

        // 0.93: over the 0.90 that trips, under the 0.95 it has to recover above.
        _incidents.Apply(Server, Seconds(110, 120, 56U));

        Assert.Null(Only().Closed);
    }

    [Fact]
    public void Recovery_uses_the_limit_from_when_it_opened()
    {
        Open();
        _settings.Triggers = new TriggerSettings { SimBelow = 0.5d, RecoverAbove = 0.6d };

        _incidents.Apply(Server, Seconds(110, 70, 56U));

        Assert.Null(Only().Closed);
    }

    [Fact]
    public void Saved_incidents_that_never_closed_close_on_load_but_the_newest()
    {
        Open(100);
        _incidents.ServerRestarted(Server, _started.AddSeconds(150).Ticks);
        Open(200);

        // Quasar went down, and the server restarted while it was away.
        string folder = Directory.GetDirectories(_directory, "incidents", SearchOption.AllDirectories).Single();
        foreach (string path in Directory.GetFiles(folder))
            StateFiles.Write(path, File.ReadAllText(path).Replace("\"Closed\":\"", "\"Was\":\"", StringComparison.Ordinal).Replace("\"ClosedBy\":\"Server restarted\"", "\"ClosedBy\":\"\"", StringComparison.Ordinal));

        _incidents = NewIncidents();
        List<IncidentInfo> list = _incidents.List(Server);

        Assert.Equal(2, list.Count);
        Assert.Null(list[0].Closed);
        Assert.Equal(MonitorIncidents.EndNotSeen, list[1].ClosedBy);
        Assert.Equal(_started.AddSeconds(200), list[1].Closed);
        Assert.Equal(_started.AddSeconds(200), _incidents.OpenSince(Server));
    }

    [Fact]
    public void A_saved_incident_whose_id_isnt_its_file_name_is_left_out_and_nothing_outside_is_touched()
    {
        Open(100);

        string folder = Directory.GetDirectories(_directory, "incidents", SearchOption.AllDirectories).Single();
        string own = Directory.GetFiles(folder).Single();
        string outside = Path.Combine(_directory, "outside.json");
        StateFiles.Write(outside, "keep");

        // A copy that says its id is a path out of the folder. Saved and pruned by that id, it would reach outside.
        string id = Path.GetFileNameWithoutExtension(own);
        StateFiles.Write(Path.Combine(folder, "planted.json"), File.ReadAllText(own).Replace(id, "..\\\\..\\\\outside", StringComparison.Ordinal));

        _incidents = NewIncidents();

        Assert.Equal(id, Assert.Single(_incidents.List(Server)).Id);
        Assert.Equal("keep", File.ReadAllText(outside));
    }

    [Fact]
    public void Lag_says_what_tripped_it_before_the_evidence_arrives()
    {
        HistoryBatch batch = Seconds(94, 6, 30U);
        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = TimeSpan.FromSeconds(100).Ticks, Kind = HistoryMarkerKind.LagTripped, Value = 1U });

        _incidents.Apply(Server, batch);

        Assert.Equal("Sim speed under 0.90 (0.50 when noticed)", Only().Reason);
    }

    [Fact]
    public void A_freeze_is_told_from_the_second_before_it()
    {
        HistoryBatch earlier = Seconds(90, 9, 60U);
        _incidents.Apply(Server, earlier);

        HistoryBatch batch = Seconds(99, 1, 60U);
        batch.Rollups[0].FrameMax = 2140U * 10000U;
        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = TimeSpan.FromSeconds(100).Ticks, Kind = HistoryMarkerKind.LagTripped, Value = 1U });
        _incidents.Apply(Server, batch);

        StoredIncident incident = _incidents.Load(Server, Only().Id)!;
        Assert.Equal("Spike", incident.Trigger);
        Assert.Equal(2140d, incident.NoticedValue!.Value, 3);
    }

    private HistoryBatch Tripped(HistoryBatch batch, double second, uint id = 1U)
    {
        batch.Markers.Add(new HistoryMarker { UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks, Kind = HistoryMarkerKind.LagTripped, Value = id });
        return batch;
    }

    [Fact]
    public void The_healthy_second_right_before_the_slow_ones_isnt_what_set_it_off()
    {
        HistoryBatch batch = Seconds(90, 5, 60U);
        batch.Rollups.AddRange(Seconds(95, 5, 30U).Rollups);

        _incidents.Apply(Server, Tripped(batch, 99.001d));

        Assert.Equal("Sim speed under 0.90 (0.50 when noticed)", Only().Reason);
    }

    [Fact]
    public void A_spike_is_told_from_its_own_second_whatever_came_before()
    {
        // Two slow seconds and a save's long frame before it, none of which set this off.
        HistoryBatch batch = Seconds(95, 2, 12U);
        batch.Rollups[0].FrameMax = 5000U * 10000U;
        batch.Rollups.AddRange(Seconds(97, 1, 60U).Rollups);
        batch.Rollups.AddRange(Seconds(98, 1, 60U).Rollups);
        batch.Rollups[3].FrameMax = 1500U * 10000U;

        _incidents.Apply(Server, Tripped(batch, 98.001d));

        Assert.Equal("One frame took 1500 ms (limit 1000 ms)", Only().Reason);
        Assert.Equal(1500d, Only().WorstFrameMs, 6);
        Assert.Equal(1d, Only().LowestSim, 6);
    }

    [Fact]
    public void Slow_seconds_that_were_long_ones_all_count()
    {
        // Five seconds that each took four, because the frames in them were slow.
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks };

        for (int row = 0; row < 5; row++)
        {
            batch.Rollups.Add(new HistoryRollup
            {
                UnitsSinceStart = TimeSpan.FromSeconds(100 + (row * 4)).Ticks,
                Frames = 48U + (uint)row,
                SimulatedFrames = 48U + (uint)row,
                WindowUnits = 40_000_000U,
                FrameMax = 900U * 10000U,
            });
        }

        _incidents.Apply(Server, Tripped(batch, 116.001d));

        Assert.Equal(0.2d, Only().LowestSim, 6);
        Assert.StartsWith("Sim speed under 0.90", Only().Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_stretches_of_lag_in_one_backlog_are_two_incidents()
    {
        HistoryBatch batch = Seconds(1, 5, 30U);
        batch.Rollups.AddRange(Seconds(6, 300, 60U).Rollups);
        batch.Rollups.AddRange(Seconds(306, 5, 30U).Rollups);
        batch.Rollups.AddRange(Seconds(311, 10, 60U).Rollups);
        Tripped(batch, 5.001d);
        Tripped(batch, 310.001d, 2U);

        _incidents.Apply(Server, batch);

        List<IncidentInfo> list = _incidents.List(Server);
        Assert.Equal(2, list.Count);
        Assert.Null(list[0].Closed);
        Assert.Equal(_started.AddSeconds(6), list[1].Closed);
        Assert.All(list, incident => Assert.Equal("Sim speed under 0.90 (0.50 when noticed)", incident.Reason));
    }

    [Fact]
    public void A_backlog_whose_seconds_come_before_its_trips_gives_the_same()
    {
        // The worker fills a batch with seconds first, so the first one has no room for the markers and says so.
        HistoryBatch first = Seconds(1, 5, 30U);
        first.Rollups.AddRange(Seconds(6, 300, 60U).Rollups);
        first.RollupHead = 320L;
        first.MarkerHead = 2L;
        _incidents.Apply(Server, first);
        Assert.Empty(_incidents.List(Server));

        HistoryBatch second = Seconds(306, 15, 30U);
        second.RollupFirst = 305L;
        second.RollupHead = 320L;
        second.MarkerHead = 2L;
        Tripped(second, 5.001d);
        Tripped(second, 310.001d, 2U);
        _incidents.Apply(Server, second);

        List<IncidentInfo> list = _incidents.List(Server);
        Assert.Equal(2, list.Count);
        Assert.Equal(_started.AddSeconds(6), list[1].Closed);
        Assert.All(list, incident => Assert.Equal(0.5d, incident.LowestSim, 6));
    }

    [Fact]
    public void Markers_ahead_of_their_seconds_are_left_for_the_next_pull()
    {
        HistoryBatch batch = Seconds(1, 5, 30U);
        batch.RollupHead = 100L;
        batch.MarkerFirst = 7L;
        batch.MarkerHead = 10L;
        Tripped(batch, 4d);
        Tripped(batch, 50d, 2U);
        Tripped(batch, 60d, 3U);

        BatchOrder.HoldEarlyMarkers(batch);

        Assert.Equal(1U, Assert.Single(batch.Markers).Value);
        Assert.Equal(8L, batch.NextMarkers);
        Assert.Equal(TimeSpan.FromSeconds(4).Ticks, BatchOrder.WholeUntil(batch));
    }

    [Fact]
    public void Nothing_waits_once_everything_has_come()
    {
        HistoryBatch batch = Tripped(Seconds(1, 5, 30U), 50d);

        BatchOrder.HoldEarlyMarkers(batch);

        Assert.Single(batch.Markers);
        Assert.Equal(long.MaxValue, BatchOrder.WholeUntil(batch));
    }

    [Fact]
    public void Seconds_still_waiting_at_a_restart_count_before_it_ends()
    {
        Open();
        HistoryBatch batch = Seconds(100, 5, 30U);
        batch.MarkerHead = 3L;
        _incidents.Apply(Server, batch);
        Assert.Equal(1d, Only().LowestSim, 6);

        _incidents.ServerRestarted(Server, _started.AddMinutes(30).Ticks);

        Assert.Equal(0.5d, Only().LowestSim, 6);
        Assert.Equal(MonitorIncidents.EndedByRestart, Only().ClosedBy);
    }

    [Fact]
    public async Task Lost_evidence_is_told_too()
    {
        int? heard = null;
        _incidents.EvidenceArrived += (_, _, index) => heard = index;
        Open();

        await _incidents.CollectEvidenceAsync(s_server, _started.AddMinutes(30).Ticks, CancellationToken.None);

        Assert.Equal(0, heard);
        Assert.Equal(MonitorIncidents.LostToRestart, _incidents.Load(Server, Only().Id)!.Evidence[0].Lost);
    }

    [Fact]
    public void A_healthy_stretch_short_of_a_minute_doesnt_close_it()
    {
        Open();

        _incidents.Apply(Server, Seconds(110, 59, 60U));

        Assert.Null(Only().Closed);
    }

    [Fact]
    public void A_dip_in_the_healthy_stretch_starts_it_again()
    {
        Open();

        _incidents.Apply(Server, Seconds(110, 50, 60U));
        _incidents.Apply(Server, Seconds(160, 1, 30U));
        _incidents.Apply(Server, Seconds(161, 50, 60U));

        Assert.Null(Only().Closed);
    }

    [Fact]
    public void Lag_that_outlasts_the_cooldown_stays_one_incident()
    {
        Open();

        _incidents.Apply(Server, Trip(1000, 2U));

        Assert.Equal(2, _incidents.Load(Server, Only().Id)!.Evidence.Count);
    }

    [Fact]
    public void A_restart_ends_it()
    {
        Open();

        _incidents.ServerRestarted(Server, _started.AddMinutes(30).Ticks);

        Assert.Equal("Server restarted", Only().ClosedBy);
    }

    [Fact]
    public void Open_since_ends_when_the_incident_closes()
    {
        Open();
        Assert.NotNull(_incidents.OpenSince(Server));

        _incidents.ServerRestarted(Server, _started.AddMinutes(30).Ticks);

        Assert.Null(_incidents.OpenSince(Server));
    }

    [Fact]
    public async Task Evidence_hands_back_the_run_it_held()
    {
        Open();
        _servers.Incidents[1L] = new IncidentResultResponse { State = RunState.Finished, Reason = "SimSpeed", Value = 0.61d, Run = new RunResultResponse { State = RunState.Finished } };

        var runs = new List<RunResultResponse>();

        await _incidents.CollectEvidenceAsync(s_server, _started.Ticks, CancellationToken.None, runs.Add);

        Assert.Single(runs);
    }

    [Fact]
    public void An_open_incident_is_still_open_after_a_Quasar_restart()
    {
        Open();

        _incidents = NewIncidents();

        Assert.NotNull(_incidents.OpenSince(Server));
    }

    [Fact]
    public async Task Very_long_names_in_evidence_are_cut()
    {
        Open();

        _servers.Incidents[1L] = new IncidentResultResponse
        {
            State = RunState.Finished,
            Reason = "SimSpeed",
            SlowCalls = [new SlowCallRow { Name = new string('x', 5000) }],
            Run = new RunResultResponse { State = RunState.Finished, Rows = [new RunRow { Name = new string('y', 5000) }] },
        };

        await _incidents.CollectEvidenceAsync(s_server, _started.Ticks, CancellationToken.None);

        IncidentResultResponse report = _incidents.Load(Server, Only().Id)!.Evidence[0].Report!;
        Assert.Equal(GameNames.LongestText, report.SlowCalls[0].Name.Length);
        Assert.Equal(GameNames.LongestText, report.Run!.Rows[0].Name.Length);
    }

    [Fact]
    public async Task Evidence_arrives_when_the_worker_has_it()
    {
        Open();
        _servers.Incidents[1L] = new IncidentResultResponse { State = RunState.Finished, Reason = "SimSpeed", Value = 0.61d };

        await _incidents.CollectEvidenceAsync(s_server, _started.Ticks, CancellationToken.None);

        Assert.Equal("Sim speed under 0.90 (0.61 when noticed)", Only().Reason);
    }

    [Fact]
    public async Task Evidence_still_being_gathered_is_asked_for_again()
    {
        Open();

        await _incidents.CollectEvidenceAsync(s_server, _started.Ticks, CancellationToken.None);
        Assert.Equal("Lag noticed", Only().Reason);

        _servers.Incidents[1L] = new IncidentResultResponse { State = RunState.Finished, Reason = "Spike", Value = 2500d };
        await _incidents.CollectEvidenceAsync(s_server, _started.Ticks, CancellationToken.None);

        Assert.Equal("One frame took 2500 ms (limit 1000 ms)", Only().Reason);
    }

    [Fact]
    public async Task Evidence_arrives_even_after_it_recovered()
    {
        Open();
        _incidents.Apply(Server, Seconds(110, 61, 60U));

        _servers.Incidents[1L] = new IncidentResultResponse { State = RunState.Finished, Reason = "SimSpeed", Value = 0.5d };
        await _incidents.CollectEvidenceAsync(s_server, _started.Ticks, CancellationToken.None);

        Assert.NotNull(_incidents.Load(Server, Only().Id)!.Evidence[0].Report);
    }

    [Fact]
    public async Task Evidence_from_before_a_restart_is_written_off()
    {
        Open();

        await _incidents.CollectEvidenceAsync(s_server, _started.AddMinutes(30).Ticks, CancellationToken.None);

        Assert.NotNull(_incidents.Load(Server, Only().Id)!.Evidence[0].Lost);
    }

    [Fact]
    public void A_loaded_incident_is_a_copy()
    {
        Open();

        _incidents.Load(Server, Only().Id)!.LowestSim = 0d;

        Assert.Equal(1d, Only().LowestSim, 6);
    }

    [Fact]
    public void Servers_have_their_own_incidents()
    {
        Open();

        Assert.Empty(_incidents.List("another"));
    }

    [Fact]
    public void Old_finished_incidents_go_with_the_retention_setting()
    {
        var old = new HistoryBatch { StartedUtcTicks = DateTime.UtcNow.AddDays(-30).Ticks };
        old.Markers.Add(new HistoryMarker { Kind = HistoryMarkerKind.LagTripped, Value = 1U });

        _incidents.Apply(Server, old);
        _incidents.ServerRestarted(Server, DateTime.UtcNow.AddDays(-29).Ticks);

        Assert.Empty(_incidents.List(Server));
    }

    [Fact]
    public void Quiet_seconds_change_nothing()
    {
        _incidents.Apply(Server, Seconds(0, 100, 60U));

        Assert.Empty(_incidents.List(Server));
    }

    [Fact]
    public void Limits_stay_within_what_makes_sense()
    {
        _settings.Triggers = new TriggerSettings { SimBelow = 5d, Seconds = 0, CooldownSeconds = 1, RunSeconds = 500, JoinGraceSeconds = 900 };

        TriggerSettings limits = _settings.Triggers;

        Assert.Equal(0.98d, limits.SimBelow, 6);
        Assert.Equal(0.99d, limits.RecoverAbove, 6);
        Assert.Equal(1, limits.Seconds);
        Assert.Equal(60, limits.CooldownSeconds);
        Assert.Equal(60, limits.RunSeconds);
        Assert.Equal(120, limits.JoinGraceSeconds);
    }

    [Fact]
    public void Recovery_stays_above_the_limit_that_trips()
    {
        _settings.Triggers = new TriggerSettings { SimBelow = 0.95d, RecoverAbove = 0.9d };

        Assert.Equal(0.96d, _settings.Triggers.RecoverAbove, 6);
    }

    [Fact]
    public void The_new_defaults_recover_and_wait_less()
    {
        Assert.Equal(0.95d, new TriggerSettings().RecoverAbove, 6);
        Assert.Equal(300, new TriggerSettings().CooldownSeconds);
        Assert.False(new TriggerSettings().DebugLogs);
    }

    [Fact]
    public void An_old_settings_file_moves_to_the_new_cooldown_and_recovery()
    {
        Directory.CreateDirectory(_directory);
        StateFiles.Write(Path.Combine(_directory, "settings.json"), "{\"RetentionDays\":3,\"Triggers\":{\"SimBelow\":0.8,\"CooldownSeconds\":900}}");

        TriggerSettings limits = new MonitorSettings(_directory).Triggers;

        Assert.Equal(300, limits.CooldownSeconds);
        Assert.Equal(0.95d, limits.RecoverAbove, 6);
        Assert.Equal(0.8d, limits.SimBelow, 6);
    }

    [Fact]
    public void An_old_settings_file_keeps_a_cooldown_someone_chose()
    {
        Directory.CreateDirectory(_directory);
        StateFiles.Write(Path.Combine(_directory, "settings.json"), "{\"RetentionDays\":3,\"Triggers\":{\"CooldownSeconds\":1200}}");

        Assert.Equal(1200, new MonitorSettings(_directory).Triggers.CooldownSeconds);
    }

    [Fact]
    public void A_new_settings_file_keeps_900_when_someone_chose_it()
    {
        _settings.Triggers = new TriggerSettings { CooldownSeconds = 900 };

        Assert.Equal(900, new MonitorSettings(_directory).Triggers.CooldownSeconds);
    }

    [Fact]
    public void Saving_one_part_leaves_the_rest_as_it_is_now()
    {
        _settings.Triggers = new TriggerSettings { Seconds = 12, PlayerTestSeconds = 7 };

        List<string> notes = _settings.ChangeTriggers(limits => limits.SimBelow = 0.01d);

        Assert.Equal("Sim speed was set to 0.10, the lowest allowed.", Assert.Single(notes));
        Assert.Equal(12, _settings.Triggers.Seconds);
        Assert.Equal(7, _settings.Triggers.PlayerTestSeconds);
    }

    [Fact]
    public void A_value_only_rounded_to_the_kept_decimals_says_nothing()
    {
        List<string> notes = _settings.ChangeTriggers(limits => limits.SimBelow = 0.123456d);

        Assert.Empty(notes);
        Assert.Equal(0.1235d, _settings.Triggers.SimBelow, 6);
    }

    [Theory]
    [InlineData(nameof(TriggerSettings.FrameP95AboveMs), 16.66667d)]
    [InlineData(nameof(TriggerSettings.SpikeMs), 1234.56789d)]
    [InlineData(nameof(TriggerSettings.RecoverAbove), 0.95555d)]
    [InlineData(nameof(TriggerSettings.PlayerTestLowestSim), 0.85555d)]
    public void A_value_kept_as_typed_with_many_decimals_says_nothing(string field, double value)
    {
        // Only sim speed is rounded to 4 decimals. These keep what was typed, so nothing was set to a limit.
        System.Reflection.PropertyInfo property = typeof(TriggerSettings).GetProperty(field)!;

        List<string> notes = _settings.ChangeTriggers(limits => property.SetValue(limits, value));

        Assert.Empty(notes);
        Assert.Equal(value, (double)property.GetValue(_settings.Triggers)!);
    }

    [Fact]
    public void A_value_just_past_its_limit_still_says_so()
    {
        // Recovered above has to be at least 0.01 over the trip limit, here 0.81. 0.80996 rounds to that at 4 decimals,
        // but it isn't rounded, so it was moved up to the limit and the note says so.
        _settings.Triggers = new TriggerSettings { SimBelow = 0.8d };

        List<string> notes = _settings.ChangeTriggers(limits => limits.RecoverAbove = 0.80996d);

        Assert.Equal("Recovered above was set to 0.81, the lowest allowed.", Assert.Single(notes));
        Assert.Equal(0.81d, _settings.Triggers.RecoverAbove, 6);
    }

    [Fact]
    public void A_value_over_its_limit_says_so()
    {
        List<string> notes = _settings.ChangeTriggers(limits => limits.RunSeconds = 500);

        Assert.Equal("Run for was set to 60, the highest allowed.", Assert.Single(notes));
    }

    [Fact]
    public void The_join_grace_can_be_turned_off_but_not_below_zero()
    {
        _settings.Triggers = new TriggerSettings { JoinGraceSeconds = -5 };

        Assert.Equal(0, _settings.Triggers.JoinGraceSeconds);
        Assert.Equal(15, new TriggerSettings().JoinGraceSeconds);
    }

    [Fact]
    public void Limits_are_still_there_after_a_Quasar_restart()
    {
        _settings.Triggers = new TriggerSettings { Seconds = 12 };

        Assert.Equal(12, new MonitorSettings(_directory).Triggers.Seconds);
    }

    [Fact]
    public void Changing_limits_tells_the_collector_to_send_them()
    {
        long version = _settings.TriggersVersion;

        _settings.Triggers = new TriggerSettings();

        Assert.NotEqual(version, _settings.TriggersVersion);
    }

    [Fact]
    public void Player_limits_stay_within_what_makes_sense()
    {
        _settings.Triggers = new TriggerSettings { PlayerTestSeconds = 500, PlayerTestCooldownSeconds = 1, PlayerTestLowestSim = 5d };

        TriggerSettings limits = _settings.Triggers;

        Assert.Equal(60, limits.PlayerTestSeconds);
        Assert.Equal(60, limits.PlayerTestCooldownSeconds);
        Assert.Equal(1d, limits.PlayerTestLowestSim, 6);
    }

    [Fact]
    public void Player_commands_can_be_turned_off()
    {
        _settings.Triggers = new TriggerSettings { PlayerMine = false, PlayerTest = false };

        Assert.False(new MonitorSettings(_directory).Triggers.PlayerMine);
        Assert.False(new MonitorSettings(_directory).Triggers.PlayerTest);
    }

    [Fact]
    public void The_retention_setting_survives_changing_limits()
    {
        _settings.RetentionDays = 5;
        _settings.Triggers = new TriggerSettings();

        Assert.Equal(5, new MonitorSettings(_directory).RetentionDays);
    }
}
