using AngleSharp.Dom;
using Bunit;
using SenX.Monitor.Browser.Components;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Browser.Services;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>Deleting for good happens after a yes, and after nothing else.</summary>
public sealed class TestsDocsDeleteFixTests
{
    private const string Server = "server-1";

    private static readonly DateTime s_time = new(2026, 11, 15, 3, 12, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, false)]
    public async Task A_run_is_deleted_only_after_a_yes(bool? answer, bool deleted)
    {
        SavedRun first = new("run-1", s_time, "Sam", 10d, 1d, 5d, false);
        SavedRun second = new("run-2", s_time.AddHours(-1d), "Sam", 10d, 1d, 5d, false);
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.RunsList, _ => new RunsView { Online = true, Indexed = true, Rows = [first, second] })
            .On<RunRequest>(MonitorOperations.RunRead, _ => RunViews.Of(new RunResultResponse(), "Main"))
            .On<RunRequest>(MonitorOperations.RunDelete, _ => new RunsView { Online = true, Indexed = true, Rows = [first] });
        var dialogs = new PageDialogs(answer);
        var zone = new ReaderClock();
        zone.UseUtc();
        await using var page = new DrawnPage(script, dialogs);
        using IRenderedComponent<RunsTab> tab = page.Draw<RunsTab>(p => p.Add(t => t.ServerId, Server).Add(t => t.Zone, zone).Add(t => t.Rights, new PageRights(true, false, false)));
        Assert.Equal(2, (await DrawnPage.RowsAsync(tab, "Saved runs")).Count);

        await tab.Find("button[aria-label='Delete the run from 2026-11-15 02:12']").ClickAsync();

        Assert.Contains("the run from 2026-11-15 02:12", Assert.Single(dialogs.Asked).Message, StringComparison.Ordinal);
        Assert.Equal(deleted ? [new RunRequest(Server, "run-2")] : [], script.Asked.Where(asked => asked.Operation == MonitorOperations.RunDelete).Select(asked => asked.Request));
        await DrawnPage.UntilAsync(tab, () => tab.FindAll("table[aria-label='Saved runs'] tbody tr").Count == (deleted ? 1 : 2));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, false)]
    public async Task Shorter_history_is_kept_only_after_a_yes_and_the_old_length_comes_back_after_a_no(bool? answer, bool deleted)
    {
        static SettingsView Keeping(int days) => new() { RetentionDays = days, MostRetentionDays = 7 };
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.SettingsRead, _ => Keeping(5))
            .On<SettingsSaveRequest>(MonitorOperations.SettingsSave, _ => new SettingsSaved([], Keeping(5)))
            .On<RetentionRequest>(MonitorOperations.RetentionSave, request => new SettingsSaved(["Kept for less."], Keeping(request.Days)));
        var dialogs = new PageDialogs(answer);
        await using var page = new DrawnPage(script, dialogs);
        using IRenderedComponent<LagSettings> settings = page.Draw<LagSettings>(p => p.Add(t => t.ServerId, Server));
        Assert.Equal("5 days", KeptFor(settings));

        await PickAsync(settings, "2 days");
        await SaveAsync(settings);

        Assert.Contains("older than 2 days, on all servers, now", Assert.Single(dialogs.Asked).Message, StringComparison.Ordinal);
        Assert.Equal(deleted ? [new RetentionRequest(Server, 2, DeleteOlder: true)] : [], script.Asked.Where(asked => asked.Operation == MonitorOperations.RetentionSave).Select(asked => asked.Request));
        Assert.Contains(deleted ? "Kept for less." : "That was left as it was.", settings.Markup, StringComparison.Ordinal);
        Assert.Equal(deleted ? "2 days" : "5 days", KeptFor(settings));
    }

    [Fact]
    public async Task Longer_history_deletes_nothing_so_nothing_is_asked()
    {
        static SettingsView Keeping(int days) => new() { RetentionDays = days, MostRetentionDays = 7 };
        PageScript script = new PageScript()
            .On<ServerRequest>(MonitorOperations.SettingsRead, _ => Keeping(5))
            .On<SettingsSaveRequest>(MonitorOperations.SettingsSave, _ => new SettingsSaved([], Keeping(5)))
            .On<RetentionRequest>(MonitorOperations.RetentionSave, request => new SettingsSaved([], Keeping(request.Days)));
        var dialogs = new PageDialogs();
        await using var page = new DrawnPage(script, dialogs);
        using IRenderedComponent<LagSettings> settings = page.Draw<LagSettings>(p => p.Add(t => t.ServerId, Server));

        await PickAsync(settings, "7 days");
        await SaveAsync(settings);

        Assert.Empty(dialogs.Asked);
        Assert.Equal([new RetentionRequest(Server, 7, DeleteOlder: false)], script.Asked.Where(asked => asked.Operation == MonitorOperations.RetentionSave).Select(asked => asked.Request));
        Assert.Equal("7 days", KeptFor(settings));
    }

    // The part of the settings with the history's length, which has a list and a Save button of its own.
    private static IElement History(IRenderedComponent<LagSettings> settings) =>
        settings.FindAll("details").Single(part => part.QuerySelector("summary")!.TextContent.Contains("History and logs", StringComparison.Ordinal));

    private static IElement Length(IRenderedComponent<LagSettings> settings) => History(settings).QuerySelector("select")!;

    private static string KeptFor(IRenderedComponent<LagSettings> settings)
    {
        IElement list = Length(settings);
        return list.QuerySelectorAll("option").Single(option => option.GetAttribute("value") == list.GetAttribute("value")).TextContent;
    }

    private static Task PickAsync(IRenderedComponent<LagSettings> settings, string length)
    {
        IElement list = Length(settings);
        return list.ChangeAsync(list.QuerySelectorAll("option").Single(option => option.TextContent == length).GetAttribute("value"));
    }

    private static Task SaveAsync(IRenderedComponent<LagSettings> settings) =>
        History(settings).QuerySelectorAll("button").Single(button => button.TextContent.Contains("Save", StringComparison.Ordinal)).ClickAsync();
}
