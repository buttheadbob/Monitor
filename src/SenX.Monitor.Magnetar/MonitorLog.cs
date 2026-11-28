#nullable enable
using System;
using PluginSdk.Logging;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Magnetar;

/// <summary>
/// Plugin logging, through Magnetar's SDK logger. It falls back to the console when that isn't
/// available, such as under PatchCheck's offline checks (tools/SenX.Monitor.Checks). Info and warning lines are written only while the
/// Debug logs setting is on, and errors always. <see cref="Always"/> and <see cref="AlwaysWarning"/> are for lines an
/// admin must see whatever that setting says, such as who changed the live server, at the level they really are.
/// Debug logs is Monitor's own filter, applied here: PluginSdk's logger, the game's log and Quasar's log sink write
/// every level they're given, so a note at Info is still written. Never called on a hot path.
/// </summary>
internal static class MonitorLog
{
    // What goes in is often a name or a message from another plugin, and a log line is one line.
    private static string One(string message)
    {
        for (int at = 0; at < message.Length; at++)
        {
            char c = message[at];

            if (char.IsControl(c) || c == '\u2028' || c == '\u2029')
            {
                var clean = new System.Text.StringBuilder(message);

                for (int i = at; i < clean.Length; i++)
                {
                    c = clean[i];

                    if (char.IsControl(c) || c == '\u2028' || c == '\u2029')
                        clean[i] = ' ';
                }

                return clean.ToString();
            }
        }

        return message;
    }

    private static Logger? s_logger;

    public static void UseSdkLogger() => s_logger = Logger.Create("Monitor");

    public static void Info(string message)
    {
        if (!MonitorDebugLogs.On)
            return;

        if (s_logger != null)
            s_logger.Info(One(message));
        else
            Console.WriteLine(One(message));
    }

    public static void Warning(string message)
    {
        if (!MonitorDebugLogs.On)
            return;

        if (s_logger != null)
            s_logger.Warning(One(message));
        else
            Console.WriteLine("WARNING: " + One(message));
    }

    /// <summary>A warning with the exception that caused it, in full, so the log has its type and stack.</summary>
    public static void Warning(string message, Exception exception)
    {
        if (!MonitorDebugLogs.On)
            return;

        if (s_logger != null)
            s_logger.Warning(One(message) + Environment.NewLine + exception);
        else
            Console.WriteLine("WARNING: " + message + " " + exception);
    }

    /// <summary>
    /// A note written whatever the Debug logs setting says, at Info level, because it isn't a failure: who did what to the
    /// live server, such as a plugin asking for a look inside, and other facts an admin must be able to find.
    /// </summary>
    public static void Always(string message)
    {
        if (s_logger != null)
            s_logger.Info(One(message));
        else
            Console.WriteLine("NOTE: " + message);
    }

    /// <summary>
    /// A warning written whatever the Debug logs setting says: something an admin must know that isn't a failure of
    /// Monitor's, such as other plugins being unable to reach it.
    /// </summary>
    public static void AlwaysWarning(string message)
    {
        if (s_logger != null)
            s_logger.Warning(One(message));
        else
            Console.WriteLine("WARNING: " + message);
    }

    public static void Error(string message, Exception exception)
    {
        if (s_logger != null)
            s_logger.Error(One(message), exception);
        else
            Console.WriteLine("ERROR: " + message + " " + exception);
    }
}
