using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using SenX.Monitor.Components;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>The Advanced "Who allocates" measurement in Quasar: its history file, averages, the Costs tab, runs and the setting.</summary>
public sealed class WhoAllocatesTests : IDisposable
{
    private static readonly ReaderClock Zone = new();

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
    public async Task The_costs_tab_shows_the_column_with_its_help_link_only_when_measured()
    {
        HistoryStore store = NewStore();
        store.Add(Server, Total(0, (HistoryDimension.Grids, 7L, 10000U, 1536U)), Name);
        string measured = await RenderAsync<CostsTab>(store, new Dictionary<string, object?>(StringComparer.Ordinal) { ["ServerId"] = Server, ["RangeMinutes"] = 5 });

        HistoryStore other = new(Path.Combine(_directory, "other"), _settings, NoLog.Instance);
        other.Add(Server, Total(0, (HistoryDimension.Grids, 7L, 10000U, null)), Name);
        string off = await RenderAsync<CostsTab>(other, new Dictionary<string, object?>(StringComparer.Ordinal) { ["ServerId"] = Server, ["RangeMinutes"] = 5 });

        Assert.Contains("Alloc KB/f", measured, StringComparison.Ordinal);
        Assert.Contains("1.5", measured, StringComparison.Ordinal);
        Assert.Contains(HelpLinks.WhoAllocates, measured, StringComparison.Ordinal);
        Assert.DoesNotContain("Alloc KB/f", off, StringComparison.Ordinal);
        Assert.DoesNotContain(HelpLinks.WhoAllocates, off, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_can_t_count_allocations_shows_n_a_and_not_nothing_allocated()
    {
        HistoryStore store = NewStore();
        store.Add(Server, Total(0, (HistoryDimension.Grids, 7L, 10000U, null)), Name);
        _settings.Triggers = new TriggerSettings { Allocations = true };
        _collector.NoteAllocationsUnavailable(Server, true);

        string page = await RenderAsync<CostsTab>(store, new Dictionary<string, object?>(StringComparer.Ordinal) { ["ServerId"] = Server, ["RangeMinutes"] = 5 });

        Assert.Contains("Alloc KB/f", page, StringComparison.Ordinal);
        Assert.Contains("n/a", page, StringComparison.Ordinal);
        Assert.DoesNotContain(">0.0<", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_row_without_bytes_shows_n_a_not_zero()
    {
        var mixed = new RunResultResponse
        {
            Rows =
            [
                new RunRow { List = RunLists.Grids, Name = "Ship", MainMsPerFrame = 1d, AllocKbPerFrame = 12.5d },
                new RunRow { List = RunLists.Grids, Name = "Base", MainMsPerFrame = 0.5d },
            ],
        };

        string page = await RenderAsync<RunReport>(NewStore(), new Dictionary<string, object?>(StringComparer.Ordinal) { ["Result"] = mixed });

        Assert.Contains("12.5", page, StringComparison.Ordinal);
        Assert.Contains("n/a", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_shows_the_column_only_when_it_was_measured()
    {
        var measured = new RunResultResponse { Rows = [new RunRow { List = RunLists.Grids, Name = "Ship", MainMsPerFrame = 1d, AllocKbPerFrame = 12.5d }] };
        var off = new RunResultResponse { Rows = [new RunRow { List = RunLists.Grids, Name = "Ship", MainMsPerFrame = 1d }] };

        string on = await RenderAsync<RunReport>(NewStore(), new Dictionary<string, object?>(StringComparer.Ordinal) { ["Result"] = measured });
        string without = await RenderAsync<RunReport>(NewStore(), new Dictionary<string, object?>(StringComparer.Ordinal) { ["Result"] = off });

        Assert.Contains("Alloc KB/f", on, StringComparison.Ordinal);
        Assert.Contains("12.5", on, StringComparison.Ordinal);
        Assert.Contains(HelpLinks.WhoAllocates, on, StringComparison.Ordinal);
        Assert.DoesNotContain("Alloc KB/f", without, StringComparison.Ordinal);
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
    public async Task The_incidents_tab_shows_n_a_by_each_Advanced_box_the_server_can_t_measure(bool notRunning, bool allocs)
    {
        HistoryStore store = NewStore();
        var incidents = new MonitorIncidents(_servers, _directory, _settings, new MonitorBaselines(store, _settings, NoLog.Instance), NoLog.Instance);
        using var webhooks = new MonitorWebhooks(incidents, _settings, store, s_http, NoLog.Instance);
        _collector.NoteNotRunningUnavailable(Server, notRunning);
        _collector.NoteAllocationsUnavailable(Server, allocs);

        string page = await RenderAsync<IncidentsTab>(
            store,
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["ServerId"] = Server },
            services =>
            {
                services.AddSingleton(incidents);
                services.AddSingleton(webhooks);
                services.AddSingleton<IAuthorizationService, AllowAll>();
                services.AddSingleton<AuthenticationStateProvider, NoOne>();
            });

        Assert.Equal(notRunning, page.Contains("Not running measures nothing there.", StringComparison.Ordinal));
        Assert.Equal(allocs, page.Contains("Who allocates measures nothing there.", StringComparison.Ordinal));
        Assert.Equal((notRunning ? 1 : 0) + (allocs ? 1 : 0), Count(page, "n/a on this server"));
    }

    private static int Count(string text, string part)
    {
        int count = 0;

        for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
            count++;

        return count;
    }

    private async Task<string> RenderAsync<T>(HistoryStore store, Dictionary<string, object?> parameters, Action<ServiceCollection>? more = null) where T : IComponent
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(Microsoft.Extensions.Logging.Abstractions.NullLogger<>));
        services.AddSingleton<IJSRuntime, NoJs>();
        services.AddSingleton<NavigationManager, TestNavigation>();
        services.AddSingleton(new MonitorAssets("_content/SenX.Monitor/"));
        services.AddSingleton(Zone);
        services.AddSingleton(store);
        services.AddSingleton(_settings);
        services.AddSingleton(_collector);
        more?.Invoke(services);

        await using ServiceProvider provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }

    private sealed class AllowAll : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements) =>
            Task.FromResult(AuthorizationResult.Success());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName) =>
            Task.FromResult(AuthorizationResult.Success());
    }

    private sealed class NoOne : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class TestNavigation : NavigationManager
    {
        public TestNavigation() => Initialize("http://localhost/", "http://localhost/monitor");
    }

    private sealed class NoJs : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
    }
}
