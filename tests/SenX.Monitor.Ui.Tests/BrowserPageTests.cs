using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using SenX.Monitor.Browser.Components;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Services;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;
using BrowserPage = SenX.Monitor.Browser.Pages.MonitorPage;

namespace SenX.Monitor.Ui.Tests;

/// <summary>The pages that run in the reader's browser, and what the worker side answers them with.</summary>
public sealed class BrowserPageTests : IDisposable
{
    private const string Online = "cluster/slot-1";
    private const string Gone = "old-server";

    // What Quasar's browser SDK writes and reads with.
    private static readonly JsonSerializerOptions s_wire = new(JsonSerializerDefaults.Web);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly ScriptedServers _servers = new();
    private readonly HistoryStore _store;
    private readonly MonitorSettings _settings;
    private readonly MonitorCollector _collector;
    private readonly MonitorPageReads _reads;

    public BrowserPageTests()
    {
        _settings = new MonitorSettings(_directory);
        _store = new HistoryStore(_directory, _settings, NoLog.Instance);
        var runs = new MonitorRuns(_servers, _directory, _settings, new NoLifetime(), NoLog.Instance);
        var baselines = new MonitorBaselines(_store, _settings, NoLog.Instance);
        var incidents = new MonitorIncidents(_servers, _directory, _settings, baselines, NoLog.Instance);
        _collector = new MonitorCollector(_servers, _store, incidents, runs, _settings, NoLog.Instance);
        _reads = new MonitorPageReads(_servers, _store, _collector, incidents, _settings, baselines);
    }

