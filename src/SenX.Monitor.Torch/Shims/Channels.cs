#nullable enable
using System.Runtime.CompilerServices;

// What the shared services take from System.Threading.Channels: a bounded queue with one reader that drops
// its oldest entry when full. await foreach only needs the right shape, so no extra assembly is involved.
namespace System.Threading.Channels;

internal enum BoundedChannelFullMode
{
    DropOldest,
}

internal sealed class BoundedChannelOptions(int capacity)
{
    public int Capacity { get; } = capacity;

    public BoundedChannelFullMode FullMode { get; set; }

    public bool SingleReader { get; set; }

    public bool SingleWriter { get; set; }
}

internal static class Channel
{
    public static Channel<T> CreateBounded<T>(BoundedChannelOptions options) => new(options.Capacity);
}

internal sealed class Channel<T>(int capacity)
{
    private readonly Queue<T> _items = new();

    // The one reader's wait while the queue is empty, if it's waiting. Guarded by the queue's lock.
    private TaskCompletionSource<bool>? _waiting;

    public ChannelWriter<T> Writer => new(this);

    public ChannelReader<T> Reader => new(this);

    internal bool Add(T item)
    {
        TaskCompletionSource<bool>? wake;

        lock (_items)
        {
            if (_items.Count >= capacity)
                _items.Dequeue();

            _items.Enqueue(item);
            wake = _waiting;
            _waiting = null;
        }

        wake?.TrySetResult(true);
        return true;
    }

    internal async Task<T> TakeAsync(CancellationToken token)
    {
        while (true)
        {
            TaskCompletionSource<bool> waiting;

            lock (_items)
            {
                if (_items.Count > 0)
                    return _items.Dequeue();

                waiting = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiting = waiting;
            }

            using (token.Register(() => waiting.TrySetCanceled(token)))
                await waiting.Task.ConfigureAwait(false);
        }
    }
}

internal readonly struct ChannelWriter<T>(Channel<T> channel)
{
    public bool TryWrite(T item) => channel.Add(item);
}

internal readonly struct ChannelReader<T>(Channel<T> channel)
{
    public ChannelItems<T> ReadAllAsync(CancellationToken token = default) => new(channel, token);
}

/// <summary>Runs until the token is cancelled, which ends the loop with an exception, as the real one does.</summary>
internal readonly struct ChannelItems<T>(Channel<T> channel, CancellationToken token)
{
    public ChannelItems<T> ConfigureAwait(bool continueOnCapturedContext) => this;

    public ChannelEnumerator<T> GetAsyncEnumerator() => new(channel, token);
}

internal sealed class ChannelEnumerator<T>(Channel<T> channel, CancellationToken token)
{
    public T Current { get; private set; } = default!;

    public ConfiguredTaskAwaitable<bool> MoveNextAsync() => Next().ConfigureAwait(false);

    private async Task<bool> Next()
    {
        Current = await channel.TakeAsync(token).ConfigureAwait(false);
        return true;
    }
}
