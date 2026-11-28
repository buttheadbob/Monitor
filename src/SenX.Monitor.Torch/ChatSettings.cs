#nullable enable
using SenX.Monitor.Contracts;
using SenX.Monitor.Magnetar.Reporting;
using SenX.Monitor.Services;

namespace SenX.Monitor.Torch;

/// <summary>
/// Saves what a chat command turned on or off. On Torch the lag settings are Monitor's own saved ones, so a change made
/// in chat is saved like one made on the Incidents tab: the tab shows it, saving the tab keeps it, and it lasts through a
/// restart. Saving writes a file, so it happens off the game thread, one change at a time in the order the commands came.
/// </summary>
internal sealed class ChatSettings(MonitorSettings settings)
{
    private readonly object _gate = new();
    private Task _last = Task.CompletedTask;

    /// <summary>True once every save asked for so far has finished. Tests wait for it.</summary>
    public bool SavesFinished
    {
        get
        {
            lock (_gate)
                return _last.IsCompleted;
        }
    }

    /// <summary>Saves a change after any saves still waiting. Nothing is thrown back: a failure goes to the log.</summary>
    public void Keep(Action<TriggerSettings> change)
    {
        lock (_gate)
            _last = _last.ContinueWith(_ => Save(change), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    /// <summary>
    /// What a reply says when Monitor's services didn't start, so a change made in chat can't be saved. The change still
    /// applies to the worker, so the reply says how long it lasts.
    /// </summary>
    public const string NotSaved = "Monitor didn't start properly, so this isn't saved and lasts until the server restarts.";

    /// <summary>
    /// Runs a command whose change is saved, then saves what <paramref name="change"/> gives for its reply: the value the
    /// command itself set, never one read back from the worker, which may not have the saved settings yet straight after
    /// a start. A null change, such as for a refusal or a usage reply, saves nothing. With no <paramref name="chat"/>,
    /// because Monitor didn't start properly, the command is told nothing is saved, so its reply doesn't say it is, and
    /// the reply then says how long the change lasts.
    /// </summary>
    public static string Keep(ChatSettings? chat, Func<bool, string> command, Func<string, Action<TriggerSettings>?> change)
    {
        string reply = command(chat != null);

        if (change(reply) is not { } save)
            return reply;

        if (chat == null)
            return reply + " " + NotSaved;

        chat.Keep(save);
        return reply;
    }

    /// <summary>
    /// The switch "!monitor advanced" turned on or off, read from the command's own words the way
    /// <see cref="AdminActions.Advanced"/> reads them. Null when there's nothing to save: asking what's on, a usage reply,
    /// or a refusal, so a measurement this server can't make is never saved as on.
    /// </summary>
    public static Action<TriggerSettings>? AdvancedChange(string[] words, string reply)
    {
        if (reply == AdminActions.NotRunningUnavailable || reply == AdminActions.AllocsUnavailable || words.Length != 2)
            return null;

        bool? on = words[1].ToLowerInvariant() switch
        {
            "on" or "true" or "yes" => true,
            "off" or "false" or "no" => false,
            _ => null,
        };

        if (on is not { } value)
            return null;

        if (string.Equals(words[0], "notrunning", StringComparison.OrdinalIgnoreCase))
            return saved => saved.NotRunning = value;

        if (string.Equals(words[0], "allocs", StringComparison.OrdinalIgnoreCase))
            return saved => saved.Allocations = value;

        return null;
    }

    private void Save(Action<TriggerSettings> change)
    {
        try
        {
            // A command that changed nothing, such as turning on what was already on, writes nothing.
            TriggerSettings now = settings.Triggers;
            TriggerSettings changed = now.Copy();
            change(changed);

            if (!string.Equals(StateJson.Serialize(changed), StateJson.Serialize(now), StringComparison.Ordinal))
                settings.ChangeTriggers(change);
        }
        catch (Exception exception)
        {
            MonitorLogSink.Error(nameof(ChatSettings), "Monitor couldn't save a setting changed in chat. It applies until the server restarts.", exception);
        }
    }
}
