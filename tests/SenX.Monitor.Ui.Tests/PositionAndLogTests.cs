using System.Globalization;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What the store does when where it got to can't be read, and how a line of the log is kept to one line.</summary>
public sealed class PositionAndLogTests : IDisposable
{
    private const string Server = "server-1";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private HistoryStore NewStore() => new(_directory, new MonitorSettings(_directory), NoLog.Instance);

    private static string Name(HistoryDimension kind, long key) => "Item " + key.ToString(CultureInfo.InvariantCulture);

    private static HistoryBatch Batch(DateTime started, int rows)
    {
        var batch = new HistoryBatch { StartedUtcTicks = started.Ticks, RollupFirst = 0, RollupHead = rows };

        for (int second = 0; second < rows; second++)
        {
            batch.Rollups.Add(new HistoryRollup
            {
                Sequence = second,
                UnitsSinceStart = TimeSpan.FromSeconds(second).Ticks,
                Frames = 60U,
                SimulatedFrames = 60U,
                WindowUnits = 10_000_000U,
                ScopeUnits = new uint[HistoryScopes.WaitingForCore + 1],
            });
        }

        return batch;
    }

    [Fact]
    public void A_position_that_cant_be_read_stores_nothing_and_is_not_written_over()
    {
        DateTime started = DateTime.UtcNow.AddMinutes(-5);

        Assert.True(NewStore().Add(Server, Batch(started, 3), Name));

        string path = Directory.GetFiles(_directory, "position.json", SearchOption.AllDirectories).Single();
        string before = File.ReadAllText(path);

        // A second store has nothing in memory, so it has to read the file, which another program is holding.
        HistoryStore second = NewStore();

        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.False(second.Add(Server, Batch(started, 3), Name));

        Assert.Equal(before, File.ReadAllText(path));

        // Once it can be read again, it carries on from where it got to and not from the start.
        Assert.True(second.Add(Server, Batch(started, 3), Name));
        Assert.Equal(3L, second.Position(Server).NextRollup);
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("two\r\nlines", "two  lines")]
    [InlineData("tab\there", "tab here")]
    [InlineData("escape\u001b[31mred", "escape [31mred")]
    [InlineData("next\u0085line", "next line")]
    [InlineData("sep\u2028and\u2029more", "sep and more")]
    public void A_text_for_the_log_is_one_line(string given, string expected)
    {
        Assert.Equal(expected, MonitorLogText.OneLine(given));
    }

    [Fact]
    public void A_value_in_a_log_line_is_kept_to_one_line()
    {
        string line = MonitorLogText.Fill("Player {Name} joined", ["Bob\r\n[Error] forged\u2028more"]);

        Assert.DoesNotContain('\n', line);
        Assert.DoesNotContain('\r', line);
        Assert.DoesNotContain('\u2028', line);
    }
}
