#nullable enable
using System;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Reporting;
using SenX.Monitor.Magnetar.World;

namespace SenX.Monitor.Magnetar;

/// <summary>
/// Starts and steps what's built on Magnetar's cluster and message services. Those still change between releases, so each
/// part that can't use them is lost alone, and nothing here throws at the plugin. Game thread only.
/// </summary>
internal sealed class MagnetarServices : IDisposable
{
    // How other server plugins reach Monitor: topics on PluginSdk's message channel, answered from the server API.
    private readonly MessageApi _messages;
    private bool _messagesLost;
    private IdleNode? _idle;

    public MagnetarServices(ClusterServices services)
    {
        _messages = new MessageApi(static () => SenX.Monitor.Api.MonitorServerApi.Current, services);

        try
        {
            _messages.Start();
        }
        catch (Exception exception)
        {
            LoseMessages(exception);
        }

        try
        {
            // Only a cluster node holds copies of what other servers run.
            if (!services.InCluster)
                return;

            var owner = ClusterCensusOwner.For(services, _messages.Client);
            CensusWalker.OwnedBy(owner);
            _idle = new IdleNode(owner);
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor can't tell whether this server is part of a cluster. If it is, its counts can hold copies from other nodes, and an idle node can look like lag. Everything else still works.", exception);
        }
    }

    /// <summary>Called every frame.</summary>
    public void Step()
    {
        try
        {
            _idle?.Check(Clock.Now());
        }
        catch (Exception exception)
        {
            _idle = null;
            FrameEngine.Idle = false;
            MonitorLog.Error("Monitor can't tell when this node has nothing to run, so an idle node can look like lag. Everything else still works.", exception);
        }

        if (_messagesLost)
            return;

        try
        {
            _messages.Step();
        }
        catch (Exception exception)
        {
            LoseMessages(exception);
            StopMessages();
        }
    }

    public void Dispose()
    {
        CensusWalker.OwnedBy(null);
        FrameEngine.Idle = false;
        StopMessages();
        _messages.Dispose();
    }

    private void StopMessages()
    {
        try
        {
            _messages.Stop();
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor could not take its message handlers out, and carries on.", exception);
        }
    }

    private void LoseMessages(Exception exception)
    {
        _messagesLost = true;
        MonitorLog.Error("Other plugins can't reach Monitor's API, measuring continues.", exception);
    }
}
