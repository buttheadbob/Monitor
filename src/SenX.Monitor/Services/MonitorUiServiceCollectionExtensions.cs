using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SenX.Monitor.Api;

namespace SenX.Monitor.Services;

public static class MonitorUiServiceCollectionExtensions
{
    /// <summary>
    /// One registration shared by the Quasar adapter and the preview host. Each brings its own
    /// <see cref="IMonitorServers"/>, and history is stored under <paramref name="dataDirectory"/>.
    /// <paramref name="assetBase"/> is where this plugin's browser files are served from. Each of Monitor's services logs
    /// through its own <see cref="MonitorLogging.For{T}"/>, so only errors are written unless Debug logs is on.
    /// </summary>
    public static IServiceCollection AddMonitorUi(this IServiceCollection services, string dataDirectory, string assetBase)
    {
        services.AddSingleton(new MonitorAssets(assetBase));
        services.AddSingleton<IHistoryReads>(provider => provider.GetRequiredService<HistoryStore>());
        services.AddSingleton<ChartBuilder>();
        services.AddSingleton<BoardBuilder>();
        services.AddSingleton<HistoryWindows>();
        services.AddSingleton(new MonitorSettings(dataDirectory));
        services.AddSingleton(provider => new HistoryStore(dataDirectory, provider.GetRequiredService<MonitorSettings>(), Log<HistoryStore>(provider)));
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<MonitorBaselines>(provider, Log<MonitorBaselines>(provider)));
        services.AddSingleton(provider => new MonitorIncidents(
            provider.GetRequiredService<IMonitorServers>(),
            dataDirectory,
            provider.GetRequiredService<MonitorSettings>(),
            provider.GetRequiredService<MonitorBaselines>(),
            Log<MonitorIncidents>(provider)));
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<MonitorCollector>(provider, Log<MonitorCollector>(provider)));
        services.AddSingleton(provider => new MonitorRuns(
            provider.GetRequiredService<IMonitorServers>(),
            dataDirectory,
            provider.GetRequiredService<MonitorSettings>(),
            provider.GetRequiredService<IHostApplicationLifetime>(),
            Log<MonitorRuns>(provider)));
        services.AddSingleton<MonitorPageReads>();
        services.AddSingleton<MonitorIncidentReads>();
        services.AddSingleton<MonitorHistoryReads>();
        services.AddSingleton<MonitorSettingsPage>();
        services.AddSingleton<MonitorRunReads>();
        services.AddSingleton<MonitorCompareReads>();
        services.AddSingleton<MonitorFleetReads>();
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<MonitorLiveReads>(provider, Log<MonitorLiveReads>(provider)));
        services.AddHostedService(provider => provider.GetRequiredService<MonitorCollector>());
        services.AddSingleton(provider => new MonitorRequestLog(Log<MonitorRequestLog>(provider)));

        services.AddSingleton(provider => new MonitorWebhooks(
            provider.GetRequiredService<MonitorIncidents>(),
            provider.GetRequiredService<MonitorSettings>(),
            provider.GetRequiredService<HistoryStore>(),
            WebhookHttp.Client,
            Log<MonitorWebhooks>(provider)));
        services.AddHostedService(provider => provider.GetRequiredService<MonitorWebhooks>());
        services.TryAddSingleton<IMonitorApi>(provider => ActivatorUtilities.CreateInstance<MonitorApi>(provider, Log<MonitorApi>(provider)));
        return services;
    }

    private static IMonitorLogger Log<T>(IServiceProvider provider) => MonitorLogging.For<T>(provider.GetRequiredService<ILoggerFactory>());
}

/// <summary>
/// The one alert client on Quasar, shared for as long as the process runs, as Torch's build does with its own. The webhook
/// service only borrows it. Its connections are renewed every few minutes, so a change to Discord's addresses is picked up
/// without a restart.
/// </summary>
internal static class WebhookHttp
{
    // No redirects: a post goes to Discord and nowhere else, so an answer that sends it on to another address is a failure.
    private static readonly SocketsHttpHandler s_handler = new() { PooledConnectionLifetime = TimeSpan.FromMinutes(2), AllowAutoRedirect = false };

    private static readonly HttpClient s_client = new(s_handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(10) };

    public static HttpClient Client => s_client;

    // How long a connection is kept before a new one is opened, which looks the host up again.
    internal static TimeSpan ConnectionLifetime => s_handler.PooledConnectionLifetime;
}
