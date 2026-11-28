using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PluginSdk.Clustering;
using PluginSdk.Commands;
using Sandbox;
using VRage.Game.ModAPI;

namespace LagNotes;

/// <summary>
/// !lagnotes sim answers with Monitor's latest figures. !lagnotes grids measures for 10 seconds, then lists the
/// costliest grids. !lagnotes status says how Monitor stands. !lagnotes inside looks inside a method, which takes
/// longer than one reply, so it's run twice: once to start it, and again for the result. They all return at once and
/// reply when Monitor has answered, because asking never happens on the game thread.
/// </summary>
[CommandRoot("lagnotes", "Lag notes", "Reads Monitor's numbers")]
public sealed class LagNotesCommands : CommandModule
{
    // Longer than the 25 s Monitor waits before it answers that it's still going, so the first ask always comes back
    // pending, and the second one gets the result Monitor kept.
    internal const int InsideSeconds = 30;

    [Command("sim", "Sim speed and frame time now")]
    [Permission(MyPromoteLevel.Admin)]
    public string Sim()
    {
        _ = ReplyAsync(Context, SimAsync);
        return "Asking Monitor.";
    }

    [Command("grids", "Measures for 10 s, then lists the 5 costliest grids")]
    [Permission(MyPromoteLevel.Admin)]
    public string Grids()
    {
        // Monitor's run log shows who started a run, so it names the admin who asked rather than this plugin.
        string requestedBy = Context.Caller.Name;
        _ = ReplyAsync(Context, () => GridsAsync(requestedBy));
        return "Measuring for 10 s.";
    }

    [Command("status", "Whether Monitor has data, and how far back its history goes")]
    [Permission(MyPromoteLevel.Admin)]
    public string Status()
    {
        _ = ReplyAsync(Context, () => StatusAsync(PluginCluster.Current));
        return "Asking Monitor.";
    }

    [Command("inside", "Looks inside a method for 30 s. Run it again after that for the result")]
    [Permission(MyPromoteLevel.Admin)]
    public string Inside(string method)
    {
        // Monitor keeps the result for whoever asked, by name, so the second run has to come from the same admin.
        string requestedBy = Context.Caller.Name;
        _ = ReplyAsync(Context, () => InsideAsync(PluginCluster.Current, method, requestedBy));
        return "Asking Monitor.";
    }

    private static async Task<string> SimAsync()
    {
        MonitorMessageReply<MonitorLatest> reply = await MonitorChannel.AskAsync<MonitorLatest>("latest", null, CancellationToken.None).ConfigureAwait(false);

        if (!reply.Ok)
            return reply.Error ?? "Monitor couldn't answer.";

        if (reply.Result is not { } latest)
            return "Monitor has no numbers yet.";

        return string.Format(CultureInfo.InvariantCulture, "Sim speed {0:0.00}, frame p99 {1:0.0} ms, {2:0.0} ms free.",
            latest.Frame.SimSpeed, latest.FrameP99, latest.Frame.AvailableMs);
    }

