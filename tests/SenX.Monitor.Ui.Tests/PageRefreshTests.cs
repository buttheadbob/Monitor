using System.Globalization;
using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using SenX.Monitor.Components;
using SenX.Monitor.Contracts;
using SenX.Monitor.Pages;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What the page draws again, and when: tabs hold still with Live off, and a server switch drops old results.</summary>
public sealed class PageRefreshTests : IDisposable
{
    private const string Server = "server-1";
    private const string Other = "server-2";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly MonitorSettings _settings;
    private readonly HistoryStore _store;

    public PageRefreshTests()
    {
        _settings = new MonitorSettings(_directory);
        _store = new HistoryStore(_directory, _settings, NoLog.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static string Name(HistoryDimension kind, long key) => "Grid " + key.ToString(CultureInfo.InvariantCulture);

    // Seconds of history from a start time, each with 60 frames.
    private static HistoryBatch Seconds(DateTime started, int first, int count)
    {
        var batch = new HistoryBatch { StartedUtcTicks = started.Ticks, RollupFirst = first, RollupHead = first + count };

        for (int second = first; second < first + count; second++)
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

    private ServiceProvider Services(HostHandle handle)
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(Microsoft.Extensions.Logging.Abstractions.NullLogger<>));
        services.AddSingleton<IJSRuntime, NoJs>();
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(Microsoft.Extensions.Logging.Abstractions.NullLogger<>));
        services.AddSingleton<NavigationManager, TestNavigation>();
        services.AddSingleton(new MonitorAssets("_content/SenX.Monitor/"));
        services.AddSingleton(new ReaderClock());
        services.AddSingleton(_store);
        services.AddSingleton(_settings);
        services.AddSingleton(new MonitorBaselines(_store, _settings, NoLog.Instance));
        services.AddSingleton(new HistoryWindows(_store));
        services.AddSingleton(handle);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Overview_holds_still_when_the_page_draws_again_with_live_off()
    {
        var handle = new HostHandle();
        await using ServiceProvider provider = Services(handle);
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        HtmlRootComponent root = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<OverviewHost>());
        string first = await renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());
        Assert.Contains("Nothing collected from this server yet", first, StringComparison.Ordinal);

