using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Services;
using SenX.Monitor.Services;

namespace SenX.Monitor.Browser.Components;

/// <summary>
/// A tab that shows one answer from the worker side. It asks when what it asks for changes, such as another server or
/// range, and again for each <see cref="Tick"/>. The page draws for other reasons too, and those ask nothing,
/// unless the last try failed.
/// </summary>
public abstract class PageTab<TView> : ComponentBase, IDisposable
    where TView : class
{
    private readonly CancellationTokenSource _closing = new();
    private (object Request, int Tick)? _wanted;
    private string? _server;
    private int _range;
    private int _asked;

    // The question still on its way, or zero.
    private int _waiting;

    [Inject] protected IJSRuntime JS { get; set; } = default!;

    [Parameter, EditorRequired] public string ServerId { get; set; } = string.Empty;

    [Parameter, EditorRequired] public ReaderClock Zone { get; set; } = new();

    [Parameter] public int RangeMinutes { get; set; }

    [Parameter] public bool Live { get; set; } = true;

    /// <summary>Changes on each refresh that this tab takes part in.</summary>
    [Parameter] public int Tick { get; set; }

    /// <summary>The page's own notices, such as lag going on.</summary>
    [Parameter] public RenderFragment? Notices { get; set; }

    /// <summary>Cancelled when the tab closes.</summary>
    protected CancellationToken Closing { get; private set; }

    /// <summary>The latest answer, or null until the first one for this server is in.</summary>
    protected TView? View { get; private set; }

    /// <summary>True when the latest try failed. What was read before stays on show.</summary>
    protected bool Failed { get; private set; }

    /// <summary>One of <see cref="MonitorOperations"/>.</summary>
    protected abstract string Operation { get; }

    /// <summary>What to ask with: a record, so the same question is only asked once per tick.</summary>
    protected abstract object Request { get; }

    protected override void OnInitialized() => Closing = _closing.Token;

    protected override Task OnParametersSetAsync() => AskAsync();

    /// <summary>For a tab that keeps something for the server on show, which another server's page mustn't have.</summary>
    protected virtual void ServerChanged()
    {
    }

    /// <summary>For a tab with figures that cover the range, which mustn't stand under another one, even while that loads.</summary>
    protected virtual void RangeChanged()
    {
    }

    /// <summary>Called when an answer is in, before it's drawn.</summary>
    protected virtual Task ArrivedAsync(TView view) => Task.CompletedTask;

    /// <summary>Asks if there is anything new to ask. A tab calls it itself after changing what <see cref="Request"/> gives.</summary>
    protected async Task AskAsync()
    {
        // Another server's figures are never left on show under this one's name.
        if (_server != ServerId)
        {
            _server = ServerId;
            _range = RangeMinutes;
            View = null;
            Failed = false;
            ServerChanged();
        }
        else if (_range != RangeMinutes)
        {
            _range = RangeMinutes;
            RangeChanged();
        }

        (object Request, int Tick) wanted = (Request, Tick);

        if (_wanted is { } last && last.Request.Equals(wanted.Request))
        {
            // The same question is on its way. Asking again would make that answer too old, and where answers take longer
            // than a tick none would ever be shown.
            if (_waiting != 0 && _waiting == _asked)
                return;

            // The page draws every few seconds even with Live off, so one that failed is tried again whatever the tick.
            if (last.Tick == wanted.Tick && !Failed)
                return;
        }

        _wanted = wanted;
        int asked = ++_asked;
        _waiting = asked;

        try
        {
            TView view = await new MonitorClient(JS).AskAsync<TView>(Operation, wanted.Request, Closing);

            // A slower answer to an earlier question, such as for the server before, is dropped.
            if (asked != _asked)
                return;

            View = view;
            Failed = false;

            // A tab can read more for this answer, and the next one doesn't wait for that.
            _waiting = 0;
            await ArrivedAsync(view);
        }
        catch (OperationCanceledException)
        {
            // The tab closed.
        }
        catch (JSException)
        {
            if (asked == _asked)
                Failed = true;
        }
        finally
        {
            if (_waiting == asked)
                _waiting = 0;
        }
    }

    /// <summary>For a change that makes the answer on show one to another question. It shows as loading until the next is in.</summary>
    protected void Forget()
    {
        View = null;
        Failed = false;
    }

    /// <summary>Takes a newer answer that came with something else, such as a change. One still on its way is then too old.</summary>
    protected Task TakeAsync(TView view)
    {
        _asked++;
        View = view;
        Failed = false;
        return ArrivedAsync(view);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;

        _closing.Cancel();
        _closing.Dispose();
    }
}
