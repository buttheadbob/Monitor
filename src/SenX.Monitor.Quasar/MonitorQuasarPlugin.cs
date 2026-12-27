using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Quasar.Plugin.Abstractions;
using Quasar.Plugin.Abstractions.Extensions;
using Quasar.Plugin.Abstractions.Navigation;
using Quasar.Plugin.Abstractions.Operations;
using Quasar.Plugin.Abstractions.Security;
using SenX.Monitor.Browser.Components.Entities;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Pages;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;

namespace SenX.Monitor.Quasar;

public sealed class MonitorQuasarPlugin : IQuasarPlugin
{
    private const int ExtensionOrder = 700;

    private const string NavIcon =
        "<path d=\"M0 0h24v24H0z\" fill=\"none\"/><path d=\"M3.5 18.49l6-6.01 4 4L22 6.92l-1.41-1.41-7.09 7.97-4-4L2 16.99z\"/>";

    public string Id => MonitorProtocol.PluginId;

    public string DisplayName => "Monitor";

    public void ConfigureServices(IServiceCollection services, QuasarPluginContext context)
    {
        services.AddSingleton<IMonitorServers, QuasarMonitorServers>();
        // Relative, because a hosted panel serves all of Quasar under a prefix of its own.
        services.AddMonitorUi(Path.Combine(context.InstallDirectory, "monitor"), "_quasar/plugins/" + MonitorProtocol.PluginId + "/");
        AddPageReads(services, context.PluginId);
    }

