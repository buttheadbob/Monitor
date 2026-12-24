namespace SenX.Monitor.Browser.Data;

/// <summary>What a page can ask Monitor's worker side for, over Quasar's browser SDK.</summary>
public static class MonitorOperations
{
    /// <summary>The plugin's id, written out because the browser has none of Monitor's other DLLs.</summary>
    public const string PluginId = "senx.monitor";

    public const string PageRead = "page.read";

    public const string FleetRead = "servers.read";

    public const string UniverseRead = "universe.read";

    public const string GridCosts = "entities.costs";

    public const string GridProfile = "entities.profile";

    public const string OverviewRead = "overview.read";

    public const string TreeRead = "history.tree";

    public const string CostsRead = "history.costs";

    public const string ModsRead = "history.mods";

    public const string NetworkRead = "history.network";

    public const string WorldRead = "history.world";

    public const string BlockTypesRead = "history.block-types";

    public const string CapacityRead = "history.capacity";

    public const string RunsList = "runs.list";

    public const string RunRead = "runs.read";

    public const string RunsCompare = "runs.compare";

    public const string RunBegin = "runs.start";

    public const string RunDelete = "runs.delete";

    public const string CompareEvents = "compare.events";

    public const string CompareRead = "compare.read";

    public const string PatchesRead = "patches.read";

    public const string AuditBegin = "patches.audit";

    public const string AuditRead = "patches.audit-result";

    public const string InsideFind = "inside.search";

    public const string InsideBegin = "inside.start";

    public const string InsideRead = "inside.result";

    public const string IncidentsList = "incidents.list";

    public const string IncidentRead = "incidents.read";

    public const string SettingsRead = "settings.read";

    public const string SettingsSave = "settings.save";

    public const string RetentionSave = "settings.retention";

    public const string DiscordRead = "discord.read";

    public const string WebhookSave = "discord.webhook-save";

    public const string WebhookRemove = "discord.webhook-remove";

    public const string WebhookTest = "discord.webhook-test";

    public const string LinkSave = "discord.link-save";
}
