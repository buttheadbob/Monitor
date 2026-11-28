#nullable enable
using System;
using System.Reflection;
using PluginSdk.Commands;
using SenX.Monitor.Magnetar.Reporting;
using VRage.Plugins;

namespace SenX.Monitor.Magnetar;

/// <summary>
/// Monitor on Magnetar: the worker. Quasar reaches it through the companion, by way of <see cref="QuasarBridge"/>.
/// If anything here goes wrong, Monitor shuts itself down and the game carries on as if it were never installed.
/// </summary>
public sealed class MonitorPlugin : IPlugin
{
    private readonly Worker _worker = new();

    // How other server plugins reach Monitor: topics on PluginSdk's message channel, answered from the server API.
    private readonly MessageApi _messages = new(static () => SenX.Monitor.Api.MonitorServerApi.Current);

    public void Init(object gameInstance)
    {
        try
        {
            MonitorLog.UseSdkLogger();
            _worker.Prepare();
            _worker.Start();
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor failed to start and has shut itself down.", exception);
            _worker.GiveUp();
            return;
        }

        try
        {
            ServerCommands.Register(Assembly.GetExecutingAssembly(), typeof(MonitorCommands));
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor's chat commands are unavailable, measuring continues.", exception);
        }

        try
        {
            _messages.Start();
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Other plugins can't reach Monitor's API, measuring continues.", exception);
        }
    }

    public void Update()
    {
        _worker.Update();

        try
        {
            _messages.Step();
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Other plugins can't reach Monitor's API any more, measuring continues.", exception);
            _messages.Dispose();
        }
    }

    public void Dispose()
    {
        // Taking the message handlers out can fail, and Monitor's patches and hooks must still come out whatever it does.
        try
        {
            _messages.Dispose();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or ObjectDisposedException)
        {
            MonitorLog.Error("Monitor could not take its message handlers out, and carries on shutting down.", exception);
        }
        finally
        {
            _worker.Unload();
        }
    }
}
