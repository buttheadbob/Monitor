#nullable enable
using System.Threading;

namespace SenX.Monitor.Api;

/// <summary>
/// What server plugins can read from Monitor about the server they're running on, and nothing else.
/// Every other server is Quasar's business, through <see cref="IMonitorApi"/>. These are the same tools
/// a Quasar plugin gets, with the same replies. On Torch they read Monitor's whole history. On a Magnetar
/// server, Quasar holds that, so history only goes back about an hour, which is what the worker keeps, and
/// <see cref="MonitorSource.SavedRun"/> only finds the latest run. <see cref="IMonitorTools.SampleRecorded"/>
/// is there for a plugin that wants to keep more than that itself.
///
/// On Torch, get it from <see cref="MonitorServerApi.Current"/>. On Magnetar, since version 5, a server plugin asks the
/// same tools through PluginSdk's plugin message channel instead, by the topics in <see cref="MonitorTopics"/>, because
/// Monitor no longer loads this assembly for other plugins there. Never wait on a task from this on the game
/// thread, because some answers need the game thread to finish.
/// </summary>
public interface IMonitorServerApi : IMonitorTools
{
    /// <summary>
    /// Goes up with each addition. Check it before using something newer than version 1. Version 5 moved Magnetar's
    /// server plugins to <see cref="MonitorTopics"/>.
    /// </summary>
    int Version { get; }
}

/// <summary>
/// Where Torch plugins find Monitor, and there is one per process on purpose: there is one Monitor on a server. On
/// Magnetar, server plugins use <see cref="MonitorTopics"/> on PluginSdk's message channel, which answers from this.
/// </summary>
public static class MonitorServerApi
{
    private static IMonitorServerApi? s_current;

    /// <summary>Monitor on this server. Null until it has started, or if it has shut itself down.</summary>
    public static IMonitorServerApi? Current => Volatile.Read(ref s_current);

    /// <summary>
    /// Monitor calls this. Nothing else should. The first one registered stays until it's unregistered, so a second
    /// registration can't take the place of a Monitor that's still running. Null clears whichever is registered, and is
    /// kept for callers built before <see cref="Unregister"/>; Monitor itself unregisters only its own.
    /// </summary>
    public static void Register(IMonitorServerApi? api)
    {
        if (api == null)
            Volatile.Write(ref s_current, null);
        else
            Interlocked.CompareExchange(ref s_current, api, null);
    }

    /// <summary>
    /// Monitor calls this as it shuts down. Nothing else should. It clears <paramref name="api"/> only if that is the one
    /// registered, so a Monitor whose registration was refused can't remove the one still running.
    /// </summary>
    public static void Unregister(IMonitorServerApi api) => Interlocked.CompareExchange(ref s_current, null, api);
}
