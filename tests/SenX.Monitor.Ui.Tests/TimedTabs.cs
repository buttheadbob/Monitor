using SenX.Monitor.Browser.Components;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Services;

namespace SenX.Monitor.Ui.Tests;

internal static class TimedTabs
{
    /// <summary>
    /// Ends when every tab that follows a timing now has looked at it again. It opens one more tab and waits until that one
    /// has looked twice: all of them look every second, so the ones from before have by then too, however slow the machine is.
    /// </summary>
    public static async Task AllLookedAgainAsync()
    {
        const string Server = "looked-at-last";
        int looks = 0;
        PageScript script = new PageScript().On<ServerRequest>(MonitorOperations.InsideRead, _ => new InsideView { Running = ++looks < 2, Finished = true });
        var memory = new PageMemory();
        InsideMemory timing = memory.Inside(Server);
        timing.Searched = true;
        timing.Until = DateTime.UtcNow;
        await using var bench = new PageBench(script);
        await bench.BeginAsync<InsideTab>(("ServerId", Server), ("Memory", memory), ("Rights", new PageRights(true, false, false)));
        await UntilAsync(() => !timing.Busy);
    }

    public static async Task UntilAsync(Func<bool> done)
    {
        for (int tries = 0; tries < 1200 && !done(); tries++)
            await Task.Delay(25);

        Xunit.Assert.True(done());
    }
}
