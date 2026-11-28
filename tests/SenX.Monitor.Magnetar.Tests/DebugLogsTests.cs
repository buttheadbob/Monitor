using System;
using System.IO;
using System.Threading;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Reporting;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>The Debug logs flag and the lag limits are one per process, so these run alone.</summary>
[CollectionDefinition(nameof(DebugLogsTests), DisableParallelization = true)]
public sealed class DebugLogsCollection
{
}

[Collection(nameof(DebugLogsTests))]
public class DebugLogsTests
{
    [Fact]
    public void Debug_logs_say_what_on_and_off_mean()
    {
        try
        {
            Assert.Equal("Debug logs are on until the server restarts, or until Quasar sends its settings again.", AdminActions.Debug(true));
            Assert.True(MonitorDebugLogs.On);
            Assert.True(IncidentService.Settings.DebugLogs);

            Assert.Equal("Debug logs are off. Monitor writes only errors and the notes an admin must always see.", AdminActions.Debug(false));
            Assert.False(MonitorDebugLogs.On);
        }
        finally
        {
            IncidentService.SetDebugLogs(false);
        }
    }

    [Fact]
    public void Settings_from_Quasar_set_debug_logs_and_recovery()
    {
        try
        {
            IncidentService.Configure(new TriggerSettings { DebugLogs = true, SimBelow = 0.8d, RecoverAbove = 0.9d, CooldownSeconds = 300 });

            Assert.True(MonitorDebugLogs.On);
            Assert.Equal(0.9d, LagWatch.Limits.RecoverAbove, 6);
            Assert.Equal(300, LagWatch.Limits.CooldownSeconds);

            // Turning watching off keeps the log setting.
            AdminActions.Watch(false);
            Assert.True(MonitorDebugLogs.On);
        }
        finally
        {
            IncidentService.Configure(new TriggerSettings());
        }

        Assert.False(MonitorDebugLogs.On);
    }

    [Fact]
    public void Lines_an_admin_must_see_are_written_with_debug_logs_off()
    {
        TextWriter before = Console.Out;
        using var written = new StringWriter();
        MonitorDebugLogs.On = false;
        Console.SetOut(written);

        try
        {
            MonitorLog.Info("a hidden line");
            MonitorLog.Warning("a hidden warning");
            MonitorLog.Always("PluginX asked Monitor to audit 3 patched methods for 10 s.");
            MonitorLog.AlwaysWarning("Other plugins can't reach Monitor yet.");
        }
        finally
        {
            Console.SetOut(before);
        }

        string text = written.ToString();
        // A note is a note, not an error, and a warning a warning, though both are written with Debug logs off.
        Assert.Contains("NOTE: PluginX asked Monitor to audit 3 patched methods for 10 s.", text, StringComparison.Ordinal);
        Assert.Contains("WARNING: Other plugins can't reach Monitor yet.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_from_Quasar_are_kept_as_a_copy_that_later_switches_dont_change()
    {
        var given = new TriggerSettings { SimBelow = 0.8d, RecoverAbove = 0.9d };

        try
        {
            IncidentService.Configure(given);
            IncidentService.SetNotRunning(true);
            IncidentService.SetDebugLogs(true);
            given.SimBelow = 0.5d;

            Assert.False(given.NotRunning);
            Assert.False(given.DebugLogs);
            Assert.Equal(0.8d, IncidentService.Settings.SimBelow, 6);
            Assert.True(IncidentService.Settings.NotRunning);
            Assert.True(IncidentService.Settings.DebugLogs);
        }
        finally
        {
            IncidentService.Configure(new TriggerSettings());
        }
    }

    [Fact]
    public void Settings_from_Quasar_and_chat_switches_at_once_never_disagree_with_what_is_in_force()
    {
        try
        {
            var quasar = new Thread(() =>
            {
                for (int i = 0; i < 2000; i++)
                    IncidentService.Configure(new TriggerSettings { DebugLogs = i % 2 == 0, NotRunning = i % 3 == 0 });
            });

            quasar.Start();

            for (int i = 0; i < 2000; i++)
            {
                IncidentService.SetDebugLogs(i % 5 == 0);
                IncidentService.SetNotRunning(i % 7 == 0);
            }

            quasar.Join();

            Assert.Equal(MonitorDebugLogs.On, IncidentService.Settings.DebugLogs);
            Assert.Equal(ThreadCpu.Enabled, IncidentService.Settings.NotRunning);
        }
        finally
        {
            IncidentService.Configure(new TriggerSettings());
        }
    }
}
