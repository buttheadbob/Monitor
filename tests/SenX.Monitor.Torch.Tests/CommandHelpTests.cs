using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Reporting;
using SenX.Monitor.Magnetar.Tests;
using Xunit;

namespace SenX.Monitor.Torch.Tests;

/// <summary>Torch's commands have help text of their own, so it's checked against what each command accepts, as on Magnetar.</summary>
public class CommandHelpTests
{
    private static readonly string[] s_noBlocks = { "--noblocks" };

    [Fact]
    public void Each_commands_help_lists_the_options_it_takes()
    {
        // Every lag-finding command but physics, whose help puts its follow-ups after the result.
        Assert.Equal(13, CommandHelp.CheckOptions(typeof(MonitorCommands)));
    }

    [Theory]
    [InlineData((int)LagView.BlockTypes, false)]
    [InlineData((int)LagView.Blocks, false)]
    [InlineData((int)LagView.Scripts, false)]
    [InlineData((int)LagView.Grids, true)]
    [InlineData((int)LagView.Players, true)]
    [InlineData((int)LagView.Factions, true)]
    public void No_blocks_is_refused_where_every_row_is_a_block(int list, bool takesIt)
    {
        CaptureArgs args = CaptureArgs.Parse(s_noBlocks, out string? _)!;

        Assert.Equal(takesIt ? null : CaptureArgs.NoBlocksProblem, args.ProblemWith(LagRuns.OptionsFor((LagView)list)));
    }
}
