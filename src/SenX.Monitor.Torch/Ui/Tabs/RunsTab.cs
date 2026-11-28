#nullable enable
using System.Windows;
using System.Windows.Controls;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;

namespace SenX.Monitor.Torch.Ui.Tabs;

/// <summary>Starts runs and shows them, which is the accurate way to find a lag cause.</summary>
public sealed class RunsTab : MonitorTab
{
    private readonly NumberBox _seconds = new(10d);
    private readonly CheckBox _clusters = Look.Check("Time physics clusters", on: true);
    private readonly TextBox _player = Look.Input(110d);
    private readonly TextBox _faction = Look.Input(110d);
    private readonly TextBox _blockType = Look.Input(110d);
    private readonly Button _start;
    private readonly Notice _message = new();
    private readonly Notice _problem = new();
    private readonly ReportGrid _saved;
    private readonly StackPanel _shownPanel = new();
    private readonly ShownRun _shown = new();
    private List<SavedRunInfo> _runs = [];

    public RunsTab(MonitorView page) : base(page)
    {
        _start = Look.Action("Start run", (_, _) => Start());

        _saved = new ReportGrid()
            .Text("Saved runs", nameof(SavedLine.When))
            .Number("Length (s)", nameof(SavedLine.Seconds), "0")
            .Number("Sim speed", nameof(SavedLine.SimSpeed))
            .Number("Frame average ms", nameof(SavedLine.AverageFrameMs), "0.0")
            .Button<SavedLine>("View", row => Show(row.Id))
            .Button<SavedLine>("Compare", row => CompareWith(row.Id, row.When))
            .Button<SavedLine>("Delete", row => Delete(row.Id));

        Add(
            Look.Hint("A run times every call for its length, then puts detail back as it was. This is the accurate way to find a lag cause. Results stay here for as long as history is kept."),
            Look.Row(
                Look.Field("Seconds", _seconds),
                _clusters,
                Look.Field("Player", _player, "Leave these empty to measure everything. A name, an identity id, or sid/STEAMID."),
                Look.Field("Faction", _faction, "A tag, a name or a faction id."),
                Look.Field("Block type", _blockType, "Part of a block class name, such as Drill."),
                _start),
            _message,
            _problem,
            _saved,
            _shownPanel);

        // A run that finishes shows itself, wherever the admin was on this page.
        Services.Runs.Changed += () => _ = Dispatcher.BeginInvoke(new Action(OnRunsChanged));
    }

    private bool Running => Services.Runs.Running(ServerId);

    // Runs have their own rhythm, and redrawing under someone typing in a box helps nobody.
    protected override int RefreshSeconds => 0;

    public override void Shown()
    {
        LoadList();
        _problem.Text = Services.Runs.Problem(ServerId);
        _start.IsEnabled = !Running;
        _start.Content = Running ? "Measuring..." : "Start run";

        if (_shown.Id == null && _runs.Count > 0)
            Show(_runs[0].Id);
    }

    private void LoadList()
    {
        _runs = Services.Runs.List(ServerId);
        _saved.Visibility = Look.VisibleIf(_runs.Count > 0);
        _saved.Show(_runs.ConvertAll(run => new SavedLine(run.Id, Look.When(run.Time), run.Seconds, run.SimSpeed, run.AverageFrameMs)));
    }

    private void OnRunsChanged()
    {
        LoadList();
        _problem.Text = Services.Runs.Problem(ServerId);
        _start.IsEnabled = !Running;
        _start.Content = Running ? "Measuring..." : "Start run";

        if (!Running && _runs.Count > 0 && _runs[0].Id != _shown.Id && !_runs[0].ByLagTrip)
            Show(_runs[0].Id);
    }

    private void Start() => Guarded(
        async () =>
        {
            if (Running)
                return;

            _message.Text = null;

            var request = new RunStartRequest
            {
                Seconds = Math.Clamp(_seconds.Whole, 1, 600),
                Clusters = _clusters.IsChecked == true,
                Player = _player.Text,
                Faction = _faction.Text,
                BlockType = _blockType.Text,
            };

            _message.Text = await Services.Runs.StartAsync(Page.Server, request, CancellationToken.None);
            OnRunsChanged();
        },
        message => _message.Text = message);

