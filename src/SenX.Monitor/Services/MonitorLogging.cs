using System.Collections;
using Microsoft.Extensions.Logging;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// A service's log lines on Quasar, written to the host's logging under the service's own category. Lines below Error
/// are written only while the Debug logs setting is on. Errors and notes always go through. Only Monitor's services get
/// this, so Quasar's own logging is left as it is.
/// </summary>
/// <remarks>
/// Quasar writes only warnings and worse unless it runs in development, and Monitor can't change that. So a line goes to
/// the host at the lowest level the host writes that isn't below the line's own: a debug line Debug logs asked for, at
/// Warning on a host that writes nothing lower. A note, such as who asked Monitor to change a live server, is never
/// below Information. It is an error only on a host an admin set to write nothing below errors, where it would
/// otherwise be lost; on Quasar's own default it is a warning, so it doesn't set off alerts on Quasar's errors.
/// </remarks>
internal sealed class HostLogger(ILogger inner) : IMonitorLogger
{
    public bool IsEnabled(MonitorLogLevel level) => Wanted(level) && HostLevel(level) != LogLevel.None;

    public void Log(MonitorLogLevel level, Exception? exception, string template, params object?[] values)
    {
        if (!Wanted(level))
            return;

        // The line is only built once the host says it would write it, at the lowest level it writes (see HostLevel).
        for (LogLevel hostLevel = LowestOf(level); hostLevel <= LogLevel.Error; hostLevel++)
        {
            if (inner.IsEnabled(hostLevel))
            {
                inner.Log(hostLevel, default, new HostLogLine(template, values), exception, HostLogLine.Text);
                return;
            }
        }
    }

    private static bool Wanted(MonitorLogLevel level) => level >= MonitorLogLevel.Error || MonitorDebugLogs.On;

    // The lowest level from the line's own up to Error that the host writes, or None when it writes none of them.
    private LogLevel HostLevel(MonitorLogLevel level)
    {
        for (LogLevel hostLevel = LowestOf(level); hostLevel <= LogLevel.Error; hostLevel++)
        {
            if (inner.IsEnabled(hostLevel))
                return hostLevel;
        }

        return LogLevel.None;
    }

    private static LogLevel LowestOf(MonitorLogLevel level) => level switch
    {
        MonitorLogLevel.Debug => LogLevel.Debug,
        MonitorLogLevel.Warning => LogLevel.Warning,
        MonitorLogLevel.Note => LogLevel.Information,
        _ => LogLevel.Error,
    };
}

/// <summary>
/// One line, with its values named by the template's holes and the template itself under "{OriginalFormat}", as the
/// host's own message templates give them, so a log that keeps values apart from the text still can.
/// </summary>
internal sealed class HostLogLine(string template, object?[] values) : IReadOnlyList<KeyValuePair<string, object?>>
{
    public static readonly Func<HostLogLine, Exception?, string> Text = (line, _) => line.ToString();

    private string[]? _names;

    private string[] Names => _names ??= MonitorLogText.Names(template);

    public int Count => Math.Min(Names.Length, values.Length) + 1;

    public KeyValuePair<string, object?> this[int index]
    {
        get
        {
            if (index < 0 || index >= Count)
                throw new ArgumentOutOfRangeException(nameof(index));

            return index == Count - 1
                ? new KeyValuePair<string, object?>("{OriginalFormat}", template)
                : new KeyValuePair<string, object?>(Names[index], values[index]);
        }
    }

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
    {
        for (int index = 0; index < Count; index++)
            yield return this[index];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override string ToString() => MonitorLogText.Fill(template, values);
}

public static class MonitorLogging
{
    /// <summary>A logger for one of Monitor's services, under the same category the host gives that type.</summary>
    public static IMonitorLogger For<T>(ILoggerFactory factory) => Wrap(factory.CreateLogger<T>());

    /// <summary>Writes Monitor's lines to a host logger, following the Debug logs setting.</summary>
    public static IMonitorLogger Wrap(ILogger inner) => new HostLogger(inner);
}
