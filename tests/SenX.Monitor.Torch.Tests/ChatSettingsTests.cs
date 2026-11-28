using System;
using System.Threading;
using SenX.Monitor.Contracts;
using SenX.Monitor.Magnetar.Reporting;
using SenX.Monitor.Services;
using SenX.Monitor.Torch.Ui.Tabs;
using Xunit;

namespace SenX.Monitor.Torch.Tests;

/// <summary>What the chat commands turn on or off on Torch is saved, so the Incidents tab can't undo it.</summary>
[Collection(nameof(OnePerProcess))]
public class ChatSettingsTests
{
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(10);

    [Fact]
    public void A_change_from_chat_is_saved_and_lasts_through_a_restart()
    {
        bool debugLogs = MonitorDebugLogs.On;
        using var folder = new TempFolder();

        try
        {
            var settings = new MonitorSettings(folder.Path);
            var chat = new ChatSettings(settings);
            long before = settings.TriggersVersion;

            chat.Keep(saved => saved.DebugLogs = true);
            chat.Keep(saved => saved.NotRunning = true);
            Finished(chat);

            Assert.True(settings.Triggers.DebugLogs);
            Assert.True(settings.Triggers.NotRunning);
            Assert.True(MonitorDebugLogs.On);

            // A new version sends the settings to the worker again, with the same values the command set.
            Assert.True(settings.TriggersVersion > before);

            var afterRestart = new MonitorSettings(folder.Path);
            Assert.True(afterRestart.Triggers.DebugLogs);
            Assert.True(afterRestart.Triggers.NotRunning);
        }
        finally
        {
            MonitorDebugLogs.On = debugLogs;
        }
    }

    [Fact]
    public void Saving_another_part_of_the_tab_keeps_what_chat_changed()
    {
        bool debugLogs = MonitorDebugLogs.On;
        using var folder = new TempFolder();

        try
        {
            var settings = new MonitorSettings(folder.Path);
            var chat = new ChatSettings(settings);

            chat.Keep(saved => saved.DebugLogs = true);
            chat.Keep(saved => saved.Enabled = false);
            Finished(chat);

            // The tab was filled before the commands, with Debug logs off and watching on, and the admin saves the players' part.
            var form = new TriggerSettings { DebugLogs = false, Enabled = true, PlayerTest = true };
            settings.ChangeTriggers(saved => TriggerSections.Copy(TriggerSections.Players, form, saved));

            Assert.True(settings.Triggers.DebugLogs);
            Assert.False(settings.Triggers.Enabled);
            Assert.True(settings.Triggers.PlayerTest);
            Assert.True(MonitorDebugLogs.On);
        }
        finally
        {
            MonitorDebugLogs.On = debugLogs;
        }
    }

    [Fact]
    public void Changes_are_saved_in_the_order_the_commands_came()
    {
        bool debugLogs = MonitorDebugLogs.On;
        using var folder = new TempFolder();

        try
        {
            var settings = new MonitorSettings(folder.Path);
            var chat = new ChatSettings(settings);

            for (int i = 0; i < 50; i++)
            {
                bool on = i % 2 == 0;
                chat.Keep(saved => saved.DebugLogs = on);
            }

            Finished(chat);
            Assert.False(settings.Triggers.DebugLogs);
        }
        finally
        {
            MonitorDebugLogs.On = debugLogs;
        }
    }

    [Fact]
    public void A_command_that_changed_nothing_writes_nothing()
    {
        using var folder = new TempFolder();
        var settings = new MonitorSettings(folder.Path);
        var chat = new ChatSettings(settings);
        long before = settings.TriggersVersion;
        bool notRunning = settings.Triggers.NotRunning;

        chat.Keep(saved => saved.NotRunning = notRunning);
        Finished(chat);

        Assert.Equal(before, settings.TriggersVersion);
    }

    [Fact]
    public void A_refused_Advanced_switch_is_never_saved_as_on()
    {
        Assert.Null(ChatSettings.AdvancedChange(["notrunning", "on"], AdminActions.NotRunningUnavailable));
        Assert.Null(ChatSettings.AdvancedChange(["allocs", "on"], AdminActions.AllocsUnavailable));
    }

    [Fact]
    public void Asking_what_is_on_or_a_usage_reply_saves_nothing()
    {
        // Straight after a start the worker still has its defaults, so nothing may be read back from it.
        Assert.Null(ChatSettings.AdvancedChange([], "Not running: off. Who allocates: off. Use ..."));
        Assert.Null(ChatSettings.AdvancedChange(["notrunning"], "Use ..."));
        Assert.Null(ChatSettings.AdvancedChange(["notrunning", "maybe"], "Use ..."));
        Assert.Null(ChatSettings.AdvancedChange(["other", "on"], "Use ..."));
        Assert.Null(ChatSettings.AdvancedChange(["notrunning", "on", "now"], "Use ..."));
    }