    // A run is read from its file off the UI thread, and only the last one asked for is shown.
    private void Show(string id) => Guarded(
        async () =>
        {
            _shown.Loading(id);
            RunResultResponse? loaded = await Services.Runs.LoadAsync(ServerId, id, CancellationToken.None);

            if (!_shown.Loaded(id, loaded))
                return;

            _shownPanel.Children.Clear();

            if (loaded != null)
                _shownPanel.Children.Add(new RunReportView(loaded));
        },
        message => _message.Text = message);

    private void CompareWith(string id, string when) => Guarded(
        async () =>
        {
            // Nothing to compare with until the run on show has loaded, or the run would be compared with itself.
            if (!_shown.CanCompareWith(id) || _shown.Value is not { } result)
                return;

            RunResultResponse? baseline = await Services.Runs.LoadAsync(ServerId, id, CancellationToken.None);

            // Another run was asked for while that was reading.
            if (baseline != null && _shown.Still(result))
                ShowComparison(baseline, result, when);
        },
        message => _message.Text = message);

    private void ShowComparison(RunResultResponse baseline, RunResultResponse result, string when)
    {
        _shownPanel.Children.Clear();

        _shownPanel.Children.Add(Look.Heading("Comparing with the run from " + when));
        _shownPanel.Children.Add(Look.Tiles(
            new Tile("Sim speed") { Value = Look.Num(baseline.SimSpeed, "0.00") + " to " + Look.Num(result.SimSpeed, "0.00") },
            new Tile("Frame average") { Value = Look.Num(baseline.AverageFrameMs, "0.0") + " to " + Look.Num(result.AverageFrameMs, "0.0") + " ms" },
            new Tile("Frame worst") { Value = Look.Num(baseline.WorstFrameMs, "0.0") + " to " + Look.Num(result.WorstFrameMs, "0.0") + " ms" }));
        _shownPanel.Children.Add(Look.Hint("Lists hold each run's top rows, so a dash means a row wasn't in that run's top, not that it cost nothing."));

        var lists = new FlowGrid(FlowGrid.TableColumn, FlowGrid.TableGap);

        foreach ((string title, string list) in RunReportView.Lists)
        {
            if (list == RunLists.Clusters)
                continue;

            List<ComparedRow> rows = RunComparison.Compare(baseline, result, list);

            if (rows.Count > 0)
                lists.Children.Add(Look.Section(title, ComparedTable.Build(rows)));
        }

        _shownPanel.Children.Add(lists);
    }

    private void Delete(string id)
    {
        Services.Runs.Delete(ServerId, id);
        LoadList();

        if (_shown.Forget(id))
            _shownPanel.Children.Clear();
    }

    public sealed record SavedLine(string Id, string When, double Seconds, double SimSpeed, double AverageFrameMs);
}

/// <summary>
/// Which run the Runs tab is showing. A run is read from its file, so the one asked for and the one loaded can differ for
/// a moment, and only a loaded run can be compared with another.
/// </summary>
internal sealed class ShownRun
{
    /// <summary>The run last asked for, which may still be loading. Null when none is.</summary>
    public string? Id { get; private set; }

    /// <summary>That run, once it has loaded. Null while it loads, or when its file was gone.</summary>
    public RunResultResponse? Value { get; private set; }

    /// <summary>A run was asked for. Until it loads, nothing is on show to compare with.</summary>
    public void Loading(string id)
    {
        Id = id;
        Value = null;
    }

    /// <summary>A run has loaded. False when another was asked for meanwhile, and then it isn't shown.</summary>
    public bool Loaded(string id, RunResultResponse? value)
    {
        if (id != Id)
            return false;

        Value = value;
        return true;
    }

    /// <summary>True when another run can be compared with the one on show: it has loaded, and it isn't that run.</summary>
    public bool CanCompareWith(string id) => Value != null && Id != null && id != Id;

    /// <summary>True while this result is still the run on show.</summary>
    public bool Still(RunResultResponse result) => ReferenceEquals(Value, result);

    /// <summary>A run was deleted. True when it was the one on show, which is then no longer.</summary>
    public bool Forget(string id)
    {
        if (id != Id)
            return false;

        Id = null;
        Value = null;
        return true;
    }
}
