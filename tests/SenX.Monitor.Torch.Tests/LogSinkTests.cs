using System;
using System.Collections.Generic;
using NLog;
using NLog.Config;
using NLog.Targets;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Torch.Tests;

/// <summary>The log sink and the Debug logs flag are one per process, so tests that change them run alone.</summary>
[CollectionDefinition(nameof(OnePerProcess), DisableParallelization = true)]
public sealed class OnePerProcess
{
}

[Collection(nameof(OnePerProcess))]
public class LogSinkTests
{
    [Fact]
    public void Each_line_keeps_its_level_and_names_who_wrote_it()
    {
        var lines = new List<(MonitorLogLevel Level, string Source, string Text)>();
        bool debugLogs = MonitorDebugLogs.On;

        try
        {
            MonitorLogSink.Write = (level, source, text, _) => lines.Add((level, source, text));
            MonitorDebugLogs.On = true;

            var logger = new SinkLogger("HistoryStore");
            logger.Log(MonitorLogLevel.Debug, null, "Read {Count} files", 3);
            logger.Log(MonitorLogLevel.Warning, null, "Slow");
            logger.Log(MonitorLogLevel.Error, null, "Lost {Server}", "local");

            Assert.Equal(
                [(MonitorLogLevel.Debug, "HistoryStore", "Read 3 files"), (MonitorLogLevel.Warning, "HistoryStore", "Slow"), (MonitorLogLevel.Error, "HistoryStore", "Lost local")],
                lines);
        }
        finally
        {
            MonitorLogSink.Write = null;
            MonitorDebugLogs.On = debugLogs;
        }
    }

    [Fact]
    public void Only_errors_are_written_while_Debug_logs_is_off()
    {
        var levels = new List<MonitorLogLevel>();
        bool debugLogs = MonitorDebugLogs.On;

        try
        {
            MonitorLogSink.Write = (level, _, _, _) => levels.Add(level);
            MonitorDebugLogs.On = false;

            var logger = new SinkLogger("MonitorRuns");
            Assert.False(logger.IsEnabled(MonitorLogLevel.Debug));
            Assert.False(logger.IsEnabled(MonitorLogLevel.Warning));
            Assert.True(logger.IsEnabled(MonitorLogLevel.Error));

            logger.Log(MonitorLogLevel.Warning, null, "Hidden");
            logger.Log(MonitorLogLevel.Error, null, "Shown");

            Assert.Equal([MonitorLogLevel.Error], levels);
        }
        finally
        {
            MonitorLogSink.Write = null;
            MonitorDebugLogs.On = debugLogs;
        }
    }

    [Fact]
    public void The_torch_only_calls_write_at_their_own_level()
    {
        var lines = new List<(MonitorLogLevel Level, string Source)>();
        bool debugLogs = MonitorDebugLogs.On;

        try
        {
            MonitorLogSink.Write = (level, source, _, _) => lines.Add((level, source));
            MonitorDebugLogs.On = true;

            MonitorLogSink.Warning("ChartBoard", "a", null);
            MonitorLogSink.Error("BoardWebServer", "b", new InvalidOperationException());

            Assert.Equal([(MonitorLogLevel.Warning, "ChartBoard"), (MonitorLogLevel.Error, "BoardWebServer")], lines);
        }
        finally
        {
            MonitorLogSink.Write = null;
            MonitorDebugLogs.On = debugLogs;
        }
    }

    [Fact]
    public void A_page_warning_is_written_only_while_Debug_logs_is_on()
    {
        var levels = new List<MonitorLogLevel>();
        bool debugLogs = MonitorDebugLogs.On;

        try
        {
            MonitorLogSink.Write = (level, _, _, _) => levels.Add(level);
            MonitorDebugLogs.On = false;

            MonitorLogSink.Warning("ChartBoard", "Hidden", null);
            MonitorLogSink.Error("ChartBoard", "Shown", null);

            Assert.Equal([MonitorLogLevel.Error], levels);
        }
        finally
        {
            MonitorLogSink.Write = null;
            MonitorDebugLogs.On = debugLogs;
        }
    }

    [Fact]
    public void Torch_s_log_gets_each_line_at_its_level_with_its_part_and_braces_as_written()
    {
        LoggingConfiguration? before = LogManager.Configuration;
        using var target = new MemoryTarget { Layout = "${level}|${logger}|${message}|${exception:format=type}" };
        var config = new LoggingConfiguration();
        config.AddTarget("memory", target);
        config.LoggingRules.Add(new LoggingRule("*", LogLevel.Trace, target));

        try
        {
            LogManager.Configuration = config;

            TorchLog.Write(MonitorLogLevel.Debug, "HistoryStore", "text {0} {Server}", null);
            TorchLog.Write(MonitorLogLevel.Warning, "ChartBoard", "slow", null);
            TorchLog.Write(MonitorLogLevel.Error, "BoardWebServer", "failed", new InvalidOperationException());

            Assert.Equal(
                [
                    "Info|Monitor|[HistoryStore] text {0} {Server}|",
                    "Warn|Monitor|[ChartBoard] slow|",
                    "Error|Monitor|[BoardWebServer] failed|System.InvalidOperationException",
                ],
                target.Logs);
        }
        finally
        {
            LogManager.Configuration = before;
        }
    }

    [Fact]
    public void A_line_names_the_part_of_Monitor_at_the_front()
    {
        Assert.Equal("[HistoryStore] Monitor couldn't read a file.", MonitorLogSink.Line("HistoryStore", "Monitor couldn't read a file."));
    }

    [Fact]
    public void Torch_gets_errors_as_errors_and_debug_lines_at_info()
    {
        // Torch's own rules write Info and up, so a Debug line written at Debug would never reach its log.
        Assert.Equal(LogLevel.Error, TorchLog.LevelOf(MonitorLogLevel.Error));
        Assert.Equal(LogLevel.Warn, TorchLog.LevelOf(MonitorLogLevel.Warning));
        Assert.Equal(LogLevel.Info, TorchLog.LevelOf(MonitorLogLevel.Debug));
    }
}
