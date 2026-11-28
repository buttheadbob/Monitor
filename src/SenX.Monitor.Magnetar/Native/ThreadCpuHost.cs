#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using SenX.Monitor.Core;

namespace SenX.Monitor.Magnetar.Native;

/// <summary>
/// Gives Core the game thread's CPU-time reader for the Advanced "Not running" setting. On Linux it also keeps the game
/// thread's wait for a core up to date, once a second, off the game thread. Where the system can't give a value, Core
/// gets none, and the value shows as not available. Nothing here can stop Monitor or the server: a failure leaves
/// "Not running" not available, and the rest carries on.
/// </summary>
internal static class ThreadCpuHost
{
    private const int CalibrationTries = 5;
    private const int QueueWaitEveryMilliseconds = 1000;

    private static Timer? s_queueWait;
    private static string? s_schedstat;
    private static double s_cyclesPerTick;
    private static Exception? s_queueWaitFault;
    private static volatile bool s_calibrating;

    // Stop moves the generation on, so a calibration that was still running when it stopped doesn't set the reader afterwards.
    private static readonly object s_generationGate = new();
    private static int s_generation;

    /// <summary>Which start the next <see cref="Stop"/> ends. A calibration carries the one it began under. Tests read it.</summary>
    internal static int CurrentGeneration
    {
        get
        {
            lock (s_generationGate)
                return s_generation;
        }
    }

    // The timer's last reading, which only the timer touches: the running total and when it was read. One tick at a time.
    private static long s_lastWait = -1L;
    private static long s_lastWaitAt;
    private static int s_reading;

    /// <summary>
    /// True when "Not running" can be measured here: a reader of the game thread's CPU time exists, or Windows is still
    /// measuring the ratio it needs, which takes about 20 ms after game ready. False on Linux off x64, where the
    /// Windows calls failed, or before game ready. The flag is read first: calibration sets the reader and then clears
    /// the flag, so reading them in the other order could miss both at the moment it finishes.
    /// </summary>
    public static bool Available => s_calibrating || ThreadCpu.Reader != null;

    /// <summary>What stopped the wait for a core being read, once, for the log. The timer thread can't log for itself.</summary>
    public static Exception? TakeQueueWaitFault() => Interlocked.Exchange(ref s_queueWaitFault, null);

    /// <summary>
    /// Call on the game thread, at game ready, because Linux's wait for a core is read per thread. A failure is logged
    /// and leaves no reader, so "Not running" shows as not available. Returns false then.
    /// </summary>
    public static bool TryStart() => TryStart(Start);

    internal static bool TryStart(Action start)
    {
        try
        {
            start();
            return true;
        }
        catch (Exception exception)
        {
            ThreadCpu.Reader = null;
            s_calibrating = false;
            Interlocked.Exchange(ref s_queueWait, null)?.Dispose();
            ThreadCpu.SetQueueWaitShare(-1d);
            MonitorLog.Error("Monitor could not set up reading the game thread's CPU time, so \"Not running\" is not available. Everything else still works.", exception);
            return false;
        }
    }

    /// <summary>
    /// True when Linux readers can be set up. The thread id comes from a system call whose number is only right on x64,
    /// so on any other processor there's no reader.
    /// </summary>
    internal static bool LinuxReadersFit(Architecture architecture) => architecture == Architecture.X64;

    private static void Start()
    {
        ThreadCpu.SetQueueWaitShare(-1d);

        if (OsTrace.IsLinux)
        {
            if (!LinuxReadersFit(RuntimeInformation.ProcessArchitecture))
                return;

            s_schedstat = "/proc/self/task/" + OsTrace.ThreadId().ToString(CultureInfo.InvariantCulture) + "/schedstat";
            s_lastWait = -1L;
            ThreadCpu.Reader = LinuxCpu;
            s_queueWait = new Timer(ReadQueueWait, null, QueueWaitEveryMilliseconds, QueueWaitEveryMilliseconds);
        }
        else if (OsTrace.IsWindows)
        {
            // Cycles become clock ticks by a ratio measured once, off the game thread. Until then nothing is measured.
            s_calibrating = true;

            int generation;

            lock (s_generationGate)
                generation = s_generation;

            ThreadPool.QueueUserWorkItem(_ => CalibrateWindows(OsTrace.ThreadCycles, generation));
        }
    }

