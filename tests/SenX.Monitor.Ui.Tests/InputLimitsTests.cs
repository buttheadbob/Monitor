using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

// The long-read slots are shared by the whole process, so the tests that hold them run on their own.
[CollectionDefinition(nameof(LongReadsCollection), DisableParallelization = true)]
public sealed class LongReadsCollection
{
}

public sealed class InputLimitsTests
{
    // What the cut was before it was halved: every length from the longest down. The two must agree.
    private static string Linear(string text, double size, double width)
    {
        if (StrokeFont.Measure(text, size) <= width)
            return text;

        for (int length = text.Length - 1; length > 0; length--)
        {
            string shorter = text.Remove(length) + "..";

            if (StrokeFont.Measure(shorter, size) <= width)
                return shorter;
        }

        return string.Empty;
    }

    [Theory]
    [InlineData("Big Ship 7", 0d)]
    [InlineData("Big Ship 7", 10d)]
    [InlineData("Big Ship 7", 40d)]
    [InlineData("Big Ship 7", 75d)]
    [InlineData("Big Ship 7", 400d)]
    [InlineData("MMMMMMMMMMMMMMMMMMMMMMMM", 75d)]
    [InlineData("a b c d e f g h i j k l m n", 120d)]
    [InlineData("i", 0.5d)]
    public void A_legend_name_is_cut_to_the_longest_that_fits(string text, double width)
    {
        Assert.Equal(Linear(text, 12d, width), StrokeFont.Fit(text, 12d, width));
    }

    [Fact]
    public void A_name_far_longer_than_any_legend_is_cut_the_same_way()
    {
        string name = new('M', 3000);

        string fitted = StrokeFont.Fit(name, 12d, 120d);

        Assert.EndsWith("..", fitted, StringComparison.Ordinal);
        Assert.True(StrokeFont.Measure(fitted, 12d) <= 120d);
        Assert.Equal(Linear(name, 12d, 120d), fitted);
    }

    [Fact]
    public void A_name_past_what_is_measured_never_comes_back_whole()
    {
        // Wide enough to hold it all, but it was cut before it was measured, so it must say so.
        string fitted = StrokeFont.Fit(new string('i', 5000), 12d, 1_000_000d);

        Assert.EndsWith("..", fitted, StringComparison.Ordinal);
        Assert.True(fitted.Length < 5000);
    }

    [Fact]
    public void A_value_in_a_log_line_cannot_start_another_line()
    {
        string line = MonitorLogText.Fill("asked by {Who} for {Server}", new object?[] { "a\r\nforged: ok", "one" });

        Assert.Equal("asked by a  forged: ok for one", line);
    }
}

[Collection(nameof(LongReadsCollection))]
public sealed class BoardLimitTests
{
    [Fact]
    public async Task A_short_window_that_starts_days_back_takes_a_long_read_slot()
    {
        DateTime to = DateTime.UtcNow.AddDays(-3);
        DateTime from = to.AddMinutes(-30);
        var release = new ManualResetEventSlim();
        var entered = new CountdownEvent(2);

        // Two of them hold both slots.
        Task<object?>[] two = Enumerable.Range(0, 2)
            .Select(_ => Task.Run(() => BoardRequest.Limited<object>(from, to, () =>
            {
                entered.Signal();
                release.Wait();
                return new object();
            })))
            .ToArray();

        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));

            // A third is turned down. A short, recent window comes from memory and isn't limited.
            Assert.Null(BoardRequest.Limited<object>(from, to, () => new object()));
            DateTime now = DateTime.UtcNow;
            Assert.NotNull(BoardRequest.Limited<object>(now.AddMinutes(-59), now, () => new object()));
        }
        finally
        {
            release.Set();
            await Task.WhenAll(two);

            // Disposed after the two have finished with them, and not before.
            release.Dispose();
            entered.Dispose();
        }
    }
}
