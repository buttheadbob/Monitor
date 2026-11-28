using System;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Reporting;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>Reply wording that doesn't need a game: who's running what, waits, and the words for a refused run.</summary>
public class CommandReplyTests
{
    private static readonly string[] WordsNoBlocks = { "--noblocks" };

    [Fact]
    public void A_busy_reply_says_whose_run_it_is_and_how_long_it_has_left()
    {
        Assert.Equal("Player Two's grids run is going, about 25 s left. Try again after it.", RunWords.Busy("grids", "Player Two", 25));
    }

    [Fact]
    public void Monitors_own_lag_run_says_where_its_result_goes()
    {
        Assert.Equal("Monitor's own lag run is going, about 4 s left. Its result goes to the Incidents tab.", RunWords.Busy(RunWords.LagLabel, null, 4));
    }

    [Fact]
    public void A_run_with_no_label_still_says_who_asked()
    {
        Assert.Equal("Quasar's run is going, about 9 s left. Try again after it.", RunWords.Busy(null, "Quasar", 9));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Player Two")]
    public void A_run_that_is_ending_says_so(string? requester)
    {
        Assert.Equal("A run is finishing. Try again in a few seconds.", RunWords.Busy("grids", requester, 0));
    }

    [Theory]
    [InlineData(5L, "5 s")]
    [InlineData(120L, "120 s")]
    [InlineData(583L, "9 min 43 s")]
    [InlineData(600L, "10 min")]
    public void A_long_wait_reads_in_minutes(long seconds, string text)
    {
        Assert.Equal(text, RunWords.Wait(seconds));
    }

    [Theory]
    [InlineData(25L, "25 s")]
    [InlineData(119L, "119 s")]
    [InlineData(185L, "3 min")]
    public void How_long_ago_reads_in_minutes_from_two(long seconds, string text)
    {
        Assert.Equal(text, RunWords.Ago(seconds));
    }

    [Theory]
    [InlineData(CaptureStart.Busy, "another run was going")]
    [InlineData(CaptureStart.NotReady, "Monitor was still starting")]
    [InlineData(CaptureStart.Paused, "the server was paused")]
    [InlineData(CaptureStart.Closed, "Monitor has shut itself down")]
    public void Why_a_run_did_not_start_is_a_sentence(CaptureStart started, string why)
    {
        Assert.Equal(why, RunWords.Why(started));
    }

    [Fact]
    public void A_closed_monitor_says_what_to_do()
    {
        Assert.Equal("Monitor has shut itself down, so it can't measure. The server log says why. A restart starts it again.", RunWords.Refused(CaptureStart.Closed));
    }

    [Fact]
    public void Drill_matches_say_how_to_pick_one()
    {
        Assert.Equal("12 matches, first 10 shown. Type more of the name, or pick one with !monitor drill N:", DrillCommand.MatchesText(12, 10));
        Assert.Equal("3 matches. Pick one with !monitor drill N:", DrillCommand.MatchesText(3, 10));
    }

    [Fact]
    public void An_unknown_option_lists_what_each_command_takes()
    {
        Assert.Equal("--secs=N --top=N --grid=ID --this --player=NAME --faction=TAG --noblocks --block=TYPE --alloc --details --gps", LagRuns.OptionText(LagView.Grids));
        Assert.Equal("--secs=N --top=N --inspect=N --takeme=N --takeme=done", LagRuns.OptionText(LagView.Physics));
        Assert.Equal("--secs=N --top=N --details", LagRuns.OptionText(LagView.Diagnose));
        Assert.Equal("--secs=N --top=N", LagRuns.OptionText(LagView.Rpcs));
    }

    [Theory]
    [InlineData((int)LagView.BlockTypes)]
    [InlineData((int)LagView.Blocks)]
    [InlineData((int)LagView.Scripts)]
    public void A_list_of_blocks_refuses_no_blocks_and_doesnt_offer_it(int list)
    {
        var view = (LagView)list;
        CaptureArgs args = CaptureArgs.Parse(WordsNoBlocks, out string? _)!;

        Assert.Equal(CaptureArgs.NoBlocksProblem, args.ProblemWith(LagRuns.OptionsFor(view)));
        Assert.Equal("--secs=N --top=N --grid=ID --this --player=NAME --faction=TAG --block=TYPE --alloc", LagRuns.OptionText(view));
    }

    [Theory]
    [InlineData((int)LagView.Grids)]
    [InlineData((int)LagView.Players)]
    [InlineData((int)LagView.Factions)]
    public void A_list_with_grid_rows_takes_no_blocks(int list)
    {
        var view = (LagView)list;
        CaptureArgs args = CaptureArgs.Parse(WordsNoBlocks, out string? _)!;

        Assert.Null(args.ProblemWith(LagRuns.OptionsFor(view)));
        Assert.Contains("--noblocks", LagRuns.OptionText(view), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.0004d, 0.001d, "Timing added about 40% to its time, so these read high.")]
    [InlineData(0.3d, 2d, "Timing added about 15% to its time, so these read high.")]
    [InlineData(0.002d, 0.001d, "Timing cost as much as the method's own time, or more, so these read high.")]
    [InlineData(0.001d, 0d, "Timing cost as much as the method's own time, or more, so these read high.")]
    public void A_drill_says_how_much_timing_added_as_the_share_that_set_off_the_warning(double timing, double main, string text)
    {
        Assert.Equal(text, LagReport.InflatedText(timing, main));
    }

    [Fact]
    public void A_drill_of_a_tiny_method_never_says_timing_added_nothing()
    {
        // The warning came on the share, but printed 0.00 ms/f.
        var result = new DrillResultResponse { Method = "Tiny", Owner = "Game", Seconds = 10, Frames = 600, CallsPerFrame = 1d, MainMs = 0.001d, TimingMsPerFrame = 0.0004d, Inflated = true };

        string text = LagReport.Drill(result).ToString();

        Assert.Contains("Timing added about 40% to its time, so these read high.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("0.00 ms/f, so", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_commands_help_lists_the_options_it_takes()
    {
        // Every lag-finding command but physics, whose help puts its follow-ups after the result.
        Assert.Equal(13, CommandHelp.CheckOptions(typeof(MonitorCommands)));
    }

    [Fact]
    public void Lag_in_the_log_says_what_was_seen_and_the_limit()
    {
        var limits = new LagLimits { SimBelow = 0.9d, Seconds = 5, SpikeMs = 1000d, FrameP95AboveMs = 30d };

        Assert.Equal("Monitor noticed lag: sim speed 0.62, under 0.90 for 5 s.", IncidentService.LagText(LagReason.SimSpeed, 0.62d, limits));
        Assert.Equal("Monitor noticed lag: one frame took 2140 ms (limit 1000 ms).", IncidentService.LagText(LagReason.Spike, 2140d, limits));
        Assert.Equal("Monitor noticed lag: frame p95 41.50 ms, over 30.00 ms for 5 s.", IncidentService.LagText(LagReason.FrameTime, 41.5d, limits));
    }

    [Fact]
    public void Watching_says_what_on_and_off_mean()
    {
        try
        {
            Assert.Equal("Watching for lag is on. Monitor posts alerts and gathers evidence when it notices lag.", AdminActions.Watch(true));
            Assert.Equal(
                "Watching for lag is off: no alerts, incidents or automatic runs until the server restarts, or until Quasar sends its settings again.",
                AdminActions.Watch(false));
        }
        finally
        {
            IncidentService.SetEnabled(true);
        }
    }

    [Fact]
    public void Stopping_with_nothing_going_says_so()
    {
        Assert.Equal("Nothing is running.", AdminActions.Stop());
    }
}