    public static void Stop()
    {
        ThreadCpu.Enabled = false;

        lock (s_generationGate)
        {
            s_generation++;
            ThreadCpu.Reader = null;
            s_calibrating = false;
        }

        Interlocked.Exchange(ref s_queueWait, null)?.Dispose();
        ThreadCpu.SetQueueWaitShare(-1d);
    }

    private static long LinuxCpu()
    {
        long nanoseconds = OsTrace.ThreadCpuNanoseconds();
        return nanoseconds < 0L ? -1L : NanosecondsToTicks(nanoseconds);
    }

    private static long WindowsCpu() => CyclesToTicks(OsTrace.ThreadCycles(), s_cyclesPerTick);

    /// <summary>What the log says when Windows gave no usable cycle count in any try.</summary>
    internal const string NoRatioLine = "Monitor could not measure how fast the game thread's CPU cycles count, so \"Not running\" is not available. Everything else still works.";

    /// <summary>
    /// Measures the ratio of cycles to clock ticks. A thread that is switched out mid-try runs fewer cycles than the clock
    /// says, so the highest ratio of a few short tries is kept. <paramref name="readCycles"/> is the calling thread's
    /// cycle count, or a negative number when it can't be read; tests swap it.
    /// </summary>
    internal static void CalibrateWindows(Func<long> readCycles, int generation = -1)
    {
        try
        {
            double best = 0d;

            for (int attempt = 0; attempt < CalibrationTries; attempt++)
            {
                long startCycles = readCycles();
                long start = Clock.Now();
                long until = start + (Clock.Frequency / 250L);

                while (Clock.Now() < until)
                {
                    // Spins on purpose: the try has to keep the thread busy for the whole wait.
                }

                long cycles = readCycles() - startCycles;
                long ticks = Clock.Now() - start;

                if (startCycles >= 0L && cycles > 0L && ticks > 0L)
                    best = Math.Max(best, cycles / (double)ticks);
            }

            // Without a ratio there's no reader. Said always, or an admin who turned "Not running" on in the settings
            // would see only gaps and no reason.
            if (best <= 0d)
            {
                MonitorLog.AlwaysWarning(NoRatioLine);
                return;
            }

            lock (s_generationGate)
            {
                // Stopped while this was measuring, so there is nothing to start.
                if (generation >= 0 && generation != s_generation)
                    return;

                s_cyclesPerTick = best;
                ThreadCpu.Reader = WindowsCpu;
            }
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor could not read thread CPU time, so \"Not running\" is not available.", exception);
        }
        finally
        {
            // A calibration that was stopped over must not clear the flag of the one that started after it.
            lock (s_generationGate)
            {
                if (generation < 0 || generation == s_generation)
                    s_calibrating = false;
            }
        }
    }

    /// <summary>Reads a file's text. Tests swap it, to see what a failing read does.</summary>
    internal static Func<string, string> ReadFile { get; set; } = File.ReadAllText;

    /// <summary>
    /// The timer's tick, once a second on Linux. With "Not running" off it reads nothing, and forgets its last reading, so
    /// the time it was off is never charged to the first second after it's turned on again. The second number in
    /// schedstat is the time spent ready to run but waiting for a core, in nanoseconds; two readings in a row give the
    /// share of the time between them. An exception on a timer thread would end the process, so every one is caught: the
    /// timer stops, and the wait shows as not available.
    /// </summary>
    internal static void ReadQueueWait(object? state)
    {
        string? schedstat = s_schedstat;

        if (schedstat == null || Interlocked.CompareExchange(ref s_reading, 1, 0) != 0)
            return;

        try
        {
            if (!ThreadCpu.Enabled)
            {
                s_lastWait = -1L;
                ThreadCpu.SetQueueWaitShare(-1d);
                return;
            }

            long total = QueueWaitTicks(ReadFile(schedstat), Clock.Frequency);
            long now = Clock.Now();
            ThreadCpu.SetQueueWaitShare(QueueWaitShare(s_lastWait, s_lastWaitAt, total, now));
            s_lastWait = total;
            s_lastWaitAt = now;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // No schedstats in this kernel, and there won't be later: the wait for a core shows as not available.
            StopQueueWait();
        }
        catch (Exception exception)
        {
            // Only the tick that stops the timer keeps it, so the line is written once, by the game thread's update.
            if (StopQueueWait())
                Interlocked.Exchange(ref s_queueWaitFault, exception);
        }
        finally
        {
            Volatile.Write(ref s_reading, 0);
        }
    }

    /// <summary>
    /// The share of the time between two readings spent waiting for a core, from 0 to 1, or a negative number when there's
    /// no earlier reading or the two can't be compared.
    /// </summary>
    internal static double QueueWaitShare(long lastTotal, long lastAt, long total, long at)
    {
        if (lastTotal < 0L || total < lastTotal || at <= lastAt)
            return -1d;

        double share = (total - lastTotal) / (double)(at - lastAt);
        return share > 1d ? 1d : share;
    }

    // True for the call that stopped it.
    private static bool StopQueueWait()
    {
        Timer? timer = Interlocked.Exchange(ref s_queueWait, null);
        s_schedstat = null;
        s_lastWait = -1L;
        ThreadCpu.SetQueueWaitShare(-1d);

        if (timer == null)
            return false;

        timer.Dispose();
        return true;
    }

    /// <summary>Sets up the schedstat read without a real timer or file, for tests.</summary>
    internal static void UseQueueWaitForTests(string? schedstat, Timer? timer)
    {
        s_schedstat = schedstat;
        s_lastWait = -1L;
        Interlocked.Exchange(ref s_queueWait, timer)?.Dispose();
    }

    /// <summary>True while the schedstat timer runs.</summary>
    internal static bool QueueWaitRunning => Volatile.Read(ref s_queueWait) != null;

    /// <summary>The wait for a core in a schedstat line, in clock ticks, or a negative number when the line can't be read.</summary>
    internal static long QueueWaitTicks(string schedstat, long frequency)
    {
        // The second field, as Split(' ') would give it, without the array.
        string line = schedstat.Trim();
        int first = -1;
        int second = -1;

        for (int i = 0; i < line.Length && second < 0; i++)
        {
            if (line[i] != ' ')
                continue;

            if (first < 0)
                first = i;
            else
                second = i;
        }

        if (first < 0)
            return -1L;

        string field = second < 0 ? line.Substring(first + 1) : line.Substring(first + 1, second - first - 1);
        return long.TryParse(field, NumberStyles.Integer, CultureInfo.InvariantCulture, out long waited) && waited >= 0L
            ? NanosecondsToTicks(waited, frequency)
            : -1L;
    }

    internal static long NanosecondsToTicks(long nanoseconds, long frequency) =>
        frequency == 1_000_000_000L ? nanoseconds : (long)(nanoseconds * (frequency / 1_000_000_000d));

    /// <summary>Cycles in clock ticks, by the ratio measured at start.</summary>
    internal static long CyclesToTicks(long cycles, double cyclesPerTick) => cycles < 0L || cyclesPerTick <= 0d ? -1L : (long)(cycles / cyclesPerTick);

    private static long NanosecondsToTicks(long nanoseconds) => NanosecondsToTicks(nanoseconds, Clock.Frequency);
}
