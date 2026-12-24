using System.Globalization;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// Monitor's settings as the Incidents tab shows and saves them. What arrives comes from the browser: every value is
/// kept to its limits by <see cref="MonitorSettings"/>, and a server's id is only used when Monitor knows it.
/// </summary>
public sealed class MonitorSettingsPage(
    IMonitorServers servers,
    HistoryStore store,
    MonitorCollector collector,
    MonitorSettings settings,
    MonitorWebhooks webhooks)
{
    public SettingsView? Read(ServerRequest request) => Known(request.Server) is { } server ? Now(server) : null;

    /// <summary>Saves the parts given, and says which values had to change to fit their limits.</summary>
    public SettingsSaved? Save(SettingsSaveRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        List<string> notes = settings.ChangeTriggers(saved =>
        {
            if (request.Lag is { } lag)
                Copy(lag, saved);

            if (request.Players is { } players)
                Copy(players, saved);

            if (request.Advanced is { } advanced)
            {
                saved.NotRunning = advanced.NotRunning;
                saved.Allocations = advanced.Allocations;
            }

            if (request.DebugLogs is { } debugLogs)
                saved.DebugLogs = debugLogs;
        });

        return new SettingsSaved(["Saved.", .. notes], Now(server));
    }

    /// <summary>
    /// Sets how long history is kept, on every server. Keeping it for less deletes history for good, so without a yes to
    /// that nothing changes.
    /// </summary>
    public SettingsSaved? KeepFor(RetentionRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        int wanted = Math.Clamp(request.Days, 1, MonitorSettings.MaxRetentionDays);
        bool shorter = wanted < settings.RetentionDays;

        if (shorter && !request.DeleteOlder)
            return new SettingsSaved(["The history kept was left as it was."], Now(server));

        settings.RetentionDays = wanted;

        if (!shorter)
            return new SettingsSaved(["Saved."], Now(server));

        store.PruneSoon();
        return new SettingsSaved(["Saved. History older than " + wanted.ToString(CultureInfo.InvariantCulture) + (wanted == 1 ? " day" : " days") + " is being deleted."], Now(server));
    }

    public DiscordView? ReadDiscord(ServerRequest request) => Known(request.Server) is { } server ? DiscordNow(server) : null;

    public DiscordSaved? SaveWebhook(WebhookSaveRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        // An empty box is not a wish to delete the webhook: the box is always empty at first, because the address is never shown.
        if (string.IsNullOrWhiteSpace(request.WebhookSecret))
            return Answer(server, false, "Paste a webhook URL to save, or use Remove to delete the one that is saved.");

        if (!settings.SetWebhook(request.ForAll ? null : server, request.WebhookSecret))
            return Answer(server, false, "That isn't a Discord webhook URL.");

        return Answer(server, true, request.ForAll ? "Saved as the webhook for all servers without their own." : "Saved as this server's webhook.");
    }

    public DiscordSaved? RemoveWebhook(WebhookRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        if (request.ForAll ? !settings.HasDefaultWebhook : !settings.HasOwnWebhook(server))
            return Answer(server, false, request.ForAll ? "There's no webhook for all servers to remove." : "This server has no webhook of its own to remove.");

        settings.SetWebhook(request.ForAll ? null : server, null);
        return Answer(server, true, request.ForAll ? "Removed the webhook for all servers." : "Removed this server's webhook.");
    }

    public async Task<DiscordSaved?> TestWebhookAsync(WebhookRequest request, CancellationToken cancellationToken)
    {
        if (Known(request.Server) is not { } server)
            return null;

        WebhookTestResult result = await webhooks.SendTestAsync(server, request.ForAll, cancellationToken).ConfigureAwait(false);
        return Answer(server, result.Sent, result.Note);
    }

    public DiscordSaved? SaveLink(LinkSaveRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        if (settings.SetLinkAddress(request.Address) is { } problem)
            return Answer(server, false, problem);

        return Answer(server, true, settings.LinkAddress is { } saved ? "Saved. Alerts link to their incident at " + saved + "." : "Removed. Alerts have no link.");
    }

    private string? Known(string? server) => ServerChoice.Known(server, servers.Connected(), store.KnownServers());

    private DiscordSaved Answer(string server, bool done, string note) => new(done, note, DiscordNow(server));

    private DiscordView DiscordNow(string server)
    {
        WebhookFailure? failure = webhooks.LastFailure(server);

        return new DiscordView
        {
            HasOwnWebhook = settings.HasOwnWebhook(server),
            HasSharedWebhook = settings.HasDefaultWebhook,
            WatchingLag = settings.Triggers.Enabled,
            FailedAt = failure?.Time,
            Failure = failure == null ? string.Empty : failure.Meaning + ". " + failure.Advice,
            LinkAddress = settings.LinkAddress ?? string.Empty,
        };
    }

    private SettingsView Now(string server)
    {
        TriggerSettings saved = settings.Triggers;

        return new SettingsView
        {
            Lag = new LagLimits
            {
                Enabled = saved.Enabled,
                SimBelow = saved.SimBelow,
                Seconds = saved.Seconds,
                FrameP95AboveMs = saved.FrameP95AboveMs,
                SpikeMs = saved.SpikeMs,
                JoinGraceSeconds = saved.JoinGraceSeconds,
                RecoverAbove = saved.RecoverAbove,
                RunSeconds = saved.RunSeconds,
                CooldownSeconds = saved.CooldownSeconds,
                TimeClusters = saved.TimeClusters,
                TellAdmins = saved.TellAdmins,
            },
            Players = new PlayerLimits
            {
                Mine = saved.PlayerMine,
                Test = saved.PlayerTest,
                TestSeconds = saved.PlayerTestSeconds,
                TestCooldownSeconds = saved.PlayerTestCooldownSeconds,
                TestLowestSim = saved.PlayerTestLowestSim,
            },
            Advanced = new AdvancedLimits { NotRunning = saved.NotRunning, Allocations = saved.Allocations },
            DebugLogs = saved.DebugLogs,
            RetentionDays = settings.RetentionDays,
            MostRetentionDays = MonitorSettings.MaxRetentionDays,
            NotRunningUnavailable = collector.NotRunningUnavailable(server),
            AllocationsUnavailable = collector.AllocationsUnavailable(server),
        };
    }

    private static void Copy(LagLimits from, TriggerSettings to)
    {
        to.Enabled = from.Enabled;
        to.SimBelow = from.SimBelow;
        to.Seconds = from.Seconds;
        to.FrameP95AboveMs = from.FrameP95AboveMs;
        to.SpikeMs = from.SpikeMs;
        to.JoinGraceSeconds = from.JoinGraceSeconds;
        to.RecoverAbove = from.RecoverAbove;
        to.RunSeconds = from.RunSeconds;
        to.CooldownSeconds = from.CooldownSeconds;
        to.TimeClusters = from.TimeClusters;
        to.TellAdmins = from.TellAdmins;
    }

    private static void Copy(PlayerLimits from, TriggerSettings to)
    {
        to.PlayerMine = from.Mine;
        to.PlayerTest = from.Test;
        to.PlayerTestSeconds = from.TestSeconds;
        to.PlayerTestCooldownSeconds = from.TestCooldownSeconds;
        to.PlayerTestLowestSim = from.TestLowestSim;
    }
}
