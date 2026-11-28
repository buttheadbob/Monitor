using SenX.Monitor.Services;

namespace SenX.Monitor.Ui.Tests;

/// <summary>A logger that writes nothing, for services whose log lines a test doesn't look at.</summary>
internal sealed class NoLog : IMonitorLogger
{
    public static readonly NoLog Instance = new();

    public bool IsEnabled(MonitorLogLevel level) => false;

    public void Log(MonitorLogLevel level, Exception? exception, string template, params object?[] values)
    {
    }
}
