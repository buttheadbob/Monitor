using System.Reflection;
using System.Runtime.CompilerServices;
using ApiConsumer.Browser;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Quasar.Plugin.Abstractions;
using Quasar.Plugin.Abstractions.Extensions;
using Quasar.Plugin.Abstractions.Navigation;
using Quasar.Plugin.Abstractions.Operations;
using Quasar.Plugin.Abstractions.Security;

namespace ApiConsumer;

/// <summary>
/// A small plugin that uses Monitor's public API, and still works when Monitor isn't installed. It's the example
/// docs/PublicApi.md points to. Its page runs in the reader's browser, so only the operations here reach Monitor.
/// </summary>
public sealed class ApiConsumerPlugin : IQuasarPlugin
{
    private const string ApiType = "SenX.Monitor.Api.IMonitorApi, SenX.Monitor.Api";

    public string Id => SampleOperations.PluginId;

    public string DisplayName => "Monitor API sample";

    public void ConfigureServices(IServiceCollection services, QuasarPluginContext context)
    {
        services.AddQuasarOperation<NoInput, SampleServers>(
            Id,
            SampleOperations.Servers,
            [QuasarPolicyNames.CanView],
            (caller, _, _) => Task.FromResult(HasMonitor(caller.Services) ? Servers(caller.Services) : new SampleServers(false, [])),
            new QuasarOperationMetadata { Effect = QuasarOperationEffect.Read, Description = "The servers Monitor knows, each with its latest sim speed." });

        services.AddQuasarOperation<SampleAsk, SampleReply>(
            Id,
            SampleOperations.Grids,
            [QuasarPolicyNames.CanView],
            (caller, ask, token) => HasMonitor(caller.Services) ? GridsAsync(caller.Services, ask.Server, token) : throw Missing(),
            new QuasarOperationMetadata { Effect = QuasarOperationEffect.Read, Description = "What a server's grids cost over the last hour." });

        // This measures a live server, so it needs more than being allowed to look. The deadline leaves room for the run.
        services.AddQuasarOperation<SampleAsk, SampleReply>(
            Id,
            SampleOperations.Measure,
            [QuasarPolicyNames.CanControlServers],
            (caller, ask, token) => HasMonitor(caller.Services) ? MeasureAsync(caller, ask.Server, token) : throw Missing(),
            new QuasarOperationMetadata { Effect = QuasarOperationEffect.Change, Deadline = TimeSpan.FromSeconds(60), Description = "Measures a server's grids for 10 seconds." });
    }

    public void ConfigureEndpoints(IEndpointRouteBuilder endpoints, QuasarPluginContext context)
    {
    }

    public IEnumerable<Assembly> GetRazorAssemblies()
    {
        yield return typeof(SamplePage).Assembly;
    }

    public IEnumerable<QuasarNavItem> GetNavItems()
    {
        yield return new QuasarNavItem("Monitor API sample", "/monitor-api-sample", string.Empty, QuasarNavZones.Tools, 900, QuasarPolicyNames.CanView);
    }

    public IEnumerable<QuasarExtensionContribution> GetExtensions() => [];

    // By name only. It's null when Monitor is missing or disabled, because no folder Quasar looks in has the file.
    private static bool HasMonitor(IServiceProvider services) =>
        Type.GetType(ApiType, throwOnError: false) is { } api && services.GetService(api) != null;

    private static QuasarOperationException Missing() => new(404, "Monitor isn't installed.");

    // Kept apart, so the runtime only loads Monitor's types once it's known they're there.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SampleServers Servers(IServiceProvider services) => MonitorReads.Servers(services);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<SampleReply> GridsAsync(IServiceProvider services, string server, CancellationToken cancellationToken) =>
        MonitorReads.GridsAsync(services, server, cancellationToken);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<SampleReply> MeasureAsync(QuasarOperationContext caller, string server, CancellationToken cancellationToken) =>
        MonitorReads.MeasureAsync(caller.Services, server, caller.User.Identity?.Name, cancellationToken);
}
