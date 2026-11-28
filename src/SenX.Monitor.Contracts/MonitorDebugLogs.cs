#nullable enable
namespace SenX.Monitor.Contracts;

/// <summary>
/// Whether Monitor writes its info and warning lines to the logs. Off by default, so only errors are written.
/// One flag per process: Quasar sets it from its saved settings, and a server from what Quasar sends or a command.
/// </summary>
public static class MonitorDebugLogs
{
    private static volatile bool s_on;

    public static bool On
    {
        get => s_on;
        set => s_on = value;
    }
}
