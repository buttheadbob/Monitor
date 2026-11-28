using SenX.Monitor.Contracts;
using SenX.Monitor.Magnetar.Reporting;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

// The settings come from Quasar, which limits them, and are limited again where they are used, inside the game.
public sealed class IncidentLimitsTests
{
    [Fact]
    public void A_number_that_is_not_a_number_falls_back_and_one_out_of_range_is_moved_in()
    {
        var given = new TriggerSettings
        {
            SimBelow = double.NaN,
            RecoverAbove = double.PositiveInfinity,
            FrameP95AboveMs = -5d,
            SpikeMs = double.NaN,
            PlayerTestLowestSim = 7d,
            PlayerTestSeconds = 9999,
            PlayerTestCooldownSeconds = -1,
        };

        TriggerSettings limited = IncidentService.Limited(given);

        Assert.InRange(limited.SimBelow, 0.1d, 0.98d);
        Assert.InRange(limited.RecoverAbove, 0.11d, 0.99d);
        Assert.Equal(0d, limited.FrameP95AboveMs);
        Assert.Equal(0d, limited.SpikeMs);
        Assert.Equal(1d, limited.PlayerTestLowestSim);
        Assert.Equal(60, limited.PlayerTestSeconds);
        Assert.Equal(60, limited.PlayerTestCooldownSeconds);
    }

    [Fact]
    public void Settings_that_are_fine_pass_through_unchanged_and_the_given_ones_are_not_touched()
    {
        var given = new TriggerSettings { SimBelow = 0.5d, PlayerTestCooldownSeconds = 600, PlayerTestSeconds = 5 };

        TriggerSettings limited = IncidentService.Limited(given);

        Assert.Equal(0.5d, limited.SimBelow);
        Assert.Equal(600, limited.PlayerTestCooldownSeconds);
        Assert.NotSame(given, limited);
    }
}
