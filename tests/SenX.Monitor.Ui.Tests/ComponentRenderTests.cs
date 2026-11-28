using System.Globalization;
using System.Reflection;
using System.Security.Claims;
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

/// <summary>
/// Each tab and small component, rendered as the page renders it, against the real services and a store that has what the
/// test puts in it. These pin what a reader of the page is told: the empty rows, the captions, and the buttons that only
/// show when the reader may use them.
/// </summary>
public sealed class ComponentRenderTests : IDisposable
{
    private const string Server = "server-1";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime _started = DateTime.UtcNow.AddMinutes(-2);
    private readonly ScriptedServers _servers = new();
    private readonly MonitorServer _server = new(Server, "Alpha", Server);

    public ComponentRenderTests()
    {
        _servers.Servers.Add(_server);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static string Name(HistoryDimension kind, long key) => kind == HistoryDimension.Rpcs ? "Rpc" + key.ToString(CultureInfo.InvariantCulture) : "Item " + key.ToString(CultureInfo.InvariantCulture);

    private ServiceProvider Provider(bool allowed = true, bool emptyAnswers = false)
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(Microsoft.Extensions.Logging.Abstractions.NullLogger<>));
        services.AddLogging();
        services.AddSingleton<IJSRuntime, NoJs>();
        services.AddSingleton<NavigationManager, TestNavigation>();

        // The Inside and Patches tabs ask the server for lists straight away. This one answers each question with nothing.
        if (emptyAnswers)
        {
            IMonitorServers empty = DispatchProxy.Create<IMonitorServers, EmptyServers>();
            ((EmptyServers)empty).Listed = [_server];
            services.AddSingleton(empty);
        }
        else
        {
            services.AddSingleton<IMonitorServers>(_servers);
        }

