using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PluginSdk.Clustering;
using SenX.Monitor.Api;
using SenX.Monitor.Magnetar.Reporting;
using SenX.Monitor.Magnetar.World;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>
/// Monitor's topics on PluginSdk's plugin message channel, which is how other server plugins on Magnetar reach it: the
/// same tools as the server API, with JSON in and out, and nothing of Monitor's loaded into the plugin asking.
/// </summary>
public sealed class MessageApiTests
{
    private static readonly DateTime s_time = new(2026, 11, 17, 12, 0, 0, DateTimeKind.Utc);
    private static readonly string[] s_firstTwo = ["1", "2"];
    private static readonly MonitorList[] s_gridsAndMods = [MonitorList.Grids, MonitorList.Mods];

    private readonly FakeApi _api = new();
    private readonly ApiTopics _topics;

    public MessageApiTests() => _topics = new ApiTopics(() => _api);

    private async Task<MonitorMessageReply<T>> AskAsync<T>(string topic, object? request = null)
    {
        byte[]? payload = request == null ? null : Encoding.UTF8.GetBytes(ApiTopics.Serialize(request));
        byte[] reply = await _topics.AnswerAsync(topic, payload, CancellationToken.None);

        return ApiTopics.Deserialize<MonitorMessageReply<T>>(reply)!;
    }

    [Fact]
    public void Every_tool_of_the_server_api_has_a_topic()
    {
        // One per tool, and one to poll for finished runs in place of the event.
        Assert.Equal(23, ApiTopics.Topics.Count);
        Assert.Equal(ApiTopics.Topics.Count, new HashSet<string>(ApiTopics.Topics, StringComparer.Ordinal).Count);
    }

    [Fact]
    public async Task The_latest_figures_come_back_as_the_record_they_are_in_the_api()
    {
        MonitorMessageReply<MonitorLatest> reply = await AskAsync<MonitorLatest>(MonitorTopics.Latest);

        Assert.True(reply.Ok);
        Assert.Equal(MonitorTopics.Version, reply.Version);
        Assert.Equal(s_time, reply.Result!.Time);
        Assert.Equal(0.98d, reply.Result.Frame.SimSpeed, 6);
        Assert.Equal(3.5d, reply.Result.PartsMs["Physics"], 6);
    }

    [Fact]
    public async Task Enums_go_as_their_names_so_any_plugin_can_read_them()
    {
        byte[] reply = await _topics.AnswerAsync(MonitorTopics.Events, Encoding.UTF8.GetBytes("{\"From\":\"2026-11-17T11:00:00Z\",\"To\":\"2026-11-17T12:00:00Z\"}"), CancellationToken.None);
        string json = Encoding.UTF8.GetString(reply);

        Assert.Contains("\"Kind\":\"Save\"", json, StringComparison.Ordinal);
        Assert.Equal(new DateTime(2026, 11, 17, 11, 0, 0, DateTimeKind.Utc), _api.LastFrom);
    }

    [Fact]
    public async Task A_request_with_lists_by_name_reaches_the_tool_as_it_was_meant()
    {
        byte[] payload = Encoding.UTF8.GetBytes("{\"Source\":\"History\",\"Lists\":[\"Grids\",\"Mods\"],\"From\":\"2026-11-17T11:00:00Z\",\"To\":\"2026-11-17T12:00:00Z\"}");

        MonitorMessageReply<MonitorReply> reply = ApiTopics.Deserialize<MonitorMessageReply<MonitorReply>>(await _topics.AnswerAsync(MonitorTopics.Request, payload, CancellationToken.None))!;

        Assert.True(reply.Ok);
        Assert.Equal(MonitorSource.History, _api.LastRequest!.Source);
        Assert.Equal(s_gridsAndMods, _api.LastRequest.Lists);
        Assert.Equal(MonitorReplyState.Finished, reply.Result!.State);
    }

