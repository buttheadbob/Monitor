using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using SenX.Monitor.Browser.Components;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Services;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>What the buttons that start work on a server, or change its alerts, send and say.</summary>
public sealed class ServerButtonTests
{
    private const string Server = "a/1";

    private static readonly PageRights s_operator = new(true, false, false);
    private static readonly DateTime s_early = new(2026, 11, 20, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime s_late = new(2026, 11, 20, 9, 30, 5, DateTimeKind.Utc);
    private static readonly SavedRun s_old = new("old", s_early, "Sam", 10d, 1d, 15d, true);

    private static ReaderClock Zone
    {
        get
        {
            var zone = new ReaderClock();
            zone.UseUtc();
            return zone;
        }
    }

    // Quasar's own words when its deadline passes, and an answer the browser gave up waiting for.
    public static TheoryData<string, bool> NoAnswerInTime => new()
    {
        { "The operation deadline expired; a write outcome may be unknown.", false },
        { "Quasar took too long to answer.", true },
    };

    private static JSException Late(string message, bool gaveUp) => gaveUp ? new JSException(message, new OperationCanceledException()) : new JSException(message);

    private static RunsView Idle(params SavedRun[] rows) => new() { Online = true, Indexed = true, Rows = rows };

    private static RunsView Measuring(params SavedRun[] rows) => Idle(rows) with { Running = true, RunningMine = true, RunningBy = "Sam", Ends = s_late };

    private static IRenderedComponent<RunsTab> Runs(DrawnPage page) =>
        page.Draw<RunsTab>(p => p.Add(t => t.ServerId, Server).Add(t => t.Zone, Zone).Add(t => t.Rights, s_operator));

    // The runs asked for in full, in order.
    private static List<string> Opened(PageScript script) =>
        script.Asked.Where(asked => asked.Operation == MonitorOperations.RunRead).Select(asked => ((RunRequest)asked.Request).Id).ToList();

    private static T Sent<T>(PageScript script, string operation) => (T)Assert.Single(script.Asked, asked => asked.Operation == operation).Request;

    [Fact]
    public async Task Start_run_sends_what_the_reader_filled_in()
    {
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.RunsList, _ => Idle())
            .On<RunStart>(MonitorOperations.RunBegin, _ => new RunStarted(null, Measuring()));
        await using var page = new DrawnPage(script);
        using IRenderedComponent<RunsTab> tab = Runs(page);

        await tab.Field("Seconds").ChangeAsync("25");
        await tab.Field("Also time physics clusters").ChangeAsync(false);
        await tab.Field("Player").ChangeAsync("Alex");
        await tab.Field("Faction").ChangeAsync("MINE");
        await tab.Field("Block type").ChangeAsync("Drill");
        await tab.Button("Start run").ClickAsync();

        Assert.Equal(new RunStart(Server, 25, false) { Player = "Alex", Faction = "MINE", BlockType = "Drill" }, Sent<RunStart>(script, MonitorOperations.RunBegin));
    }

    [Fact]
    public async Task A_run_going_on_says_whose_it_is_and_when_it_ends_and_a_second_cant_start()
    {
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.RunsList, _ => Idle())
            .On<RunStart>(MonitorOperations.RunBegin, _ => new RunStarted(null, Measuring()));
        await using var page = new DrawnPage(script);
        using IRenderedComponent<RunsTab> tab = Runs(page);

        Assert.False(tab.Button("Start run").HasAttribute("disabled"));
        await tab.Button("Start run").ClickAsync();

        Assert.True(Assert.Single(tab.FindAll("button"), button => button.TextContent.Trim().StartsWith("Measuring", StringComparison.Ordinal)).HasAttribute("disabled"));
        Assert.Contains("A run by Sam ends at 09:30:05.", tab.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Only_the_readers_own_run_opens_by_itself_when_it_ends(bool mine)
    {
        RunsView now = Idle(s_old);
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.RunsList, _ => now)
            .On<RunStart>(MonitorOperations.RunBegin, _ => new RunStarted(null, Measuring(s_old)))
            .On<RunRequest>(MonitorOperations.RunRead, request => new RunView { StartedBy = "whoever began " + request.Id });
        await using var page = new DrawnPage(script);
        using IRenderedComponent<RunsTab> tab = Runs(page);
        await tab.Button("Start run").ClickAsync();

        // The next look finds it still going.
        now = Measuring(s_old);
        tab.Render(p => p.Add(t => t.Tick, 1));
        Assert.Equal(["old"], Opened(script));

        now = Idle(new SavedRun("new", s_late, "Sam", 10d, 1d, 15d, mine), s_old);
        tab.Render(p => p.Add(t => t.Tick, 2));

        Assert.Equal(mine ? ["old", "new"] : ["old"], Opened(script));
        Assert.Contains("started by whoever began " + (mine ? "new" : "old"), tab.Markup, StringComparison.Ordinal);
        Assert.False(tab.Button("Start run").HasAttribute("disabled"));
    }

