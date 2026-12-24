#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using SenX.Monitor.Api;
using SenX.Monitor.Magnetar.World;

namespace SenX.Monitor.Magnetar.Reporting;

/// <summary>
/// Puts Monitor's topics on PluginSdk's plugin message channel, which is how other server plugins on Magnetar reach
/// Monitor: they send a request to <see cref="MonitorTopics.PluginId"/> on their own node, and get JSON back. Nothing of
/// Monitor's loads into them, so there's no assembly to find. The handlers start on the game thread, and each answer
/// moves straight to the thread pool, so no request costs the frame anything but the hand-over. Game thread only.
/// </summary>
internal sealed class MessageApi : IDisposable
{
    // How often a server whose provider isn't ready is checked again, in frames: about once a second.
    private const int CheckEveryFrames = 60;

    // How long to wait for PluginSdk's services before the log says other plugins can't reach Monitor: about a minute.
    private const int UnavailableAfterChecks = 60;

    private readonly ApiTopics _topics;
    private readonly ClusterServices _services;
    private readonly CancellationTokenSource _stopping = new();
    private readonly List<IDisposable> _handlers = [];
    private string? _pluginId;
    private object? _registeredOn;
    private int _framesToCheck;
    private int _checksUnavailable;
    private int _registerFailures;
    private bool _stopped;

    public MessageApi(Func<IMonitorServerApi?> api, ClusterServices services)
    {
        _topics = new ApiTopics(api);
        _services = services;
    }

    /// <summary>The topics' answers, for a test to shorten how long a run is waited for.</summary>
    internal ApiTopics Topics => _topics;

    /// <summary>PluginSdk's services as Monitor, once <see cref="Start"/> has found the id it was loaded with.</summary>
    internal object? Client { get; private set; }

    /// <summary>
    /// Opts Monitor in to PluginSdk's plugin services, under the id Magnetar loaded it with. That's the id in its hub
    /// manifest, and for a plain DLL in a local folder its file name. Without either, other plugins can't reach it.
    /// </summary>
    public void Start()
    {
        foreach (string id in new[] { MonitorTopics.PluginId, typeof(MessageApi).Assembly.GetName().Name + ".dll" })
        {
            try
            {
                Client = _services.ForPlugin(id);
                _pluginId = id;
                break;
            }
            catch (InvalidOperationException)
            {
                // Not the id Magnetar loaded Monitor with. The next is tried.
            }
            catch (ArgumentException)
            {
                // Not an id the channel takes. The next is tried.
            }
        }

        // Written whatever Debug logs says: another plugin's author needs the id, and an admin needs to know it's missing.
        if (_pluginId == null)
            MonitorLog.AlwaysWarning("Other plugins can't reach Monitor, because Magnetar didn't load it under its own id. Install it with its Monitor.xml.");
        else if (_pluginId != MonitorTopics.PluginId)
            MonitorLog.Always("Other plugins reach Monitor as " + _pluginId + " on this server, because it was loaded without its Monitor.xml.");
    }

    /// <summary>
    /// Puts the topics on the channel once a provider is ready, and again if the provider is replaced. Every frame, and
    /// once they're on, this only compares two references: the provider, and the API runs-finished listens to, which
    /// Monitor registers at game ready and could register after the topics went on.
    /// </summary>
    public void Step()
    {
        if (_pluginId == null || _stopped)
            return;

        _topics.Listen();

        object? provider = _services.Current();

        if (ReferenceEquals(provider, _registeredOn) && provider != null)
            return;

        if (--_framesToCheck > 0)
            return;

        _framesToCheck = CheckEveryFrames;

        try
        {
            if (provider != null && _services.Available(provider))
                Register(provider, _pluginId);
            else
                NoteUnavailable();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or ObjectDisposedException)
        {
            // Said once however long it goes on, whatever Debug logs says, or an admin whose plugins can't reach Monitor sees nothing.
            if (++_registerFailures == 1)
                MonitorLog.AlwaysWarning("Monitor couldn't offer its topics to other plugins, and keeps trying: " + exception.Message);
        }
    }

    // PluginSdk logs its own reason, such as PluginState being held by another process, only to the console, so the
    // server log says once that the topics aren't on. Once again after they were on and went.
    internal void NoteUnavailable()
    {
        if (++_checksUnavailable == UnavailableAfterChecks)
            MonitorLog.AlwaysWarning("Other plugins can't reach Monitor yet, because Magnetar's plugin services haven't started. On a standalone server they keep their state in Magnetar's PluginState folder, and the console says why they didn't start. Monitor keeps trying.");
    }

    /// <summary>Registers every topic on <paramref name="provider"/> as <paramref name="pluginId"/>, replacing any registered before.</summary>
    internal void Register(object provider, string pluginId)
    {
        Unregister();
        _topics.Listen();

        foreach (string topic in ApiTopics.Topics)
        {
            string name = topic;
            _handlers.Add(_services.Register(provider, pluginId, name, payload => Answer(name, payload)));
        }

        _registeredOn = provider;
        _checksUnavailable = 0;
        _registerFailures = 0;
    }

    // The handler starts on the game thread, so the work and the JSON go to the thread pool at once.
    private Task<byte[]> Answer(string topic, byte[]? payload)
    {
        CancellationToken token = _stopping.Token;
        return Task.Run(() => _topics.AnswerAsync(topic, payload, token), token);
    }

    private void Unregister()
    {
        _registeredOn = null;

        Exception? failure = null;

        // Each is off the list before it's asked to go, so one that fails isn't asked again, and keeps none of the others.
        while (_handlers.Count > 0)
        {
            IDisposable handler = _handlers[_handlers.Count - 1];
            _handlers.RemoveAt(_handlers.Count - 1);

            try
            {
                handler.Dispose();
            }
            catch (Exception exception)
            {
                failure ??= exception;
            }
        }

        if (failure != null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }

    /// <summary>Takes the topics off the channel for good. Throws what a provider throws, once all of them have been asked to go.</summary>
    public void Stop()
    {
        if (_stopped)
            return;

        _stopped = true;

        try
        {
            Unregister();
        }
        finally
        {
            _topics.StopListening();
            _stopping.Cancel();
        }
    }

    public void Dispose()
    {
        try
        {
            Stop();
        }
        finally
        {
            _stopping.Dispose();
        }
    }
}