        services.AddSingleton<Microsoft.Extensions.Hosting.IHostApplicationLifetime, NoLifetime>();
        services.AddMonitorUi(_directory, "_content/SenX.Monitor/");
        services.AddAuthorizationCore(options =>
        {
            foreach (string policy in new[] { MonitorPolicies.View, MonitorPolicies.Control, MonitorPolicies.Settings, MonitorPolicies.Discord })
                options.AddPolicy(policy, builder => builder.RequireAssertion(_ => allowed));
        });
        services.AddSingleton<AuthenticationStateProvider, SignedIn>();
        return services.BuildServiceProvider();
    }

    private static async Task<string> RenderAsync<T>(ServiceProvider provider, Dictionary<string, object?> parameters) where T : IComponent
    {
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }

    private static Dictionary<string, object?> With(params (string Name, object? Value)[] values) =>
        values.ToDictionary(value => value.Name, value => value.Value, StringComparer.Ordinal);

    // Two minutes of rollups, and the latest total's RPCs: one received from clients and one sent to them.
    private void FillWithRpcs(ServiceProvider provider)
    {
        var batch = new HistoryBatch { StartedUtcTicks = _started.Ticks, RollupFirst = 0, RollupHead = 60 };

        for (int second = 0; second < 60; second++)
        {
            var scopes = new uint[HistoryScopes.WaitingForCore + 1];
            scopes[HistoryScopes.Frame] = 10000U * 60U;
            batch.Rollups.Add(new HistoryRollup { Sequence = second, UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks, Frames = 60U, SimulatedFrames = 60U, WindowUnits = 10_000_000U, ScopeUnits = scopes });
        }

        long units = TimeSpan.FromSeconds(30).Ticks;
        batch.Groups.Add(new HistoryGroup { Dimension = HistoryDimension.Rpcs, Key = 1L, MainUnits = 20000U, UnitsSinceStart = units });
        batch.Groups.Add(new HistoryGroup { Dimension = HistoryDimension.RpcsSent, Key = 2L, MainUnits = 10000U, UnitsSinceStart = units });
        provider.GetRequiredService<HistoryStore>().Add(Server, batch, Name);
    }

    [Fact]
    public async Task The_network_tab_says_nobody_is_online_and_that_there_are_no_rpcs_when_the_store_is_empty()
    {
        await using ServiceProvider provider = Provider();

        string html = await RenderAsync<NetworkTab>(provider, With(("ServerId", Server), ("RangeMinutes", 5)));

        Assert.Contains("Nobody online", html, StringComparison.Ordinal);
        Assert.Contains("No RPCs in the latest total.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Latest total,", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_network_tab_only_offers_to_look_inside_an_rpc_to_a_reader_who_may(bool canLookInside)
    {
        await using ServiceProvider provider = Provider();
        FillWithRpcs(provider);

        string html = await RenderAsync<NetworkTab>(provider, With(("ServerId", Server), ("RangeMinutes", 5), ("CanLookInside", canLookInside)));

        Assert.Contains("Latest total,", html, StringComparison.Ordinal);
        Assert.Contains("Rpc1", html, StringComparison.Ordinal);
        Assert.Equal(canLookInside, html.Contains("Look inside", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_world_tab_says_nobody_is_online_when_the_store_is_empty()
    {
        await using ServiceProvider provider = Provider();

        string html = await RenderAsync<WorldTab>(provider, With(("ServerId", Server), ("RangeMinutes", 5)));

        Assert.Contains("Nobody online", html, StringComparison.Ordinal);
        Assert.Contains("<h2>Capacity</h2>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_mods_tab_says_there_is_no_code_to_show_when_the_store_is_empty()
    {
        await using ServiceProvider provider = Provider();

        string html = await RenderAsync<ModsTab>(provider, With(("ServerId", Server), ("RangeMinutes", 5)));

        Assert.Contains("No mod or plugin code in the latest total.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_runs_tab_says_when_the_server_is_offline_and_offers_no_run()
    {
        await using ServiceProvider provider = Provider();

        string html = await RenderAsync<RunsTab>(provider, With(("Server", _server), ("Offline", true)));

        Assert.Contains("The server is offline, so a run can't start.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Start run", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_runs_tab_offers_to_start_a_run_only_to_a_reader_who_may(bool allowed)
    {
        await using ServiceProvider provider = Provider(allowed);

        string html = await RenderAsync<RunsTab>(provider, With(("Server", _server)));

        Assert.Equal(allowed, html.Contains(">Start run</button>", StringComparison.Ordinal));
        Assert.Equal(!allowed, html.Contains("Starting a run needs permission to control servers.", StringComparison.Ordinal));
        Assert.DoesNotContain("The server is offline", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_inside_tab_asks_for_permission_instead_of_offering_to_look_inside(bool allowed)
    {
        await using ServiceProvider provider = Provider(allowed, emptyAnswers: true);

        string html = await RenderAsync<InsideTab>(provider, With(("Server", _server)));

        Assert.Equal(!allowed, html.Contains("This needs permission to control servers.", StringComparison.Ordinal));
        Assert.Equal(allowed, html.Contains(">Search</button>", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_patches_tab_renders_for_a_server_with_nothing_audited()
    {
        await using ServiceProvider provider = Provider(emptyAnswers: true);

        string html = await RenderAsync<PatchesTab>(provider, With(("Server", _server)));

        Assert.DoesNotContain("Last audit", html, StringComparison.Ordinal);
        Assert.Contains("No other plugin has patched anything on this server.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_all_servers_view_lists_each_server_as_a_card_and_in_the_latest_figures()
    {
        _servers.Servers.Add(new MonitorServer("server-2", "Beta", "server-2"));
        await using ServiceProvider provider = Provider();

        string html = await RenderAsync<AllServersView>(provider, With(("RangeMinutes", 5)));

        Assert.Contains("Alpha", html, StringComparison.Ordinal);
        Assert.Contains("Beta", html, StringComparison.Ordinal);
        Assert.Contains("<h2>Latest figures</h2>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_confirm_dialog_shows_its_message_and_the_label_of_what_it_would_do()
    {
        await using ServiceProvider provider = Provider();

        string html = await RenderAsync<ConfirmDialog>(provider, With(("Message", "Delete this run?"), ("ConfirmLabel", "Delete run")));

        Assert.Contains("Delete this run?", html, StringComparison.Ordinal);
        Assert.Contains(">Delete run</button>", html, StringComparison.Ordinal);
        Assert.Contains(">Cancel</button>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_copy_button_shows_its_label_and_title_and_never_the_text_it_copies()
    {
        await using ServiceProvider provider = Provider();

        string html = await RenderAsync<CopyButton>(provider, With(("Text", (Func<string>)(() => "SECRET-REPORT-TEXT")), ("Label", "Copy the numbers"), ("Title", "Puts the numbers on the clipboard")));

        Assert.Contains(">Copy the numbers</button>", html, StringComparison.Ordinal);
        Assert.Contains("title=\"Puts the numbers on the clipboard\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET-REPORT-TEXT", html, StringComparison.Ordinal);
    }

    private sealed class SignedIn : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity("test"))));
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
