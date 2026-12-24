using System.Globalization;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Components;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>Two stretches of a server's history side by side, for the Compare tab. A server Monitor doesn't know gets null.</summary>
public sealed class MonitorCompareReads(IMonitorServers servers, HistoryStore store, HistoryWindows windows)
{
    private const int RowsPerList = 10;

    private static readonly (string Title, HistoryDimension List, string? Group)[] s_lists =
    [
        ("Grids", HistoryDimension.Grids, null),
        ("Block types", HistoryDimension.BlockTypes, null),
        ("Players", HistoryDimension.Owners, null),
        ("Factions", HistoryDimension.Factions, null),
        ("Session components", HistoryDimension.Session, null),
        ("Game logic", HistoryDimension.Logic, null),
        ("Scripts", HistoryDimension.Scripts, null),
        ("Mods and plugins", HistoryDimension.Mods, RunViews.ModsAndEntities),
        ("Entity types", HistoryDimension.EntityTypes, RunViews.ModsAndEntities),
    ];

    /// <summary>What happened on the server that's worth comparing around.</summary>
    public List<CompareEvent>? Events(ServerRequest request) =>
        Known(request.Server) is { } server
            ? store.Markers(server, DateTime.UtcNow.AddDays(-MonitorSettings.MaxRetentionDays), DateTime.UtcNow)
                .Where(marker => marker.Kind is not StoredMarkerKind.Save and not StoredMarkerKind.ThreadJump)
                .Select(marker => new CompareEvent(marker.Time, marker.Text))
                .ToList()
            : null;

    public ComparedView? Compare(CompareRequest request)
    {
        if (Known(request.Server) is not { } server)
            return null;

        DateTime beforeFrom = Utc(request.BeforeFrom);
        DateTime beforeTo = Utc(request.BeforeTo);
        DateTime afterFrom = Utc(request.AfterFrom);
        DateTime afterTo = Utc(request.AfterTo);

        if (beforeFrom >= beforeTo || afterFrom >= afterTo)
            return new ComparedView { Problem = "Each stretch has to end after it starts." };

        // Reading long stretches takes memory, so it's limited the same way as the charts.
        return BoardRequest.Limited(
            beforeFrom < afterFrom ? beforeFrom : afterFrom,
            beforeTo > afterTo ? beforeTo : afterTo,
            () => Compare(server, beforeFrom, beforeTo, afterFrom, afterTo))
            ?? new ComparedView { Problem = "Busy with other long ranges. Try again in a moment." };
    }

    private ComparedView Compare(string server, DateTime beforeFrom, DateTime beforeTo, DateTime afterFrom, DateTime afterTo)
    {
        WindowSummary before = windows.Summarize(server, beforeFrom, beforeTo);
        WindowSummary after = windows.Summarize(server, afterFrom, afterTo);

        if (!before.HasData || !after.HasData)
            return new ComparedView { Problem = "There's no history for " + (before.HasData ? "the second" : "the first") + " stretch." };

        var lists = new List<ComparedList> { new("Frame", null, MonitorRunReads.ToRows(RunComparison.Join(Parts(before), Parts(after)))) };

        foreach ((string title, HistoryDimension list, string? group) in s_lists)
        {
            List<ComparedCost> rows = MonitorRunReads.ToRows(HistoryWindows.Compare(windows.List(server, list, beforeFrom, beforeTo), windows.List(server, list, afterFrom, afterTo)).Take(RowsPerList));

            if (rows.Count > 0)
                lists.Add(new ComparedList(title, group, rows));
        }

        return new ComparedView
        {
            Figures =
            [
                Figure("Sim speed", before.SimSpeed, after.SimSpeed, higherIsBetter: true, "0.00", string.Empty),
                Figure("Frame average", before.AverageFrameMs, after.AverageFrameMs, higherIsBetter: false, "0.0", " ms"),
                Figure("Frame worst", before.WorstFrameMs, after.WorstFrameMs, higherIsBetter: false, "0", " ms"),
                Figure("Available", before.AvailableMs, after.AvailableMs, higherIsBetter: true, "0.0", " ms"),
            ],
            Lists = lists,
        };
    }

    private static ComparedFigure Figure(string label, double before, double after, bool higherIsBetter, string format, string unit) =>
        new(label, MonitorRunReads.Two(before, after, format) + unit, Change(before, after, higherIsBetter, format));

    private static Dictionary<string, double> Parts(WindowSummary window)
    {
        var parts = new Dictionary<string, double>(StringComparer.Ordinal);

        for (int part = 0; part < window.Parts.Count; part++)
            parts[FrameParts.All[part].Name] = window.Parts[part];

        return parts;
    }

    /// <summary>
    /// A figure's change, such as "+0.05 (+6%), better". It's worked out from the two figures as they're shown, so
    /// "33 to 34" is never "No change" and "34 to 34" always is.
    /// </summary>
    public static string Change(double before, double after, bool higherIsBetter, string format)
    {
        double shownBefore = Shown(before, format);
        double change = Shown(after, format) - shownBefore;

        // Not "change < 0.0005", so a figure that isn't a number is no change too.
        if (!(Math.Abs(change) >= 0.0005d))
            return "No change";

        string amount = PageText.Num(Math.Abs(change), format);
        string sign = change > 0d ? "+" : "-";
        string percent = shownBefore != 0d ? " (" + sign + PageText.Num(Math.Abs(change / shownBefore * 100d), "0") + "%)" : string.Empty;
        bool better = change > 0d == higherIsBetter;

        return sign + amount + percent + ", " + (better ? "better" : "worse");
    }

    // A figure rounded the way it's shown.
    private static double Shown(double value, string format) =>
        double.Parse(PageText.Num(value, format), NumberStyles.Float, CultureInfo.InvariantCulture);

    // The page sends UTC. A time that doesn't say what it is came from something else, and is taken as UTC too.
    private static DateTime Utc(DateTime time) => time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : DateTime.SpecifyKind(time, DateTimeKind.Utc);

    private string? Known(string server) => ServerChoice.Known(server, servers.Connected(), store.KnownServers());
}