    private static async Task<string> GridsAsync(string requestedBy)
    {
        var options = new MonitorRunOptions { Seconds = 10, Lists = ["Grids"], RequestedBy = requestedBy };
        MonitorMessageReply<MonitorReply> reply = await MonitorChannel.AskAsync<MonitorReply>("measure", options, CancellationToken.None).ConfigureAwait(false);

        if (!reply.Ok)
            return reply.Error ?? "Monitor couldn't answer.";

        // Ten seconds fit in one reply. A longer run comes back pending, and its result follows on saved-run.
        if (reply.Pending || reply.Result is not { } run)
            return "The run is still going. Its result follows on Monitor's saved-run topic.";

        // A refusal is a normal answer, such as a run already going or the one-a-minute limit.
        if (run.State != "Finished")
        {
            string wait = run.RetryAfter is { } after ? " Try again in " + ((int)after.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " s." : string.Empty;
            return run.State + ": " + run.Message + wait;
        }

        var text = new StringBuilder();
        text.AppendFormat(CultureInfo.InvariantCulture, "Sim speed {0:0.00}", run.Frame?.SimSpeed ?? 0d).AppendLine();

        foreach (MonitorRow row in run.Lists.Where(list => list.List == "Grids").SelectMany(list => list.Rows).Take(5))
            text.AppendFormat(CultureInfo.InvariantCulture, "{0:0.00} ms/f {1} {2}", row.MainMs, row.Thread, row.Name).AppendLine();

        return text.ToString();
    }

    // The two below take the channel, so a test can ask through PluginSdk's standalone one.
    internal static async Task<string> StatusAsync(IPluginClusterProvider? channel)
    {
        MonitorMessageReply<MonitorStatus> reply = await MonitorChannel.AskAsync<MonitorStatus>(channel, "status", null, CancellationToken.None).ConfigureAwait(false);
        return StatusText(reply, DateTime.UtcNow);
    }

    internal static string StatusText(MonitorMessageReply<MonitorStatus> reply, DateTime now)
    {
        if (!reply.Ok)
            return reply.Error ?? "Monitor couldn't answer.";

        if (reply.Result is not { } status)
            return "Monitor sent no status.";

        var text = new StringBuilder();
        text.AppendLine(status.Connected ? "Connected: yes" : "Connected: no");

        if (status.Started is { } started)
            text.Append("Up for ").AppendLine(Span(now - started));
        else
            text.AppendLine("Not up yet");

        if (status.LastData is { } last)
            text.Append("Last data ").Append(Span(now - last)).AppendLine(" ago");
        else
            text.AppendLine("No data yet");

        text.AppendLine(status.RunGoing ? "A run is going" : "No run going");
        text.Append("History reaches back ").AppendLine(Span(status.HistoryReach));
        return text.ToString();
    }

    // Short and plain: "45 s", "12 min", "3 h 05 min", "2 d 4 h".
    private static string Span(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
            span = TimeSpan.Zero;

        if (span.TotalMinutes < 1d)
            return string.Format(CultureInfo.InvariantCulture, "{0} s", (int)span.TotalSeconds);

        if (span.TotalHours < 1d)
            return string.Format(CultureInfo.InvariantCulture, "{0} min", (int)span.TotalMinutes);

        if (span.TotalDays < 1d)
            return string.Format(CultureInfo.InvariantCulture, "{0} h {1:00} min", (int)span.TotalHours, span.Minutes);

        return string.Format(CultureInfo.InvariantCulture, "{0} d {1} h", (int)span.TotalDays, span.Hours);
    }

    // Monitor only looks inside a method a search has found, so this searches first. A method keeps its id, so running
    // this again with the same name asks the same again, and gets the result Monitor kept.
    internal static async Task<string> InsideAsync(IPluginClusterProvider? channel, string name, string requestedBy)
    {
        var search = new MonitorFindMethodsRequest { Text = name };
        MonitorMessageReply<List<MonitorMethod>> found = await MonitorChannel.AskAsync<List<MonitorMethod>>(channel, "find-methods", search, CancellationToken.None).ConfigureAwait(false);

        if (!found.Ok)
            return found.Error ?? "Monitor couldn't answer.";

        List<MonitorMethod> methods = found.Result ?? [];

        if (Pick(methods, name) is not { } method)
            return NotPickedText(methods, name);

        var request = new MonitorLookInsideRequest { MethodId = method.Id, Seconds = InsideSeconds, RequestedBy = requestedBy };
        MonitorMessageReply<MonitorInside> reply = await MonitorChannel.AskAsync<MonitorInside>(channel, "look-inside", request, CancellationToken.None).ConfigureAwait(false);

        return InsideText(reply, method.Name);
    }

    // Part of a name can match several methods. The one whose name is exactly what was typed wins, then the only one.
    internal static MonitorMethod? Pick(List<MonitorMethod> methods, string name) =>
        methods.Find(method => string.Equals(method.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? (methods.Count == 1 ? methods[0] : null);

    internal static string NotPickedText(List<MonitorMethod> methods, string name)
    {
        if (methods.Count == 0)
            return "Monitor has no method called " + name + " to look inside.";

        var text = new StringBuilder();
        text.AppendFormat(CultureInfo.InvariantCulture, "{0} methods match {1}. Run one of these:", methods.Count, name).AppendLine();

        foreach (MonitorMethod method in methods.Take(5))
            text.Append("!lagnotes inside ").AppendLine(method.Name);

        return text.ToString();
    }

    internal static string InsideText(MonitorMessageReply<MonitorInside> reply, string method)
    {
        if (!reply.Ok)
            return reply.Error ?? "Monitor couldn't answer.";

        // Still going, the first time and every time until it's done. Monitor keeps the result for 2 minutes after.
        if (reply.Pending)
        {
            var going = new StringBuilder();
            going.AppendFormat(CultureInfo.InvariantCulture, "Monitor is looking inside {0} for {1} s.", method, InsideSeconds).AppendLine();
            going.AppendFormat(CultureInfo.InvariantCulture, "Run !lagnotes inside {0} again after that for the result.", method).AppendLine();
            return going.ToString();
        }

        if (reply.Result is not { } inside)
            return "Monitor sent no result.";

        // A refusal is a normal answer, such as another look inside going or the one-a-minute limit.
        if (inside.State != "Finished")
            return inside.State + ": " + inside.Message;

        var text = new StringBuilder();
        text.AppendFormat(CultureInfo.InvariantCulture, "{0} ({1}) over {2} s", inside.Method, inside.Owner, inside.Seconds).AppendLine();
        text.AppendFormat(CultureInfo.InvariantCulture, "{0:0.00} ms/f, {1:0.00} ms/f of it its own", inside.MainMs, inside.SelfMs).AppendLine();

        foreach (MonitorRow row in inside.Rows.OrderByDescending(row => row.MainMs).Take(5))
            text.AppendFormat(CultureInfo.InvariantCulture, "{0:0.00} ms/f {1} {2}", row.MainMs, row.Thread, row.Name).AppendLine();

        return text.ToString();
    }

    // Replies go out on the game thread, and nothing waits for Monitor there. Nobody waits for this either, so every
    // failure is caught here and the admin always gets a reply.
    private static async Task ReplyAsync(CommandContext context, Func<Task<string>> ask)
    {
        string text;

        try
        {
            text = await Task.Run(ask).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // The whole error goes to the log, and the admin gets a short reply.
            Console.WriteLine(exception);
            text = "Asking Monitor failed. The server log says why.";
        }

        MySandboxGame.Static.Invoke(() => context.Respond(text), "LagNotes");
    }
}
