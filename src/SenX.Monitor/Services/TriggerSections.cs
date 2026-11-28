using System.Reflection;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// The parts of the lag settings that each save on their own on the Incidents tab: what counts as lag, what players
/// can run, logs, and advanced. Saving one part writes only that part, and keeps what's being typed in the others.
/// </summary>
public static class TriggerSections
{
    public const string Lag = "lag";
    public const string Players = "players";
    public const string Logs = "logs";
    public const string Advanced = "advanced";

    private static readonly string[] s_all = [Lag, Players, Logs, Advanced];

    /// <summary>Copies one part's values from <paramref name="from"/> onto <paramref name="to"/>, and nothing else.</summary>
    public static void Copy(string section, TriggerSettings from, TriggerSettings to)
    {
        switch (section)
        {
            case Lag:
                to.Enabled = from.Enabled;
                to.SimBelow = from.SimBelow;
                to.Seconds = from.Seconds;
                to.FrameP95AboveMs = from.FrameP95AboveMs;
                to.SpikeMs = from.SpikeMs;
                to.JoinGraceSeconds = from.JoinGraceSeconds;
                to.RecoverAbove = from.RecoverAbove;
                to.RunSeconds = from.RunSeconds;
                to.CooldownSeconds = from.CooldownSeconds;
                to.TimeClusters = from.TimeClusters;
                to.TellAdmins = from.TellAdmins;
                break;
            case Players:
                to.PlayerMine = from.PlayerMine;
                to.PlayerTest = from.PlayerTest;
                to.PlayerTestSeconds = from.PlayerTestSeconds;
                to.PlayerTestCooldownSeconds = from.PlayerTestCooldownSeconds;
                to.PlayerTestLowestSim = from.PlayerTestLowestSim;
                break;
            case Logs:
                to.DebugLogs = from.DebugLogs;
                break;
            case Advanced:
                to.NotRunning = from.NotRunning;
                to.Allocations = from.Allocations;
                break;
        }
    }

    /// <summary>True when one part holds the same values in both.</summary>
    public static bool Same(string section, TriggerSettings first, TriggerSettings second)
    {
        // The second with the first's part copied on reads the same as the second only when that part was the same.
        TriggerSettings baseline = Parts(second);
        TriggerSettings probe = Parts(second);
        Copy(section, first, probe);
        Writable(probe);
        return string.Equals(StateJson.Serialize(probe), StateJson.Serialize(baseline), StringComparison.Ordinal);
    }

    private static readonly PropertyInfo[] s_numbers = typeof(TriggerSettings).GetProperties()
        .Where(property => property.PropertyType == typeof(double) && property.CanRead && property.CanWrite)
        .ToArray();

    // Every part's values on a fresh copy, ready to be written.
    private static TriggerSettings Parts(TriggerSettings settings)
    {
        var copy = new TriggerSettings();

        foreach (string section in s_all)
            Copy(section, settings, copy);

        Writable(copy);
        return copy;
    }

    // A number box can hold "NaN", which can't be written as JSON. It becomes a value no setting can be saved with, so
    // a box holding it still counts as changed.
    private static void Writable(TriggerSettings settings)
    {
        foreach (PropertyInfo property in s_numbers)
        {
            if (property.GetValue(settings) is double value && (double.IsNaN(value) || double.IsInfinity(value)))
                property.SetValue(settings, double.MinValue);
        }
    }

    /// <summary>
    /// What the form shows after <paramref name="saved"/> was saved: what's saved now, so another admin's newer values
    /// show, apart from the other parts this admin changed since <paramref name="loaded"/> and hasn't saved yet, which
    /// keep what they typed.
    /// </summary>
    public static TriggerSettings AfterSave(string saved, TriggerSettings form, TriggerSettings loaded, TriggerSettings now)
    {
        foreach (string section in s_all)
        {
            if (section != saved && !Same(section, form, loaded))
                Copy(section, form, now);
        }

        return now;
    }
}
