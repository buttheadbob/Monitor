#nullable enable
using SenX.Monitor.Torch;

// What the shared services take from Microsoft.Extensions.Hosting, which net48 doesn't have. Shipping the
// real one would add assemblies that Torch's fixed binding redirects don't cover.
namespace Microsoft.Extensions.Hosting;

/// <summary>Says when the host is closing, so waits can end.</summary>
public interface IHostApplicationLifetime
{
    CancellationToken ApplicationStopping { get; }
}

/// <summary>Work that runs for as long as the plugin does, off the game thread.</summary>
public abstract class BackgroundService : IDisposable
{
    private static readonly TimeSpan s_restartAfter = TimeSpan.FromMinutes(1);

    private readonly CancellationTokenSource _stopping = new();
    private Task? _running;
    private bool _disposed;

    protected abstract Task ExecuteAsync(CancellationToken stoppingToken);

    /// <summary>Starts the work once. A stopped service stays stopped, because Torch restarts as a whole process.</summary>
    public void Start()
    {
        if (_running != null || _stopping.IsCancellationRequested)
            return;

        CancellationToken token = _stopping.Token;
        _running = Task.Run(() => RunAsync(token), token);
    }

    // The real host stops the whole application when one of these fails. Here that's Torch, so it says
    // so in the log and tries again, and history shows a gap rather than quietly ending for good.
    private async Task RunAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await ExecuteAsync(token).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                string name = GetType().Name;
                MonitorLogSink.Error(name, name + " failed, and starts again in a minute.", exception);
            }

            try
            {
                await Task.Delay(s_restartAfter, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static readonly TimeSpan s_mostStopWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Asks the work to stop and waits a moment for it, because it saves what is open as it ends, and this runs while Torch
    /// is closing. A work that is slow to end is let go after that.
    /// </summary>
    public void Stop()
    {
        Task? running = _running;

        if (!_disposed)
            _stopping.Cancel();

        _running = null;

        if (running == null)
            return;

        // Waits on the task's handle, so a task that ended by being cancelled or failing doesn't throw here: what it says is
        // logged where it happened.
        ((IAsyncResult)running).AsyncWaitHandle.WaitOne(s_mostStopWait);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || _disposed)
            return;

        Stop();
        _disposed = true;
        _stopping.Dispose();
    }
}
