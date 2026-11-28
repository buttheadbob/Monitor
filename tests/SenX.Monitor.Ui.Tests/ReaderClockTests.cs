using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>
/// Times on the page are in the browser's zone, the same as the charts, and never in the zone of the machine Quasar
/// runs on. Server ids from the address or the picker are only taken when Monitor knows the server.
/// </summary>
public sealed class ReaderClockTests
{
    private static readonly DateTime s_utc = new(2026, 7, 1, 3, 12, 9, DateTimeKind.Utc);
    private static readonly MonitorServer[] s_connected = [new("agent-1", "One", "history-1")];
    private static readonly KnownServer[] s_known = [new("history-2", "Two", string.Empty, s_utc)];

    [Fact]
    public void Until_the_browser_says_times_are_utc()
    {
        var clock = new ReaderClock();

        Assert.False(clock.Known);
        Assert.Equal("2026-07-01 03:12", clock.When(s_utc));
        Assert.Equal("03:12", clock.Clock(s_utc));
        Assert.Equal("03:12:09", clock.ClockSeconds(s_utc));
    }

    [NeedsLocaleDataFact("zone:Europe/Berlin")]
    public void A_browser_that_didnt_answer_leaves_utc_and_says_so_until_one_does()
    {
        var clock = new ReaderClock();

        clock.UseUtc();
        Assert.True(clock.Known);
        Assert.True(clock.Unread);
        Assert.Equal("03:12", clock.Clock(s_utc));

        clock.Set("Europe/Berlin", 0);
        Assert.False(clock.Unread);

        // A browser that answers UTC itself has said its zone, so nothing is flagged.
        var utc = new ReaderClock();
        utc.Set(null, 0);
        Assert.False(utc.Unread);
    }

    [Theory]
    [InlineData("/etc/localtime")]
    [InlineData("/usr/share/zoneinfo/Europe/Berlin")]
    [InlineData("../../../etc/passwd")]
    [InlineData("Europe/../Berlin")]
    public void A_zone_name_that_is_a_path_is_never_looked_up(string name)
    {
        Assert.Null(ReaderClock.FindZone(name));
    }

    [NeedsLocaleDataFact("zone:Europe/Berlin")]
    public void A_named_zone_follows_daylight_saving_for_each_time()
    {
        var clock = new ReaderClock();
        clock.Set("Europe/Berlin", 0);

        Assert.True(clock.Known);
        Assert.Equal("05:12", clock.Clock(s_utc));
        Assert.Equal("04:12", clock.Clock(new DateTime(2026, 1, 1, 3, 12, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void Without_a_zone_name_the_offset_is_used()
    {
        var clock = new ReaderClock();
        clock.Set(null, -300);

        Assert.Equal("22:12", clock.Clock(s_utc));
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("Not A Zone")]
    [InlineData("Nowhere/Atall")]
    public void A_zone_name_that_isnt_one_falls_back_to_the_offset(string name)
    {
        var clock = new ReaderClock();
        clock.Set(name, 60);

        Assert.Equal("04:12", clock.Clock(s_utc));
    }

    [Fact]
    public void An_offset_past_any_real_zone_is_held_to_the_largest()
    {
        var clock = new ReaderClock();
        clock.Set(null, 100_000);

        Assert.Equal(TimeSpan.FromHours(14), clock.Zone.BaseUtcOffset);
    }

    [NeedsLocaleDataFact("zone:Asia/Tokyo")]
    public void A_time_typed_on_the_readers_clock_goes_back_to_utc()
    {
        var clock = new ReaderClock();
        clock.Set("Asia/Tokyo", 0);

        DateTime typed = clock.ToReader(s_utc);

        Assert.Equal(new DateTime(2026, 7, 1, 12, 12, 9, DateTimeKind.Unspecified), typed);
        Assert.Equal(s_utc, clock.FromReader(typed));
        Assert.Equal(DateTimeKind.Utc, clock.FromReader(typed).Kind);
    }

    [Fact]
    public void Setting_the_zone_makes_it_known()
    {
        var clock = new ReaderClock();
        Assert.False(clock.Known);

        clock.Set("UTC", 0);

        Assert.True(clock.Known);
    }

    [Theory]
    [InlineData("history-1", "history-1")]
    [InlineData("history-2", "history-2")]
    [InlineData("agent-1", null)]
    [InlineData("made-up", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Only_a_connected_or_known_server_can_be_picked(string? wanted, string? taken)
    {
        Assert.Equal(taken, ServerChoice.Known(wanted, s_connected, s_known));
    }

    [Fact]
    public void A_picked_id_is_monitors_own_string_not_the_browsers()
    {
        string wanted = new(['h', 'i', 's', 't', 'o', 'r', 'y', '-', '1']);

        Assert.Same(s_connected[0].HistoryId, ServerChoice.Known(wanted, s_connected, s_known));
    }
}