    [Fact]
    public void An_Advanced_switch_saves_only_itself_with_the_value_the_command_set()
    {
        bool debugLogs = MonitorDebugLogs.On;
        using var folder = new TempFolder();

        try
        {
            var settings = new MonitorSettings(folder.Path);
            settings.ChangeTriggers(saved => saved.NotRunning = true);
            var chat = new ChatSettings(settings);

            // Turning Who allocates on leaves the saved Not running alone, whatever the worker's copy says.
            chat.Keep(ChatSettings.AdvancedChange(["ALLOCS", "Yes"], "Who allocates is on, and that's saved.")!);
            Finished(chat);

            Assert.True(settings.Triggers.NotRunning);
            Assert.True(settings.Triggers.Allocations);

            chat.Keep(ChatSettings.AdvancedChange(["notrunning", "off"], "Not running is off.")!);
            Finished(chat);

            Assert.False(settings.Triggers.NotRunning);
            Assert.True(settings.Triggers.Allocations);
        }
        finally
        {
            MonitorDebugLogs.On = debugLogs;
        }
    }

    [Fact]
    public void A_change_is_saved_as_the_command_set_it()
    {
        bool debugLogs = MonitorDebugLogs.On;
        using var folder = new TempFolder();

        try
        {
            var settings = new MonitorSettings(folder.Path);
            var chat = new ChatSettings(settings);
            const bool on = false;

            bool? told = null;
            string reply = ChatSettings.Keep(
                chat,
                saved =>
                {
                    told = saved;
                    return "Watching for lag is on.";
                },
                _ => saved => saved.Enabled = on);
            Finished(chat);

            Assert.Equal("Watching for lag is on.", reply);
            Assert.True(told);

            Assert.False(settings.Triggers.Enabled);
        }
        finally
        {
            MonitorDebugLogs.On = debugLogs;
        }
    }

    [Fact]
    public void Without_Monitor_s_services_the_command_is_told_and_the_reply_says_the_change_isnt_saved()
    {
        bool? told = null;
        string reply = ChatSettings.Keep(
            null,
            saved =>
            {
                told = saved;
                return "Watching for lag is off: no alerts, incidents or automatic runs until it's turned on again.";
            },
            _ => _ => throw new InvalidOperationException("Nothing can be saved."));

        Assert.False(told);
        Assert.Equal("Watching for lag is off: no alerts, incidents or automatic runs until it's turned on again. " + ChatSettings.NotSaved, reply);

        // Nothing to save, such as a usage reply, says nothing about saving.
        Assert.Equal("Use on or off.", ChatSettings.Keep(null, _ => "Use on or off.", _ => null));
    }

    [Fact]
    public void Torch_replies_say_a_change_is_saved_only_when_it_is()
    {
        bool debugLogs = MonitorDebugLogs.On;
        bool enabled = IncidentService.Settings.Enabled;

        try
        {
            Assert.Equal("Watching for lag is off, and that's saved: no alerts, incidents or automatic runs until it's turned on again.", AdminActions.Watch(false, saved: true));
            Assert.Equal("Watching for lag is off: no alerts, incidents or automatic runs until it's turned on again.", AdminActions.Watch(false, saved: false));
            Assert.Equal(AdminActions.Watch(true, saved: true), AdminActions.Watch(true, saved: false));

            Assert.Equal("Debug logs are on, and that's saved in Monitor's settings.", AdminActions.Debug(true, saved: true));
            Assert.Equal("Debug logs are on.", AdminActions.Debug(true, saved: false));
            Assert.Equal(AdminActions.DebugOffReply, AdminActions.Debug(false, saved: false));

            Assert.Equal("Not running is off.", AdminActions.Advanced(["notrunning", "off"], saved: false));
            Assert.Equal("Who allocates is off.", AdminActions.Advanced(["allocs", "off"], saved: false));

            // On is refused where it can't be measured; where it can, only the saved reply says it's saved.
            AssertOnReply(AdminActions.Advanced(["notrunning", "on"], saved: false), "Not running is on.", AdminActions.NotRunningUnavailable);
            AdminActions.Advanced(["notrunning", "off"], saved: false);
            AssertOnReply(AdminActions.Advanced(["allocs", "on"], saved: false), "Who allocates is on.", AdminActions.AllocsUnavailable);
            AdminActions.Advanced(["allocs", "off"], saved: false);
        }
        finally
        {
            AdminActions.Watch(enabled, saved: true);
            AdminActions.Debug(debugLogs, saved: true);
            MonitorDebugLogs.On = debugLogs;
        }
    }