        // History arrives, and the page draws again for its notices only, as it does with Live off.
        _store.Add(Server, Seconds(DateTime.UtcNow.AddMinutes(-1), 0, 5), Name);
        await renderer.Dispatcher.InvokeAsync(() => handle.Overview!.Redraw(notice: "lag"));
        string held = await renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());

        Assert.Contains("notice lag", held, StringComparison.Ordinal);
        Assert.Contains("Nothing collected from this server yet", held, StringComparison.Ordinal);

        // A new tick, which only comes with Live on, reads again.
        await renderer.Dispatcher.InvokeAsync(() => handle.Overview!.Redraw(notice: "lag", tick: 1));
        string moved = await renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());

        Assert.DoesNotContain("Nothing collected from this server yet", moved, StringComparison.Ordinal);
        Assert.Contains("Frame p99", moved, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_comparison_for_the_server_before_is_dropped_when_another_is_picked()
    {
        DateTime now = DateTime.UtcNow;
        _store.Add(Server, Seconds(now.AddHours(-2).AddMinutes(10), 0, 30), Name);
        _store.Add(Server, Seconds(now.AddHours(-1).AddMinutes(10), 0, 30), Name);

        var handle = new HostHandle();
        await using ServiceProvider provider = Services(handle);
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<CompareHost>());
        CompareHost host = handle.Compare!;
        MethodInfo run = typeof(CompareTab).GetMethod("RunAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;

        // The comparison starts, and before it comes back another server is picked. The dispatcher runs one thing at a
        // time, so the comparison can't come back before the switch.
        Task? comparing = null;
        await renderer.Dispatcher.InvokeAsync(() =>
        {
            comparing = (Task)run.Invoke(host.Tab, null)!;
            host.Pick(Other);
        });
        Assert.NotNull(comparing);
        await comparing;

        Assert.Null(Field(host.Tab!, "_before"));
        Assert.Null(Field(host.Tab!, "_after"));
        Assert.False((bool)Field(host.Tab!, "_working")!);

        // The same comparison with no switch does show, so the history above was enough to compare.
        await renderer.Dispatcher.InvokeAsync(() => host.Pick(Server));
        await renderer.Dispatcher.InvokeAsync(() => (Task)run.Invoke(host.Tab, null)!);
        Assert.NotNull(Field(host.Tab!, "_before"));
    }

    [Fact]
    public async Task Picking_another_event_while_a_comparison_works_waits_for_it()
    {
        DateTime now = DateTime.UtcNow;
        _store.Add(Server, Seconds(now.AddMinutes(-50), 0, 600), Name);

        var handle = new HostHandle();
        await using ServiceProvider provider = Services(handle);
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);
        HtmlRootComponent root = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<CompareHost>());
        CompareTab tab = handle.Compare!.Tab!;

        var events = new List<StoredMarker>
        {
            new(now.AddMinutes(-45), StoredMarkerKind.Restart, "A"),
            new(now.AddMinutes(-20), StoredMarkerKind.Restart, "B"),
        };
        typeof(CompareTab).GetField("_events", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tab, events);
        typeof(CompareTab).GetField("_minutes", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tab, 3);
        MethodInfo eventChanged = typeof(CompareTab).GetMethod("EventChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        MethodInfo minutesChanged = typeof(CompareTab).GetMethod("MinutesChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;

        // Event A starts a comparison. Before it comes back, B is picked and the minutes change. The dispatcher runs one
        // thing at a time, so both land while A is still working.
        Task? first = null;
        string? whileWorking = null;
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            first = (Task)eventChanged.Invoke(tab, [new ChangeEventArgs { Value = "0" }])!;
            whileWorking = root.ToHtmlString();
            await (Task)eventChanged.Invoke(tab, [new ChangeEventArgs { Value = "1" }])!;
            await (Task)minutesChanged.Invoke(tab, [new ChangeEventArgs { Value = "9" }])!;
        });
        await first!;

        // The select and boxes are held while it works, and what came anyway changed nothing.
        Assert.Contains("disabled", whileWorking, StringComparison.Ordinal);
        Assert.Equal(0, (int)Field(tab, "_event")!);
        Assert.Equal(3, (int)Field(tab, "_minutes")!);
        Assert.Equal(new ReaderClock().ToReader(events[0].Time), (DateTime)Field(tab, "_beforeTo")!);
        Assert.NotNull(Field(tab, "_before"));
        Assert.False((bool)Field(tab, "_working")!);
    }

    [Fact]
    public async Task Inside_follows_the_server_its_drill_down_runs_on_after_another_is_picked()
    {
        var servers = new ScriptedServers { DrillResult = id => new DrillResultResponse { State = RunState.Finished, Method = "on " + id } };
        var page = new MonitorPageState();
        page.Inside(Server).Until = DateTime.UtcNow.AddSeconds(1.2d);

        await FollowAsync(typeof(InsideTab), servers, page, () => page.Inside(Server).Until == null, backAgain: false);

        Assert.Equal(["node-1"], servers.ResultsAskedOf);
        Assert.Equal("on node-1", page.Inside(Server).Result?.Method);
        Assert.Null(page.Inside(Other).Result);
    }

    [Fact]
    public async Task Inside_waits_once_for_a_drill_down_when_its_server_is_picked_again()
    {
        var servers = new ScriptedServers { DrillResult = id => new DrillResultResponse { State = RunState.Finished, Method = "on " + id } };
        var page = new MonitorPageState();
        page.Inside(Server).Until = DateTime.UtcNow.AddSeconds(1.2d);

        await FollowAsync(typeof(InsideTab), servers, page, () => page.Inside(Server).Until == null, backAgain: true);

        Assert.Equal(["node-1"], servers.ResultsAskedOf);
    }

    [Fact]
    public async Task Patches_follows_the_server_its_audit_runs_on_after_another_is_picked()
    {
        var servers = new ScriptedServers { AuditResult = id => new AuditResultResponse { State = RunState.Finished, Number = id == "node-1" ? 1L : 2L } };
        var page = new MonitorPageState();
        page.Patches(Server).Loaded = true;
        page.Patches(Other).Loaded = true;
        page.Patches(Server).Until = DateTime.UtcNow.AddSeconds(1.2d);

        await FollowAsync(typeof(PatchesTab), servers, page, () => page.Patches(Server).Until == null, backAgain: false);

        Assert.Equal(["node-1"], servers.ResultsAskedOf);
        Assert.Equal(1L, page.Patches(Server).Audit?.Number);
        Assert.Null(page.Patches(Other).Audit);
    }

    [Fact]
    public async Task Patches_waits_once_for_an_audit_when_its_server_is_picked_again()
    {
        var servers = new ScriptedServers { AuditResult = id => new AuditResultResponse { State = RunState.Finished } };
        var page = new MonitorPageState();
        page.Patches(Server).Loaded = true;
        page.Patches(Other).Loaded = true;
        page.Patches(Server).Until = DateTime.UtcNow.AddSeconds(1.2d);

        await FollowAsync(typeof(PatchesTab), servers, page, () => page.Patches(Server).Until == null, backAgain: true);

        Assert.Equal(["node-1"], servers.ResultsAskedOf);
    }

    // Shows the tab on the first server, whose drill-down or audit is timing, then picks the second (and, when asked,
    // the first again), and waits until the result is in and a while after, so a second wait would have asked too.
    private static async Task FollowAsync(Type tab, ScriptedServers servers, MonitorPageState page, Func<bool> done, bool backAgain)
    {
        var handle = new TabHandle();
        var services = new ServiceCollection();
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(Microsoft.Extensions.Logging.Abstractions.NullLogger<>));
        services.AddSingleton<IMonitorServers>(servers);
        services.AddSingleton(page);
        services.AddSingleton<IAuthorizationService, DenyAll>();
        services.AddSingleton<AuthenticationStateProvider, NoOne>();
        services.AddSingleton(new MonitorRequestLog(NoLog.Instance));
        services.AddSingleton(handle);
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<ServerTabHost>(ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(ServerTabHost.Tab)] = tab })));
        await renderer.Dispatcher.InvokeAsync(() => handle.Host!.Pick(s_two));

        if (backAgain)
            await renderer.Dispatcher.InvokeAsync(() => handle.Host!.Pick(s_one));

        for (int i = 0; i < 200 && !await renderer.Dispatcher.InvokeAsync(done); i++)
            await Task.Delay(25);

        Assert.True(await renderer.Dispatcher.InvokeAsync(done));
        await Task.Delay(1500);
    }

    [Theory]
    [InlineData(false, false, "Incidents", true)]
    [InlineData(true, false, "Incidents", true)]
    [InlineData(false, false, "Overview", false)]
    [InlineData(true, false, "Overview", true)]
    [InlineData(true, false, "Inside", false)]
    [InlineData(false, true, "Overview", false)]
    [InlineData(true, true, "Runs", true)]
    public void The_tick_moves_incidents_whatever_live_says_and_range_tabs_only_while_live(bool live, bool all, string tab, bool moves)
    {
        Assert.Equal(moves, MonitorPage.Redraws(live, all, tab));
    }

    [Fact]
    public Task A_replaced_cluster_node_redraws_the_page_so_tabs_send_to_the_new_node()
    {
        var servers = new ScriptedServers();
        servers.Servers.Add(s_one);

        return WithPageAsync(servers, new NoJs(), async (renderer, page, _) =>
        {
            MethodInfo refresh = typeof(MonitorPage).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)!;
            MethodInfo shown = typeof(MonitorPage).GetMethod("Shown", BindingFlags.Instance | BindingFlags.NonPublic)!;

            string before = await renderer.Dispatcher.InvokeAsync(() =>
            {
                refresh.Invoke(page, null);
                return (string)shown.Invoke(page, null)!;
            });

            // The node is replaced: same history, same name, a new id to send to.
            servers.Servers[0] = s_one with { Id = "node-1b" };
            string after = await renderer.Dispatcher.InvokeAsync(() =>
            {
                refresh.Invoke(page, null);
                return (string)shown.Invoke(page, null)!;
            });

            Assert.NotEqual(before, after, StringComparer.Ordinal);
        });
    }

    [Fact]
    public Task A_browser_that_doesnt_say_its_zone_gets_utc_and_the_page_says_so()
    {
        return WithPageAsync(new ScriptedServers(), new FailingJs(), async (renderer, page, root) =>
        {
            MethodInfo afterRender = typeof(MonitorPage).GetMethod("OnAfterRenderAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;

            await renderer.Dispatcher.InvokeAsync(() => (Task)afterRender.Invoke(page, [true])!);
            string html = await renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());

            Assert.Contains("Times on this page are in UTC", html, StringComparison.Ordinal);
        });
    }

    private async Task WithPageAsync(ScriptedServers servers, IJSRuntime js, Func<HtmlRenderer, MonitorPage, HtmlRootComponent, Task> test)
    {
        var runs = new MonitorRuns(servers, _directory, _settings, new NoLifetime(), NoLog.Instance);
        var baselines = new MonitorBaselines(_store, _settings, NoLog.Instance);
        var incidents = new MonitorIncidents(servers, _directory, _settings, baselines, NoLog.Instance);
        using var collector = new MonitorCollector(servers, _store, incidents, runs, _settings, NoLog.Instance);

        var handle = new TabHandle();
        var services = new ServiceCollection();
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(Microsoft.Extensions.Logging.Abstractions.NullLogger<>));
        services.AddSingleton<IMonitorServers>(servers);
        services.AddSingleton(collector);
        services.AddSingleton(incidents);
        services.AddSingleton(_settings);
        services.AddSingleton(_store);
        services.AddSingleton<NavigationManager, TestNavigation>();
        services.AddSingleton<IAuthorizationService, DenyAll>();
        services.AddSingleton<AuthenticationStateProvider, NoOne>();
        services.AddSingleton(new ReaderClock());
        services.AddSingleton(js);
        services.AddSingleton(new MonitorAssets("_content/SenX.Monitor/"));
        services.AddSingleton(handle);
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        HtmlRootComponent root = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<PageHost>());
        await test(renderer, handle.Page!, root);
    }

    private static readonly MonitorServer s_one = new("node-1", "One", Server);
    private static readonly MonitorServer s_two = new("node-2", "Two", Other);

    /// <summary>Hands the test the hosts and tabs the renderer made.</summary>
    public sealed class TabHandle
    {
        public ServerTabHost? Host { get; set; }

        public MonitorPage? Page { get; set; }
    }

    /// <summary>Stands in for the page: draws the Inside or Patches tab for the server picked.</summary>
    public sealed class ServerTabHost : ComponentBase
    {
        private MonitorServer _server = s_one;

        [Inject] public TabHandle Handle { get; set; } = null!;

        [Parameter] public Type Tab { get; set; } = typeof(InsideTab);

        protected override void OnInitialized() => Handle.Host = this;

        public void Pick(MonitorServer server)
        {
            _server = server;
            StateHasChanged();
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent(0, Tab);
            builder.AddComponentParameter(1, "Server", _server);
            builder.CloseComponent();
        }
    }

    /// <summary>Draws the whole page and hands it to the test.</summary>
    public sealed class PageHost : ComponentBase
    {
        [Inject] public TabHandle Handle { get; set; } = null!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MonitorPage>(0);
            builder.AddComponentReferenceCapture(1, page => Handle.Page = (MonitorPage)page);
            builder.CloseComponent();
        }
    }

    private sealed class DenyAll : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements) =>
            Task.FromResult(AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName) =>
            Task.FromResult(AuthorizationResult.Failed());
    }

    private sealed class NoOne : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class FailingJs : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => NoAnswer<TValue>();

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => NoAnswer<TValue>();

        private static ValueTask<TValue> NoAnswer<TValue>() => ValueTask.FromException<TValue>(new JSException("The browser didn't answer."));
    }

    [Theory]
    [InlineData(60, 3, true)]
    [InlineData(4320, 3, true)]
    [InlineData(10080, 3, false)]
    [InlineData(2, 3, false)]
    [InlineData(-5, 3, false)]
    [InlineData(10080, 7, true)]
    public void The_page_takes_only_a_range_its_select_offers(int minutes, int retentionDays, bool taken)
    {
        Assert.Equal(taken, MonitorPage.Offered(minutes, retentionDays));
    }

    private static object? Field(object target, string name) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target);

    /// <summary>Hands the test the hosts the renderer made.</summary>
    public sealed class HostHandle
    {
        public OverviewHost? Overview { get; set; }

        public CompareHost? Compare { get; set; }
    }

    /// <summary>Stands in for the page: draws the Overview tab with Live off, and draws again with new notices on request.</summary>
    public sealed class OverviewHost : ComponentBase
    {
        private string _notice = "none";
        private int _tick;

        [Inject] public HostHandle Handle { get; set; } = null!;

        protected override void OnInitialized() => Handle.Overview = this;

        public void Redraw(string notice, int tick = 0)
        {
            _notice = notice;
            _tick = tick;
            StateHasChanged();
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            string notice = _notice;

            builder.OpenComponent<OverviewTab>(0);
            builder.AddComponentParameter(1, nameof(OverviewTab.ServerId), Server);
            builder.AddComponentParameter(2, nameof(OverviewTab.RangeMinutes), 5);
            builder.AddComponentParameter(3, nameof(OverviewTab.Live), false);
            builder.AddComponentParameter(4, nameof(OverviewTab.Tick), _tick);
            builder.AddComponentParameter(5, nameof(OverviewTab.Notices), (RenderFragment)(inner => inner.AddContent(0, "notice " + notice)));
            builder.CloseComponent();
        }
    }

    /// <summary>Stands in for the page: draws the Compare tab for the server picked.</summary>
    public sealed class CompareHost : ComponentBase
    {
        private string _server = Server;

        [Inject] public HostHandle Handle { get; set; } = null!;

        public CompareTab? Tab { get; private set; }

        protected override void OnInitialized() => Handle.Compare = this;

        public void Pick(string server)
        {
            _server = server;
            StateHasChanged();
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<CompareTab>(0);
            builder.AddComponentParameter(1, nameof(CompareTab.ServerId), _server);
            builder.AddComponentReferenceCapture(2, tab => Tab = (CompareTab)tab);
            builder.CloseComponent();
        }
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