    [Fact]
    public async Task A_run_the_server_refuses_says_why_and_can_be_tried_again()
    {
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.RunsList, _ => Idle())
            .On<RunStart>(MonitorOperations.RunBegin, _ => new RunStarted("Another run is going on.", Idle()));
        await using var page = new DrawnPage(script);
        using IRenderedComponent<RunsTab> tab = Runs(page);

        await tab.Button("Start run").ClickAsync();

        Assert.Contains("Another run is going on.", tab.Markup, StringComparison.Ordinal);
        Assert.False(tab.Button("Start run").HasAttribute("disabled"));
    }

    [Fact]
    public async Task A_run_quasar_turns_down_says_it_didnt_start()
    {
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.RunsList, _ => Idle())
            .On<RunStart>(MonitorOperations.RunBegin, _ => throw new JSException("Not allowed.\n   at some script"));
        await using var page = new DrawnPage(script);
        using IRenderedComponent<RunsTab> tab = Runs(page);

        await tab.Button("Start run").ClickAsync();

        string said = tab.WordsOf(".monitor-details", before: true);
        Assert.Contains("The run didn't start. Not allowed.", said, StringComparison.Ordinal);
        Assert.DoesNotContain("some script", said, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(NoAnswerInTime))]
    public async Task A_run_with_no_answer_in_time_says_it_may_have_started(string message, bool gaveUp)
    {
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.RunsList, _ => Idle())
            .On<RunStart>(MonitorOperations.RunBegin, _ => throw Late(message, gaveUp));
        await using var page = new DrawnPage(script);
        using IRenderedComponent<RunsTab> tab = Runs(page);

        await tab.Button("Start run").ClickAsync();

        string said = tab.WordsOf(".monitor-details", before: true);
        Assert.Contains("The run may have started, and is in the list below when it's done.", said, StringComparison.Ordinal);
        Assert.DoesNotContain("didn't start", said, StringComparison.Ordinal);
    }

    private static readonly string[] s_patched = ["A.One()", "B.Two()", "C.Three()"];

    private static PageScript Patched() => new PageScript().On<ServerRequest>(MonitorOperations.PatchesRead, _ => new PatchesView
    {
        Methods = [.. s_patched.Select(method => new PatchedMethod(method, [new MethodPatch("Some plugin", "Prefix")]))],
    });

    private static IRenderedComponent<PatchesTab> Patches(DrawnPage page) =>
        page.Draw<PatchesTab>(p => p.Add(t => t.ServerId, Server).Add(t => t.Zone, Zone).Add(t => t.Rights, s_operator).Add(t => t.Memory, new PageMemory()));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_audit_measures_the_chosen_methods_and_a_result_that_fails_once_is_asked_for_again(bool quasarFails)
    {
        int looks = 0;
        PageScript script = Patched()
            .On<AuditRequest>(MonitorOperations.AuditBegin, _ => new LiveStarted(true, 0, null))
            .On<ServerRequest>(MonitorOperations.AuditRead, _ => ++looks switch
            {
                1 when quasarFails => throw new JSException("503"),
                1 => new AuditView { Problem = "The server didn't answer." },
                _ => new AuditView { Seconds = 45, Rows = [new AuditedMethod("C.Three()", "Some plugin", 12.5d, 0.25d, 1.5d, 0.125d)] },
            });
        await using var page = new DrawnPage(script);
        using IRenderedComponent<PatchesTab> tab = Patches(page);
        await DrawnPage.RowsAsync(tab, "Patched methods");
        Assert.True(tab.Button("Audit 0 chosen").HasAttribute("disabled"));

        await tab.Find("input[aria-label='Audit A.One()']").ChangeAsync(true);
        await tab.Find("input[aria-label='Audit B.Two()']").ChangeAsync(true);
        await tab.Find("input[aria-label='Audit C.Three()']").ChangeAsync(true);
        await tab.Find("input[aria-label='Audit B.Two()']").ChangeAsync(false);
        await tab.Field("Audit for this many seconds").ChangeAsync("45");
        await tab.Button("Audit 2 chosen").ClickAsync();

        AuditRequest sent = Sent<AuditRequest>(script, MonitorOperations.AuditBegin);
        Assert.Equal((Server, 45), (sent.Server, sent.Seconds));
        Assert.Equal(["A.One()", "C.Three()"], sent.Methods.Order(StringComparer.Ordinal), StringComparer.Ordinal);

        Assert.Equal(2, looks);
        Assert.Contains("Last audit, over 45 s", tab.Markup, StringComparison.Ordinal);
        Assert.Equal(["C.Three()", "Some plugin", "12.5", "0.250", "1.500", "0.125"], Assert.Single(await DrawnPage.RowsAsync(tab, "Last audit")).Select(cell => cell.Text), StringComparer.Ordinal);
        Assert.Empty(tab.FindAll(".quasar-notice"));
    }

    [Fact]
    public async Task An_audit_that_doesnt_begin_says_why_and_no_result_is_asked_for()
    {
        PageScript script = Patched().On<AuditRequest>(MonitorOperations.AuditBegin, _ => new LiveStarted(false, 0, "Another audit is going on."));
        await using var page = new DrawnPage(script);
        using IRenderedComponent<PatchesTab> tab = Patches(page);
        await DrawnPage.RowsAsync(tab, "Patched methods");

        await tab.Find("input[aria-label='Audit A.One()']").ChangeAsync(true);
        await tab.Button("Audit 1 chosen").ClickAsync();

        Assert.Contains("Another audit is going on.", tab.Markup, StringComparison.Ordinal);
        Assert.Equal(0, script.Count(MonitorOperations.AuditRead));
        Assert.False(tab.Button("Audit 1 chosen").HasAttribute("disabled"));
    }

    private static List<string> Trail(IRenderedComponent<InsideTab> tab) =>
        tab.FindAll("nav[aria-label='Methods looked inside'] button").Select(step => step.TextContent.Trim()).ToList();

    [Fact]
    public async Task Look_inside_times_a_method_and_then_what_it_calls_and_only_what_began_is_in_the_trail()
    {
        bool refuse = false;
        PageScript script = new PageScript()
            .On<InsideSearch>(MonitorOperations.InsideFind, _ => new InsideFound(null, [new InsideMethod("id-1", "Outer.Run", "Some plugin")]))
            .On<InsideRequest>(MonitorOperations.InsideBegin, _ => refuse ? new LiveStarted(false, 0, "Another method is being timed.") : new LiveStarted(true, 0, null))
            .On<ServerRequest>(MonitorOperations.InsideRead, _ => new InsideView { Finished = true, Calls = [new InsideCall("id-2", "Inner.Work", "The game", 2d, 0.5d, 0d, 1d, "Main", 100d)] });
        await using var page = new DrawnPage(script);
        using IRenderedComponent<InsideTab> tab = page.Draw<InsideTab>(p => p.Add(t => t.ServerId, Server).Add(t => t.Rights, s_operator).Add(t => t.Memory, new PageMemory()));
        await DrawnPage.RowsAsync(tab, "Methods");
        await tab.Field("Time for this many seconds").ChangeAsync("7");

        await tab.Find("button[aria-label='Look inside Outer.Run']").ClickAsync();

        Assert.Equal(new InsideRequest(Server, "id-1", "Outer.Run", 7), Sent<InsideRequest>(script, MonitorOperations.InsideBegin));
        Assert.Equal(["Outer.Run"], Trail(tab));
        Assert.Equal("Inner.Work", Assert.Single(await DrawnPage.RowsAsync(tab, "What it calls"))[0].Text);

        await tab.Find("button[aria-label='Look inside Inner.Work']").ClickAsync();
        Assert.Equal(["Outer.Run", "Inner.Work"], Trail(tab));

        // Back to the first one, which is looked inside again.
        await tab.FindAll("nav[aria-label='Methods looked inside'] button")[0].ClickAsync();
        Assert.Equal(["Outer.Run"], Trail(tab));
        Assert.Equal(3, script.Count(MonitorOperations.InsideBegin));

        refuse = true;
        await DrawnPage.RowsAsync(tab, "What it calls");
        await tab.Find("button[aria-label='Look inside Inner.Work']").ClickAsync();

        Assert.Equal(["Outer.Run"], Trail(tab));
        Assert.Contains("Another method is being timed.", tab.Markup, StringComparison.Ordinal);
    }

    private static readonly string[] s_webhookButtons = ["Save webhook", "Send a test", "Remove this server's webhook"];

    private static IRenderedComponent<DiscordSettings> Discord(DrawnPage page) =>
        page.Draw<DiscordSettings>(p => p.Add(t => t.ServerId, Server).Add(t => t.Zone, Zone));

    [Fact]
    public async Task The_webhook_buttons_wait_until_what_is_set_up_was_read()
    {
        var read = new TaskCompletionSource<object?>();
        PageScript script = new PageScript().OnLater<ServerRequest>(MonitorOperations.DiscordRead, _ => read.ComesAsync());
        await using var page = new DrawnPage(script);
        using IRenderedComponent<DiscordSettings> settings = Discord(page);

        Assert.All(s_webhookButtons, name => Assert.True(settings.Button(name).HasAttribute("disabled"), name));

        read.SetResult(new DiscordView { WatchingLag = true });
        await DrawnPage.UntilAsync(settings, () => !settings.Button("Save webhook").HasAttribute("disabled"));

        Assert.All(s_webhookButtons, name => Assert.False(settings.Button(name).HasAttribute("disabled"), name));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_webhook_is_saved_tested_and_removed_for_this_server_or_for_all(bool forAll)
    {
        var view = new DiscordView { WatchingLag = true };
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.DiscordRead, _ => view)
            .On<WebhookSaveRequest>(MonitorOperations.WebhookSave, _ => new DiscordSaved(true, "Saved it.", view with { HasOwnWebhook = true }))
            .On<WebhookRequest>(MonitorOperations.WebhookTest, _ => new DiscordSaved(true, "Posted it.", view))
            .On<WebhookRequest>(MonitorOperations.WebhookRemove, _ => new DiscordSaved(true, "Removed it.", view));
        await using var page = new DrawnPage(script);
        using IRenderedComponent<DiscordSettings> settings = Discord(page);

        await settings.Field("For all servers").ChangeAsync(forAll);
        await settings.Field("Webhook URL").ChangeAsync("the address");
        Assert.Equal("the address", settings.Field("Webhook URL").GetAttribute("value"));

        await settings.Button("Save webhook").ClickAsync();
        Assert.Equal(new WebhookSaveRequest(Server, forAll, "the address"), Sent<WebhookSaveRequest>(script, MonitorOperations.WebhookSave));
        Assert.True(string.IsNullOrEmpty(settings.Field("Webhook URL").GetAttribute("value")));
        Assert.Contains("Saved it.", settings.Markup, StringComparison.Ordinal);
        Assert.Contains("This server has its own webhook.", settings.Markup, StringComparison.Ordinal);

        await settings.Button("Send a test").ClickAsync();
        Assert.Equal(new WebhookRequest(Server, forAll), Sent<WebhookRequest>(script, MonitorOperations.WebhookTest));
        Assert.Contains("Posted it.", settings.Markup, StringComparison.Ordinal);

        await settings.Button(forAll ? "Remove the shared webhook" : "Remove this server's webhook").ClickAsync();
        Assert.Equal(new WebhookRequest(Server, forAll), Sent<WebhookRequest>(script, MonitorOperations.WebhookRemove));
        Assert.Contains("Removed it.", settings.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_webhook_that_wasnt_saved_stays_in_the_box(bool quasarFails)
    {
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.DiscordRead, _ => new DiscordView())
            .On<WebhookSaveRequest>(MonitorOperations.WebhookSave, _ => quasarFails ? throw new JSException("No address like that.") : new DiscordSaved(false, "No address like that.", new DiscordView()));
        await using var page = new DrawnPage(script);
        using IRenderedComponent<DiscordSettings> settings = Discord(page);

        await settings.Field("Webhook URL").ChangeAsync("nearly an address");
        await settings.Button("Save webhook").ClickAsync();

        Assert.Equal("nearly an address", settings.Field("Webhook URL").GetAttribute("value"));
        Assert.Contains("No address like that.", settings.Markup, StringComparison.Ordinal);
        Assert.False(settings.Button("Save webhook").HasAttribute("disabled"));
    }
}

/// <summary>Finds what a reader would, by the words on it.</summary>
internal static class DrawnPageFinds
{
    public static IElement Button<T>(this IRenderedComponent<T> page, string text) where T : IComponent =>
        Assert.Single(page.FindAll("button"), button => button.TextContent.Trim() == text);

    /// <summary>The box, switch or list with this label.</summary>
    public static IElement Field<T>(this IRenderedComponent<T> page, string label) where T : IComponent
    {
        IElement found = Assert.Single(page.FindAll("label"), row => row.TextContent.Trim() == label);
        return found.QuerySelector("input") ?? page.Find("[id='" + found.GetAttribute("for") + "']");
    }

    /// <summary>The words in this part of the page, or in everything next to it that comes before.</summary>
    public static string WordsOf<T>(this IRenderedComponent<T> page, string selector, bool before = false) where T : IComponent
    {
        IElement part = page.Find(selector);
        return before ? string.Join(' ', part.ParentElement!.Children.TakeWhile(child => child != part).Select(child => child.TextContent)) : part.TextContent;
    }
}