    // What the pages in the browser ask for. Quasar checks the policy on every request, whatever the page itself shows.
    internal static void AddPageReads(IServiceCollection services, string pluginId)
    {
        services.AddQuasarOperation<PageRequest, PageView>(
            pluginId,
            MonitorOperations.PageRead,
            [QuasarPolicyNames.CanView],
            async (caller, request, _) => caller.Services.GetRequiredService<MonitorPageReads>().Page(request) with { Rights = await RightsAsync(caller) },
            Read("Lists the servers Monitor knows, connected and offline, and says whether the one asked for is answering or has lag going on now."));

        Ask<MonitorFleetReads, FleetRequest, FleetView>(MonitorOperations.FleetRead, QuasarPolicyNames.CanView, (page, _) => page.Fleet(),
            Read("Returns how every connected server is doing now: sim speed, free frame time, players, grids and blocks."));

        Ask<MonitorFleetReads, UniverseRequest, UniverseView>(MonitorOperations.UniverseRead, QuasarPolicyNames.CanView, (page, request) => page.Universe(request),
            Read("Returns one cluster's nodes together: totals with nothing counted twice, each node, its costliest grids, who is on which node, and recent lag."));

        Ask<MonitorFleetReads, GridCostsRequest, List<GridCost>>(MonitorOperations.GridCosts, QuasarPolicyNames.CanView, (page, request) => page.GridCosts(request),
            Read("Returns what the costliest grids of one server cost per frame, by entity id, for the Entities page."));

        AskAsync<MonitorFleetReads, ProfileRequest, ProfileStarted>(MonitorOperations.GridProfile, QuasarPolicyNames.CanControlServers, (page, request, reader, token) => page.ProfileAsync(request, reader, token),
            Change("Measures one grid on a server for a few seconds by timing every call on it.", TimeSpan.FromMinutes(1)));

        Ask<MonitorPageReads, OverviewRequest, OverviewView>(MonitorOperations.OverviewRead, QuasarPolicyNames.CanView, (page, request) => page.Overview(request),
            Read("Returns one server's latest performance figures from Monitor, and its events over the last given minutes."));

        Ask<MonitorHistoryReads, RangeRequest, TreeView>(MonitorOperations.TreeRead, QuasarPolicyNames.CanView, (page, request) => page.Tree(request),
            Read("Returns where one server's frame time went over the last given minutes, part by part."));

        Ask<MonitorHistoryReads, CostsRequest, CostsView>(MonitorOperations.CostsRead, QuasarPolicyNames.CanView, (page, request) => page.Costs(request),
            Read("Returns one list of the latest background total for a server, such as its costliest grids, block types or players."),
            "Monitor doesn't know that server or that list.");

        Ask<MonitorHistoryReads, ModsRequest, ModsView>(MonitorOperations.ModsRead, QuasarPolicyNames.CanView, (page, request) => page.Mods(request),
            Read("Returns what each mod and plugin cost in the latest background total, and the parts of one of them when asked."));

        Ask<MonitorHistoryReads, ServerRequest, NetworkView>(MonitorOperations.NetworkRead, QuasarPolicyNames.CanView, (page, request) => page.Network(request),
            Read("Returns a server's latest traffic figures, each player's, and the remote calls sent and received."));

        Ask<MonitorHistoryReads, RangeRequest, WorldView>(MonitorOperations.WorldRead, QuasarPolicyNames.CanView, (page, request) => page.World(request),
            Read("Returns who is online on a server, its factions with their grids and blocks, and owners who cost time while offline."));

        Ask<MonitorHistoryReads, RangeRequest, List<BlockTypeCount>>(MonitorOperations.BlockTypesRead, QuasarPolicyNames.CanView, (page, request) => page.BlockTypes(request),
            Read("Returns how many blocks of each type a server's world has, and how that changed over the last given minutes."));

        Ask<MonitorHistoryReads, ServerRequest, CapacityView>(MonitorOperations.CapacityRead, QuasarPolicyNames.CanView, (page, request) => page.Capacity(request),
            Read("Works out how a server's frame time has moved with its players over all the history kept. This reads many files.", TimeSpan.FromMinutes(2)));

        Ask<MonitorIncidentReads, ServerRequest, List<IncidentRow>>(MonitorOperations.IncidentsList, QuasarPolicyNames.CanView, (page, request) => page.List(request),
            Read("Lists the times one server lagged, newest first, with what set each off and how bad it got."));

        Ask<MonitorIncidentReads, IncidentRequest, IncidentView>(MonitorOperations.IncidentRead, QuasarPolicyNames.CanView, (page, request) => page.Read(request),
            Read("Returns one lag incident with the evidence Monitor gathered while it went on."),
            "Monitor doesn't have that incident any more.");

        AskAsync<MonitorRunReads, ServerRequest, RunsView>(MonitorOperations.RunsList, QuasarPolicyNames.CanView, (page, request, reader, _) => Task.FromResult(page.List(request, reader)),
            Read("Lists a server's saved runs, newest first, and the run going on now."));

        AskAsync<MonitorRunReads, RunRequest, RunView>(MonitorOperations.RunRead, QuasarPolicyNames.CanView, (page, request, _, token) => page.ReadAsync(request, token),
            Read("Returns one saved run: what every grid, block type, player, mod and more cost while it measured."),
            "Monitor doesn't have that run any more.");

        AskAsync<MonitorRunReads, RunCompareRequest, ComparedView>(MonitorOperations.RunsCompare, QuasarPolicyNames.CanView, (page, request, _, token) => page.CompareAsync(request, token),
            Read("Compares two saved runs of a server, biggest change first."),
            "Monitor doesn't have one of those runs any more.");

        AskAsync<MonitorRunReads, RunStart, RunStarted>(MonitorOperations.RunBegin, QuasarPolicyNames.CanControlServers, (page, request, reader, token) => page.StartAsync(request, reader, token),
            Change("Measures a server for a set time by timing every call, which costs it some speed while it goes on.", TimeSpan.FromMinutes(1)));

        AskAsync<MonitorRunReads, RunRequest, RunsView>(MonitorOperations.RunDelete, QuasarPolicyNames.CanControlServers, (page, request, reader, _) => Task.FromResult(page.Delete(request, reader)),
            Change("Deletes one saved run for good."));

        Ask<MonitorCompareReads, ServerRequest, List<CompareEvent>>(MonitorOperations.CompareEvents, QuasarPolicyNames.CanView, (page, request) => page.Events(request),
            Read("Lists what happened on a server that its history can be compared around, such as restarts and mod changes."));

        Ask<MonitorCompareReads, CompareRequest, ComparedView>(MonitorOperations.CompareRead, QuasarPolicyNames.CanView, (page, request) => page.Compare(request),
            Read("Compares two stretches of a server's history, biggest change first.", TimeSpan.FromMinutes(2)));

        AskAsync<MonitorLiveReads, ServerRequest, PatchesView>(MonitorOperations.PatchesRead, QuasarPolicyNames.CanView, (page, request, _, token) => page.PatchesAsync(request, token),
            Read("Lists the game methods other plugins patch on a running server, and the last audit of what that costs.", TimeSpan.FromMinutes(1)));

        AskAsync<MonitorLiveReads, AuditRequest, LiveStarted>(MonitorOperations.AuditBegin, QuasarPolicyNames.CanControlServers, (page, request, reader, token) => page.StartAuditAsync(request, reader, token),
            Change("Measures what plugins' patches cost on a running server for a set time, by rebuilding up to 8 patched methods.", TimeSpan.FromMinutes(1)));

        AskAsync<MonitorLiveReads, ServerRequest, AuditView>(MonitorOperations.AuditRead, QuasarPolicyNames.CanView, (page, request, _, token) => page.AuditAsync(request, token),
            Read("Returns what the last audit of plugins' patches on a running server found.", TimeSpan.FromMinutes(1)));

        // A search and its result cost the server a game frame, so they need the same permission as looking inside.
        AskAsync<MonitorLiveReads, InsideSearch, InsideFound>(MonitorOperations.InsideFind, QuasarPolicyNames.CanControlServers, (page, request, _, token) => page.SearchAsync(request, token),
            Read("Finds methods of plugins, mods and the game on a running server that can be looked inside.", TimeSpan.FromMinutes(1)) with { AgentAccess = QuasarAgentAccess.Denied });

        AskAsync<MonitorLiveReads, InsideRequest, LiveStarted>(MonitorOperations.InsideBegin, QuasarPolicyNames.CanControlServers, (page, request, reader, token) => page.StartInsideAsync(request, reader, token),
            Change("Times what one method calls on a running server for a set time, by rebuilding that method.", TimeSpan.FromMinutes(1)));

        AskAsync<MonitorLiveReads, ServerRequest, InsideView>(MonitorOperations.InsideRead, QuasarPolicyNames.CanControlServers, (page, request, _, token) => page.InsideAsync(request, token),
            Read("Returns what the last look inside a method on a running server found.", TimeSpan.FromMinutes(1)));

        Ask<MonitorSettingsPage, ServerRequest, SettingsView>(MonitorOperations.SettingsRead, QuasarPolicyNames.CanEditConfigs, (page, request) => page.Read(request),
            Read("Returns what Monitor counts as lag, what players can run, and how long history is kept."));

        Ask<MonitorSettingsPage, SettingsSaveRequest, SettingsSaved>(MonitorOperations.SettingsSave, QuasarPolicyNames.CanEditConfigs, (page, request) => page.Save(request),
            Change("Changes what Monitor counts as lag, what players can run, its Advanced measurements or its debug logs, on all servers."));

        Ask<MonitorSettingsPage, RetentionRequest, SettingsSaved>(MonitorOperations.RetentionSave, QuasarPolicyNames.CanEditConfigs, (page, request) => page.KeepFor(request),
            Change("Changes how many days of history Monitor keeps, on all servers. Fewer days deletes the older history for good."));

        Ask<MonitorSettingsPage, ServerRequest, DiscordView>(MonitorOperations.DiscordRead, QuasarPolicyNames.CanManageDiscord, (page, request) => page.ReadDiscord(request),
            Read("Says whether a server has a Discord webhook for lag alerts and how its last post went, without the webhook's address."));

        Ask<MonitorSettingsPage, WebhookSaveRequest, DiscordSaved>(MonitorOperations.WebhookSave, QuasarPolicyNames.CanManageDiscord, (page, request) => page.SaveWebhook(request),
            Change("Sets the Discord webhook lag alerts are posted to, for one server or for all without their own."));

        Ask<MonitorSettingsPage, WebhookRequest, DiscordSaved>(MonitorOperations.WebhookRemove, QuasarPolicyNames.CanManageDiscord, (page, request) => page.RemoveWebhook(request),
            Change("Removes the Discord webhook for lag alerts, for one server or for all without their own."));

        AskAsync<MonitorSettingsPage, WebhookRequest, DiscordSaved>(MonitorOperations.WebhookTest, QuasarPolicyNames.CanManageDiscord, (page, request, _, token) => page.TestWebhookAsync(request, token),
            Change("Posts a test message to the Discord webhook for lag alerts."));

        Ask<MonitorSettingsPage, LinkSaveRequest, DiscordSaved>(MonitorOperations.LinkSave, QuasarPolicyNames.CanManageDiscord, (page, request) => page.SaveLink(request),
            Change("Sets the address of Quasar that lag alerts link to."));

        void Ask<TPage, TRequest, TAnswer>(string operation, string policy, Func<TPage, TRequest, TAnswer?> answer, QuasarOperationMetadata about, string? missing = null)
            where TPage : notnull
            where TAnswer : class =>
            AskAsync<TPage, TRequest, TAnswer>(operation, policy, (page, request, _, _) => Task.FromResult(answer(page, request)), about, missing);

        // The answer is also told who is asking, for what's kept or logged under their name.
        void AskAsync<TPage, TRequest, TAnswer>(string operation, string policy, Func<TPage, TRequest, string, CancellationToken, Task<TAnswer?>> answer, QuasarOperationMetadata about, string? missing = null)
            where TPage : notnull
            where TAnswer : class =>
            services.AddQuasarOperation<TRequest, TAnswer>(
                pluginId,
                operation,
                [policy],
                async (caller, request, token) =>
                {
                    try
                    {
                        return await answer(caller.Services.GetRequiredService<TPage>(), request, ReaderName(caller), token) ?? throw NotFound(missing ?? UnknownServer);
                    }
                    catch (MonitorBusyException busy)
                    {
                        throw new QuasarOperationException(429, busy.Message);
                    }
                },
                about);
    }

