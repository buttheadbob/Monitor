using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace SenX.Monitor.Torch.Tests;

public class ChannelTests
{
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_waiting_reader_wakes_when_an_item_is_added()
    {
        var channel = new Channel<int>(4);
        Task<int> taken = channel.TakeAsync(CancellationToken.None);

        Assert.False(taken.IsCompleted);
        channel.Add(7);

        Assert.Same(taken, await Task.WhenAny(taken, Task.Delay(s_wait)));
        Assert.Equal(7, await taken);
    }

    [Fact]
    public async Task A_full_channel_drops_its_oldest_item()
    {
        var channel = new Channel<int>(2);
        channel.Add(1);
        channel.Add(2);
        channel.Add(3);

        Assert.Equal(2, await channel.TakeAsync(CancellationToken.None));
        Assert.Equal(3, await channel.TakeAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Cancelling_ends_a_wait_and_the_next_reader_still_gets_items()
    {
        var channel = new Channel<int>(2);

        using (var cancel = new CancellationTokenSource())
        {
            Task<int> taken = channel.TakeAsync(cancel.Token);
            cancel.Cancel();

            OperationCanceledException? cancelled = null;

            try
            {
                await taken;
            }
            catch (OperationCanceledException exception)
            {
                cancelled = exception;
            }

            Assert.NotNull(cancelled);
        }

        channel.Add(5);
        Assert.Equal(5, await channel.TakeAsync(CancellationToken.None));
    }
}

public class BackgroundServiceTests
{
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Start_runs_the_work_once_and_Stop_cancels_it()
    {
        using var service = new WaitingService();

        Task started = service.Started.Task;
        Task ended = service.Ended.Task;

        service.Start();
        service.Start();

        Assert.Same(started, await Task.WhenAny(started, Task.Delay(s_wait)));

        service.Stop();
        Assert.Same(ended, await Task.WhenAny(ended, Task.Delay(s_wait)));
        Assert.Equal(1, service.Runs);
    }

    [Fact]
    public void A_stopped_service_stays_stopped()
    {
        using var service = new WaitingService();

        service.Stop();
        service.Start();

        Assert.Equal(0, service.Runs);
    }

    private sealed class WaitingService : BackgroundService
    {
        private int _runs;

        public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<bool> Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Runs => Volatile.Read(ref _runs);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            Interlocked.Increment(ref _runs);
            Started.TrySetResult(true);

            try
            {
                await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
            }
            finally
            {
                Ended.TrySetResult(true);
            }
        }
    }
}

public class ReplyCountTests
{
    [Fact]
    public void Waiting_ends_at_the_next_reply_or_when_the_time_is_up()
    {
        var replies = new ReplyCount();
        replies.Add();
        int seen = replies.Count;

        Assert.False(replies.WaitPast(seen, 50));

        // The reply comes once the wait has begun, so only the reply can end it. After saying it's about to wait, this
        // thread blocks nowhere else, so the first time it's seen blocked it is waiting for the reply.
        Thread waiter = Thread.CurrentThread;
        using var aboutToWait = new ManualResetEventSlim(false);
        var later = new Thread(() =>
        {
            aboutToWait.Wait(10000);
            SpinWait.SpinUntil(() => waiter.ThreadState.HasFlag(System.Threading.ThreadState.WaitSleepJoin), 10000);
            replies.Add();
        });

        later.Start();
        aboutToWait.Set();
        Assert.True(replies.WaitPast(seen, 10000));
        later.Join();

        // Replies that already came count without waiting.
        Assert.True(replies.WaitPast(0, 0));
    }
}
