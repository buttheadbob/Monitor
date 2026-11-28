#nullable enable
using System.Windows;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;

namespace SenX.Monitor.Torch.Ui.Tabs;

/// <summary>Where the frame went over the range, as a tree that opens and closes.</summary>
public sealed class TreeTab : MonitorTab
{
    private const int MaxPoints = 1200;
    private const double IndentPerLevel = 16d;

    // What an Advanced part shows when its setting was off for the whole range, as Quasar's tree does.
    private const string NotMeasured = "n/a";

    private readonly HashSet<int> _closed = [];
    private readonly ReportGrid _table;
    private readonly Notice _nothing = new();
    private (double[] Totals, double[] FrameOf) _totals = ([], []);
    private bool _loading;

    public TreeTab(MonitorView page) : base(page)
    {
        _table = new ReportGrid()
            .Toggled<TreeRow>("Part", nameof(TreeRow.Name), nameof(TreeRow.Glyph), row => Toggle(row.Id), nameof(TreeRow.Indent), nameof(TreeRow.ToggleShown))
            .Number("Total ms/f", nameof(TreeRow.TotalMs), missing: NotMeasured)
            .Number("Self ms/f", nameof(TreeRow.SelfMs), missing: NotMeasured)
            .Number("Share of frame", nameof(TreeRow.Share), "0.0'%'", NotMeasured)
            .Text("Thread", nameof(TreeRow.Thread), stretch: false);

        Add(
            Look.Hint("Where the frame went over this range. Total includes what's inside a part, and Self is what's left after those, so a large Self means time the parts below don't explain. All of it is game thread time, and Thread says where some of that is the game thread waiting for others."),
            _nothing,
            _table);
    }

    // Averages over a range move slowly, and the whole table rebuilds when they do.
    protected override int RefreshSeconds => 10;

    // Called by the page's clock and its controls.
    public override void Refresh()
    {
        if (_loading)
            return;

        _loading = true;
        _ = ReadAndRebuildAsync();
    }

    // Nothing may escape this, because nobody waits for it: the whole body is guarded.
    private async Task ReadAndRebuildAsync()
    {
        try
        {
            string server = ServerId;
            int minutes = RangeMinutes;

            try
            {
                // A long range reads files, and the page shouldn't stop while it does.
                _totals = await Task.Run(() => Totals(server, minutes), Page.Closing);
                Rebuild();
            }
            catch (OperationCanceledException) when (Page.Closing.IsCancellationRequested)
            {
                // Torch is closing, and that's no failure.
            }
            catch (Exception exception)
            {
                MonitorLogSink.Warning(nameof(TreeTab), "Monitor could not read the tree.", exception);
            }
            finally
            {
                _loading = false;
            }

            // The range changed while that was reading.
            if (minutes != RangeMinutes)
                Refresh();
        }
        catch (Exception exception)
        {
            MonitorLogSink.Warning(nameof(TreeTab), "Monitor could not refresh the tree.", exception);
        }
    }

    private (double[] Totals, double[] FrameOf) Totals(string server, int minutes) =>
        TreeAverages.Average(Services.Store.Points(server, DateTime.UtcNow.AddMinutes(-minutes), DateTime.UtcNow, MaxPoints));

    private void Toggle(int id)
    {
        if (!_closed.Remove(id))
            _closed.Add(id);

        Rebuild();
    }

    private void Rebuild()
    {
        List<TreeLine> lines = TreeTotals.Lines(_totals, _closed);

        _nothing.Text = lines.Count == 0 ? "Nothing collected for this range yet." : null;
        _table.Show(lines.ConvertAll(line => new TreeRow(
            line.Id,
            line.Name,
            line.TotalMs,
            line.SelfMs,
            line.Share,
            new Thickness(line.Depth * IndentPerLevel, 0d, 0d, 0d),
            _closed.Contains(line.Id) ? "+" : "-",
            line.HasChildren ? Visibility.Visible : Visibility.Hidden)));
    }

    /// <summary>One row. A null figure is a part that wasn't measured in the range, and shows as n/a.</summary>
    public sealed record TreeRow(int Id, string Name, double? TotalMs, double? SelfMs, double? Share, Thickness Indent, string Glyph, Visibility ToggleShown)
    {
        public string Thread => TreeShape.ThreadOf(Id);
    }
}

/// <summary>One row of the tree, worked out apart from the page. Null figures mean the part wasn't measured.</summary>
internal sealed record TreeLine(int Id, int Depth, string Name, double? TotalMs, double? SelfMs, double? Share, bool HasChildren);

/// <summary>
/// The tree's rows, from the figures Quasar's tree uses too (<see cref="TreeAverages"/>). History stores NaN for an
/// Advanced part in a second its setting was off, so such a part averages over the points that measured it, and shows
/// n/a where none did.
/// </summary>
internal static class TreeTotals
{
    // Too small to read, and hiding these keeps the tree to what matters.
    public const double SmallestShownMs = 0.005d;

    /// <summary>The rows to show, top down, leaving out what's under a closed part.</summary>
    public static List<TreeLine> Lines((double[] Totals, double[] FrameOf) averages, ISet<int> closed)
    {
        var lines = new List<TreeLine>();
        double[] totals = averages.Totals;

        if (totals.Length > TreeShape.Frame && totals[TreeShape.Frame] > 0d)
        {
            foreach (TreeNode top in TreeShape.ChildrenOf(0))
                Add(lines, averages, closed, top, 0);
        }

        return lines;
    }

    private static void Add(List<TreeLine> lines, (double[] Totals, double[] FrameOf) averages, ISet<int> closed, TreeNode node, int depth)
    {
        double[] totals = averages.Totals;
        double total = totals[node.Id];

        // Never measured in this range, because the Advanced setting was off. Under a measured part it shows n/a.
        if (double.IsNaN(total))
        {
            if (node.Parent != 0 && !double.IsNaN(totals[node.Parent]))
                lines.Add(new TreeLine(node.Id, depth, node.Name, null, null, null, false));

            return;
        }

        if (total < SmallestShownMs && !TreeShape.IsAdvanced(node.Id))
            return;

        List<TreeNode> children = TreeShape.ChildrenOf(node.Id).ToList();
        double self = Math.Max(0d, total - children.Where(child => !double.IsNaN(totals[child.Id])).Sum(child => totals[child.Id]));
        double share = TreeAverages.Share(total, averages.FrameOf[node.Id]);

        lines.Add(new TreeLine(node.Id, depth, node.Name, total, self, share, children.Count > 0));

        if (closed.Contains(node.Id))
            return;

        foreach (TreeNode child in children.OrderByDescending(child => double.IsNaN(totals[child.Id]) ? double.NegativeInfinity : totals[child.Id]))
            Add(lines, averages, closed, child, depth + 1);
    }
}
