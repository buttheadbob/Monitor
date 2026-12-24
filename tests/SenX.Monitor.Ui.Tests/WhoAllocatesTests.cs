using System.Globalization;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Components;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>The Advanced "Who allocates" measurement in Quasar: its history file, averages, the Costs tab, runs and the setting.</summary>
public sealed class WhoAllocatesTests : IDisposable
{
    private const string Server = "server-1";

    // An hour ago, on the minute. Anything past the retention setting is deleted as soon as a row goes in.
    private static readonly DateTime s_started = new(DateTime.UtcNow.AddHours(-1).Ticks / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute, DateTimeKind.Utc);

    // The webhooks the incidents tab is built with. Nothing here sends one, so one client serves every test.
    private static readonly HttpClient s_http = new();

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly MonitorSettings _settings;
    private readonly ScriptedServers _servers = new();
    private readonly MonitorCollector _collector;

    public WhoAllocatesTests()
    {
        _settings = new MonitorSettings(_directory);

        HistoryStore store = NewStore();
        var runs = new MonitorRuns(_servers, _directory, _settings, new NoLifetime(), NoLog.Instance);
        var incidents = new MonitorIncidents(_servers, _directory, _settings, new MonitorBaselines(store, _settings, NoLog.Instance), NoLog.Instance);
        _collector = new MonitorCollector(_servers, store, incidents, runs, _settings, NoLog.Instance);
    }

