#nullable enable
using Microsoft.Extensions.Hosting;
using SenX.Monitor.Services;
using SenX.Monitor.Torch.Web;

namespace SenX.Monitor.Torch;

/// <summary>
/// Everything behind the pages, wired by hand because Torch has no service container. These are the
/// same classes Quasar's build runs, so history, incidents, runs and alerts behave the same. They run
/// whether or not the window is open, so a problem overnight can still be looked at in the morning.
/// </summary>
public sealed class MonitorServices : IHostApplicationLifetime, IDisposable
{
    // One client for every alert, for as long as Torch runs, so posts never hold sockets of their own.
    // No redirects: a post goes to Discord and nowhere else, so an answer that sends it on to another address is a failure.
    private static readonly HttpClientHandler s_webhookHandler = new() { AllowAutoRedirect = false };

    private static readonly HttpClient s_webhookHttp = new(s_webhookHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(10) };

    private readonly CancellationTokenSource _closing = new();

    // Kept apart from the source, which Dispose disposes, so whatever reads it late still gets a cancelled token.
    private readonly CancellationToken _stopping;
    private readonly object _boardGate = new();

    private BoardWebServer? _board;
    private int _disposed;

    public MonitorServices(IMonitorServers servers, string directory)
    {
        _stopping = _closing.Token;
        Servers = servers;
        Settings = new MonitorSettings(directory);
        Store = new HistoryStore(directory, Settings, new SinkLogger(nameof(HistoryStore)));
        Charts = new ChartBuilder(Store, servers);
        Windows = new HistoryWindows(Store);
        Boards = new BoardBuilder(Store, servers, Settings);
        Baselines = new MonitorBaselines(Store, Settings, new SinkLogger(nameof(MonitorBaselines)));
        Incidents = new MonitorIncidents(servers, directory, Settings, Baselines, new SinkLogger(nameof(MonitorIncidents)));
        Runs = new MonitorRuns(servers, directory, Settings, this, new SinkLogger(nameof(MonitorRuns)));
        Collector = new MonitorCollector(servers, Store, Incidents, Runs, Settings, new SinkLogger(nameof(MonitorCollector)));
        Webhooks = new MonitorWebhooks(Incidents, Settings, Store, s_webhookHttp, new SinkLogger(nameof(MonitorWebhooks)));
        Api = new MonitorApi(servers, Store, Windows, Runs, Collector, Incidents, Settings, this, new SinkLogger(nameof(MonitorApi)));
        FromChat = new ChatSettings(Settings);
    }

    public IMonitorServers Servers { get; }

    public MonitorSettings Settings { get; }

    public HistoryStore Store { get; }

    public ChartBuilder Charts { get; }

    public HistoryWindows Windows { get; }

    public BoardBuilder Boards { get; }

    public MonitorBaselines Baselines { get; }

    public MonitorIncidents Incidents { get; }

    public MonitorRuns Runs { get; }

    public MonitorCollector Collector { get; }

    public MonitorWebhooks Webhooks { get; }

    public MonitorApi Api { get; }

    /// <summary>Saves what the chat commands turn on or off, so the saved settings and the Incidents tab agree with them.</summary>
    internal ChatSettings FromChat { get; }

    public CancellationToken ApplicationStopping => _stopping;

    public void Start()
    {
        Collector.Start();
        Webhooks.Start();
    }

    /// <summary>Starts the small web server the first time a board is opened, and gives the board's address.</summary>
    public string BoardAddress() => Board().Address;

    /// <summary>The small web server behind the boards, started the first time it's asked for.</summary>
    internal BoardWebServer Board()
    {
        lock (_boardGate)
        {
            // A server started after Dispose would never be stopped.
            if (Volatile.Read(ref _disposed) != 0)
                throw new ObjectDisposedException(nameof(MonitorServices));

            _board ??= new BoardWebServer(this);
            return _board;
        }
    }

    /// <summary>Stops everything. Only the first call does anything, so a second never throws.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        lock (_boardGate)
        {
            _board?.Dispose();
            _board = null;
        }

        _closing.Cancel();
        Collector.Dispose();
        Webhooks.Dispose();
        _closing.Dispose();
    }
}
