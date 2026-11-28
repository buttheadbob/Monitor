#nullable enable
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;

namespace SenX.Monitor.Torch.Ui.Tabs;

/// <summary>Lag Monitor noticed by itself, with the evidence it kept, and what counts as lag.</summary>
public sealed class IncidentsTab : MonitorTab
{
    private static readonly TimeSpan s_around = TimeSpan.FromMinutes(5);

    private readonly ChartBoard _board;
    private readonly Notice _nothing = new();
    private readonly ReportGrid _list;
    private readonly StackPanel _shownPanel = new();
    private readonly FlowGrid _chart = new();
    private readonly TextBlock _heading = Look.Heading();
    private readonly TextBlock _unusual = Look.Hint();
    private readonly Button _copy;
    private readonly StackPanel _evidence = new();
    private readonly Limits _limits;
    private readonly PasswordBox _webhook = new() { Width = 300d, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock _webhookState = Look.Hint();
    private readonly TextBlock _webhookNote = Look.Hint();
    private readonly TextBlock _lagNote = Look.Hint();
    private readonly TextBlock _playersNote = Look.Hint();
    private readonly TextBlock _logsNote = Look.Hint();
    private readonly TextBlock _advancedNote = Look.Hint();

    // What a server that can't make a measurement shows beside its switch, as on Quasar's page.
    private readonly TextBlock _notRunningNa = Hidden(Look.Label("n/a on this server"));
    private readonly TextBlock _allocsNa = Hidden(Look.Label("n/a on this server"));
    private readonly TextBlock _notRunningWhy = Hidden(Look.Hint(NotRunningUnavailableText));
    private readonly TextBlock _allocsWhy = Hidden(Look.Hint(AllocsUnavailableText));
    private StoredIncident? _shown;

    /// <summary>Why Not running measures nothing on a server that can't read the game thread's CPU time. The same words as Quasar's page.</summary>
    public const string NotRunningUnavailableText = "Monitor can't read the game thread's CPU time on this server. Not running measures nothing there.";

    /// <summary>Why Who allocates measures nothing on a server whose .NET can't count allocations. The same words as Quasar's page.</summary>
    public const string AllocsUnavailableText = "This server's .NET version can't count what each call allocates. Who allocates measures nothing there.";

    public IncidentsTab(MonitorView page) : base(page)
    {
        _board = NewBoard();
        _limits = new Limits(Services.Settings.Triggers);
        _copy = Look.Action("Copy as text", (_, _) => CopyShown());

        _list = new ReportGrid()
            .Text("When", nameof(IncidentLine.When), stretch: false)
            .Text("What", nameof(IncidentLine.What))
            .Text("Lasted", nameof(IncidentLine.Lasted), stretch: false)
            .Number("Lowest sim", nameof(IncidentLine.LowestSim))
            .Number("Worst frame ms", nameof(IncidentLine.WorstFrameMs), "0")
            .Button<IncidentLine>("View", row => Show(row.Id));

        _chart.Children.Add(_board.Chart("cause", "What was using the frame", wide: true));

        _shownPanel.Visibility = Visibility.Collapsed;
        _shownPanel.Children.Add(Look.Row(_heading, _copy));
        _shownPanel.Children.Add(_unusual);
        _shownPanel.Children.Add(_chart);
        _shownPanel.Children.Add(_evidence);

        Add(
            Look.Hint("Monitor watches for lag by itself, measures it, and keeps the evidence here, so a problem overnight can still be looked at in the morning."),
            Settings("What counts as lag", _limits.LagRow, _lagNote, Look.Action("Save", (_, _) => SaveLimits(_lagNote, TriggerSections.Lag))),
            Settings("What players can run", _limits.PlayerRow, _playersNote, Look.Action("Save", (_, _) => SaveLimits(_playersNote, TriggerSections.Players))),
            Settings("History and logs", _limits.LogsRow, _logsNote, Look.Action("Save", (_, _) => SaveLimits(_logsNote, TriggerSections.Logs)), Look.Hint("How long history is kept is chosen at the top of this page, for all servers.")),
            Settings("Advanced", AdvancedRow(), _advancedNote, Look.Action("Save", (_, _) => SaveLimits(_advancedNote, TriggerSections.Advanced)), _notRunningWhy, _allocsWhy),
            DiscordSettings(),
            _nothing,
            _list,
            _shownPanel);
    }

    private Expander Settings(string title, WrapPanel row, TextBlock note, Button save, params UIElement[] hints)
    {
        save.Margin = new Thickness(0, 0, 14, 6);
        row.Children.Add(save);

        StackPanel content = Look.Stack(row);

        foreach (UIElement hint in hints)
            content.Children.Add(hint);

        content.Children.Add(note);
        return Folded(title, content);
    }

    // Each switch with what it says on a server that can't make that measurement.
    private WrapPanel AdvancedRow() => Look.Row(_limits.NotRunningBox, _notRunningNa, _limits.AllocationsBox, _allocsNa);

    // Shown only once the server has said it can't make that measurement.
    private static TextBlock Hidden(TextBlock text)
    {
        text.Visibility = Visibility.Collapsed;
        return text;
    }

    // Known once the server has said, which can be after the tab is first shown, so it's checked on every refresh.
    private void ShowAvailability()
    {
        bool noNotRunning = Services.Collector.NotRunningUnavailable(ServerId);
        bool noAllocs = Services.Collector.AllocationsUnavailable(ServerId);
        _notRunningNa.Visibility = Look.VisibleIf(noNotRunning);
        _notRunningWhy.Visibility = Look.VisibleIf(noNotRunning);
        _allocsNa.Visibility = Look.VisibleIf(noAllocs);
        _allocsWhy.Visibility = Look.VisibleIf(noAllocs);
    }

    private static Expander Folded(string title, UIElement content)
    {
        var expander = new Expander { Header = title, Content = content, Margin = new Thickness(0, 0, 0, 8) };
        expander.SetResourceReference(ForegroundProperty, Look.TextKey);
        return expander;
    }

    private Expander DiscordSettings()
    {
        WrapPanel row = Look.Row(
            Look.Field("Webhook URL", _webhook),
            Look.Action("Save", (_, _) => SaveWebhook()),
            Look.Action("Remove", (_, _) => RemoveWebhook()),
            Look.Action("Send a test", (_, _) => TestWebhook()));

        return Folded("Discord alerts", Look.Stack(
            Look.Hint("Posts to a Discord webhook when lag is noticed, when the evidence is in, and when it ends."),
            _webhookState,
            row,
            _webhookNote));
    }

    public override void Shown()
    {
        _webhookState.Text = Services.Settings.HasOwnWebhook(ServerId) ? "A webhook is saved." : "No webhook is saved, so nothing is posted.";
        Refresh();
    }

    public override void Refresh()
    {
        // A chat command can turn watching, Debug logs or an advanced measurement on or off while this is on screen.
        _limits.Follow(Services.Settings.Triggers);
        ShowAvailability();

        List<IncidentInfo> incidents = Services.Incidents.List(ServerId);

        _nothing.Text = incidents.Count == 0 ? "No lag noticed in the history kept." : null;
        _list.Visibility = Look.VisibleIf(incidents.Count > 0);
        _list.Show(incidents.ConvertAll(incident => new IncidentLine(
            incident.Id,
            Look.When(incident.Opened),
            incident.Reason,
            LastedText(incident),
            incident.LowestSim,
            incident.WorstFrameMs)));

        // Evidence can arrive while it's on show.
        if (_shown != null && _shown.Evidence.Exists(evidence => evidence.Report == null && evidence.Lost == null))
            ShowDetail(Services.Incidents.Load(ServerId, _shown.Id));
    }

    private void Show(string id)
    {
        StoredIncident? incident = Services.Incidents.Load(ServerId, id);

        // Worked out once, because a chart whose window kept moving would be rebuilt on every refresh.
        if (incident != null)
            _board.Show(new ChartRequest("overview", ServerId, 0, From: incident.Opened - s_around, To: (incident.Closed ?? DateTime.UtcNow) + s_around));

        ShowDetail(incident);
    }

    private void ShowDetail(StoredIncident? incident)
    {
        _shown = incident;
        _shownPanel.Visibility = Look.VisibleIf(incident != null);

        if (incident is not { } shown)
            return;

        _heading.Text = MonitorIncidents.ReasonOf(shown) + " at " + Look.When(shown.Opened);
        _unusual.Text = shown.Unusual.Count > 0 ? "Unusual for this server when it began: " + string.Join("; ", shown.Unusual) + "." : string.Empty;
        _unusual.Visibility = Look.VisibleIf(shown.Unusual.Count > 0);

        _evidence.Children.Clear();

        foreach (IncidentEvidence evidence in shown.Evidence)
            AddEvidence(evidence);
    }

    private void AddEvidence(IncidentEvidence evidence)
    {
        if (evidence.Report is not { } report)
        {
            _evidence.Children.Add(evidence.Lost != null ? new Notice { Text = evidence.Lost } : Look.Hint("Still gathering the evidence."));
            return;
        }

        _evidence.Children.Add(Look.Heading("Noticed at " + Look.Clock(evidence.Time)));

        if (report.NoRun != null)
            _evidence.Children.Add(Look.Hint("No run for this one, because " + report.NoRun + "."));

        var columns = new FlowGrid(FlowGrid.TableColumn, FlowGrid.TableGap);

        if (report.Frames.Count > 0)
        {
            ReportGrid frames = new ReportGrid()
                .Text("Took most", nameof(FrameLine.Part))
                .Text("GC", nameof(FrameLine.Collection), stretch: false)
                .Number("ms", nameof(FrameLine.Ms), "0.0");

            frames.Show(report.Frames.ConvertAll(frame => new FrameLine(BiggestPart(frame), CollectionText(frame), frame.Ms)));
            columns.Children.Add(Look.Section("Worst frames just before", frames));
        }

        if (report.Run == null && report.SlowCalls.Count > 0)
            columns.Children.Add(Look.Section("Slowest single calls", RunReportView.SlowCalls(report.SlowCalls)));

        _evidence.Children.Add(columns);

        if (report.Run is { } run)
            _evidence.Children.Add(new RunReportView(run));
    }

    private void CopyShown()
    {
        if (_shown != null)
            Look.Copy(ReportText.Fenced(ReportText.ForIncident(_shown)));
    }

    // Each Save writes only its own part, so it can't put back what a chat command or the other part changed since, and
    // the other part keeps what's typed in it and not saved yet. Beside the Save, it says which values had to change to
    // fit their limits, as Quasar's tab does.
    private void SaveLimits(TextBlock note, params string[] sections)
    {
        List<string> notes = _limits.Save(Services.Settings, sections);
        notes.Insert(0, "Saved.");

        _lagNote.Text = string.Empty;
        _playersNote.Text = string.Empty;
        _logsNote.Text = string.Empty;
        _advancedNote.Text = string.Empty;
        note.Text = string.Join(" ", notes);
    }

    private void SaveWebhook()
    {
        bool saved = Services.Settings.SetWebhook(ServerId, _webhook.Password);

        _webhookNote.Text = saved ? "Saved." : "That isn't a Discord webhook URL.";

        if (saved)
            _webhook.Clear();

        Shown();
    }

    private void RemoveWebhook()
    {
        Services.Settings.SetWebhook(ServerId, null);
        _webhookNote.Text = "Removed.";
        Shown();
    }

    private void TestWebhook() => Guarded(
        async () => _webhookNote.Text = await Services.Webhooks.SendTestAsync(ServerId, CancellationToken.None)
            ? "Sent. Check the channel."
            : "That didn't work. Check the webhook is saved and still exists in Discord.",
        message => _webhookNote.Text = message);

    private static string LastedText(IncidentInfo incident)
    {
        if (incident.Length is not { } length)
            return "Still going";

        string time = length.TotalMinutes >= 1d
            ? Look.Num(length.TotalMinutes, "0") + " min"
            : Look.Num(length.TotalSeconds, "0") + " s";

        return incident.ClosedBy == "Recovered" ? time : time + ", " + incident.ClosedBy.ToLowerInvariant();
    }

    private static string BiggestPart(IncidentFrame frame)
    {
        (string name, double ms) = FrameParts.Biggest(frame);
        return name + " " + Look.Num(ms, "0.0") + " ms";
    }

    private static string CollectionText(IncidentFrame frame) => frame.Collection < 0 ? "-" : "Gen " + frame.Collection.ToString(CultureInfo.InvariantCulture);

    public sealed record IncidentLine(string Id, string When, string What, string Lasted, double LowestSim, double WorstFrameMs);

    public sealed record FrameLine(string Part, string Collection, double Ms);

    /// <summary>The settings as controls. Saving copies a part of them onto the saved settings, because those are shared.</summary>
    private sealed class Limits
    {
        private readonly CheckBox _enabled = Look.Check("Watch for lag");
        private readonly NumberBox _simBelow = new(0d);
        private readonly NumberBox _recoverAbove = new(0d);
        private readonly CheckBox _debugLogs = Look.Check("Debug logs", tip: "Writes Monitor's info and warning lines to Torch's log. Off writes only errors and the notes an admin must always see.");
        private readonly NumberBox _p95 = new(0d);
        private readonly NumberBox _seconds = new(0d);
        private readonly NumberBox _spike = new(0d);
        private readonly NumberBox _joinGrace = new(0d);
        private readonly NumberBox _runSeconds = new(0d);
        private readonly NumberBox _cooldown = new(0d);
        private readonly CheckBox _clusters = Look.Check("Time physics clusters", tip: "This changes how physics is scheduled, with nobody watching.");
        private readonly CheckBox _tellAdmins = Look.Check("Tell admins in the game");
        private readonly CheckBox _playerMine = Look.Check("!monitor mine", tip: "Reads the latest background total, so it costs the server nothing.");
        private readonly CheckBox _playerTest = Look.Check("!monitor test", tip: "A test times every call on the server for its length.");
        private readonly NumberBox _testSeconds = new(0d);
        private readonly NumberBox _testCooldown = new(0d);
        private readonly NumberBox _testLowestSim = new(0d);
        private readonly FollowedSwitch _enabledShown = new();
        private readonly FollowedSwitch _debugLogsShown = new();
        private readonly FollowedSwitch _notRunningShown = new();
        private readonly FollowedSwitch _allocationsShown = new();

        // What the boxes were last filled with from the saved settings, to tell which parts the admin has changed since.
        private TriggerSettings _loaded;

        public Limits(TriggerSettings settings)
        {
            LagRow = Look.Row(
                _enabled,
                Look.Field("Sim speed under", _simBelow, "A second under this counts as slow."),
                Look.Field("Recovered above", _recoverAbove, "After an alert, sim speed has to come back over this before there can be another."),
                Look.Field("Or frame p95 over (ms)", _p95, "Zero turns this off. Catches frames slowing down before sim speed falls."),
                Look.Field("For (seconds)", _seconds),
                Look.Field("Or one frame over (ms)", _spike, "Zero turns this off. Saves are left out, because they stop the game by design."),
                Look.Field("Not within (seconds of a spawn)", _joinGrace, "A character spawning makes the game load voxel files, which can hold a frame for seconds. Such a frame is recorded as a join hitch, with no alert or run. Zero turns this off."),
                Look.Field("Run for (seconds)", _runSeconds, "Timing every call adds cost during lag, so this is short. Zero gathers evidence without a run."),
                Look.Field("At most every (seconds)", _cooldown),
                _clusters,
                _tellAdmins);

            LogsRow = Look.Row(_debugLogs);

            PlayerRow = Look.Row(
                _playerMine,
                _playerTest,
                Look.Field("For (seconds)", _testSeconds),
                Look.Field("At most every (seconds per player)", _testCooldown),
                Look.Field("Not under sim speed", _testLowestSim, "Refused below this, so players can't add to lag."));

            _loaded = settings.Copy();
            Show(settings, settings);
        }

        public WrapPanel LagRow { get; }

        public WrapPanel PlayerRow { get; }

        public WrapPanel LogsRow { get; }

        /// <summary>Not running, which "!monitor advanced notrunning" also turns on or off.</summary>
        public CheckBox NotRunningBox { get; } = Look.Check("Not running", tip: "Measures how long the game thread was ready to run and the system didn't run it. The same as !monitor advanced notrunning.");

        /// <summary>Who allocates, which "!monitor advanced allocs" also turns on or off.</summary>
        public CheckBox AllocationsBox { get; } = Look.Check("Who allocates", tip: "Counts what each call allocates, for runs with --alloc and !monitor top allocs. The same as !monitor advanced allocs.");

        /// <summary>
        /// Saves the <paramref name="sections"/> from the boxes, then shows what's saved, apart from the other parts the
        /// admin changed and hasn't saved, which keep what's typed. Gives back which values had to change to fit.
        /// </summary>
        public List<string> Save(MonitorSettings store, string[] sections)
        {
            TriggerSettings form = Read();
            List<string> notes = store.ChangeTriggers(saved =>
            {
                foreach (string section in sections)
                    TriggerSections.Copy(section, form, saved);
            });

            TriggerSettings now = store.Triggers;
            Show(TorchForm.AfterSave(sections, form, _loaded, now.Copy()), now);
            _loaded = now;
            return notes;
        }

        // Fills the boxes from shown, and notes what's saved as what the switches a chat command can change last showed.
        private void Show(TriggerSettings shown, TriggerSettings saved)
        {
            _enabledShown.Shown(saved.Enabled);
            _debugLogsShown.Shown(saved.DebugLogs);
            _notRunningShown.Shown(saved.NotRunning);
            _allocationsShown.Shown(saved.Allocations);
            _enabled.IsChecked = shown.Enabled;
            _simBelow.Number = shown.SimBelow;
            _recoverAbove.Number = shown.RecoverAbove;
            _debugLogs.IsChecked = shown.DebugLogs;
            _p95.Number = shown.FrameP95AboveMs;
            _seconds.Number = shown.Seconds;
            _spike.Number = shown.SpikeMs;
            _joinGrace.Number = shown.JoinGraceSeconds;
            _runSeconds.Number = shown.RunSeconds;
            _cooldown.Number = shown.CooldownSeconds;
            _clusters.IsChecked = shown.TimeClusters;
            _tellAdmins.IsChecked = shown.TellAdmins;
            _playerMine.IsChecked = shown.PlayerMine;
            _playerTest.IsChecked = shown.PlayerTest;
            _testSeconds.Number = shown.PlayerTestSeconds;
            _testCooldown.Number = shown.PlayerTestCooldownSeconds;
            _testLowestSim.Number = shown.PlayerTestLowestSim;
            NotRunningBox.IsChecked = shown.NotRunning;
            AllocationsBox.IsChecked = shown.Allocations;
        }

        /// <summary>
        /// Shows a saved change to a switch a chat command can also change. A box the admin changed and hasn't saved
        /// keeps what they chose, unless the saved value changes again.
        /// </summary>
        public void Follow(TriggerSettings settings)
        {
            // A box that follows a saved change shows what's saved, so that's no change of the admin's.
            if (_enabledShown.Changed(settings.Enabled))
            {
                _enabled.IsChecked = settings.Enabled;
                _loaded.Enabled = settings.Enabled;
            }

            if (_debugLogsShown.Changed(settings.DebugLogs))
            {
                _debugLogs.IsChecked = settings.DebugLogs;
                _loaded.DebugLogs = settings.DebugLogs;
            }

            if (_notRunningShown.Changed(settings.NotRunning))
            {
                NotRunningBox.IsChecked = settings.NotRunning;
                _loaded.NotRunning = settings.NotRunning;
            }

            if (_allocationsShown.Changed(settings.Allocations))
            {
                AllocationsBox.IsChecked = settings.Allocations;
                _loaded.Allocations = settings.Allocations;
            }
        }

        private TriggerSettings Read() => new()
        {
            Enabled = _enabled.IsChecked == true,
            SimBelow = _simBelow.Number,
            RecoverAbove = _recoverAbove.Number,
            DebugLogs = _debugLogs.IsChecked == true,
            FrameP95AboveMs = _p95.Number,
            Seconds = _seconds.Whole,
            SpikeMs = _spike.Number,
            JoinGraceSeconds = _joinGrace.Whole,
            RunSeconds = _runSeconds.Whole,
            CooldownSeconds = _cooldown.Whole,
            TimeClusters = _clusters.IsChecked == true,
            TellAdmins = _tellAdmins.IsChecked == true,
            PlayerMine = _playerMine.IsChecked == true,
            PlayerTest = _playerTest.IsChecked == true,
            PlayerTestSeconds = _testSeconds.Whole,
            PlayerTestCooldownSeconds = _testCooldown.Whole,
            PlayerTestLowestSim = _testLowestSim.Number,
            NotRunning = NotRunningBox.IsChecked == true,
            Allocations = AllocationsBox.IsChecked == true,
        };
    }
}

/// <summary>
/// The saved value a box last showed, for a switch that something other than the box can change. A new saved value
/// is shown once; after that the box is the admin's until the saved value changes again.
/// </summary>
internal sealed class FollowedSwitch
{
    private bool _shown;

