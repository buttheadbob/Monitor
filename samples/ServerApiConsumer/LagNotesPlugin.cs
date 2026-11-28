using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using PluginSdk.Commands;
using VRage.Plugins;

namespace LagNotes;

/// <summary>
/// A Magnetar plugin that uses Monitor when it's there and still works when it isn't. Four admin commands ask Monitor's
/// topics, and a poll hears of every run that finishes, in place of an event.
/// </summary>
public sealed class LagNotesPlugin : IPlugin
{
    // Monitor keeps the last 32 finished runs for this, so every 10 seconds misses none.
    private static readonly TimeSpan s_pollEvery = TimeSpan.FromSeconds(10);

    private readonly CancellationTokenSource _stopping = new();

    public void Init(object gameInstance)
    {
        ServerCommands.Register(Assembly.GetExecutingAssembly(), typeof(LagNotesCommands));
        _ = PollRunsAsync(_stopping.Token);
    }

    public void Update()
    {
        // Nothing to do each frame.
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }

    // Off the game thread. Nobody waits for this, so nothing may escape it. A missing Monitor is only a reply that says
    // so, a reply that fails is written to the log, and either way the poll carries on until the plugin unloads.
    private static async Task PollRunsAsync(CancellationToken stopping)
    {
        long cursor = 0L;

        while (!stopping.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(s_pollEvery, stopping).ConfigureAwait(false);

                MonitorMessageReply<MonitorRunsFinished> reply = await MonitorChannel.AskAsync<MonitorRunsFinished>(
                    "runs-finished", new MonitorRunsFinishedRequest { After = cursor }, stopping).ConfigureAwait(false);

                if (!reply.Ok || reply.Result == null)
                    continue;

                cursor = reply.Result.Cursor;

                foreach (MonitorRunFinished run in reply.Result.Runs)
                    Console.WriteLine("Monitor finished run " + run.RunId);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                // The plugin is unloading.
                return;
            }
            catch (Exception exception)
            {
                // A reply this plugin couldn't read, or anything else. The next poll tries again.
                Console.WriteLine("LagNotes couldn't ask Monitor for finished runs:");
                Console.WriteLine(exception);
            }
        }
    }
}
