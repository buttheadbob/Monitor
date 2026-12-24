#nullable enable
using System.Globalization;
using System.Windows.Controls;
using SenX.Monitor.Components.Charts;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;

namespace SenX.Monitor.Torch.Ui.Tabs;

/// <summary>Who's on and what's built: facts that aren't timings, from the census.</summary>
public sealed class WorldTab : MonitorTab
{
    private const int SlicesShown = 12;

    // Block types change with each census pass, every 30 seconds, and the chart reads more history than the others.
    private const int BlockTypesRefreshSeconds = 30;

    private readonly ChartBoard _board;
    private readonly ChartBoard _typesBoard;
    private readonly ReportGrid _blockTypes;
    private readonly StackPanel _blockTypesSection;
    private (string Server, int Minutes, DateTime Latest) _blockTypesFor;
    private bool _loadingBlockTypes;
    private readonly Donut _blocksByFaction = new(unit: string.Empty, smallest: 1d, whole: true);
    private readonly Donut _membersByFaction = new(unit: string.Empty, smallest: 1d, whole: true);
    private readonly ReportGrid _offline;
    private readonly ReportGrid _capacity;
    private readonly ReportGrid _players;
    private readonly ReportGrid _factions;
    private readonly StackPanel _offlineSection;
    private readonly TextBlock _capacityNote = Look.Hint();

    public WorldTab(MonitorView page) : base(page)
    {
        _board = NewBoard();
        _typesBoard = NewBoard(BlockTypesRefreshSeconds);

        var charts = new FlowGrid();
        charts.Children.Add(_board.Chart("online", "Who was online", wide: true));
        charts.Children.Add(_board.Chart("players", "Players online"));
        charts.Children.Add(_board.Chart("blocks", "Total blocks"));
        charts.Children.Add(_board.Chart("gridKinds", "Grids: stations and ships", caption: "Concealed grids are in the bands too."));
        charts.Children.Add(_board.Chart("pcu", "PCU"));
        charts.Children.Add(_board.Chart("ping", "Server ping"));
        charts.Children.Add(_blocksByFaction.InBox("Blocks by faction"));
        charts.Children.Add(_membersByFaction.InBox("Online members by faction"));

        var typeCharts = new FlowGrid();
        typeCharts.Children.Add(_typesBoard.Chart(
            "blockTypes",
            "Blocks by type",
            wide: true,
            caption: "The " + ChartBuilder.BlockTypeLines.ToString(CultureInfo.InvariantCulture) + " biggest types now. Armor and blocks with no logic are in the table below."));

        _blockTypes = new ReportGrid()
            .Text("Block type", nameof(BlockTypeLine.Name))
            .Number("Blocks now", nameof(BlockTypeLine.Now), "N0")
            .Text("Change", nameof(BlockTypeLine.Change), stretch: false);

        _blockTypesSection = Look.Stack(Look.Hint("Every block type now, and how much it changed over the range shown."), _blockTypes);
        _blockTypesSection.Visibility = System.Windows.Visibility.Collapsed;

        _offline = ThreadColumn.Add(new ReportGrid()
            .Text("Owner", nameof(StoredGroup.Name))
            .Number("Main ms/f", nameof(StoredGroup.MainMs))
            .Number("Work ms/f", nameof(StoredGroup.WorkerMs)));

        _capacity = new ReportGrid()
            .Text("Players", nameof(CapacityLine.Players), stretch: false)
            .Number("Frame ms", nameof(CapacityLine.FrameMs), "0.0")
            .Number("Worst 1% ms", nameof(CapacityLine.WorstMs), "0.0")
            .Number("Census passes", nameof(CapacityLine.Moments), "0");

        _players = new ReportGrid()
            .Text("Player", nameof(WorldPlayer.Name))
            .Text("Faction", nameof(WorldPlayer.Faction))
            .Number("Ping ms", nameof(WorldPlayer.PingMs), "0");

        _factions = new ReportGrid()
            .Text("Faction", nameof(WorldFaction.Name))
            .Number("Online", nameof(WorldFaction.Online), "0")
            .Number("Grids", nameof(WorldFaction.Grids), "0")
            .Number("Blocks", nameof(WorldFaction.Blocks), "N0")
            .Number("PCU", nameof(WorldFaction.Pcu), "N0");

        _offlineSection = Look.Section(
            "Costing time while offline",
            Look.Hint("From the latest background total, so it only shows owners in that total's top 20."),
            _offline);

        _capacity.Visibility = System.Windows.Visibility.Collapsed;

        var tables = new FlowGrid(FlowGrid.TableColumn, FlowGrid.TableGap);
        tables.Children.Add(_offlineSection);
        tables.Children.Add(Look.Section(
            "Capacity",
            Look.Hint("How frame time has moved with players, over all the history kept. This reads a lot of files, so it only runs when asked."),
            Look.Row(Look.Action("Work it out", (_, _) => WorkOutCapacity())),
            _capacity,
            _capacityNote));
        tables.Children.Add(Look.Section("Players online", _players));
        tables.Children.Add(Look.Section("Factions", _factions));

        Add(charts, typeCharts, _blockTypesSection, tables);
    }

