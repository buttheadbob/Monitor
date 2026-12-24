using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Services;
using SenX.Monitor.Components;

namespace SenX.Monitor.Browser.Components;

/// <summary>
/// A tab that measures a running server for a set time and then shows what it found. What it knows is the page's to keep,
/// so a reader can look at another tab or server meanwhile and find the result here after.
/// </summary>
public abstract class TimedTab<TMemory> : ComponentBase, IDisposable
    where TMemory : TimedMemory, new()
{
    private const int LookEveryMs = 1000;
    private const int MostFailedReads = 5;

    // An answer can cost the server a game frame, so one that keeps failing isn't asked at each refresh.
    private const int SecondsBetweenTries = 30;

    private readonly CancellationTokenSource _closing = new();
    private bool _away;

    [Inject] protected IJSRuntime JS { get; set; } = default!;

    [Parameter, EditorRequired] public string ServerId { get; set; } = string.Empty;

    [Parameter, EditorRequired] public PageMemory Memory { get; set; } = new();

    [Parameter] public PageRights Rights { get; set; } = new(false, false, false);

    /// <summary>False while the server is away.</summary>
    [Parameter] public bool Online { get; set; } = true;

    [Parameter] public RenderFragment? Notices { get; set; }

    /// <summary>What's known for the server on show.</summary>
    protected TMemory Now { get; private set; } = new();

    /// <summary>Cancelled when the tab closes.</summary>
    protected CancellationToken Closing { get; private set; }

    /// <summary>The server <see cref="Now"/> is for.</summary>
    protected string? LoadedServer { get; private set; }

    protected string Left
    {
        get
        {
            int left = Now.Until is { } until ? (int)Math.Ceiling((until - DateTime.UtcNow).TotalSeconds) : 0;
            return left > 0 ? PageText.Count(left) + " s" : "a moment";
        }
    }

    protected abstract TMemory MemoryOf(string server);

    /// <summary>Asks for the result, and keeps it if it's there. False while the timing still goes on.</summary>
    protected abstract Task<bool> ReadResultAsync(TMemory memory, string server);

    protected override void OnInitialized() => Closing = _closing.Token;

    /// <summary>Takes up what's known for the server on show. True when that's another server than before.</summary>
    protected bool TakeUp()
    {
        if (LoadedServer == ServerId)
            return false;

        LoadedServer = ServerId;
        Now = MemoryOf(ServerId);

        // One this page began before, on this tab or another copy of it.
        if (Now.Busy)
            _ = FollowAsync(Now, ServerId);

        return true;
    }

    /// <summary>
    /// True when the server didn't answer before and it's time to ask again: at once when it's back or another one is on show,
    /// and otherwise after a while, because a server that just came back can fail to answer too.
    /// </summary>
    protected bool ShouldAskAgain(bool other)
    {
        bool back = _away && Online;
        _away = !Online;
        return Online && !Now.Busy && Now.Unanswered is { } failed && (other || back || (DateTime.UtcNow - failed).TotalSeconds >= SecondsBetweenTries);
    }

    /// <summary>Asks again for a result that couldn't be read. False when there's none to ask for.</summary>
    protected bool ReadAgain()
    {
        if (!Now.ResultLeft)
            return false;

        Now.ResultLeft = false;
        Now.Unanswered = null;
        Now.Message = null;
        Now.FailedReads = 0;
        Now.Until = DateTime.UtcNow;
        _ = FollowAsync(Now, ServerId);
        return true;
    }

    /// <summary>Gives up on a result for now. It's asked for again later, as the server may still have it.</summary>
    protected static void LeaveResult(TMemory memory, string message)
    {
        memory.Message = message;
        memory.ResultLeft = true;
        memory.Unanswered = DateTime.UtcNow;
    }

    protected ValueTask<TAnswer> AskAsync<TAnswer>(string operation, object request, CancellationToken cancellationToken) =>
        new MonitorClient(JS).AskAsync<TAnswer>(operation, request, cancellationToken);

    /// <summary>Begins a timing and waits for its result. False when it didn't begin, and the message says why.</summary>
    protected async Task<bool> BeginAsync(string operation, object request)
    {
        TMemory memory = Now;
        string server = ServerId;

        if (memory.Busy)
            return false;

        memory.Starting = true;
        memory.ResultLeft = false;
        memory.Unanswered = null;
        memory.Message = null;

        try
        {
            // Not tied to this tab: the server may begin even if the reader leaves, and the page has to know it did.
            LiveStarted started = await AskAsync<LiveStarted>(operation, request, CancellationToken.None);

            if (!started.Started)
            {
                memory.Unanswered = started.Offline ? DateTime.UtcNow : null;
                memory.Message = started.Problem;
                return false;
            }

            memory.FailedReads = 0;
            memory.Until = DateTime.UtcNow.AddSeconds(started.Seconds);
        }
        catch (JSException problem)
        {
            memory.Message = MonitorClient.NotStarted("That didn't work.", "It may have started.", problem);
            return false;
        }
        catch (OperationCanceledException)
        {
            // The browser is closing the page.
            return false;
        }
        finally
        {
            memory.Starting = false;
        }

        await FollowAsync(memory, server);
        return true;
    }

    /// <summary>Counts down while a server measures, then gets the result, whichever server is on show meanwhile. One tab follows each at a time.</summary>
    protected async Task FollowAsync(TMemory memory, string server)
    {
        CancellationToken closing = Closing;

        if (closing.IsCancellationRequested || memory.FollowedBy is { IsCancellationRequested: false })
            return;

        memory.FollowedBy = closing;

        try
        {
            while (memory.Busy)
            {
                await Task.Delay(LookEveryMs, closing);
                StateHasChanged();

                if (memory.Until is not { } until || DateTime.UtcNow < until)
                    continue;

                try
                {
                    if (await ReadResultAsync(memory, server))
                        memory.Until = null;
                }
                catch (JSException) when (TryAgain(memory))
                {
                    // Lag is what these look for, and it can cost an answer.
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The tab closed. The server finishes by itself, and the tab asks for the result when it opens again.
            return;
        }
        catch (JSException problem)
        {
            LeaveResult(memory, "The result couldn't be read. " + MonitorClient.Reason(problem));
            memory.Until = null;
        }
        finally
        {
            if (memory.FollowedBy == closing)
                memory.FollowedBy = null;
        }

        StateHasChanged();
    }

    /// <summary>For a result that couldn't be read. True while it's worth another try.</summary>
    protected static bool TryAgain(TMemory memory) => ++memory.FailedReads < MostFailedReads;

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
