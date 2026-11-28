using System;
using System.Diagnostics;
using System.Threading;
using SenX.Monitor.Core;
using Xunit;

namespace SenX.Monitor.Core.Tests;

/// <summary>The Advanced "Not running" measurement: the game thread's wall time in a frame's busy part, less its own CPU time.</summary>
public sealed class ThreadCpuTests : IDisposable
{
    private long _cpu;
    private int _reads;

    public ThreadCpuTests()
    {
        TestSetup.Reset();
        ThreadCpu.Enabled = false;
        ThreadCpu.Reader = ReadCpu;
        ThreadCpu.SetQueueWaitShare(-1d);
        FrameEngine.Start();
        FrameEngine.SecondElapsed = null;
        FrameEngine.CommitSecondNow();
    }

    public void Dispose()
    {
        ThreadCpu.Enabled = false;
        ThreadCpu.Reader = null;
        ThreadCpu.SetQueueWaitShare(-1d);
    }

    private long ReadCpu()
    {
        _reads++;
        return _cpu;
    }

    private static long Raw(long units) => (long)(units * (double)Stopwatch.Frequency / Clock.UnitsPerSecond);

    private static FrameRecord LastFrame()
    {
        FrameRecord record = default;
        Assert.True(FrameEngine.Flight.TryCopy(FrameEngine.Flight.Head - 1, out record));
        return record;
    }

    // A frame whose busy part lasts about busyMs, in which the thread's own CPU time grows by cpuUnits.
    private void Frame(int busyMs, long cpuUnits)
    {
        FrameEngine.OnFrameStart();
        long start = Clock.Now();
        TreeCounters.Add(Scope.Components, 1L);
        Waits.ForMilliseconds(busyMs);
        _cpu += Raw(cpuUnits);
        FrameEngine.OnFrameEnd(start);
    }

    [Fact]
    public void Off_by_default_nothing_is_read_or_recorded()
    {
        Frame(2, 0L);

        FrameRecord record = LastFrame();
        Assert.Equal(0, _reads);
        Assert.Equal(0U, record.ScopeUnits[Scope.NotRunning]);
        Assert.Equal(FrameFlags.None, record.Flags & FrameFlags.NotRunningMeasured);
    }

    [Fact]
    public void On_the_busy_part_less_the_thread_s_cpu_time_is_not_running()
    {
        ThreadCpu.Enabled = true;

        // Asleep for most of the frame, the way a thread that was switched out or waiting looks.
        Frame(20, 10_000L);

        FrameRecord record = LastFrame();
        Assert.Equal(2, _reads);
        Assert.Equal(FrameFlags.NotRunningMeasured, record.Flags & FrameFlags.NotRunningMeasured);
        Assert.InRange(record.ScopeUnits[Scope.NotRunning], record.BusyUnits - 10_100U, record.BusyUnits - 9_900U);
    }

    [Fact]
    public void A_thread_that_ran_the_whole_frame_was_not_held_up()
    {
        ThreadCpu.Enabled = true;

        Frame(2, 1_000_000L);

        FrameRecord record = LastFrame();
        Assert.Equal(FrameFlags.NotRunningMeasured, record.Flags & FrameFlags.NotRunningMeasured);
        Assert.Equal(0U, record.ScopeUnits[Scope.NotRunning]);
    }

    [Fact]
    public void A_failing_reader_turns_the_setting_off_and_the_frame_still_counts()
    {
        ThreadCpu.Enabled = true;
        ThreadCpu.Reader = () => throw new InvalidOperationException("no clock");
        ulong before = FrameEngine.Frame;

        Frame(1, 0L);

        Assert.False(ThreadCpu.Enabled);
        Assert.Equal(before + 1UL, FrameEngine.Frame);
        Assert.Equal(FrameFlags.None, LastFrame().Flags & FrameFlags.NotRunningMeasured);
    }

    [Fact]
    public void A_reader_with_no_answer_measures_nothing()
    {
        ThreadCpu.Enabled = true;
        ThreadCpu.Reader = () => -1L;

        Frame(1, 0L);

        Assert.True(ThreadCpu.Enabled);
        Assert.Equal(FrameFlags.None, LastFrame().Flags & FrameFlags.NotRunningMeasured);
    }

    [Fact]
    public void A_second_says_it_was_measured()
    {
        ThreadCpu.Enabled = true;
        Frame(2, 0L);
        FrameEngine.CommitSecondNow();

        Assert.True(FrameEngine.TryReadLatest(out RollupRecord row));
        Assert.Equal(RollupFlags.NotRunningMeasured, row.Flags & RollupFlags.NotRunningMeasured);
        Assert.True(row.ScopeUnits[Scope.NotRunning] > 0U);
    }

    [Fact]
    public void A_second_with_the_setting_off_says_nothing_was_measured()
    {
        Frame(2, 0L);
        FrameEngine.CommitSecondNow();

        Assert.True(FrameEngine.TryReadLatest(out RollupRecord row));
        Assert.Equal(RollupFlags.None, row.Flags & (RollupFlags.NotRunningMeasured | RollupFlags.QueueWaitMeasured));
    }

