using System;
using System.IO;
using SenX.Monitor.Api;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar;
using SenX.Monitor.Magnetar.Patching;
using SenX.Monitor.Magnetar.Reporting;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

public sealed class WorkerTests
{
    // A failed mod download ends the game before a world loads, and shutting down mustn't report a problem of its own.
    [Fact]
    public void Shutting_down_before_a_world_loaded_is_quiet()
    {
        TextWriter console = Console.Out;
        using var written = new StringWriter();
        Console.SetOut(written);

        try
        {
            var worker = new Worker();
            worker.Prepare();
            worker.Shutdown();
        }
        finally
        {
            Console.SetOut(console);
        }

        Assert.DoesNotContain("ERROR", written.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Giving_up_refuses_new_work_and_answers_a_run_in_progress()
    {
        var worker = new Worker();
        worker.Prepare();

        try
        {
            CaptureResult? delivered = new();
            bool answered = false;

            Assert.Equal(CaptureStart.Started, StartRun(result =>
            {
                answered = true;
                delivered = result;
            }));

            worker.GiveUp();

            Assert.True(answered);
            Assert.Null(delivered);
            Assert.True(Worker.Closed);
            Assert.Equal(CaptureStart.Closed, Capture.TryStart(1, null, _ => { }));
            Assert.Contains("shut itself down", DrillDown.Start(new DrillStartRequest { Seconds = 1 }).Message, StringComparison.Ordinal);
            Assert.Contains("shut itself down", PatchAudit.Start(new AuditStartRequest { Seconds = 1 }).Message, StringComparison.Ordinal);
        }
        finally
        {
            worker.Prepare();
            Capture.Abandon();
        }
    }

    [Fact]
    public void Shutting_down_takes_away_only_this_workers_own_api()
    {
        IMonitorServerApi running = ServerApi.Instance;
        var refused = new Worker { Api = new ServerApi() };
        var own = new Worker { Api = running };

        try
        {
            MonitorServerApi.Register(null);
            MonitorServerApi.Register(running);

            // A second Monitor, whose registration was refused, leaves the one still running in place.
            refused.Prepare();
            refused.Shutdown();
            Assert.Same(running, MonitorServerApi.Current);

            own.Prepare();
            own.Shutdown();
            Assert.Null(MonitorServerApi.Current);
        }
        finally
        {
            MonitorServerApi.Register(null);
        }
    }

    [Theory]
    [InlineData((int)SiteState.Ok, false)]
    [InlineData((int)SiteState.Drifted, false)]
    [InlineData((int)SiteState.Unavailable, true)]
    [InlineData((int)SiteState.TakenOver, true)]
    [InlineData((int)SiteState.Refused, true)]
    public void Only_a_site_that_isn_t_measured_makes_the_always_written_warning(int state, bool lost)
    {
        // A drifted site is still patched and timed, so on its own it isn't a part of the game going unmeasured.
        var target = new CallTarget("Some.Type", "Work", 0, 1, CallSiteKind.Bracket, Scope.Update, null);
        var results = new[]
        {
            new SiteResult("Caller.Ok", target, SiteState.Ok, 1, 1, string.Empty),
            new SiteResult("Caller.Other", target, (SiteState)state, 1, 1, string.Empty),
        };

        Assert.Equal(lost, PatchEngine.AnyLost(results));
    }

    private static CaptureStart StartRun(Action<CaptureResult?> done)
    {
        FrameEngine.Start();
        DetailController.Configure(new[] { Site.EntityBefore });

        // A run won't start on a paused server, and it needs a simulated frame to know it isn't one.
        TreeCounters.Calls![Scope.Components] = 1L;
        FrameEngine.OnFrameEnd(Clock.Now());

        return Capture.TryStart(1, null, done);
    }
}