    /// <summary>The box now shows <paramref name="saved"/>. Gives it back, to set the box with.</summary>
    public bool Shown(bool saved)
    {
        _shown = saved;
        return saved;
    }

    /// <summary>True when the saved value isn't the one last shown, which then counts as shown.</summary>
    public bool Changed(bool saved)
    {
        if (saved == _shown)
            return false;

        _shown = saved;
        return true;
    }
}

/// <summary>
/// What the Torch settings form shows after one of its Saves, worked out as Quasar's form does: what's saved now, apart
/// from the parts this Save didn't write that the admin changed since the form was filled, which keep what's typed. Chat
/// commands change watching, Debug logs and the advanced switches too, and the form follows those as they're saved (see
/// FollowedSwitch), so a part the admin didn't touch shows what chat saved.
/// </summary>
internal static class TorchForm
{
    private static readonly string[] s_shown = [TriggerSections.Lag, TriggerSections.Players, TriggerSections.Logs, TriggerSections.Advanced];

    public static TriggerSettings AfterSave(string[] saved, TriggerSettings form, TriggerSettings loaded, TriggerSettings now)
    {
        foreach (string section in s_shown)
        {
            if (Array.IndexOf(saved, section) < 0 && !TriggerSections.Same(section, form, loaded))
                TriggerSections.Copy(section, form, now);
        }

        return now;
    }
}