    [Fact]
    public async Task Leaving_the_lists_out_means_all_of_them_not_a_failure()
    {
        MonitorMessageReply<MonitorReply> reply = await AskAsync<MonitorReply>(MonitorTopics.Costs, new { From = s_time.AddHours(-1), To = s_time });

        Assert.True(reply.Ok);
        Assert.Empty(_api.LastLists!);
    }

    [Fact]
    public async Task A_cost_history_by_id_asks_for_that_row_and_by_name_for_that_name()
    {
        await AskAsync<List<MonitorCostPoint>>(MonitorTopics.CostHistory, new MonitorCostHistoryRequest(MonitorList.Grids, null, 42L, s_time.AddHours(-1), s_time));
        Assert.Equal("id 42", _api.LastCostRow);

        await AskAsync<List<MonitorCostPoint>>(MonitorTopics.CostHistory, new MonitorCostHistoryRequest(MonitorList.Mods, "Weapon Core", null, s_time.AddHours(-1), s_time));
        Assert.Equal("name Weapon Core", _api.LastCostRow);
    }

    [Fact]
    public async Task A_request_that_isnt_json_says_so()
    {
        byte[] reply = await _topics.AnswerAsync(MonitorTopics.History, Encoding.UTF8.GetBytes("{ not json"), CancellationToken.None);

        MonitorMessageReply<object> read = ApiTopics.Deserialize<MonitorMessageReply<object>>(reply)!;
        Assert.False(read.Ok);
        Assert.StartsWith("The request couldn't be read as JSON for topic history", read.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_topic_says_so()
    {
        MonitorMessageReply<object> reply = await AskAsync<object>("nothing-here");

        Assert.False(reply.Ok);
        Assert.Equal("Monitor has no topic called nothing-here.", reply.Error);
    }

    [Fact]
    public async Task Without_a_running_monitor_every_topic_says_so()
    {
        var topics = new ApiTopics(() => null);

        MonitorMessageReply<object> reply = ApiTopics.Deserialize<MonitorMessageReply<object>>(await topics.AnswerAsync(MonitorTopics.Status, null, CancellationToken.None))!;

        Assert.False(reply.Ok);
        Assert.Equal("Monitor isn't ready yet, or it has shut itself down. The server log says which.", reply.Error);
    }

    [Fact]
    public async Task A_reply_too_big_for_one_message_says_to_ask_for_less()
    {
        _api.ManyPlayers = 5000;

        byte[] reply = await _topics.AnswerAsync(MonitorTopics.Players, null, CancellationToken.None);

        Assert.True(reply.Length <= ApiTopics.MaxReplyBytes);
        MonitorMessageReply<object> read = ApiTopics.Deserialize<MonitorMessageReply<object>>(reply)!;
        Assert.False(read.Ok);
        Assert.StartsWith("The reply is larger than the 64 KB", read.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_longer_than_the_channel_waits_comes_back_pending_and_its_result_follows()
    {
        _topics.LongestWait = TimeSpan.FromMilliseconds(50);
        _api.Run = new TaskCompletionSource<MonitorReply>(TaskCreationOptions.RunContinuationsAsynchronously);

        MonitorMessageReply<MonitorReply> pending = await AskAsync<MonitorReply>(MonitorTopics.Measure, new MonitorRunOptions { RequestedBy = "Plugin", Seconds = 60 });

        Assert.True(pending.Ok);
        Assert.True(pending.Pending);
        Assert.Null(pending.Result);
        Assert.Equal("Plugin", _api.LastOptions!.RequestedBy);
        Assert.Equal(60, _api.LastOptions.Seconds);

        _topics.Listen();
        _api.Run.SetResult(new MonitorReply { State = MonitorReplyState.Finished });
        _api.RaiseRunFinished("7");

        // The result follows: runs-finished names the run, and saved-run gives it.
        MonitorMessageReply<MonitorRunsFinished> finished = await AskAsync<MonitorRunsFinished>(MonitorTopics.RunsFinished, new MonitorRunsFinishedRequest(0L));
        Assert.Equal("7", Assert.Single(finished.Result!.Runs).RunId);

        MonitorMessageReply<MonitorReply> saved = await AskAsync<MonitorReply>(MonitorTopics.SavedRun, new MonitorSavedRunRequest("7", []));
        Assert.True(saved.Ok);
        Assert.Equal("7", _api.LastSavedRun);
        Assert.Equal(MonitorReplyState.Finished, saved.Result!.State);
        _topics.StopListening();
    }

    [Fact]
    public async Task A_look_inside_that_outlasts_the_wait_gives_its_result_when_asked_again()
    {
        _topics.LongestWait = TimeSpan.FromMilliseconds(50);
        _api.Inside = new TaskCompletionSource<MonitorInside>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new MonitorLookInsideRequest("method-1", 60, "Plugin");

        MonitorMessageReply<MonitorInside> pending = await AskAsync<MonitorInside>(MonitorTopics.LookInside, request);
        Assert.True(pending.Pending);
        Assert.Equal(1, _api.InsideCalls);

        // Asked again while it's going: still going, and no second one started.
        MonitorMessageReply<MonitorInside> stillGoing = await AskAsync<MonitorInside>(MonitorTopics.LookInside, request with { Seconds = 30 });
        Assert.True(stillGoing.Pending);
        Assert.Equal(1, _api.InsideCalls);

        _api.Inside.SetResult(new MonitorInside { State = MonitorReplyState.Finished, Method = "method-1" });

        MonitorMessageReply<MonitorInside> done = await AskAsync<MonitorInside>(MonitorTopics.LookInside, request);
        Assert.True(done.Ok);
        Assert.False(done.Pending);
        Assert.Equal("method-1", done.Result!.Method);
        Assert.Equal(MonitorReplyState.Finished, done.Result.State);
        Assert.Equal(1, _api.InsideCalls);

        // The result is given once. Asking after that is a new look inside.
        await AskAsync<MonitorInside>(MonitorTopics.LookInside, request);
        Assert.Equal(2, _api.InsideCalls);
    }

    [Fact]
    public async Task A_look_inside_for_another_method_or_plugin_isnt_answered_from_one_still_going()
    {
        _topics.LongestWait = TimeSpan.FromMilliseconds(50);
        _api.Inside = new TaskCompletionSource<MonitorInside>(TaskCreationOptions.RunContinuationsAsynchronously);

        await AskAsync<MonitorInside>(MonitorTopics.LookInside, new MonitorLookInsideRequest("method-1", 60, "Plugin"));
        await AskAsync<MonitorInside>(MonitorTopics.LookInside, new MonitorLookInsideRequest("method-2", 60, "Plugin"));
        await AskAsync<MonitorInside>(MonitorTopics.LookInside, new MonitorLookInsideRequest("method-1", 60, "Other plugin"));

        Assert.Equal(3, _api.InsideCalls);
        _api.Inside.SetResult(new MonitorInside());
    }

    [Fact]
    public async Task An_audit_that_outlasts_the_wait_gives_its_result_when_asked_again()
    {
        _topics.LongestWait = TimeSpan.FromMilliseconds(50);
        _api.Audit = new TaskCompletionSource<MonitorAudit>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new MonitorAuditRequest(s_firstTwo, 60, "Plugin");

        Assert.True((await AskAsync<MonitorAudit>(MonitorTopics.Audit, request)).Pending);
        Assert.True((await AskAsync<MonitorAudit>(MonitorTopics.Audit, request)).Pending);

        _api.Audit.SetResult(new MonitorAudit { State = MonitorReplyState.Finished, Seconds = 60 });

        MonitorMessageReply<MonitorAudit> done = await AskAsync<MonitorAudit>(MonitorTopics.Audit, request);
        Assert.False(done.Pending);
        Assert.Equal(60, done.Result!.Seconds);
        Assert.Equal(1, _api.AuditCalls);
    }

    [Fact]
    public async Task A_look_inside_that_failed_after_its_first_reply_says_so_when_asked_again()
    {
        _topics.LongestWait = TimeSpan.FromMilliseconds(50);
        _api.Inside = new TaskCompletionSource<MonitorInside>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new MonitorLookInsideRequest("method-1", 60, "Plugin");

        Assert.True((await AskAsync<MonitorInside>(MonitorTopics.LookInside, request)).Pending);
        _api.Inside.SetException(new InvalidOperationException("Broke."));

        MonitorMessageReply<MonitorInside> failed = await AskAsync<MonitorInside>(MonitorTopics.LookInside, request);
        Assert.False(failed.Ok);
        Assert.Equal("It failed after its first reply. The server log says why.", failed.Error);
    }

    [Fact]
    public async Task A_look_inside_nobody_collected_in_time_is_not_given_as_a_new_one()
    {
        _topics.LongestWait = TimeSpan.FromMilliseconds(50);
        _topics.KeptFor = TimeSpan.FromMilliseconds(20);
        _api.Inside = new TaskCompletionSource<MonitorInside>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new MonitorLookInsideRequest("method-1", 60, "Plugin");

        Assert.True((await AskAsync<MonitorInside>(MonitorTopics.LookInside, request)).Pending);
        _api.Inside.SetResult(new MonitorInside { State = MonitorReplyState.Finished, Method = "old" });

        // Finished well over the time it's kept, the same request is a new look inside, not the old result.
        Waits.ForMilliseconds(200);
        _api.Inside = new TaskCompletionSource<MonitorInside>(TaskCreationOptions.RunContinuationsAsynchronously);
        MonitorMessageReply<MonitorInside> fresh = await AskAsync<MonitorInside>(MonitorTopics.LookInside, request);

        Assert.True(fresh.Pending);
        Assert.Equal(2, _api.InsideCalls);
        _api.Inside.SetResult(new MonitorInside());
    }

    [Fact]
    public async Task An_audit_collected_in_time_is_given_after_a_wait()
    {
        _topics.LongestWait = TimeSpan.FromMilliseconds(50);
        _api.Audit = new TaskCompletionSource<MonitorAudit>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new MonitorAuditRequest(s_firstTwo, 60, "Plugin");

        Assert.True((await AskAsync<MonitorAudit>(MonitorTopics.Audit, request)).Pending);
        _api.Audit.SetResult(new MonitorAudit { State = MonitorReplyState.Finished, Seconds = 60 });
        Waits.ForMilliseconds(200);

        MonitorMessageReply<MonitorAudit> done = await AskAsync<MonitorAudit>(MonitorTopics.Audit, request);

        Assert.False(done.Pending);
        Assert.Equal(60, done.Result!.Seconds);
        Assert.Equal(1, _api.AuditCalls);
    }

    [Fact]
    public async Task Sixteen_looks_inside_are_kept_and_finished_ones_make_room()
    {
        _topics.LongestWait = TimeSpan.FromMilliseconds(20);
        _api.Inside = new TaskCompletionSource<MonitorInside>(TaskCreationOptions.RunContinuationsAsynchronously);

        for (int i = 0; i < 16; i++)
            await AskAsync<MonitorInside>(MonitorTopics.LookInside, new MonitorLookInsideRequest("method-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), 60, "Plugin"));

        // Full of ones still going: a seventeenth isn't kept, so asking it again starts it again.
        var extra = new MonitorLookInsideRequest("method-extra", 60, "Plugin");
        await AskAsync<MonitorInside>(MonitorTopics.LookInside, extra);
        await AskAsync<MonitorInside>(MonitorTopics.LookInside, extra);
        Assert.Equal(18, _api.InsideCalls);

        // A kept one is still answered as going, not started again.
        Assert.True((await AskAsync<MonitorInside>(MonitorTopics.LookInside, new MonitorLookInsideRequest("method-3", 60, "Plugin"))).Pending);
        Assert.Equal(18, _api.InsideCalls);

        // Once they've finished, a new one goes in, and asking it again doesn't start it again.
        _api.Inside.SetResult(new MonitorInside());
        _api.Inside = new TaskCompletionSource<MonitorInside>(TaskCreationOptions.RunContinuationsAsynchronously);
        await AskAsync<MonitorInside>(MonitorTopics.LookInside, extra);
        Assert.True((await AskAsync<MonitorInside>(MonitorTopics.LookInside, extra)).Pending);
        Assert.Equal(19, _api.InsideCalls);
        _api.Inside.SetResult(new MonitorInside());
    }

    [Fact]
    public async Task Finished_runs_follow_an_api_registered_after_the_topics_went_on()
    {
        // What MessageApi.Step does every frame: Monitor registers its API at game ready, which can be after this.
        FakeApi? current = null;
        var topics = new ApiTopics(() => current);
        topics.Listen();

        current = _api;
        topics.Listen();
        _api.RaiseRunFinished("late");

        MonitorMessageReply<MonitorRunsFinished> finished = await RunsSinceAsync(topics, 0L);
        Assert.Equal("late", Assert.Single(finished.Result!.Runs).RunId);

        // A replaced API is let go, and the new one followed.
        var replacement = new FakeApi();
        current = replacement;
        topics.Listen();
        _api.RaiseRunFinished("old");
        replacement.RaiseRunFinished("new");

        MonitorMessageReply<MonitorRunsFinished> next = await RunsSinceAsync(topics, finished.Result.Cursor);
        Assert.Equal("new", Assert.Single(next.Result!.Runs).RunId);
        topics.StopListening();
    }

    private static async Task<MonitorMessageReply<MonitorRunsFinished>> RunsSinceAsync(ApiTopics topics, long after)
    {
        byte[] payload = Encoding.UTF8.GetBytes(ApiTopics.Serialize(new MonitorRunsFinishedRequest(after)));
        return ApiTopics.Deserialize<MonitorMessageReply<MonitorRunsFinished>>(await topics.AnswerAsync(MonitorTopics.RunsFinished, payload, CancellationToken.None))!;
    }

    [Fact]
    public void Plugin_services_that_never_start_are_logged_once_after_a_minute_and_again_after_they_went()
    {
        string directory = Path.Combine(Path.GetTempPath(), "monitor-messages-" + Guid.NewGuid().ToString("N"));
        TextWriter console = Console.Out;
        using var written = new StringWriter();
        Console.SetOut(written);

        try
        {
            // The provider goes after Monitor's handlers on it, as on a server.
            using var provider = new StandalonePluginProvider(directory);
            using var messages = new MessageApi(() => _api, new ClusterServices());

            for (int i = 0; i < 59; i++)
                messages.NoteUnavailable();

            Assert.Equal(0, ServicesMissingLines(written.ToString()));

            for (int i = 0; i < 61; i++)
                messages.NoteUnavailable();

            Assert.Equal(1, ServicesMissingLines(written.ToString()));

            // Once they were on, losing them again is said again.
            messages.Register(provider, MonitorTopics.PluginId);

            for (int i = 0; i < 60; i++)
                messages.NoteUnavailable();

            Assert.Equal(2, ServicesMissingLines(written.ToString()));
        }
        finally
        {
            Console.SetOut(console);

            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    private static int ServicesMissingLines(string text)
    {
        const string line = "Other plugins can't reach Monitor yet, because Magnetar's plugin services haven't started.";
        int count = 0;

        for (int at = text.IndexOf(line, StringComparison.Ordinal); at >= 0; at = text.IndexOf(line, at + 1, StringComparison.Ordinal))
            count++;

        return count;
    }

    [Fact]
    public async Task A_requesters_label_on_a_request_is_one_short_line()
    {
        await AskAsync<MonitorReply>(MonitorTopics.Request, new MonitorRequest { Source = MonitorSource.Run, RequestedBy = "Plugin\r\n[Error] forged " + new string('x', 200) });

        Assert.NotNull(_api.LastRequest);
        Assert.DoesNotContain('\n', _api.LastRequest!.RequestedBy);
        Assert.DoesNotContain('\r', _api.LastRequest.RequestedBy);
        Assert.True(_api.LastRequest.RequestedBy.Length <= 64);
    }

    [Fact]
    public async Task A_short_run_comes_back_with_its_result()
    {
        _api.Run = new TaskCompletionSource<MonitorReply>();
        _api.Run.SetResult(new MonitorReply { State = MonitorReplyState.Refused, Message = "One a minute." });

        MonitorMessageReply<MonitorReply> reply = await AskAsync<MonitorReply>(MonitorTopics.Measure, new MonitorRunOptions { RequestedBy = "Plugin" });

        Assert.False(reply.Pending);
        Assert.Equal(MonitorReplyState.Refused, reply.Result!.State);
        Assert.Equal("One a minute.", reply.Result.Message);
    }

    [Fact]
    public async Task Finished_runs_are_polled_with_a_cursor_in_place_of_the_event()
    {
        _topics.Listen();

        MonitorMessageReply<MonitorRunsFinished> none = await AskAsync<MonitorRunsFinished>(MonitorTopics.RunsFinished, new MonitorRunsFinishedRequest(0L));
        Assert.Empty(none.Result!.Runs);

        _api.RaiseRunFinished("1");
        _api.RaiseRunFinished("2");

        MonitorMessageReply<MonitorRunsFinished> first = await AskAsync<MonitorRunsFinished>(MonitorTopics.RunsFinished, new MonitorRunsFinishedRequest(none.Result.Cursor));
        Assert.Equal(s_firstTwo, first.Result!.Runs.Select(run => run.RunId), StringComparer.Ordinal);
        Assert.False(first.Result.Missed);

        _api.RaiseRunFinished("3");

        MonitorMessageReply<MonitorRunsFinished> next = await AskAsync<MonitorRunsFinished>(MonitorTopics.RunsFinished, new MonitorRunsFinishedRequest(first.Result.Cursor));
        Assert.Equal("3", Assert.Single(next.Result!.Runs).RunId);

        _topics.StopListening();
    }

    [Fact]
    public async Task A_poller_that_fell_behind_is_told_it_missed_runs()
    {
        _topics.Listen();
        _api.RaiseRunFinished("first");
        MonitorMessageReply<MonitorRunsFinished> start = await AskAsync<MonitorRunsFinished>(MonitorTopics.RunsFinished, new MonitorRunsFinishedRequest(0L));

        for (int i = 0; i < 40; i++)
            _api.RaiseRunFinished(i.ToString(System.Globalization.CultureInfo.InvariantCulture));

        MonitorMessageReply<MonitorRunsFinished> behind = await AskAsync<MonitorRunsFinished>(MonitorTopics.RunsFinished, new MonitorRunsFinishedRequest(start.Result!.Cursor));

        Assert.True(behind.Result!.Missed);
        Assert.Equal(32, behind.Result.Runs.Count);
        _topics.StopListening();
    }

    [Fact]
    public async Task Another_plugin_reaches_monitor_through_the_standalone_provider()
    {
        string directory = Path.Combine(Path.GetTempPath(), "monitor-messages-" + Guid.NewGuid().ToString("N"));

        try
        {
            using var provider = new StandalonePluginProvider(directory);
            using var messages = new MessageApi(() => _api, new ClusterServices());
            messages.Register(provider, MonitorTopics.PluginId);

            // What another plugin does: ask Monitor's id, on its own node.
            NodeContext node = provider.Context;
            Task<PluginResult> asking = provider.RequestAsync(
                MonitorTopics.PluginId,
                new PluginTarget { Kind = PluginTargetKind.Node, Node = node.Node, Incarnation = node.Incarnation },
                MonitorTopics.Status,
                Encoding.UTF8.GetBytes("{}"),
                Guid.NewGuid(),
                TimeSpan.FromSeconds(10),
                CancellationToken.None);

            // The handlers start on the game thread, which here is this loop.
            for (int i = 0; i < 2000 && !asking.IsCompleted; i++)
            {
                provider.Update();
                await Task.Delay(5);
            }

            PluginResult result = await asking;
            Assert.Equal(PluginResultCode.Success, result.Code);

            MonitorMessageReply<MonitorStatus> reply = ApiTopics.Deserialize<MonitorMessageReply<MonitorStatus>>(result.Payload)!;
            Assert.True(reply.Ok);
            Assert.True(reply.Result!.Connected);
            Assert.Equal(TimeSpan.FromHours(1), reply.Result.HistoryReach);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Disposing_takes_monitors_topics_off_the_channel()
    {
        string directory = Path.Combine(Path.GetTempPath(), "monitor-messages-" + Guid.NewGuid().ToString("N"));

        try
        {
            using var provider = new StandalonePluginProvider(directory);
            var messages = new MessageApi(() => _api, new ClusterServices());
            messages.Register(provider, MonitorTopics.PluginId);
            messages.Dispose();

            // Registering again only works once the old handlers are gone.
            using IDisposable again = provider.RegisterHandler(MonitorTopics.PluginId, MonitorTopics.Status, _ => Task.FromResult<byte[]>([]));
            Assert.NotNull(again);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>A server API with fixed answers, which keeps what it was asked. The sample's tests use it too.</summary>
    internal sealed class FakeApi : IMonitorServerApi
    {
        /// <summary>The time its answers are from.</summary>
        public static DateTime Now => s_time;

        /// <summary>What a method search finds.</summary>
        public List<MonitorMethod> Methods { get; } = [];

        public string? LastMethodSearch { get; private set; }

        public string? LastInsideMethod { get; private set; }

        public string? LastInsideRequestedBy { get; private set; }

        public MonitorRequest? LastRequest { get; private set; }

        public MonitorRunOptions? LastOptions { get; private set; }

        public IReadOnlyCollection<MonitorList>? LastLists { get; private set; }

        public DateTime LastFrom { get; private set; }

        public string? LastCostRow { get; private set; }

        public int ManyPlayers { get; set; }

        public TaskCompletionSource<MonitorReply>? Run { get; set; }

        public TaskCompletionSource<MonitorInside>? Inside { get; set; }

        public TaskCompletionSource<MonitorAudit>? Audit { get; set; }

        public int InsideCalls { get; private set; }

        public int AuditCalls { get; private set; }

        public string? LastSavedRun { get; private set; }

        public string Server => string.Empty;

        public int Version => 5;

        public event Action<MonitorRunFinished>? RunFinished;

        public event Action<MonitorSample>? SampleRecorded
        {
            add
            {
                // The topics never listen to samples.
            }

            remove
            {
                // Nothing was added.
            }
        }

        public event Action<MonitorEvent>? EventRecorded
        {
            add
            {
                // The topics never listen to events.
            }

            remove
            {
                // Nothing was added.
            }
        }

        public event Action<MonitorIncident>? IncidentChanged
        {
            add
            {
                // Never raised on Magnetar.
            }

            remove
            {
                // Nothing was added.
            }
        }

        public void RaiseRunFinished(string id) => RunFinished?.Invoke(new MonitorRunFinished(string.Empty, id));

        public MonitorLatest? Latest() =>
            new(s_time, new MonitorFrame(0.98d, 12d, 40d, 4d), 30d, new Dictionary<string, double>(StringComparer.Ordinal) { ["Physics"] = 3.5d }, null);

        public MonitorStatus Status() => new(true, s_time.AddHours(-2), s_time, false, null, TimeSpan.FromHours(1));

        public Task<MonitorReply> RequestAsync(MonitorRequest request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new MonitorReply { State = MonitorReplyState.Finished, Source = request.Source });
        }

        public Task<IReadOnlyList<MonitorPlayerNow>> PlayersAsync(CancellationToken cancellationToken)
        {
            var players = new List<MonitorPlayerNow>();

            for (int i = 0; i < ManyPlayers; i++)
                players.Add(new MonitorPlayerNow("Player number " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), i, "TAG", 30d, 1d, 1d, 1d, 0d, 0L));

            return Task.FromResult<IReadOnlyList<MonitorPlayerNow>>(players);
        }

        public Task<IReadOnlyList<MonitorFactionNow>> FactionsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MonitorFactionNow>>([]);

        public Task<IReadOnlyList<MonitorRow>> TopAsync(MonitorList list, int count, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MonitorRow>>([]);

        public Task<IReadOnlyList<MonitorSample>> SamplesAsync(DateTime from, DateTime to, IReadOnlyCollection<MonitorList> lists, int top, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MonitorSample>>([]);

        public Task<MonitorHistory> HistoryAsync(DateTime from, DateTime to, CancellationToken cancellationToken) =>
            Task.FromResult(new MonitorHistory(new MonitorRange(from, to), null, [], [], []));

        public Task<MonitorReply> CostsAsync(DateTime from, DateTime to, IReadOnlyCollection<MonitorList> lists, CancellationToken cancellationToken)
        {
            LastLists = lists;
            return Task.FromResult(new MonitorReply { State = MonitorReplyState.Finished });
        }

        public Task<IReadOnlyList<MonitorCostPoint>> CostHistoryAsync(MonitorList list, string name, DateTime from, DateTime to, CancellationToken cancellationToken)
        {
            LastCostRow = "name " + name;
            return Task.FromResult<IReadOnlyList<MonitorCostPoint>>([]);
        }

        public Task<IReadOnlyList<MonitorCostPoint>> CostHistoryAsync(MonitorList list, long id, DateTime from, DateTime to, CancellationToken cancellationToken)
        {
            LastCostRow = "id " + id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Task.FromResult<IReadOnlyList<MonitorCostPoint>>([]);
        }

        public Task<byte[]?> ChartImageAsync(MonitorChart chart, DateTime from, DateTime to, int width, int height, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);

        public Task<IReadOnlyList<MonitorEvent>> EventsAsync(DateTime from, DateTime to, CancellationToken cancellationToken)
        {
            LastFrom = from;
            return Task.FromResult<IReadOnlyList<MonitorEvent>>([new MonitorEvent(string.Empty, s_time, MonitorEventKind.Save, "The world was saved.")]);
        }

        public Task<MonitorComparison> CompareAsync(MonitorRange before, MonitorRange after, IReadOnlyCollection<MonitorList> lists, CancellationToken cancellationToken) =>
            Task.FromResult(new MonitorComparison(null, null, []));

        public Task<MonitorReply> MeasureAsync(MonitorRunOptions options, CancellationToken cancellationToken)
        {
            LastOptions = options;
            return Run?.Task ?? Task.FromResult(new MonitorReply());
        }

        public MonitorRunProgress? CurrentRun() => null;

        public Task<IReadOnlyList<MonitorSavedRun>> SavedRunsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MonitorSavedRun>>([]);

        public async Task<MonitorReply> SavedRunAsync(string? id, IReadOnlyCollection<MonitorList> lists, CancellationToken cancellationToken)
        {
            LastSavedRun = id;
            Task<MonitorReply>? finished = Run?.Task;
            return finished is { IsCompleted: true } ? await finished.ConfigureAwait(false) : new MonitorReply();
        }

        public Task<IReadOnlyList<MonitorIncident>> IncidentsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MonitorIncident>>([]);

        public Task<IReadOnlyList<MonitorMethod>> FindMethodsAsync(string text, CancellationToken cancellationToken)
        {
            LastMethodSearch = text;
            return Task.FromResult<IReadOnlyList<MonitorMethod>>(Methods.FindAll(method => System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(method.Name, text, System.Globalization.CompareOptions.OrdinalIgnoreCase) >= 0));
        }

        public Task<MonitorInside> LookInsideAsync(string methodId, int seconds, string requestedBy, CancellationToken cancellationToken)
        {
            InsideCalls++;
            LastInsideMethod = methodId;
            LastInsideRequestedBy = requestedBy;
            return Inside?.Task ?? Task.FromResult(new MonitorInside());
        }

        public Task<IReadOnlyList<MonitorPatchedMethod>> PatchesAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MonitorPatchedMethod>>([]);

        public Task<MonitorAudit> AuditAsync(IReadOnlyCollection<string> methods, int seconds, string requestedBy, CancellationToken cancellationToken)
        {
            AuditCalls++;
            return Audit?.Task ?? Task.FromResult(new MonitorAudit());
        }
    }
}