    private static string ReaderName(QuasarOperationContext caller) => caller.User.Identity?.Name is { Length: > 0 } name ? name : "Monitor's page";

    private const string UnknownServer = "Monitor doesn't know that server.";

    private static QuasarOperationException NotFound(string message) => new(404, message);

    private static QuasarOperationMetadata Read(string description, TimeSpan? deadline = null) =>
        deadline is { } limit
            ? new() { Effect = QuasarOperationEffect.Read, Description = description, Deadline = limit }
            : new() { Effect = QuasarOperationEffect.Read, Description = description };

    // An assistant acting for an admin can look, but settings, history and alerts are changed by the admin on the page.
    private static QuasarOperationMetadata Change(string description, TimeSpan? deadline = null) =>
        deadline is { } limit
            ? new() { Effect = QuasarOperationEffect.Change, AgentAccess = QuasarAgentAccess.Denied, Description = description, Deadline = limit }
            : new() { Effect = QuasarOperationEffect.Change, AgentAccess = QuasarAgentAccess.Denied, Description = description };

    // Only so the page can leave out what the reader can't use. Each request is checked again when it's made.
    private static async Task<PageRights> RightsAsync(QuasarOperationContext caller)
    {
        var authorization = caller.Services.GetRequiredService<IAuthorizationService>();

        async Task<bool> May(string policy) => (await authorization.AuthorizeAsync(caller.User, null, policy)).Succeeded;

        return new PageRights(await May(QuasarPolicyNames.CanControlServers), await May(QuasarPolicyNames.CanEditConfigs), await May(QuasarPolicyNames.CanManageDiscord));
    }

