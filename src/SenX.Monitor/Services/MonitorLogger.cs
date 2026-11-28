#nullable enable
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace SenX.Monitor.Services;

/// <summary>The levels Monitor's services log at.</summary>
public enum MonitorLogLevel
{
    Debug,
    Warning,
    Error,

    /// <summary>
    /// Always written, whatever Debug logs says, but not an error: who asked Monitor to change a live server, and when
    /// Monitor measures one. It comes after Error, so every logger that always writes errors always writes these too.
    /// </summary>
    Note,
}

/// <summary>
/// Where one of Monitor's services writes its log lines. Each service gets its own, named for that service. Quasar's
/// build writes to the host's logging, and Torch's to Torch's log. Lines below Error are written only while the Debug
/// logs setting is on.
/// </summary>
public interface IMonitorLogger
{
    /// <summary>Whether a line at this level would be written, so a caller can skip building its values.</summary>
    bool IsEnabled(MonitorLogLevel level);

    /// <summary>Writes a line. The template names its holes, as in "{Server}", and the values fill them in order.</summary>
    void Log(MonitorLogLevel level, Exception? exception, string template, params object?[] values);
}

/// <summary>The calls the services make, one for each level.</summary>
internal static class MonitorLoggerExtensions
{
    public static void LogDebug(this IMonitorLogger logger, Exception? exception, string template, params object?[] values) =>
        Write(logger, MonitorLogLevel.Debug, exception, template, values);

    public static void LogWarning(this IMonitorLogger logger, Exception? exception, string template, params object?[] values) =>
        Write(logger, MonitorLogLevel.Warning, exception, template, values);

    public static void LogWarning(this IMonitorLogger logger, string template, params object?[] values) =>
        Write(logger, MonitorLogLevel.Warning, null, template, values);

    public static void LogError(this IMonitorLogger logger, Exception? exception, string template, params object?[] values) =>
        Write(logger, MonitorLogLevel.Error, exception, template, values);

    public static void LogError(this IMonitorLogger logger, string template, params object?[] values) =>
        Write(logger, MonitorLogLevel.Error, null, template, values);

    public static void LogNote(this IMonitorLogger logger, string template, params object?[] values) =>
        Write(logger, MonitorLogLevel.Note, null, template, values);

    private static void Write(IMonitorLogger logger, MonitorLogLevel level, Exception? exception, string template, object?[] values)
    {
        if (logger.IsEnabled(level))
            logger.Log(level, exception, template, values);
    }
}

/// <summary>
/// Lets a failure that can come back again and again be logged once in a while, so a full disk doesn't fill the log.
/// </summary>
internal sealed class FailureNotes(TimeSpan every)
{
    private readonly ConcurrentDictionary<string, DateTime> _last = new(StringComparer.Ordinal);

    /// <summary>True the first time for this key, then again once the wait has passed since the last true.</summary>
    public bool Due(string key)
    {
        DateTime now = DateTime.UtcNow;

        while (true)
        {
            if (!_last.TryGetValue(key, out DateTime last))
            {
                if (_last.TryAdd(key, now))
                    return true;
            }
            else if (now - last < every)
            {
                return false;
            }
            else if (_last.TryUpdate(key, now, last))
            {
                return true;
            }
        }
    }
}

/// <summary>
/// Turns a template and its values into the line that's written, the way Microsoft's logging does: "{Name}" is a hole,
/// "{{" and "}}" are a brace, and a hole's name stops at a "," or ":" that gives an alignment or a format, which is
/// used as string.Format would use it.
/// </summary>
internal static class MonitorLogText
{
    /// <summary>
    /// A text with every control character, and the line and paragraph separators, made a space, because a log line is
    /// one line and a name or a message from a player or another plugin can hold anything.
    /// </summary>
    internal static string OneLine(string text)
    {
        for (int at = 0; at < text.Length; at++)
        {
            if (!NeedsReplacing(text[at]))
                continue;

            var clean = new StringBuilder(text);

            for (int i = at; i < clean.Length; i++)
            {
                if (NeedsReplacing(clean[i]))
                    clean[i] = ' ';
            }

            return clean.ToString();
        }

        return text;
    }

    private static bool NeedsReplacing(char c) => char.IsControl(c) || c == '\u2028' || c == '\u2029';

    /// <summary>The template with each hole filled by the next value. Holes left over, with no value, stay as written.</summary>
    public static string Fill(string template, object?[] values)
    {
        if (values.Length == 0)
            return template;

        var text = new StringBuilder(template.Length + 16 * values.Length);
        int at = 0;
        int value = 0;

        while (at < template.Length)
        {
            char c = template[at];

            // A doubled brace is one brace, in the text and never a hole.
            if ((c == '{' || c == '}') && at + 1 < template.Length && template[at + 1] == c)
            {
                text.Append(c);
                at += 2;
                continue;
            }

            if (c == '{' && value < values.Length && HoleAt(template, at, out int close, out int nameEnd))
            {
                // A name or a text from a player or another plugin can hold a line break, and a log line is one line.
                text.Append(OneLine(Format(values[value++], template, nameEnd, close)));
                at = close + 1;
                continue;
            }

            text.Append(c);
            at++;
        }

        return text.ToString();
    }

    /// <summary>The names of the template's holes, in order, as in "Server" for "{Server}" and for "{Server,-10:x}".</summary>
    public static string[] Names(string template)
    {
        var names = new List<string>();
        int at = 0;

        while (at < template.Length)
        {
            char c = template[at];

            if ((c == '{' || c == '}') && at + 1 < template.Length && template[at + 1] == c)
            {
                at += 2;
                continue;
            }

            if (c == '{' && HoleAt(template, at, out int close, out int nameEnd))
            {
                names.Add(template.Substring(at + 1, nameEnd - at - 1));
                at = close + 1;
                continue;
            }

            at++;
        }

        return names.ToArray();
    }

    // Whether a hole opens at this brace: where it closes, and where its name stops before any alignment or format.
    private static bool HoleAt(string template, int open, out int close, out int nameEnd)
    {
        close = template.IndexOf('}', open + 1);
        nameEnd = close;

        if (close < 0)
            return false;

        for (int at = open + 1; at < close; at++)
        {
            if (template[at] is ',' or ':')
            {
                nameEnd = at;
                break;
            }
        }

        return true;
    }

    // Numbers and times read the same whatever the machine's language, and a missing value says so. An alignment pads,
    // and a format is used by a value that can take one, as string.Format would.
    private static string Format(object? value, string template, int nameEnd, int close)
    {
        if (value == null)
            return "(null)";

        if (nameEnd == close)
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

        try
        {
#if NETCOREAPP
            string format = string.Concat("{0", template.AsSpan(nameEnd, close - nameEnd), "}");
#else
            string format = "{0" + template.Substring(nameEnd, close - nameEnd) + "}";
#endif
            return string.Format(CultureInfo.InvariantCulture, format, value);
        }
        catch (FormatException)
        {
            // A format the value can't take is left out, so a log line never fails to be written.
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        }
    }
}
