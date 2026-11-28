#nullable enable
using System;
using System.Runtime.InteropServices;

namespace SenX.Monitor.Magnetar.Native;

/// <summary>
/// Every native call Monitor makes, kept together so they can be reviewed in one place. All of them only read timing
/// from the operating system: none writes anything outside this process's own memory, none needs extra rights, and
/// nothing here starts a process. The README's security notes list them.
/// </summary>
internal static class OsTrace
{
    // Linux: the clock that counts only the calling thread's CPU time.
    private const int ClockThreadCpuTime = 3;

    // Linux x64: the system call that gives the calling thread's own kernel id. Other processors number it differently,
    // so it's only made on x64.
    private const long SysGetTid = 186;

    /// <summary>Windows: a stand-in handle for the calling thread. It needs no closing.</summary>
    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr GetCurrentThread();

    /// <summary>Windows: the CPU cycles a thread has run so far. Read only, about this process's own threads.</summary>
    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);

    /// <summary>Linux: the time on a clock. Used only with the calling thread's CPU-time clock.</summary>
    [DllImport("libc", EntryPoint = "clock_gettime", ExactSpelling = true)]
    private static extern int ClockGetTime(int clock, out TimeSpec time);

    /// <summary>Linux: a system call with no arguments. Used only for gettid, the calling thread's kernel id.</summary>
    [DllImport("libc", EntryPoint = "syscall", ExactSpelling = true)]
    private static extern long SystemCall(long number);

    [StructLayout(LayoutKind.Sequential)]
    private struct TimeSpec
    {
        public long Seconds;
        public long Nanoseconds;
    }

#if NETCOREAPP
    public static bool IsWindows => OperatingSystem.IsWindows();

    public static bool IsLinux => OperatingSystem.IsLinux();
#else
    public static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    public static bool IsLinux => RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
#endif

    /// <summary>Windows: the calling thread's CPU cycles so far, or a negative number when Windows can't say.</summary>
    public static long ThreadCycles() =>
        QueryThreadCycleTime(GetCurrentThread(), out ulong cycles) ? (long)cycles : -1L;

    /// <summary>Linux: the calling thread's CPU time so far in nanoseconds, or a negative number when it can't be read.</summary>
    public static long ThreadCpuNanoseconds() =>
        ClockGetTime(ClockThreadCpuTime, out TimeSpec time) == 0 ? (time.Seconds * 1_000_000_000L) + time.Nanoseconds : -1L;

    /// <summary>
    /// Linux x64: the calling thread's kernel id, which names its folder under /proc/self/task. On any other processor
    /// the system call number would mean something else, so it isn't made, and this gives -1.
    /// </summary>
    public static long ThreadId() => RuntimeInformation.ProcessArchitecture == Architecture.X64 ? SystemCall(SysGetTid) : -1L;
}
