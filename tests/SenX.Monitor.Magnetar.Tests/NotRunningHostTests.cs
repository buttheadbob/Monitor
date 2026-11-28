using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Native;
using SenX.Monitor.Magnetar.Reporting;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>The host side of the Advanced "Not running" measurement: the OS readers' arithmetic, and the chat switch.</summary>
public class NotRunningHostTests
{
    private static readonly string[] NotRunningOn = ["notrunning", "on"];
    private static readonly string[] AllocsOn = ["allocs", "on"];

    [Theory]
    [InlineData("123456789 4500000 77\n", 1_000_000_000L, 4_500_000L)]
    [InlineData("1 2000000 3", 10_000_000L, 20_000L)]
    public void Linux_reads_the_wait_for_a_core_from_schedstat(string schedstat, long frequency, long ticks)
    {
        Assert.Equal(ticks, ThreadCpuHost.QueueWaitTicks(schedstat, frequency));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1 two 3")]
    [InlineData("1 -5 3")]
    public void A_schedstat_line_that_can_t_be_read_gives_no_wait(string schedstat)
    {
        Assert.True(ThreadCpuHost.QueueWaitTicks(schedstat, 10_000_000L) < 0L);
    }

    [Fact]
    public void Linux_nanoseconds_become_clock_ticks_on_either_clock()
    {
        Assert.Equal(1_500L, ThreadCpuHost.NanosecondsToTicks(1_500L, 1_000_000_000L));
        Assert.Equal(15L, ThreadCpuHost.NanosecondsToTicks(1_500L, 10_000_000L));
    }

    [Fact]
    public void Windows_cycles_become_clock_ticks_by_the_measured_ratio()
    {
        Assert.Equal(1_000L, ThreadCpuHost.CyclesToTicks(300_000L, 300d));
        Assert.True(ThreadCpuHost.CyclesToTicks(-1L, 300d) < 0L);
        Assert.True(ThreadCpuHost.CyclesToTicks(5L, 0d) < 0L);
    }

    [Fact]
    public void This_system_s_thread_cpu_time_only_grows_while_the_thread_works()
    {
        long before = OsTrace.IsWindows ? OsTrace.ThreadCycles() : OsTrace.ThreadCpuNanoseconds();
        Thread.SpinWait(5_000_000);
        long after = OsTrace.IsWindows ? OsTrace.ThreadCycles() : OsTrace.ThreadCpuNanoseconds();

        Assert.True(before >= 0L);
        Assert.True(after > before);
    }

    [Theory]
    [InlineData("on", true)]
    [InlineData("ON", true)]
    [InlineData("off", false)]
    public void The_chat_switch_turns_it_on_and_off(string word, bool on)
    {
        ThreadCpu.Enabled = !on;
        Func<long>? reader = ThreadCpu.Reader;
        ThreadCpu.Reader = () => 0L;

        try
        {
            string reply = AdminActions.Advanced(new[] { "notrunning", word });

            Assert.Equal(on, ThreadCpu.Enabled);
            Assert.Equal(on ? AdminActions.NotRunningOnReply : "Not running is off.", reply);
            Assert.Equal(on, IncidentService.Settings.NotRunning);
        }
        finally
        {
            ThreadCpu.Reader = reader;
            IncidentService.SetNotRunning(false);
        }
    }

    [Fact]
    public void The_server_says_when_Not_running_can_t_be_measured()
    {
        Func<long>? reader = ThreadCpu.Reader;

        try
        {
            ThreadCpu.Reader = null;
            Assert.True(Worker.ReadRuntimeInfo().NotRunningUnavailable);

            ThreadCpu.Reader = () => 0L;
            Assert.False(Worker.ReadRuntimeInfo().NotRunningUnavailable);
        }
        finally
        {
            ThreadCpu.Reader = reader;
        }
    }

    [Fact]
    public void Turning_it_on_says_it_counts_the_game_thread_off_its_core_for_any_reason()
    {
        string reply = AdminActions.NotRunningOnReply;

        Assert.StartsWith("Not running is on until the server restarts, or until Quasar sends its settings again. ", reply, StringComparison.Ordinal);
        Assert.Contains("off its core for any reason: waiting on its own worker threads, locks, disk or garbage collection, or the machine being busy.", reply, StringComparison.Ordinal);
        const string linuxNote = "On Linux, Waiting for a core is the part where the machine was busy.";

        if (OsTrace.IsLinux)
            Assert.Contains(linuxNote, reply, StringComparison.Ordinal);
        else
            Assert.DoesNotContain(linuxNote, reply, StringComparison.Ordinal);

        Assert.DoesNotContain("no CPU core", reply, StringComparison.Ordinal);
    }

    [Fact]
    public void Where_nothing_can_read_the_game_thread_s_cpu_time_it_says_so_and_stays_off()
    {
        Func<long>? reader = ThreadCpu.Reader;
        ThreadCpu.Reader = null;
        ThreadCpu.Enabled = false;

        try
        {
            Assert.Equal(AdminActions.NotRunningUnavailable, AdminActions.Advanced(NotRunningOn));
            Assert.False(ThreadCpu.Enabled);
            Assert.False(IncidentService.Settings.NotRunning);
            Assert.StartsWith("Not running: not available. Who allocates:", AdminActions.Advanced(Array.Empty<string>()), StringComparison.Ordinal);
        }
        finally
        {
            ThreadCpu.Reader = reader;
            IncidentService.SetNotRunning(false);
        }
    }

    [Fact]
    public void The_wait_for_a_core_is_a_share_of_the_time_between_two_readings()
    {
        Assert.Equal(0.25d, ThreadCpuHost.QueueWaitShare(1_000L, 10_000L, 3_000L, 18_000L), 6);
        Assert.Equal(1d, ThreadCpuHost.QueueWaitShare(0L, 0L, 50L, 10L));
        Assert.True(ThreadCpuHost.QueueWaitShare(-1L, 0L, 3_000L, 18_000L) < 0d);
        Assert.True(ThreadCpuHost.QueueWaitShare(5_000L, 0L, 3_000L, 18_000L) < 0d);
        Assert.True(ThreadCpuHost.QueueWaitShare(1_000L, 18_000L, 3_000L, 18_000L) < 0d);
    }

    [Fact]
    public void Time_with_not_running_off_is_never_charged_to_the_first_second_after()
    {
        // The running total grows by a lot while it's off. Turned on again, the first reading has nothing to compare to,
        // so it gives no share, and only the next gives the share of the second between them.
        Func<string, string> before = ThreadCpuHost.ReadFile;
        using var timer = new Timer(_ => { }, null, Timeout.Infinite, Timeout.Infinite);
        long waited = 0L;
        ThreadCpuHost.ReadFile = _ => "1 " + waited.ToString(System.Globalization.CultureInfo.InvariantCulture) + " 3";

        try
        {
            ThreadCpuHost.UseQueueWaitForTests("/proc/self/task/1/schedstat", timer);
            ThreadCpu.Enabled = true;
            ThreadCpuHost.ReadQueueWait(null);

            ThreadCpu.Enabled = false;
            ThreadCpuHost.ReadQueueWait(null);
            Assert.True(ThreadCpu.QueueWaitShare < 0d);

            waited = 3_600_000_000_000L;
            ThreadCpu.Enabled = true;
            ThreadCpuHost.ReadQueueWait(null);
            Assert.True(ThreadCpu.QueueWaitShare < 0d);

            Waits.ForMilliseconds(20);
            ThreadCpuHost.ReadQueueWait(null);
            Assert.Equal(0d, ThreadCpu.QueueWaitShare);
        }
        finally
        {
            ThreadCpuHost.ReadFile = before;
            ThreadCpuHost.UseQueueWaitForTests(null, null);
            ThreadCpu.Enabled = false;
        }
    }

    [Fact]
    public void With_no_words_the_chat_switch_says_what_is_on()
    {
        ThreadCpu.Enabled = false;
        Allocations.Enabled = false;
        Func<long>? reader = ThreadCpu.Reader;
        ThreadCpu.Reader = () => 0L;

        try
        {
            Assert.StartsWith("Not running: off. Who allocates: off. Use !monitor advanced", AdminActions.Advanced(Array.Empty<string>()), StringComparison.Ordinal);
        }
        finally
        {
            ThreadCpu.Reader = reader;
        }
    }

    [Theory]
    [InlineData("notrunning")]
    [InlineData("allocs")]
    [InlineData("notrunning", "maybe")]
    [InlineData("allocs", "maybe")]
    [InlineData("everything", "on")]
    public void A_wrong_chat_switch_says_how_to_use_it_and_changes_nothing(params string[] words)
    {
        ThreadCpu.Enabled = false;
        Allocations.Enabled = false;

        Assert.Equal("Use !monitor advanced notrunning on or off, or !monitor advanced allocs on or off.", AdminActions.Advanced(words));
        Assert.False(ThreadCpu.Enabled);
        Assert.False(Allocations.Enabled);
    }

    [Theory]
    [InlineData("on", true)]
    [InlineData("Off", false)]
    public void The_allocs_switch_turns_who_allocates_on_and_off_and_leaves_not_running_alone(string word, bool on)
    {
        ThreadCpu.Enabled = false;
        Allocations.Enabled = !on;

        try
        {
            string reply = AdminActions.Advanced(new[] { "allocs", word });

            Assert.Equal(on, Allocations.Enabled);
            Assert.False(ThreadCpu.Enabled);
            Assert.Equal(on ? "Who allocates is on until the server restarts, or until Quasar sends its settings again. See it with !monitor top allocs, or add --alloc to a run." : "Who allocates is off.", reply);
            Assert.Equal(on, IncidentService.Settings.Allocations);
        }
        finally
        {
            IncidentService.SetAllocations(false);
        }
    }

    [Fact]
    public void Turning_watching_on_or_off_keeps_what_the_advanced_switches_set()
    {
        Func<long>? reader = ThreadCpu.Reader;
        ThreadCpu.Reader = () => 0L;

        try
        {
            AdminActions.Advanced(NotRunningOn);
            AdminActions.Advanced(AllocsOn);

            AdminActions.Watch(false);
            Assert.True(ThreadCpu.Enabled);
            Assert.True(Allocations.Enabled);

            AdminActions.Watch(true);
            Assert.True(ThreadCpu.Enabled);
            Assert.True(Allocations.Enabled);
        }
        finally
        {
            ThreadCpu.Reader = reader;
            IncidentService.SetNotRunning(false);
            IncidentService.SetAllocations(false);
            IncidentService.SetEnabled(true);
        }
    }

    [Fact]
    public void A_start_that_fails_leaves_no_reader_and_monitor_carries_on()
    {
        ThreadCpu.Reader = () => 1L;

        bool started = ThreadCpuHost.TryStart(() => throw new DllNotFoundException("libc"));

        Assert.False(started);
        Assert.Null(ThreadCpu.Reader);
        Assert.True(ThreadCpu.QueueWaitShare < 0d);
    }

    [Theory]
    [InlineData(Architecture.X64, true)]
    [InlineData(Architecture.Arm64, false)]
    [InlineData(Architecture.X86, false)]
    [InlineData(Architecture.Arm, false)]
    public void Linux_readers_are_only_set_up_on_x64_where_the_thread_id_call_is_right(Architecture architecture, bool fits)
    {
        Assert.Equal(fits, ThreadCpuHost.LinuxReadersFit(architecture));
    }

    [Fact]
    public void Any_failure_reading_schedstat_stops_the_timer_and_leaves_the_wait_not_available()
    {
        Func<string, string> before = ThreadCpuHost.ReadFile;
        using var timer = new Timer(_ => { }, null, Timeout.Infinite, Timeout.Infinite);
        int reads = 0;
        ThreadCpuHost.ReadFile = _ =>
        {
            reads++;
            throw new InvalidOperationException("Something odd.");
        };

        try
        {
            ThreadCpu.Enabled = true;
            ThreadCpu.SetQueueWaitShare(0.5d);
            ThreadCpuHost.UseQueueWaitForTests("/proc/self/task/1/schedstat", timer);

            ThreadCpuHost.ReadQueueWait(null);
            ThreadCpuHost.ReadQueueWait(null);

            Assert.Equal(1, reads);
            Assert.False(ThreadCpuHost.QueueWaitRunning);
            Assert.True(ThreadCpu.QueueWaitShare < 0d);
        }
        finally
        {
            ThreadCpuHost.ReadFile = before;
            ThreadCpuHost.UseQueueWaitForTests(null, null);
            ThreadCpu.Enabled = false;
        }
    }

    [Fact]
    public void A_kernel_without_schedstat_stops_the_timer_too()
    {
        Func<string, string> before = ThreadCpuHost.ReadFile;
        using var timer = new Timer(_ => { }, null, Timeout.Infinite, Timeout.Infinite);
        ThreadCpuHost.ReadFile = _ => throw new FileNotFoundException();

        try
        {
            ThreadCpu.Enabled = true;
            ThreadCpuHost.UseQueueWaitForTests("/proc/self/task/1/schedstat", timer);

            ThreadCpuHost.ReadQueueWait(null);

            Assert.False(ThreadCpuHost.QueueWaitRunning);
            Assert.True(ThreadCpu.QueueWaitShare < 0d);
        }
        finally
        {
            ThreadCpuHost.ReadFile = before;
            ThreadCpuHost.UseQueueWaitForTests(null, null);
            ThreadCpu.Enabled = false;
        }
    }

    [Fact]
    public void With_not_running_off_the_timer_reads_nothing()
    {
        Func<string, string> before = ThreadCpuHost.ReadFile;
        using var timer = new Timer(_ => { }, null, Timeout.Infinite, Timeout.Infinite);
        int reads = 0;
        ThreadCpuHost.ReadFile = _ =>
        {
            reads++;
            return "1 2 3";
        };

        try
        {
            ThreadCpu.Enabled = false;
            ThreadCpuHost.UseQueueWaitForTests("/proc/self/task/1/schedstat", timer);

            ThreadCpuHost.ReadQueueWait(null);
            Assert.Equal(0, reads);

            ThreadCpu.Enabled = true;
            ThreadCpuHost.ReadQueueWait(null);
            Assert.Equal(1, reads);
            Assert.True(ThreadCpuHost.QueueWaitRunning);
        }
        finally
        {
            ThreadCpuHost.ReadFile = before;
            ThreadCpuHost.UseQueueWaitForTests(null, null);
            ThreadCpu.Enabled = false;
        }
    }

    [Fact]
    public void Who_allocates_can_t_be_turned_on_where_the_runtime_can_t_count_a_thread_s_bytes()
    {
        // Asking first binds the runtime's reader, so it can be put back after.
        Assert.True(GcProbe.CanReadThreadAllocation);
        Allocations.Enabled = false;
        Func<long>? before = GcProbe.UseReaderForTests(null);

        try
        {
            Assert.Equal("Who allocates isn't available on this server's .NET version.", AdminActions.Advanced(AllocsOn));
            Assert.False(Allocations.Enabled);
            Assert.False(IncidentService.Settings.Allocations);

            // A setting from Quasar can't turn it on either.
            Allocations.Enabled = true;
            Assert.False(Allocations.Enabled);

            Assert.Contains("Who allocates: not available.", AdminActions.Advanced(Array.Empty<string>()), StringComparison.Ordinal);
            Assert.True(Worker.ReadRuntimeInfo().AllocationsUnavailable);
        }
        finally
        {
            GcProbe.UseReaderForTests(before);
            IncidentService.SetAllocations(false);
        }

        Assert.False(Worker.ReadRuntimeInfo().AllocationsUnavailable);
    }

    [Fact]
    public void A_reader_that_never_counts_is_not_taken()
    {
        Assert.True(GcProbe.CanReadThreadAllocation);
        Assert.False(GcProbe.Counts(() => 0L));
        Assert.False(GcProbe.Counts(() => throw new PlatformNotSupportedException()));
        Assert.True(GcProbe.Counts(GcProbe.AllocatedOnThread));
    }

    [Fact]
    public void Windows_calibration_that_gets_no_ratio_says_so_in_the_log_and_leaves_no_reader()
    {
        Func<long>? reader = ThreadCpu.Reader;
        ThreadCpu.Reader = null;
        TextWriter console = Console.Out;
        using var written = new StringWriter();
        Console.SetOut(written);

        try
        {
            ThreadCpuHost.CalibrateWindows(() => -1L);
        }
        finally
        {
            Console.SetOut(console);
        }

        try
        {
            Assert.Null(ThreadCpu.Reader);
            Assert.False(ThreadCpuHost.Available);
            Assert.Contains("WARNING: " + ThreadCpuHost.NoRatioLine, written.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            ThreadCpu.Reader = reader;
        }
    }

    [Fact]
    public void Windows_calibration_that_gets_a_ratio_gives_a_reader_and_logs_nothing()
    {
        Func<long>? reader = ThreadCpu.Reader;
        ThreadCpu.Reader = null;
        long cycles = 0L;
        TextWriter console = Console.Out;
        using var written = new StringWriter();
        Console.SetOut(written);

        try
        {
            ThreadCpuHost.CalibrateWindows(() => cycles += 1_000_000L);

            Assert.NotNull(ThreadCpu.Reader);
            Assert.True(ThreadCpuHost.Available);
        }
        finally
        {
            Console.SetOut(console);
            ThreadCpu.Reader = reader;
        }

        Assert.DoesNotContain(ThreadCpuHost.NoRatioLine, written.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Windows_calibration_that_finishes_after_stop_leaves_no_reader()
    {
        Func<long>? reader = ThreadCpu.Reader;
        bool enabled = ThreadCpu.Enabled;
        ThreadCpu.Reader = null;
        long cycles = 0L;
        TextWriter console = Console.Out;
        using var written = new StringWriter();
        Console.SetOut(written);

        try
        {
            // The calibration began under this start, then the server stopped Monitor while it was still measuring.
            int began = ThreadCpuHost.CurrentGeneration;
            ThreadCpuHost.Stop();
            ThreadCpuHost.CalibrateWindows(() => cycles += 1_000_000L, began);

            Assert.Null(ThreadCpu.Reader);
            Assert.False(ThreadCpuHost.Available);
        }
        finally
        {
            Console.SetOut(console);
            ThreadCpu.Reader = reader;
            ThreadCpu.Enabled = enabled;
        }
    }

    [Theory]
    [InlineData(7)]
    [InlineData(-1)]
    public void A_detail_mode_that_isn_t_named_is_refused(int mode)
    {
        Assert.Equal("Use grouped, everything or off.", AdminActions.Detail((DetailMode)mode));
    }

    // The command takes the word as typed, so a number is refused rather than read as a mode, on both hosts.
    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("7")]
    [InlineData("-1")]
    [InlineData("loud")]
    [InlineData("off,grouped")]
    [InlineData("")]
    [InlineData(null)]
    public void A_detail_word_that_isn_t_a_mode_is_refused(string? mode)
    {
        Assert.Null(AdminActions.DetailModeNamed(mode));
        Assert.Equal("Use grouped, everything or off.", AdminActions.Detail(mode!));
    }

    [Theory]
    [InlineData("grouped", DetailMode.Grouped)]
    [InlineData("Everything", DetailMode.Everything)]
    [InlineData("OFF", DetailMode.Off)]
    public void A_detail_word_is_read_whatever_its_case(string mode, DetailMode expected)
    {
        Assert.Equal(expected, AdminActions.DetailModeNamed(mode));
    }
}