    public void ConfigureEndpoints(IEndpointRouteBuilder endpoints, QuasarPluginContext context) =>
        endpoints.MapMonitorApi(QuasarPolicyNames.CanView);

    public IEnumerable<Assembly> GetRazorAssemblies()
    {
        yield return typeof(MonitorPage).Assembly;
    }

    public IEnumerable<QuasarNavItem> GetNavItems()
    {
        yield return new QuasarNavItem("Monitor", "/monitor", NavIcon, QuasarNavZones.Main, 700, QuasarPolicyNames.CanView);
    }

    // Quasar takes a component only from the browser DLL. The header and the cell go to the same place in their rows.
    public IEnumerable<QuasarExtensionContribution> GetExtensions()
    {
        yield return new QuasarExtensionContribution(QuasarExtensionTargets.EntityViewerColumnHeader, typeof(EntityCostHeader), QuasarPatchMode.After, ExtensionOrder, Id, QuasarPolicyNames.CanView);
        yield return new QuasarExtensionContribution(QuasarExtensionTargets.EntityViewerColumnCell, typeof(EntityCostCell), QuasarPatchMode.After, ExtensionOrder, Id, QuasarPolicyNames.CanView);
        yield return new QuasarExtensionContribution(QuasarExtensionTargets.EntityActions, typeof(EntityProfileAction), QuasarPatchMode.Before, ExtensionOrder, Id, QuasarPolicyNames.CanControlServers);
    }
}