    public override void Shown()
    {
        _board.Show(new ChartRequest("world", ServerId, RangeMinutes));
        _typesBoard.Show(new ChartRequest("blocktypes", ServerId, RangeMinutes));
        Refresh();
    }

    public override void Refresh()
    {
        WorldNow world = Services.Store.World(ServerId);

        _blocksByFaction.Show(Slices(world, faction => faction.Blocks));
        _membersByFaction.Show(Slices(world, faction => faction.OnlineMembers));

        // Both lists get their names from the same lookup, so a name is enough to match them.
        HashSet<string> online = world.Players.Select(player => NameFor(HistoryDimension.Owners, player.IdentityId)).ToHashSet(StringComparer.Ordinal);
        List<StoredGroup> offline = Services.Store.LatestGroups(ServerId, HistoryDimension.Owners).Where(owner => !online.Contains(owner.Name)).ToList();

        _offlineSection.Visibility = Look.VisibleIf(offline.Count > 0);
        _offline.Show(offline);

        _players.Show(world.Players
            .OrderByDescending(player => player.PingMs)
            .Select(player => new WorldPlayer(NameFor(HistoryDimension.Owners, player.IdentityId), NameFor(HistoryDimension.Factions, player.FactionId), player.PingMs))
            .ToList());

        _factions.Show(world.Factions
            .OrderByDescending(faction => faction.Blocks)
            .Select(faction => new WorldFaction(NameFor(HistoryDimension.Factions, faction.FactionId), faction.OnlineMembers, faction.Grids, faction.Blocks, faction.Pcu))
            .ToList());

        LoadBlockTypes();
    }

    // A pass comes every 30 seconds, so the table is only worked out again when one does, or the range or server changes.
    // Where the range starts can mean reading files, so that's done off the page's thread.
    private void LoadBlockTypes()
    {
        if (_loadingBlockTypes)
            return;

        List<StoredBlockType> latest = Services.Store.LatestBlockTypes(ServerId);
        (string Server, int Minutes, DateTime Latest) wanted = (ServerId, RangeMinutes, latest.Count > 0 ? latest[0].Time : default);

        if (wanted == _blockTypesFor)
            return;

        // Another server's table never stays on show while this one's is read.
        if (wanted.Server != _blockTypesFor.Server)
            _blockTypesSection.Visibility = System.Windows.Visibility.Collapsed;

        _loadingBlockTypes = true;
        _ = ReadBlockTypesAsync(wanted, latest);
    }