    public void Dispose()
    {
        _collector.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static string Name(HistoryDimension kind, long key) => "Grid " + key.ToString(CultureInfo.InvariantCulture);

    // Seconds of history from a start time, each with 60 frames.
    private static HistoryBatch Seconds(DateTime started, int count)
    {
        var batch = new HistoryBatch { StartedUtcTicks = started.Ticks, RollupFirst = 0, RollupHead = count };

        for (int second = 0; second < count; second++)
        {
            var scopes = new uint[HistoryScopes.WaitingForCore + 1];
            scopes[HistoryScopes.Frame] = 10000U * 60U;

            batch.Rollups.Add(new HistoryRollup
            {
                Sequence = second,
                UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks,
                Frames = 60U,
                SimulatedFrames = 60U,
                WindowUnits = 10_000_000U,
                ScopeUnits = scopes,
                FrameP99 = 160000U,
            });
        }

        return batch;
    }

    [Fact]
    public void Quasar_can_load_the_page_with_only_the_browser_dll()
    {
        Assembly browser = typeof(BrowserPage).Assembly;
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "quasar-plugin.json")));

        Assert.Equal(browser.GetName().Name + ".dll", manifest.RootElement.GetProperty("browserAssembly").GetString());
        Assert.Equal(MonitorOperations.PluginId, manifest.RootElement.GetProperty("id").GetString());
        Assert.Equal(MonitorProtocol.PluginId, typeof(MonitorOperations).GetField(nameof(MonitorOperations.PluginId))!.GetRawConstantValue());

        // The browser gets this one DLL of Monitor's, so a reference to another would fail there and nowhere else.
        Assert.DoesNotContain(browser.GetReferencedAssemblies(), name => name.Name!.StartsWith("SenX.", StringComparison.Ordinal));
    }

    [Fact]
    public void The_pages_addresses_match_the_ones_the_worker_serves()
    {
        Assert.Equal(MonitorEndpoints.ChartsRoute, BrowserRoutes.Charts);
        Assert.Equal(BoardPage.PageRoute, BrowserRoutes.Board);
        Assert.Equal("_quasar/plugins/" + MonitorProtocol.PluginId + "/", BrowserRoutes.Assets);
    }

    [Fact]
    public void The_page_is_only_for_people_who_may_view()
    {
        AuthorizeAttribute rule = Assert.Single(typeof(BrowserPage).GetCustomAttributes<AuthorizeAttribute>());

        Assert.Equal(MonitorPolicies.View, rule.Policy);
    }

    [Fact]
    public void The_page_shows_the_server_asked_for_only_when_monitor_knows_it()
    {
        _servers.Servers.Add(new MonitorServer("node-1", "One", Online, "Cluster"));
        _store.NoteServer(new MonitorServer("node-0", "Old", Gone));
        _store.Add(Gone, Seconds(DateTime.UtcNow.AddHours(-1), 5), Name);

        Assert.Equal(Online, _reads.Page(new PageRequest(null)).Server);
        Assert.Equal(Online, _reads.Page(new PageRequest("made up")).Server);

        PageView gone = _reads.Page(new PageRequest(Gone));

        Assert.Equal(Gone, gone.Server);
        Assert.NotNull(gone.OfflineSince);
        Assert.Equal(new PageServer(Online, "One", "Cluster"), Assert.Single(gone.Connected));
        Assert.Equal(Gone, Assert.Single(gone.Offline).Id);
        Assert.Null(_reads.Page(new PageRequest(Online)).OfflineSince);
    }

    [Fact]
    public void A_server_without_a_name_goes_by_its_id()
    {
        _servers.Servers.Add(new MonitorServer("node-1", " ", Online));

        Assert.Equal(Online, Assert.Single(_reads.Page(new PageRequest(null)).Connected).Name);
    }

    [Fact]
    public void With_no_servers_the_page_has_none_to_show()
    {
        PageView page = _reads.Page(new PageRequest("made up"));

        Assert.Equal(string.Empty, page.Server);
        Assert.Empty(page.Connected);
        Assert.Empty(page.Offline);
    }

    [Fact]
    public void The_overview_is_refused_for_a_server_monitor_does_not_know() =>
        Assert.Null(_reads.Overview(new OverviewRequest("made up", 5)));

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public void The_overview_takes_any_range_the_browser_sends(int minutes)
    {
        _store.NoteServer(new MonitorServer("node-1", "One", Online));
        _store.Add(Online, Seconds(DateTime.UtcNow.AddSeconds(-10), 5), Name);

        Assert.NotNull(_reads.Overview(new OverviewRequest(Online, minutes)));
    }

    [Fact]
    public void The_overview_reaches_the_browser_as_it_was_read()
    {
        _store.NoteServer(new MonitorServer("node-1", "One", Online));
        _store.Add(Online, Seconds(DateTime.UtcNow.AddSeconds(-10), 5), Name);
        OverviewView read = _reads.Overview(new OverviewRequest(Online, 5))!;
        OverviewView arrived = JsonSerializer.Deserialize<OverviewView>(JsonSerializer.Serialize(read, s_wire), s_wire)!;

        Assert.NotNull(arrived.SimSpeed);
        Assert.Equal(read.SimSpeed, arrived.SimSpeed);
        Assert.Equal(16d, arrived.FrameP99Ms!.Value, 1);
        Assert.Equal(read.MainThread, arrived.MainThread);
        Assert.Equal(DateTimeKind.Utc, arrived.Latest!.Value.Kind);

        // Nothing counted the world yet, so these are unknown and not zero.
        Assert.Null(arrived.Players);
        Assert.Null(arrived.Pcu);
    }

    [Fact]
    public async Task The_overview_draws_the_figures_the_worker_sent()
    {
        var js = new ScriptedJs
        {
            Overview = new OverviewView
            {
                Latest = DateTime.UtcNow,
                SimSpeed = 0.97d,
                AvailableMs = 4.26d,
                Players = 1204d,
                GcMode = "Server, concurrent",
                NewCosts = ["Grids Big <b>one</b> 3.0 ms/f, not seen before"],
                Events = [new OverviewEvent(new DateTime(2026, 11, 15, 3, 12, 0, DateTimeKind.Utc), "World saved")],
            },
        };

        string html = await RenderOverviewAsync(js);

        Assert.Contains("0.97", html, StringComparison.Ordinal);
        Assert.Contains("4.3 ms", html, StringComparison.Ordinal);
        Assert.Contains("1,204", html, StringComparison.Ordinal);
        Assert.Contains("Server, concurrent", html, StringComparison.Ordinal);
        // The table draws its rows once the browser has drawn it, which this renderer never does, so only its heading is here.
        Assert.Contains("Dashed lines on the charts mark these", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>one</b>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Game thread not running", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_overview_says_so_when_the_worker_does_not_answer()
    {
        string html = await RenderOverviewAsync(new ScriptedJs());

        Assert.Contains("Monitor couldn&#x27;t read this server&#x27;s figures", html, StringComparison.Ordinal);
    }

    private static async Task<string> RenderOverviewAsync(IJSRuntime js)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(js);
        services.AddSingleton<NavigationManager, FixedNavigation>();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent root = await renderer.RenderComponentAsync<OverviewTab>(ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [nameof(OverviewTab.ServerId)] = Online,
                [nameof(OverviewTab.RangeMinutes)] = 5,
                [nameof(OverviewTab.Zone)] = new ReaderClock(),
            }));

            return root.ToHtmlString();
        });
    }

    private static string RepoRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Monitor.slnx")))
                return folder.FullName;
        }

        throw new DirectoryNotFoundException("Monitor.slnx wasn't found above " + AppContext.BaseDirectory);
    }

    /// <summary>Answers an Overview request, or fails it as Quasar's SDK does, when there is nothing to answer with.</summary>
    private sealed class ScriptedJs : IJSRuntime
    {
        public OverviewView? Overview { get; init; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Assert.Equal("quasarSdk.request", identifier);
            Assert.Equal([MonitorOperations.PluginId, MonitorOperations.OverviewRead, new OverviewRequest(Online, 5)], args!);

            return Overview is TValue answer ? ValueTask.FromResult(answer) : ValueTask.FromException<TValue>(new JSException("503"));
        }
    }

    private sealed class FixedNavigation : NavigationManager
    {
        public FixedNavigation() => Initialize("http://localhost/", "http://localhost/monitor");
    }
}