    private static void AssertOnReply(string reply, string lead, string refusal)
    {
        if (reply != refusal)
            Assert.StartsWith(lead + " ", reply, StringComparison.Ordinal);

        Assert.DoesNotContain("saved", reply, StringComparison.Ordinal);
    }

    [Fact]
    public void A_box_follows_a_saved_change_once_and_then_keeps_the_admins_choice()
    {
        var debugLogs = new FollowedSwitch();

        Assert.False(debugLogs.Shown(false));

        // Nothing changed on disk, so a box the admin ticked and hasn't saved stays ticked.
        Assert.False(debugLogs.Changed(false));

        // A chat command turned it on: the box shows that, once.
        Assert.True(debugLogs.Changed(true));
        Assert.False(debugLogs.Changed(true));

        // And off again.
        Assert.True(debugLogs.Changed(false));
    }

    [Fact]
    public void Saving_one_part_of_the_form_keeps_what_is_typed_in_the_other()
    {
        var loaded = new TriggerSettings { SimBelow = 0.6d, PlayerTestSeconds = 10, DebugLogs = false, NotRunning = true };

        // The admin typed in both parts, and saves only what players can run. The Advanced part is as it was filled.
        var form = new TriggerSettings { SimBelow = 0.4d, PlayerTestSeconds = 20, DebugLogs = true, NotRunning = true };
        var now = new TriggerSettings { SimBelow = 0.6d, PlayerTestSeconds = 20, DebugLogs = false, NotRunning = true };

        TriggerSettings shown = TorchForm.AfterSave([TriggerSections.Players], form, loaded, now);

        Assert.Equal(0.4d, shown.SimBelow);
        Assert.True(shown.DebugLogs);
        Assert.Equal(20, shown.PlayerTestSeconds);

        // An Advanced part the admin didn't touch shows what's saved.
        Assert.True(shown.NotRunning);
    }

    [Fact]
    public void An_unsaved_change_to_the_Advanced_part_is_kept_when_another_part_is_saved()
    {
        var loaded = new TriggerSettings { PlayerTestSeconds = 10, NotRunning = true, Allocations = false };

        // The admin unticked Not running and ticked Who allocates, then saved only what players can run.
        var form = new TriggerSettings { PlayerTestSeconds = 20, NotRunning = false, Allocations = true };
        var now = new TriggerSettings { PlayerTestSeconds = 20, NotRunning = true, Allocations = false };

        TriggerSettings shown = TorchForm.AfterSave([TriggerSections.Players], form, loaded, now);

        Assert.False(shown.NotRunning);
        Assert.True(shown.Allocations);
    }

    [Fact]
    public void Saving_the_Advanced_part_writes_both_switches_and_nothing_else()
    {
        using var folder = new TempFolder();
        var settings = new MonitorSettings(folder.Path);
        settings.ChangeTriggers(saved => saved.SimBelow = 0.7d);

        var form = new TriggerSettings { SimBelow = 0.3d, NotRunning = true, Allocations = true };
        settings.ChangeTriggers(saved => TriggerSections.Copy(TriggerSections.Advanced, form, saved));

        // Read back as a restart would.
        TriggerSettings reread = new MonitorSettings(folder.Path).Triggers;
        Assert.True(reread.NotRunning);
        Assert.True(reread.Allocations);
        Assert.Equal(0.7d, reread.SimBelow);
    }

    [Fact]
    public void A_part_the_admin_didnt_change_shows_what_is_saved_now()
    {
        var loaded = new TriggerSettings { SimBelow = 0.6d, PlayerTestSeconds = 10 };
        TriggerSettings form = loaded.Copy();
        form.PlayerTestSeconds = 30;

        // Something else saved a new sim speed since the form was filled.
        var now = new TriggerSettings { SimBelow = 0.7d, PlayerTestSeconds = 30 };

        TriggerSettings shown = TorchForm.AfterSave([TriggerSections.Players], form, loaded, now);

        Assert.Equal(0.7d, shown.SimBelow);
        Assert.Equal(30, shown.PlayerTestSeconds);
    }

    private static void Finished(ChatSettings chat)
    {
        if (!SpinWait.SpinUntil(() => chat.SavesFinished, s_wait))
            throw new TimeoutException("The settings weren't saved.");
    }
}
