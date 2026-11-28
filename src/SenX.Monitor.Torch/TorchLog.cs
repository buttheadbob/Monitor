#nullable enable
using System.Globalization;
using NLog;
using SenX.Monitor.Services;

namespace SenX.Monitor.Torch;

/// <summary>
/// Writes Monitor's lines to Torch's log. Every line goes under "Monitor", the name Torch's console and log window show
/// and a log rule matches, at its own level, and names the part of Monitor that wrote it at the front of its text.
/// </summary>
internal static class TorchLog
{
    private static readonly Logger s_log = LogManager.GetLogger("Monitor");

    /// <summary>What <see cref="MonitorLogSink.Write"/> points at while the plugin runs.</summary>
    public static void Write(MonitorLogLevel level, string source, string text, Exception? exception)
    {
        LogLevel torchLevel = LevelOf(level);

        // Built without a format, so braces in the text are written as they are.
        if (s_log.IsEnabled(torchLevel))
            s_log.Log(LogEventInfo.Create(torchLevel, s_log.Name, exception, CultureInfo.InvariantCulture, MonitorLogSink.Line(source, text)));
    }

    /// <summary>
    /// Torch's level for one of Monitor's. Debug lines are written at Info, because Torch's own rules drop anything below
    /// that, and they're only written at all while an admin has Monitor's Debug logs on.
    /// </summary>
    public static LogLevel LevelOf(MonitorLogLevel level) => level switch
    {
        MonitorLogLevel.Error => LogLevel.Error,
        MonitorLogLevel.Warning => LogLevel.Warn,
        _ => LogLevel.Info,
    };
}