    public void Dispose()
    {
        _collector.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private HistoryStore NewStore() => new(_directory, _settings, NoLog.Instance);

    private static string Name(HistoryDimension kind, long key) => kind == HistoryDimension.Grids ? "Grid " + key.ToString(CultureInfo.InvariantCulture) : "Type " + key.ToString(CultureInfo.InvariantCulture);

    private static HistoryBatch Total(int second, params (HistoryDimension List, long Key, uint MainUnits, uint? Bytes)[] rows)
    {
        var batch = new HistoryBatch { StartedUtcTicks = s_started.Ticks };

        foreach ((HistoryDimension list, long key, uint main, uint? bytes) in rows)
        {
            batch.Groups.Add(new HistoryGroup
            {
                UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks,
                Dimension = list,
                Key = key,
                MainUnits = main,
                AllocBytesPerFrame = bytes,
            });
        }

        return batch;
    }

    private List<StoredGroup> FromFiles(HistoryDimension list) =>
        NewStore().Groups(Server, list, s_started.AddHours(-1), s_started.AddHours(1));

    [Fact]
    public void Bytes_survive_a_restart_through_their_own_file()
    {
        NewStore().Add(Server, Total(0, (HistoryDimension.Grids, 7L, 10000U, 2048U)), Name);

        StoredGroup row = Assert.Single(FromFiles(HistoryDimension.Grids));

        Assert.Equal(2f, row.AllocKb);
        Assert.Single(Directory.EnumerateDirectories(_directory, "allocs", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_total_with_it_off_writes_no_allocs_file_and_reads_as_not_measured()
    {
        NewStore().Add(Server, Total(0, (HistoryDimension.Grids, 7L, 10000U, null)), Name);

        Assert.Null(Assert.Single(FromFiles(HistoryDimension.Grids)).AllocKb);
        Assert.Empty(Directory.EnumerateDirectories(_directory, "allocs", SearchOption.AllDirectories));
    }

    [Fact]
    public void Group_files_keep_their_format_so_older_files_still_read()
    {
        NewStore().Add(Server, Total(0, (HistoryDimension.Grids, 7L, 10000U, null)), Name);
        string[] before = Directory.EnumerateFiles(_directory, "*.bin", SearchOption.AllDirectories).Where(path => path.Contains("groups", StringComparison.Ordinal)).ToArray();
        long sizeOff = new FileInfo(Assert.Single(before)).Length;

        File.Delete(before[0]);
        NewStore().Add(Server, Total(0, (HistoryDimension.Grids, 7L, 10000U, 2048U)), Name);
        string after = Assert.Single(Directory.EnumerateFiles(_directory, "*.bin", SearchOption.AllDirectories), path => path.Contains("groups", StringComparison.Ordinal));

        Assert.Equal(sizeOff, new FileInfo(after).Length);
    }

    [Fact]
    public void Rows_without_an_id_are_matched_by_name()
    {
        NewStore().Add(Server, Total(0, (HistoryDimension.BlockTypes, 1L, 30000U, null), (HistoryDimension.BlockTypes, 2L, 10000U, 4096U)), Name);

        Dictionary<string, float?> rows = FromFiles(HistoryDimension.BlockTypes).ToDictionary(row => row.Name, row => row.AllocKb, StringComparer.Ordinal);

        Assert.Null(rows["Type 1"]);
        Assert.Equal(4f, rows["Type 2"]);
    }

    [Fact]
    public void The_latest_total_in_memory_carries_bytes()
    {
        HistoryStore store = NewStore();
        store.Add(Server, Total(0, (HistoryDimension.Grids, 7L, 10000U, 1024U)), Name);

        Assert.Equal(1f, Assert.Single(store.LatestGroups(Server, HistoryDimension.Grids)).AllocKb);
    }

    [Fact]
    public void A_range_averages_only_the_totals_that_measured_it()
    {
        var rows = new List<StoredGroup>
        {
            new(s_started, HistoryDimension.Grids, "Grid 7", 1f, 0f, 1f, 1f) { Key = 7L },
            new(s_started.AddMinutes(2), HistoryDimension.Grids, "Grid 7", 1f, 0f, 1f, 1f) { Key = 7L, AllocKb = 8f },
            new(s_started.AddMinutes(4), HistoryDimension.Grids, "Grid 7", 1f, 0f, 1f, 1f) { Key = 7L, AllocKb = 4f },
        };

        WindowRow row = Assert.Single(HistoryWindows.ToRows(rows));

        Assert.Equal(6d, row.AllocKb!.Value, 3);
    }

    [Fact]
    public void A_range_with_it_never_on_has_no_value()
    {
        var rows = new List<StoredGroup> { new(s_started, HistoryDimension.Grids, "Grid 7", 1f, 0f, 1f, 1f) { Key = 7L } };

        Assert.Null(Assert.Single(HistoryWindows.ToRows(rows)).AllocKb);
    }

    [Fact]
    public void The_costs_tab_has_it_only_when_measured()
    {
        HistoryStore store = NewStore();
        store.Add(Server, Total(0, (HistoryDimension.Grids, 7L, 10000U, 1536U)), Name);
        CostsView measured = Costs(store);

        HistoryStore other = new(Path.Combine(_directory, "other"), _settings, NoLog.Instance);
        other.Add(Server, Total(0, (HistoryDimension.Grids, 7L, 10000U, null)), Name);
        CostsView off = Costs(other);

        Assert.True(measured.Allocations);
        Assert.Equal(1.5d, Assert.Single(measured.Rows).AllocKb!.Value, 3);
        Assert.False(off.Allocations);
        Assert.Null(Assert.Single(off.Rows).AllocKb);
    }

    [Fact]
    public void A_server_that_can_t_count_allocations_says_so_and_not_nothing_allocated()
    {
        HistoryStore store = NewStore();
        store.Add(Server, Total(0, (HistoryDimension.Grids, 7L, 10000U, null)), Name);
        _settings.Triggers = new TriggerSettings { Allocations = true };
        _collector.NoteAllocationsUnavailable(Server, true);

        CostsView view = Costs(store);

        Assert.True(view.Allocations);
        Assert.Null(Assert.Single(view.Rows).AllocKb);
    }

    [Fact]
    public void A_run_row_without_bytes_has_no_figure_not_zero()
    {
        var mixed = new RunResultResponse
        {
            Rows =
            [
                new RunRow { List = RunLists.Grids, Name = "Ship", MainMsPerFrame = 1d, AllocKbPerFrame = 12.5d },
                new RunRow { List = RunLists.Grids, Name = "Base", MainMsPerFrame = 0.5d },
            ],
        };

        Assert.Equal([12.5d, null], Assert.Single(RunViews.Of(mixed, "Main").Lists).Rows.Select(row => row.AllocKb));
    }

    [Fact]
    public void The_setting_is_off_by_default_survives_a_restart_and_is_sent_to_servers()
    {
        Assert.False(_settings.Triggers.Allocations);

        _settings.Triggers = new TriggerSettings { Allocations = true };

        Assert.True(new MonitorSettings(_directory).Triggers.Allocations);
        Assert.False(new MonitorSettings(_directory).Triggers.NotRunning);
    }

    [Fact]
    public void The_help_link_is_a_fixed_wiki_address()
    {
        Assert.Equal("https://github.com/buttheadbob/Monitor/wiki/Advanced#who-allocates", HelpLinks.WhoAllocates);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void The_settings_say_what_the_server_can_t_measure(bool notRunning, bool allocs)
    {
        HistoryStore store = NewStore();
        store.NoteServer(new MonitorServer("node-1", "One", Server));
        var incidents = new MonitorIncidents(_servers, _directory, _settings, new MonitorBaselines(store, _settings, NoLog.Instance), NoLog.Instance);
        using var webhooks = new MonitorWebhooks(incidents, _settings, store, s_http, NoLog.Instance);
        _collector.NoteNotRunningUnavailable(Server, notRunning);
        _collector.NoteAllocationsUnavailable(Server, allocs);

        SettingsView view = new MonitorSettingsPage(_servers, store, _collector, _settings, webhooks).Read(new ServerRequest(Server))!;

        Assert.Equal(notRunning, view.NotRunningUnavailable);
        Assert.Equal(allocs, view.AllocationsUnavailable);
    }

    private CostsView Costs(HistoryStore store)
    {
        store.NoteServer(new MonitorServer("node-1", "One", Server));
        return new MonitorHistoryReads(_servers, store, new HistoryWindows(store), _collector, _settings).Costs(new CostsRequest(Server, "Grids"))!;
    }
}
