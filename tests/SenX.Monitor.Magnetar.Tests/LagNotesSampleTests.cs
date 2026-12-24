using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using LagNotes;
using PluginSdk.Clustering;
using SenX.Monitor.Magnetar.Reporting;
using SenX.Monitor.Magnetar.World;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>
/// The ServerApiConsumer sample's commands, asked through PluginSdk's standalone channel of Monitor's own topics, so
/// what a live test sees can be checked without a server: its records read Monitor's JSON, and its replies say what
/// came back. The commands' Context only exists in a game, so these call what the commands call.
/// </summary>
public sealed class LagNotesSampleTests : IDisposable
{
    private const string Method = "MyCubeGrid.UpdateAfterSimulation";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-lagnotes-" + Guid.NewGuid().ToString("N"));
    private readonly MessageApiTests.FakeApi _api = new();
    private readonly StandalonePluginProvider _provider;
    private readonly MessageApi _messages;

    public LagNotesSampleTests()
    {
        _provider = new StandalonePluginProvider(_directory);
        _messages = new MessageApi(() => _api, new ClusterServices());
        _messages.Register(_provider, Api.MonitorTopics.PluginId);
    }

    public void Dispose()
    {
        // The provider goes after Monitor's handlers on it, as on a server.
        _messages.Dispose();
        _provider.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    // Starts the ask, then runs the handlers, which start on the game thread: here, this loop.
    private async Task<T> PumpAsync<T>(Func<Task<T>> ask)
    {
        Task<T> asking = ask();

        for (int i = 0; i < 2000 && !asking.IsCompleted; i++)
        {
            _provider.Update();
            await Task.Delay(5);
        }

        return await asking;
    }

    private static string Lines(params string[] lines) => string.Join(Environment.NewLine, lines) + Environment.NewLine;

    [Fact]
    public async Task Status_says_how_monitor_stands()
    {
        MonitorMessageReply<MonitorStatus> reply = await PumpAsync(() => MonitorChannel.AskAsync<MonitorStatus>(_provider, "status", null, CancellationToken.None));

        // The fake started 2 hours before its last data, and keeps an hour of history.
        Assert.Equal(
            Lines("Connected: yes", "Up for 2 h 05 min", "Last data 5 min ago", "No run going", "History reaches back 1 h 00 min"),
            LagNotesCommands.StatusText(reply, MessageApiTests.FakeApi.Now.AddMinutes(5)));

        // What the command sends: the same, with the time now.
        string text = await PumpAsync(() => LagNotesCommands.StatusAsync(_provider));
        Assert.StartsWith("Connected: yes" + Environment.NewLine, text, StringComparison.Ordinal);
        Assert.EndsWith("No run going" + Environment.NewLine + "History reaches back 1 h 00 min" + Environment.NewLine, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Status_reads_plainly_from_seconds_to_days_and_before_the_world_is_up()
    {
        DateTime now = MessageApiTests.FakeApi.Now;
        var reply = new MonitorMessageReply<MonitorStatus>
        {
            Ok = true,
            Result = new MonitorStatus { LastData = now.AddSeconds(-45), RunGoing = true, HistoryReach = new TimeSpan(2, 4, 30, 0) },
        };

        Assert.Equal(Lines("Connected: no", "Not up yet", "Last data 45 s ago", "A run is going", "History reaches back 2 d 4 h"), LagNotesCommands.StatusText(reply, now));

        // A clock a little behind Monitor's doesn't make a time ago negative.
        reply.Result.LastData = now.AddSeconds(3);
        reply.Result.Started = null;
        Assert.Contains("Last data 0 s ago" + Environment.NewLine, LagNotesCommands.StatusText(reply, now), StringComparison.Ordinal);

        reply.Result.LastData = null;
        Assert.Contains("No data yet" + Environment.NewLine, LagNotesCommands.StatusText(reply, now), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_monitor_the_replies_say_why()
    {
        // No plugin services at all.
        Assert.Equal("Monitor isn't running on this server.", await LagNotesCommands.StatusAsync(null));
        Assert.Equal("Monitor isn't running on this server.", await LagNotesCommands.InsideAsync(null, Method, "Admin"));

        // Plugin services, but nothing answering Monitor's topics.
        _messages.Dispose();
        const string notInstalled = "Monitor isn't installed on this server, or it's an older version without topics.";
        Assert.Equal(notInstalled, await PumpAsync(() => LagNotesCommands.StatusAsync(_provider)));
        Assert.Equal(notInstalled, await PumpAsync(() => LagNotesCommands.InsideAsync(_provider, Method, "Admin")));
    }

    [Fact]
    public async Task A_look_inside_asked_twice_is_pending_then_gives_the_result_monitor_kept()
    {
        _messages.Topics.LongestWait = TimeSpan.FromMilliseconds(50);
        _api.Methods.Add(new Api.MonitorMethod("method-1", Method, "Game"));
        _api.Inside = new TaskCompletionSource<Api.MonitorInside>(TaskCreationOptions.RunContinuationsAsynchronously);

        string first = await PumpAsync(() => LagNotesCommands.InsideAsync(_provider, Method, "Admin"));

        Assert.Equal(Lines("Monitor is looking inside " + Method + " for 30 s.", "Run !lagnotes inside " + Method + " again after that for the result."), first);
        Assert.Equal(Method, _api.LastMethodSearch);
        Assert.Equal("method-1", _api.LastInsideMethod);
        Assert.Equal("Admin", _api.LastInsideRequestedBy);

        // Asked again while it's going: the same reply, and no second one started.
        Assert.Equal(first, await PumpAsync(() => LagNotesCommands.InsideAsync(_provider, Method, "Admin")));
        Assert.Equal(1, _api.InsideCalls);

        _api.Inside.SetResult(new Api.MonitorInside
        {
            State = Api.MonitorReplyState.Finished,
            Method = Method,
            Owner = "Game",
            Seconds = 30,
            MainMs = 3.1d,
            SelfMs = 0.4d,
            Rows =
            [
                new Api.MonitorInsideRow(string.Empty, "MyCubeGrid.UpdatePhysicsShape", "Game", 12.5d, 0.7d, 0d, 4.4d),
                new Api.MonitorInsideRow("method-2", "MyGridConveyorSystem.UpdateAfterSimulation", "Game", 1240d, 1.6d, 0d, 2.1d),
                new Api.MonitorInsideRow("method-3", "ExampleShieldLogic.UpdateAfter", "Mod: Example Shields", 3d, 0.1d, 0.3d, 1.1d),
            ],
        });

        string second = await PumpAsync(() => LagNotesCommands.InsideAsync(_provider, Method, "Admin"));

        // Costliest first, with the thread each one's time went on.
        Assert.Equal(
            Lines(
                Method + " (Game) over 30 s",
                "3.10 ms/f, 0.40 ms/f of it its own",
                "1.60 ms/f Main MyGridConveyorSystem.UpdateAfterSimulation",
                "0.70 ms/f Main MyCubeGrid.UpdatePhysicsShape",
                "0.10 ms/f Mixed ExampleShieldLogic.UpdateAfter"),
            second);
        Assert.Equal(1, _api.InsideCalls);
    }

    [Fact]
    public async Task Part_of_a_name_picks_the_only_match_and_several_are_listed_to_pick_from()
    {
        _api.Methods.Add(new Api.MonitorMethod("method-1", Method, "Game"));
        _api.Methods.Add(new Api.MonitorMethod("method-2", "MyCubeGrid.UpdateBeforeSimulation", "Game"));
        _api.Methods.Add(new Api.MonitorMethod("method-3", "ExampleShieldLogic.UpdateAfter", "Mod: Example Shields"));

        Assert.Equal(
            Lines("2 methods match mycubegrid.update. Run one of these:", "!lagnotes inside " + Method, "!lagnotes inside MyCubeGrid.UpdateBeforeSimulation"),
            await PumpAsync(() => LagNotesCommands.InsideAsync(_provider, "mycubegrid.update", "Admin")));
        Assert.Equal("Monitor has no method called Nothing to look inside.", await PumpAsync(() => LagNotesCommands.InsideAsync(_provider, "Nothing", "Admin")));
        Assert.Equal(0, _api.InsideCalls);

        // The only match, and a name typed exactly, whatever its case, though another name contains it.
        var methods = new List<MonitorMethod>
        {
            new() { Id = "a", Name = "MyGrid.Update10" },
            new() { Id = "b", Name = "MyGrid.Update" },
        };
        Assert.Equal("b", LagNotesCommands.Pick(methods, "mygrid.update")!.Id);
        Assert.Null(LagNotesCommands.Pick(methods, "MyGrid"));
        Assert.Equal("a", LagNotesCommands.Pick(methods.GetRange(0, 1), "Update")!.Id);
    }

    [Fact]
    public void A_refused_or_failed_look_inside_says_why()
    {
        var refused = new MonitorMessageReply<MonitorInside>
        {
            Ok = true,
            Result = new MonitorInside { State = "Refused", Message = "Plugins can only do this once a minute. Try again in 40 s." },
        };
        Assert.Equal("Refused: Plugins can only do this once a minute. Try again in 40 s.", LagNotesCommands.InsideText(refused, Method));

        var failed = new MonitorMessageReply<MonitorInside> { Ok = false, Error = "It failed after its first reply. The server log says why." };
        Assert.Equal("It failed after its first reply. The server log says why.", LagNotesCommands.InsideText(failed, Method));

        Assert.Equal("Monitor sent no result.", LagNotesCommands.InsideText(new MonitorMessageReply<MonitorInside> { Ok = true }, Method));
    }

    [Fact]
    public async Task The_wiki_copies_the_sample_as_it_is()
    {
        // The code files, line for line, built into this assembly so it checks them wherever it runs. The project file
        // isn't compared, because build tools can rewrite its conditions.
        string[] wiki = await ResourceAsync("Wiki/API.md");

        foreach (string file in new[] { "MonitorChannel.cs", "LagNotesCommands.cs" })
            Assert.True(HasBlock(wiki, await ResourceAsync("Sample/" + file)), file + " in docs/wiki/API.md isn't the same as the sample's.");
    }

    private static async Task<string[]> ResourceAsync(string name)
    {
        // The reader closes the stream.
        using var reader = new StreamReader(typeof(LagNotesSampleTests).Assembly.GetManifestResourceStream(name)
                                            ?? throw new FileNotFoundException(name + " isn't built into the tests."));
        string text = await reader.ReadToEndAsync().ConfigureAwait(false);
        // The newline that ends the file ends its last line, so it doesn't make an empty line after it.
        string[] lines = text.TrimEnd('\r', '\n').Split('\n');

        for (int i = 0; i < lines.Length; i++)
            lines[i] = lines[i].TrimEnd('\r');

        return lines;
    }

    // Whether the page has the code as one whole block: a fence, every line of it, and a fence.
    private static bool HasBlock(string[] page, string[] code)
    {
        for (int start = 1; start + code.Length < page.Length; start++)
        {
            if (!page[start - 1].StartsWith("```", StringComparison.Ordinal) || !string.Equals(page[start + code.Length], "```", StringComparison.Ordinal))
                continue;

            int same = 0;

            while (same < code.Length && string.Equals(page[start + same], code[same], StringComparison.Ordinal))
                same++;

            if (same == code.Length)
                return true;
        }

        return false;
    }
}
