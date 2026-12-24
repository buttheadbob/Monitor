using Microsoft.Extensions.DependencyInjection;
using Quasar.Plugin.Abstractions.Operations;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Quasar;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>
/// Who may ask the worker side for what. A page only hides what its reader can't use, so these are the real gate. A new
/// operation has to be added here too, with the permission it's meant to need.
/// </summary>
public sealed class OperationPolicyTests
{
    private const string View = "CanView";
    private const string Control = "CanControlServers";
    private const string Settings = "CanEditConfigs";
    private const string Discord = "CanManageDiscord";

    private static readonly Dictionary<string, (string Policy, bool Changes)> s_approved = new(StringComparer.Ordinal)
    {
        [MonitorOperations.PageRead] = (View, false),
        [MonitorOperations.FleetRead] = (View, false),
        [MonitorOperations.UniverseRead] = (View, false),
        [MonitorOperations.GridCosts] = (View, false),
        [MonitorOperations.GridProfile] = (Control, true),
        [MonitorOperations.OverviewRead] = (View, false),
        [MonitorOperations.TreeRead] = (View, false),
        [MonitorOperations.CostsRead] = (View, false),
        [MonitorOperations.ModsRead] = (View, false),
        [MonitorOperations.NetworkRead] = (View, false),
        [MonitorOperations.WorldRead] = (View, false),
        [MonitorOperations.BlockTypesRead] = (View, false),
        [MonitorOperations.CapacityRead] = (View, false),
        [MonitorOperations.RunsList] = (View, false),
        [MonitorOperations.RunRead] = (View, false),
        [MonitorOperations.RunsCompare] = (View, false),
        [MonitorOperations.RunBegin] = (Control, true),
        [MonitorOperations.RunDelete] = (Control, true),
        [MonitorOperations.CompareEvents] = (View, false),
        [MonitorOperations.CompareRead] = (View, false),
        [MonitorOperations.PatchesRead] = (View, false),
        [MonitorOperations.AuditBegin] = (Control, true),
        [MonitorOperations.AuditRead] = (View, false),
        [MonitorOperations.InsideFind] = (Control, false),
        [MonitorOperations.InsideBegin] = (Control, true),
        [MonitorOperations.InsideRead] = (Control, false),
        [MonitorOperations.IncidentsList] = (View, false),
        [MonitorOperations.IncidentRead] = (View, false),
        [MonitorOperations.SettingsRead] = (Settings, false),
        [MonitorOperations.SettingsSave] = (Settings, true),
        [MonitorOperations.RetentionSave] = (Settings, true),
        [MonitorOperations.DiscordRead] = (Discord, false),
        [MonitorOperations.WebhookSave] = (Discord, true),
        [MonitorOperations.WebhookRemove] = (Discord, true),
        [MonitorOperations.WebhookTest] = (Discord, true),
        [MonitorOperations.LinkSave] = (Discord, true),
    };

    private static List<QuasarOperation> Registered()
    {
        var services = new ServiceCollection();
        MonitorQuasarPlugin.AddPageReads(services, MonitorOperations.PluginId);
        return services.Select(service => service.ImplementationInstance).OfType<QuasarOperation>().ToList();
    }

    [Fact]
    public void Every_operation_needs_the_permission_it_was_given_here()
    {
        Assert.Equal(
            s_approved.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => (entry.Key, entry.Value.Policy, entry.Value.Changes)),
            Registered().OrderBy(operation => operation.OperationId, StringComparer.Ordinal).Select(operation => (operation.OperationId, Assert.Single(operation.DefaultPolicies), operation.Metadata.Effect == QuasarOperationEffect.Change)));
    }

    [Fact]
    public void An_assistant_can_change_nothing()
    {
        Assert.All(Registered().Where(operation => operation.Metadata.Effect == QuasarOperationEffect.Change), operation => Assert.Equal(QuasarAgentAccess.Denied, operation.Metadata.AgentAccess));

        // It takes the server a game frame each time, so it isn't for something that may ask over and over.
        Assert.Equal(QuasarAgentAccess.Denied, Registered().Single(operation => operation.OperationId == MonitorOperations.InsideFind).Metadata.AgentAccess);
    }
}
