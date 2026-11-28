using System.Threading;
using SenX.Monitor.Core;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>Lets time pass in a test by waiting until Monitor's own clock says it has, rather than sleeping blind.</summary>
internal static class Waits
{
    /// <summary>Returns once this many milliseconds have passed on the clock.</summary>
    public static void ForMilliseconds(int milliseconds)
    {
        long until = Clock.Now() + (milliseconds * Clock.Frequency / 1000L);
        SpinWait.SpinUntil(() => Clock.Now() >= until);
    }
}
