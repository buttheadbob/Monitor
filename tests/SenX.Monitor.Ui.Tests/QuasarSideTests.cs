using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Quasar.Plugin.Abstractions;
using Quasar.Plugin.Abstractions.Companion;
using Quasar.Plugin.Abstractions.Manifests;
using Quasar.Plugin.Abstractions.Operations;
using Quasar.Plugin.Abstractions.Security;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Contracts;
using SenX.Monitor.Quasar;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>Where Monitor meets Quasar: the servers it says are connected, and the requests it hands on from a page.</summary>
[Collection(nameof(LongReadsCollection))]
public sealed class QuasarSideTests : IDisposable
{
    private const string Server = "server-1";
    private const string Agent = "agent-1";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly ScriptedServers _servers = new();
    private readonly NoteLog _log = new();
    private readonly ServiceProvider _worker;

    public QuasarSideTests()
    {
        _servers.Servers.Add(new MonitorServer("node-1", "Main", Server) { AgentId = Agent });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IMonitorServers>(_servers);
        services.AddSingleton<IHostApplicationLifetime>(new NoLifetime());
        services.AddSingleton<IAuthorizationService>(new ClaimedPolicies());
        services.AddMonitorUi(_directory, "/monitor/");
        services.AddSingleton(provider => new MonitorLiveReads(_servers, provider.GetRequiredService<HistoryStore>(), _log));
        MonitorQuasarPlugin.AddPageReads(services, MonitorOperations.PluginId);
        _worker = services.BuildServiceProvider();
    }