    [Fact]
    public void A_second_takes_its_share_of_the_wait_for_a_core()
    {
        ThreadCpu.Enabled = true;
        ThreadCpu.SetQueueWaitShare(0.01d);

        // Not running reads high here, as no CPU time is added, so the share of the second is what's left.
        Frame(5, 0L);
        FrameEngine.CommitSecondNow();

        Assert.True(FrameEngine.TryReadLatest(out RollupRecord row));
        Assert.Equal(RollupFlags.QueueWaitMeasured, row.Flags & RollupFlags.QueueWaitMeasured);
        Assert.True(row.ScopeUnits[Scope.WaitingForCore] < row.ScopeUnits[Scope.NotRunning]);
        Assert.InRange(row.ScopeUnits[Scope.WaitingForCore], (uint)(row.WindowUnits * 0.01d) - 1U, (uint)(row.WindowUnits * 0.01d) + 1U);
    }

    [Fact]
    public void Waiting_for_a_core_is_never_more_than_the_not_running_it_s_part_of()
    {
        // The share covers the whole second, between frames too. Of the busy part's not-running time it can be no more.
        ThreadCpu.Enabled = true;
        ThreadCpu.SetQueueWaitShare(1d);

        Frame(2, Raw(1_000L));
        Waits.ForMilliseconds(20);
        FrameEngine.CommitSecondNow();

        Assert.True(FrameEngine.TryReadLatest(out RollupRecord row));
        Assert.Equal(RollupFlags.QueueWaitMeasured, row.Flags & RollupFlags.QueueWaitMeasured);
        Assert.Equal(row.ScopeUnits[Scope.NotRunning], row.ScopeUnits[Scope.WaitingForCore]);
    }


    [Fact]
    public void Where_the_system_gives_no_wait_for_a_core_the_second_says_so()
    {
        ThreadCpu.Enabled = true;
        ThreadCpu.SetQueueWaitShare(-1d);

        Frame(1, 0L);
        FrameEngine.CommitSecondNow();
        Frame(1, 0L);
        FrameEngine.CommitSecondNow();

        Assert.True(FrameEngine.TryReadLatest(out RollupRecord row));
        Assert.Equal(RollupFlags.NotRunningMeasured, row.Flags & RollupFlags.NotRunningMeasured);
        Assert.Equal(RollupFlags.None, row.Flags & RollupFlags.QueueWaitMeasured);
        Assert.Equal(0U, row.ScopeUnits[Scope.WaitingForCore]);
    }

    [Fact]
    public void A_run_counts_the_frames_that_measured_it()
    {
        var result = new CaptureResult();
        FrameRecord measured = default;
        measured.Flags = FrameFlags.Simulated | FrameFlags.NotRunningMeasured;
        measured.ScopeUnits[Scope.NotRunning] = 500U;
        FrameRecord plain = default;
        plain.Flags = FrameFlags.Simulated;

        result.AddFrame(ref measured, simulated: true);
        result.AddFrame(ref plain, simulated: true);

        Assert.Equal(1L, result.NotRunningFrames);
        Assert.Equal(500L, result.ScopeUnits(Scope.NotRunning));
    }

    [Fact]
    public void A_run_s_not_running_per_frame_covers_only_the_frames_that_measured_it()
    {
        // Turned on part way through: one frame measured 500, one simulated frame measured nothing, and a frame that
        // simulated nothing doesn't count, as for every other per-frame figure.
        var result = new CaptureResult();
        FrameRecord measured = default;
        measured.Flags = FrameFlags.Simulated | FrameFlags.NotRunningMeasured;
        measured.ScopeUnits[Scope.NotRunning] = 500U;
        FrameRecord plain = default;
        plain.Flags = FrameFlags.Simulated;
        FrameRecord idle = default;
        idle.Flags = FrameFlags.NotRunningMeasured;
        idle.ScopeUnits[Scope.NotRunning] = 9000U;

        result.AddFrame(ref measured, simulated: true);
        result.AddFrame(ref plain, simulated: true);
        result.AddFrame(ref idle, simulated: false);

        Assert.Equal(1L, result.NotRunningFrames);
        Assert.Equal(500d, result.NotRunningPerFrame);
    }

    [Fact]
    public void The_next_run_doesn_t_claim_not_running_was_measured()
    {
        var result = new CaptureResult();
        FrameRecord measured = default;
        measured.Flags = FrameFlags.Simulated | FrameFlags.NotRunningMeasured;
        measured.ScopeUnits[Scope.NotRunning] = 500U;
        result.AddFrame(ref measured, simulated: true);

        result.Reset();

        Assert.Equal(0L, result.NotRunningFrames);
        Assert.Equal(0d, result.NotRunningPerFrame);
    }

    [Fact]
    public void Measuring_allocates_nothing()
    {
        ThreadCpu.Enabled = true;

        long bytes = Allocation.Measure(() =>
        {
            for (int i = 0; i < 200; i++)
            {
                FrameEngine.OnFrameStart();
                long start = Clock.Now();
                TreeCounters.Add(Scope.Components, 1L);
                FrameEngine.OnFrameEnd(start);
            }
        });

        Assert.Equal(0L, bytes);
    }
}
