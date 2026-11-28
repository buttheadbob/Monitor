using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>Saving one part of the lag settings on the Incidents tab keeps what's being typed in the other parts.</summary>
public sealed class TriggerSectionsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
    private readonly MonitorSettings _settings;

    public TriggerSectionsTests() => _settings = new MonitorSettings(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    // What the tab does when one part's Save is pressed.
    private TriggerSettings Save(string section, TriggerSettings form, TriggerSettings loaded)
    {
        _settings.ChangeTriggers(saved => TriggerSections.Copy(section, form, saved));
        return TriggerSections.AfterSave(section, form, loaded, _settings.Triggers);
    }

    [Fact]
    public void A_box_holding_NaN_counts_as_changed_and_doesnt_stop_a_save()
    {
        TriggerSettings loaded = _settings.Triggers;
        TriggerSettings form = _settings.Triggers;
        form.SpikeMs = double.NaN;
        form.PlayerTestSeconds = 7;

        Assert.False(TriggerSections.Same(TriggerSections.Lag, form, loaded));
        Assert.True(TriggerSections.Same(TriggerSections.Logs, form, loaded));

        TriggerSettings shown = Save(TriggerSections.Players, form, loaded);

        Assert.Equal(7, _settings.Triggers.PlayerTestSeconds);
        Assert.True(double.IsNaN(shown.SpikeMs));
    }

    [Fact]
    public void Saving_one_part_keeps_the_unsaved_edits_in_the_others()
    {
        TriggerSettings loaded = _settings.Triggers;
        TriggerSettings form = _settings.Triggers;
        form.PlayerTestSeconds = 7;
        form.NotRunning = !loaded.NotRunning;
        form.SpikeMs = 3000d;

        TriggerSettings shown = Save(TriggerSections.Lag, form, loaded);

        // The lag part was saved, and the others still show what was typed, unsaved.
        Assert.Equal(3000d, _settings.Triggers.SpikeMs);
        Assert.Equal(loaded.PlayerTestSeconds, _settings.Triggers.PlayerTestSeconds);
        Assert.Equal(loaded.NotRunning, _settings.Triggers.NotRunning);
        Assert.Equal(7, shown.PlayerTestSeconds);
        Assert.Equal(!loaded.NotRunning, shown.NotRunning);
        Assert.Equal(3000d, shown.SpikeMs);
    }

    [Fact]
    public void A_part_nobody_touched_here_shows_another_admins_newer_value()
    {
        TriggerSettings loaded = _settings.Triggers;
        TriggerSettings form = _settings.Triggers;
        form.SpikeMs = 3000d;

        // Another admin saves the players part meanwhile.
        _settings.ChangeTriggers(saved => saved.PlayerTestSeconds = 9);

        TriggerSettings shown = Save(TriggerSections.Lag, form, loaded);

        Assert.Equal(9, shown.PlayerTestSeconds);
        Assert.Equal(9, _settings.Triggers.PlayerTestSeconds);
    }

    [Fact]
    public void Saving_a_part_writes_only_that_part()
    {
        TriggerSettings loaded = _settings.Triggers;
        TriggerSettings form = _settings.Triggers;
        form.Allocations = !loaded.Allocations;
        form.PlayerMine = !loaded.PlayerMine;

        Save(TriggerSections.Advanced, form, loaded);

        Assert.Equal(!loaded.Allocations, _settings.Triggers.Allocations);
        Assert.Equal(loaded.PlayerMine, _settings.Triggers.PlayerMine);
    }

    [Theory]
    [InlineData(TriggerSections.Lag)]
    [InlineData(TriggerSections.Players)]
    [InlineData(TriggerSections.Logs)]
    [InlineData(TriggerSections.Advanced)]
    public void A_part_reads_the_same_until_one_of_its_values_changes(string section)
    {
        TriggerSettings first = _settings.Triggers;
        TriggerSettings second = _settings.Triggers;

        Assert.True(TriggerSections.Same(section, first, second));
    }
}
