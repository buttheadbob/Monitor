using System;
using System.IO;
using System.Threading;
using PluginSdk.Commands;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Reporting;
using VRage.Game.ModAPI;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>
/// What Monitor says when the memory "Who allocates" needs couldn't be set up, and after a later try works. Every reply
/// follows what is true now: a failed try is refused and said, and a try that worked measures and is used.
/// </summary>
public sealed class WhoAllocatesFaultTests : IDisposable
{
    private const string NoRoom = "No room for the tables.";

    private static readonly string[] AllocsOn = ["allocs", "on"];
    private static readonly string[] AllocsOff = ["allocs", "off"];
    private static readonly string[] AllocRun = ["--alloc"];

    public WhoAllocatesFaultTests()
    {
        MonitorCore.Initialize();
        ThreadBlocks.Initialize(new DetailLayout { MainSlots = 1 << 8, WorkerSlots = 1 << 6, KeySlots = 1 << 6, SlowEntries = 1 << 4, WorkerBlocks = 2 });
        ThreadBlocks.AddAllocationTables();
        IncidentService.SetAllocations(false);
    }

    public void Dispose()
    {
        Allocations.AddTablesForTests = null;
        ThreadBlocks.AddAllocationTables();
        IncidentService.SetAllocations(false);
    }

    private sealed class Quiet : ICommandResponder
    {
        public void Send(in CommandReply reply, in CommandCaller caller)
        {
            // Replies are read from what Start returns.
        }
    }

    private static CommandContext Caller() =>
        new(new CommandCaller(0UL, 0L, "Console", MyPromoteLevel.Owner, isConsole: true), "monitor", Array.Empty<string>(), string.Empty, new Quiet());

    // The tables said to be missing, as before the first try, and every try failing from now on. On a server it's out of
    // memory, most likely, but any failure is handled the same way, so the test throws its own: the runtime keeps
    // OutOfMemoryException for itself.
    private static void FailEveryTry()
    {
        ThreadBlocks.ForgetAllocationTablesForTests();
        Allocations.AddTablesForTests = () => throw new InvalidOperationException(NoRoom);
    }

    // Turns it on from off, which tries on a pool thread, and waits for that try to fail. A failure kept from an
    // earlier test reads again once the tables are said to be missing, so only a new one counts.
    private static Exception TurnOnUntilItFails()
    {
        Exception? before = Allocations.Fault;
        TurnOnAndWait(() => Allocations.Fault is { } fault && !ReferenceEquals(fault, before));
        return Allocations.Fault!;
    }

    // Turns it on from off, which tries on a pool thread, and waits for that try to end one way or the other.
    private static void TurnOnAndWait(Func<bool> ended)
    {
        AdminActions.Advanced(AllocsOff);
        string reply = AdminActions.Advanced(AllocsOn);
        Assert.StartsWith("Who allocates is on", reply, StringComparison.Ordinal);
        Assert.True(SpinWait.SpinUntil(ended, TimeSpan.FromSeconds(10)), "The try never ended.");
    }

    [Fact]
    public void A_failed_try_is_said_everywhere_and_alloc_runs_are_refused()
    {
        FailEveryTry();
        Assert.Equal(NoRoom, TurnOnUntilItFails().Message);

        Assert.True(Allocations.Enabled);
        Assert.False(Allocations.Measuring);
        Assert.Contains("Who allocates: on, but its memory couldn't be set up.", AdminActions.Advanced(Array.Empty<string>()), StringComparison.Ordinal);
        Assert.Contains("couldn't set up the memory", LagRuns.Start(Caller(), LagView.Grids, "Grids", AllocRun).ToString(), StringComparison.Ordinal);
        Assert.Equal(AdminActions.AllocsNoMemory, LagReport.AllocsNotMeasured(LagReport.AllocsNotWholeRun));

        // The reply says how to try again, which is true: it isn't "until the server restarts".
        Assert.Contains("Turning it off and on again tries again.", AdminActions.AllocsNoMemory, StringComparison.Ordinal);
        Assert.DoesNotContain("restarts", AdminActions.AllocsNoMemory, StringComparison.Ordinal);
    }

    [Fact]
    public void Turning_it_on_again_after_a_failure_says_it_is_trying_again_or_that_it_still_failed()
    {
        FailEveryTry();
        Assert.Equal(NoRoom, TurnOnUntilItFails().Message);

        // On while on makes no new try, so the reply says it still has no memory, not "see it with top allocs".
        Assert.Equal(AdminActions.AllocsNoMemory, AdminActions.Advanced(AllocsOn));

        // From off, a new try starts. It fails too here, so whenever it ends the reply can't promise it works. The test
        // waits for it, so it can't land in the next one.
        Exception before = Allocations.Fault!;
        AdminActions.Advanced(AllocsOff);
        string again = AdminActions.Advanced(AllocsOn);
        Assert.EndsWith(AdminActions.AllocsRetrying, again, StringComparison.Ordinal);
        Assert.True(SpinWait.SpinUntil(() => !ReferenceEquals(Allocations.Fault, before), TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void A_try_that_works_after_a_failure_measures_and_every_reply_follows()
    {
        FailEveryTry();
        Assert.Equal(NoRoom, TurnOnUntilItFails().Message);

        Allocations.AddTablesForTests = null;
        TurnOnAndWait(() => Allocations.Measuring);

        Assert.Null(Allocations.Fault);
        Assert.Contains("Who allocates: on.", AdminActions.Advanced(Array.Empty<string>()), StringComparison.Ordinal);
        Assert.Equal(LagReport.AllocsNotWholeRun, LagReport.AllocsNotMeasured(LagReport.AllocsNotWholeRun));
    }

    [Fact]
    public void The_log_says_each_failed_try_once()
    {
        TextWriter before = Console.Out;
        using var written = new StringWriter();
        Console.SetOut(written);

        try
        {
            FailEveryTry();
            Exception first = TurnOnUntilItFails();

            Worker.LogKeptFaults();
            Worker.LogKeptFaults();
            Assert.Equal(1, Lines(written.ToString()));

            // A new try that fails is a new line.
            TurnOnAndWait(() => Allocations.Fault is { } fault && !ReferenceEquals(fault, first));
            Worker.LogKeptFaults();
            Assert.Equal(2, Lines(written.ToString()));
        }
        finally
        {
            Console.SetOut(before);
        }
    }

    private static int Lines(string text)
    {
        int count = 0;

        for (int at = text.IndexOf(Worker.AllocationFaultLine, StringComparison.Ordinal); at >= 0; at = text.IndexOf(Worker.AllocationFaultLine, at + 1, StringComparison.Ordinal))
            count++;

        return count;
    }
}