    public void Dispose()
    {
        _worker.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static List<MonitorServer> Connected(params QuasarCompanionServer[] servers) => [.. new QuasarMonitorServers(new ListedServers(servers)).Connected()];

    [Fact]
    public void A_server_on_its_own_keeps_its_history_under_its_own_id()
    {
        MonitorServer server = Assert.Single(Connected(new QuasarCompanionServer("server-a", "agent-a", "First")));

        Assert.Equal(new MonitorServer("server-a", "First", "server-a", string.Empty) { AgentId = "agent-a" }, server);
        Assert.Empty(server.UniverseId);
    }

    [Fact]
    public void A_node_keeps_its_history_under_its_slot_which_its_replacement_takes_over()
    {
        static QuasarCompanionServer Node(string id) => new(id, "agent-" + id, "Node 2") { ClusterId = "c1", ClusterDisplayName = "The Cluster", ClusterSlot = "2" };

        MonitorServer node = Assert.Single(Connected(Node("before")));

        Assert.Equal(new MonitorServer("before", "Node 2", "c1/2", "The Cluster") { AgentId = "agent-before", ClusterId = "c1" }, node);
        Assert.Equal(node.HistoryId, Assert.Single(Connected(Node("after"))).HistoryId);

        // While both are connected, one is followed.
        Assert.Equal("before", Assert.Single(Connected(Node("before"), Node("after"))).Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_server_with_no_name_goes_by_its_id(string name) =>
        Assert.Equal("server-a", Assert.Single(Connected(new QuasarCompanionServer("server-a", "agent-a", name))).Name);

    [Theory]
    [InlineData("c1", "")]
    [InlineData("", "2")]
    public void A_node_whose_cluster_or_slot_is_missing_goes_by_its_own_id(string cluster, string slot) =>
        Assert.Equal("server-a", Assert.Single(Connected(new QuasarCompanionServer("server-a", "agent-a", "First") { ClusterId = cluster, ClusterSlot = slot })).HistoryId);

    [Fact]
    public async Task A_server_that_never_answers_is_waited_for_10_seconds_whatever_the_collector_asks()
    {
        var channel = new ListedServers([]);
        var servers = new QuasarMonitorServers(channel);

        await servers.PullHistoryAsync("node-1", new HistoryPullRequest(), CancellationToken.None);
        await servers.LookUpAsync("node-1", new IdentityRequest(), CancellationToken.None);
        await servers.RunResultAsync("node-1", new RunResultRequest(), CancellationToken.None);
        await servers.IncidentResultAsync("node-1", new IncidentResultRequest(), CancellationToken.None);
        await servers.RuntimeInfoAsync("node-1", CancellationToken.None);
        await servers.SetTriggersAsync("node-1", new TriggerSettings(), CancellationToken.None);

        Assert.Equal(Enumerable.Repeat(TimeSpan.FromSeconds(10), 6), channel.Waits);
    }

    [Fact]
    public void The_full_boards_files_are_found_under_a_hosted_panels_prefix()
    {
        var services = new ServiceCollection();

        new MonitorQuasarPlugin().ConfigureServices(services, new QuasarPluginContext
        {
            Manifest = new QuasarPluginManifest { Id = MonitorOperations.PluginId, DisplayName = "Monitor", Version = "1.0.0.0", EntryAssembly = "x.dll", EntryType = "X", ProjectPath = "x.csproj" },
            InstallDirectory = _directory,
            PluginDirectory = _directory,
            CacheDirectory = _directory,
            Configuration = new ConfigurationBuilder().Build(),
            Environment = new HostingEnvironment(),
        });

        MonitorAssets assets = services.Select(service => service.ImplementationInstance).OfType<MonitorAssets>().Single();
        var page = new Uri("https://panels.example/panel-1/" + BoardPage.PageRoute);

        Assert.Contains("src=\"../" + assets.Base + "board.js\"", BoardPage.Html(assets.Base), StringComparison.Ordinal);
        Assert.Equal("https://panels.example/panel-1/_quasar/plugins/senx.monitor/board.js", new Uri(page, "../" + assets.Base + "board.js").AbsoluteUri);
    }

    private static ClaimsPrincipal Reader(string? name, params string[] policies) =>
        new(new ClaimsIdentity([.. name == null ? Array.Empty<Claim>() : [new Claim(ClaimTypes.Name, name)], .. policies.Select(policy => new Claim("may", policy))], "test"));

    // As a request from a browser: JSON, and whoever is signed in.
    private Task<object?> AskAsync(string operation, object request, string? reader = "Sam") => AskAsAsync(Reader(reader), operation, request);

    private Task<object?> AskAsAsync(ClaimsPrincipal reader, string operation, object request) =>
        _worker.GetServices<QuasarOperation>().Single(row => row.OperationId == operation)
            .InvokeAsync(new QuasarOperationContext(reader, _worker), JsonSerializer.SerializeToElement(request, JsonSerializerOptions.Web), CancellationToken.None);

    // The two that name no server. The first answers a made-up one with a server Monitor does know.
    public static TheoryData<string> NamesAServer =>
        [.. new ServiceCollection().With(services => MonitorQuasarPlugin.AddPageReads(services, MonitorOperations.PluginId))
            .Select(service => service.ImplementationInstance).OfType<QuasarOperation>().Select(operation => operation.OperationId)
            .Except([MonitorOperations.PageRead, MonitorOperations.FleetRead], StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(NamesAServer))]
    public async Task A_request_for_a_server_monitor_doesnt_know_is_answered_404(string operation)
    {
        // Every field any of them has. Each takes its own.
        var request = new { Server = "made-up", Agent = "made-up", Universe = "made-up", List = CostLists.All[0].Id, Minutes = 5, Seconds = 5, Id = "x", Name = "x", Grid = "7", Before = "x", After = "y", Days = 1, WebhookSecret = "x", Address = "", Methods = new[] { "x" } };

        QuasarOperationException refused = await Assert.ThrowsAsync<QuasarOperationException>(() => AskAsync(operation, request));

        Assert.Equal(404, refused.StatusCode);
        Assert.StartsWith("Monitor doesn't", refused.Message, StringComparison.Ordinal);
        Assert.Empty(_servers.Started);
        Assert.Empty(_log.Lines);
    }

    [Theory]
    [InlineData(MonitorOperations.TreeRead)]
    [InlineData(MonitorOperations.BlockTypesRead)]
    public async Task A_long_range_is_answered_429_while_others_read_as_many_as_are_allowed(string operation)
    {
        DateTime now = DateTime.UtcNow;
        DateTime days = now.AddDays(-2);
        var request = new RangeRequest(Server, 24 * 60);
        Task<object?>? turnedDown = null;
        Task<object?>? shortOne = null;

        // Both places are taken while this asks.
        BoardRequest.Limited(days, now, () => BoardRequest.Limited(days, now, () =>
        {
            turnedDown = AskAsync(operation, request);
            shortOne = AskAsync(operation, new RangeRequest(Server, 5));
            return "inner";
        }) ?? "none");

        int answered = 0;

        try
        {
            await turnedDown!;
        }
        catch (QuasarOperationException refused)
        {
            answered = refused.StatusCode;
        }

        Assert.Equal(429, answered);
        Assert.NotNull(await shortOne!);
        Assert.NotNull(await AskAsync(operation, request));
    }

    [Theory]
    [InlineData("Sam", "Sam")]
    [InlineData(null, "Monitor's page")]
    public async Task A_run_is_started_and_kept_under_the_readers_name(string? reader, string name)
    {
        MonitorRuns runs = _worker.GetRequiredService<MonitorRuns>();
        runs.PollEvery = TimeSpan.FromMilliseconds(10);
        _servers.Hold = new TaskCompletionSource();

        var started = (RunStarted)(await AskAsync(MonitorOperations.RunBegin, new RunStart(Server, 1, true), reader))!;

        Assert.Equal(name, Assert.Single(_servers.Started).RequestedBy);
        Assert.True(started.Now is { RunningMine: true } && started.Now.RunningBy == name);
        Assert.False(((RunsView)(await AskAsync(MonitorOperations.RunsList, new ServerRequest(Server), "Alex"))!).RunningMine);

        _servers.Hold.SetResult();
        await TimedTabs.UntilAsync(() => !runs.Running(Server));
        Assert.Equal(name, Assert.Single(((RunsView)(await AskAsync(MonitorOperations.RunsList, new ServerRequest(Server), reader))!).Rows).StartedBy);
    }

    [Fact]
    public async Task A_profile_of_one_grid_is_started_under_the_readers_name()
    {
        MonitorRuns runs = _worker.GetRequiredService<MonitorRuns>();
        runs.PollEvery = TimeSpan.FromMilliseconds(10);

        var started = (ProfileStarted)(await AskAsync(MonitorOperations.GridProfile, new ProfileRequest(Agent, "7", 1)))!;

        Assert.Equal(Server, started.Server);
        RunStartRequest sent = Assert.Single(_servers.Started);
        Assert.Equal(("Sam", 7L), (sent.RequestedBy, sent.GridId));
        await TimedTabs.UntilAsync(() => !runs.Running(Server));
    }

    [Fact]
    public async Task An_audit_and_a_look_inside_are_logged_under_the_readers_name()
    {
        await AskAsync(MonitorOperations.AuditBegin, new AuditRequest(Server, ["A.One()"], 10));
        await AskAsync(MonitorOperations.InsideBegin, new InsideRequest(Server, "id-1", "Outer.Run", 5), reader: null);

        Assert.Equal(
            ["Sam asked Monitor to audit 1 patched methods on Main for 10 s.", "Monitor's page asked Monitor to look inside Outer.Run (id-1) on Main for 5 s."],
            _log.Lines);
    }

    [Theory]
    [InlineData(QuasarPolicyNames.CanControlServers, true, false, false)]
    [InlineData(QuasarPolicyNames.CanEditConfigs, false, true, false)]
    [InlineData(QuasarPolicyNames.CanManageDiscord, false, false, true)]
    [InlineData(QuasarPolicyNames.CanView, false, false, false)]
    public async Task The_page_is_told_what_its_reader_may_do(string policy, bool control, bool settings, bool discord)
    {
        var page = (PageView)(await AskAsAsync(Reader("Sam", policy), MonitorOperations.PageRead, new PageRequest(Server)))!;

        Assert.Equal(Server, page.Server);
        Assert.Equal(new PageRights(control, settings, discord), page.Rights);
    }

    private sealed class ListedServers(IReadOnlyList<QuasarCompanionServer> servers) : IQuasarCompanionChannel
    {
        public IReadOnlyList<QuasarCompanionServer> GetConnectedServers() => servers;

        public Task<TResponse> SendAsync<TRequest, TResponse>(string serverId, string companionPluginId, string operation, TRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public List<TimeSpan> Waits { get; } = [];

        public Task<TResponse> SendAsync<TRequest, TResponse>(string serverId, string companionPluginId, string operation, TRequest request, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Waits.Add(timeout);
            return Task.FromResult(JsonSerializer.Deserialize<TResponse>(typeof(TResponse) == typeof(byte[]) ? "\"\"" : "{}") ?? throw new InvalidOperationException("No answer."));
        }
    }

    private sealed class HostingEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";

        public string ApplicationName { get; set; } = "Test";

        public string ContentRootPath { get; set; } = string.Empty;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    // Allows a reader the policies they were made with.
    private sealed class ClaimedPolicies : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements) => throw new NotSupportedException();

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName) =>
            Task.FromResult(user.HasClaim("may", policyName) ? AuthorizationResult.Success() : AuthorizationResult.Failed());
    }

    private sealed class NoteLog : IMonitorLogger
    {
        public List<string> Lines { get; } = [];

        public bool IsEnabled(MonitorLogLevel level) => true;

        public void Log(MonitorLogLevel level, Exception? exception, string template, params object?[] values) => Lines.Add(MonitorLogText.Fill(template, values));
    }
}

file static class Services
{
    public static ServiceCollection With(this ServiceCollection services, Action<ServiceCollection> add)
    {
        add(services);
        return services;
    }
}