    // Nothing may escape this, because nobody waits for it: the whole body is guarded.
    private async Task ReadBlockTypesAsync((string Server, int Minutes, DateTime Latest) wanted, List<StoredBlockType> latest)
    {
        try
        {
            try
            {
                DateTime to = DateTime.UtcNow;
                List<BlockTypeChange> changes = await Task.Run(
                    () => HistoryWindows.BlockTypeChanges(Services.Store.FirstBlockTypes(wanted.Server, to.AddMinutes(-wanted.Minutes), to), latest),
                    Page.Closing);

                // Shown only while it's still what the page asks for; otherwise the next refresh works it out again.
                if (wanted.Server == ServerId && wanted.Minutes == RangeMinutes)
                {
                    _blockTypesFor = wanted;
                    _blockTypesSection.Visibility = Look.VisibleIf(changes.Count > 0);
                    _blockTypes.Show(changes.ConvertAll(change => new BlockTypeLine(change.Name, change.Now, Signed(change.Change))));
                }
            }
            catch (OperationCanceledException) when (Page.Closing.IsCancellationRequested)
            {
                // Torch is closing, and that's no failure.
            }
            catch (Exception exception)
            {
                // Tried again with the next pass, not on every refresh, so a lasting fault doesn't fill the log.
                _blockTypesFor = wanted;
                _blockTypesSection.Visibility = System.Windows.Visibility.Collapsed;
                MonitorLogSink.Warning(nameof(WorldTab), "Monitor could not read the block types.", exception);
            }
            finally
            {
                _loadingBlockTypes = false;
            }
        }
        catch (Exception exception)
        {
            MonitorLogSink.Warning(nameof(WorldTab), "Monitor could not refresh the block types.", exception);
        }
    }

    private static string Signed(long change) => change > 0L
        ? "+" + change.ToString("N0", CultureInfo.InvariantCulture)
        : change.ToString("N0", CultureInfo.InvariantCulture);

    private void WorkOutCapacity()
    {
        string server = ServerId;
        DateTime from = DateTime.UtcNow - Services.Settings.Retention;

        Guarded(
            async () =>
            {
                CapacityReport report = await Task.Run(() => Services.Windows.Capacity(server, from, DateTime.UtcNow), Page.Closing);

                _capacity.Visibility = Look.VisibleIf(report.Rows.Count > 0);
                _capacity.Show(report.Rows.Select(row => new CapacityLine(row.PlayersFrom.ToString(CultureInfo.InvariantCulture) + " to " + row.PlayersTo.ToString(CultureInfo.InvariantCulture), row.FrameMs, row.WorstMs, row.Moments)).ToList());

                _capacityNote.Text = CapacityNote(report);
            },
            message => _capacityNote.Text = message);
    }

    private static string CapacityNote(CapacityReport report)
    {
        if (report.Rows.Count == 0)
            return "There isn't enough history yet.";

        if (report.PlayersAtBudget == 0)
            return "A straight line through this leaves no room in the frame budget for even one player. Treat it as a guide, because load doesn't always grow in a straight line.";

        return report.PlayersAtBudget is { } players
            ? "A straight line through this reaches the frame budget at about " + players.ToString(CultureInfo.InvariantCulture) + " players. Treat it as a guide, because load doesn't always grow in a straight line."
            : "The history doesn't fit a line well enough to say where the limit is.";
    }

    private List<ChartSlice> Slices(WorldNow world, Func<HistoryFaction, double> value)
    {
        List<HistoryFaction> factions = world.Factions.OrderByDescending(value).Take(SlicesShown).ToList();
        List<string> names = factions.ConvertAll(faction => NameFor(HistoryDimension.Factions, faction.FactionId));
        List<string> colors = ChartColors.Apart(names);
        return factions.Select((faction, index) => new ChartSlice(names[index], colors[index], value(faction))).ToList();
    }

    private string NameFor(HistoryDimension kind, long key) =>
        Services.Collector.NameOf(ServerId, kind, key) ?? key.ToString(CultureInfo.InvariantCulture);

    public sealed record CapacityLine(string Players, double FrameMs, double WorstMs, int Moments);

    public sealed record BlockTypeLine(string Name, long Now, string Change);

    public sealed record WorldPlayer(string Name, string Faction, uint PingMs);

    public sealed record WorldFaction(string Name, uint Online, uint Grids, uint Blocks, uint Pcu);
}
