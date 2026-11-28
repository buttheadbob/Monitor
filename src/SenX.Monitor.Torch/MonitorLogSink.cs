#nullable enable
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;

namespace SenX.Monitor.Torch;

/// <summary>
/// Where every message goes. The plugin points it at Torch's log, so the pages themselves can run with no Torch at all.
/// </summary>
public static class MonitorLogSink
{
    /// <summary>Takes how serious the line is, the name of the part of Monitor that wrote it, the text and any exception. Null drops messages.</summary>
    public static Action<MonitorLogLevel, string, string, Exception?>? Write { get; set; }

    /// <summary>Something went wrong, and Monitor carries on. Written only while Monitor's Debug logs setting is on, like every warning.</summary>
    internal static void Warning(string source, string text, Exception? exception)
    {
        if (MonitorDebugLogs.On)
            Write?.Invoke(MonitorLogLevel.Warning, source, text, exception);
    }

    /// <summary>Something failed that an admin needs to know about.</summary>
    internal static void Error(string source, string text, Exception? exception) => Write?.Invoke(MonitorLogLevel.Error, source, text, exception);

    /// <summary>
    /// The text a line is written with. Every line goes under the one logger name, "Monitor", which is what Torch's console
    /// and log window show and what a log rule matches, so the part of Monitor that wrote it goes at the front of the text.
    /// </summary>
    public static string Line(string source, string text) => "[" + source + "] " + text;
}

/// <summary>One shared service's logger on Torch. Its lines go to the sink under the service's name, at their own level.</summary>
internal sealed class SinkLogger(string category) : IMonitorLogger
{
    // Lines below an error are written only while Monitor's Debug logs setting is on.
    public bool IsEnabled(MonitorLogLevel level) => level >= MonitorLogLevel.Error || MonitorDebugLogs.On;

    public void Log(MonitorLogLevel level, Exception? exception, string template, params object?[] values)
    {
        if (IsEnabled(level))
            MonitorLogSink.Write?.Invoke(level, category, MonitorLogText.Fill(template, values), exception);
    }
}
