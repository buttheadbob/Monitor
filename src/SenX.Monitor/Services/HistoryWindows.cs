#nullable enable
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>How a stretch of history went. Times are ms per frame, and <see cref="Seconds"/> is how much of it has data.</summary>
public sealed record WindowSummary(
    DateTime From,
    DateTime To,
    double SimSpeed,
    double AverageFrameMs,
    double WorstFrameMs,
    double AvailableMs,
    IReadOnlyList<double> Parts,
    int Points)
{
    public bool HasData => Points > 0;

    /// <summary>How much time the points really cover, which leaves out a server being away or paused.</summary>
    public double Seconds { get; init; }

    /// <summary>The frames simulated across them.</summary>
    public long Frames { get; init; }
}

/// <summary>
/// One row of a list over a stretch of history. Background totals keep each sweep's top 20, so a row
/// outside that in some sweeps has no figure there. Its times are averaged over the sweeps it appeared
/// in, and <see cref="SeenShare"/> says what share that was.
/// </summary>
public sealed record WindowRow(string Name, long Key, double MainMs, double WorkerMs, double PeakMs, double CallsPerFrame, double SeenShare)
{
    public double TotalMs => MainMs + WorkerMs;

    /// <summary>For rows that count traffic. Zero for the rest.</summary>
    public double BytesPerSecond { get; init; }

    /// <summary>From the latest total it was in. See <see cref="StoredGroup.Blocks"/>.</summary>
    public long Blocks { get; init; }

    /// <summary>From the latest total it was in. See <see cref="StoredGroup.Grids"/>.</summary>
    public long Grids { get; init; }

    /// <summary>KB allocated per frame, averaged over the totals that measured it. Null when none did.</summary>
    public double? AllocKb { get; init; }
}

/// <summary>How frames went at one level of players.</summary>
public sealed record CapacityRow(int PlayersFrom, int PlayersTo, double FrameMs, double WorstMs, int Moments);

/// <summary>A block type's count in the latest pass, and how much it moved since the first pass of a range.</summary>
public sealed record BlockTypeChange(string Name, long Now, long Change);

/// <summary>
/// How frame time has moved with players. <see cref="PlayersAtBudget"/> is where a straight line through
/// that history reaches the 16.67 ms budget, and it's null unless the fit is good enough to be worth saying. It's zero
/// when frames are over budget with nobody on.
/// </summary>
public sealed record CapacityReport(IReadOnlyList<CapacityRow> Rows, int? PlayersAtBudget);

/// <summary>Reads stretches of history as totals, for comparing two of them and for other plugins.</summary>
public sealed class HistoryWindows(HistoryStore store)
{
    private const int CapacityBands = 8;
    private const int LeastCapacitySamples = 60;
    private const int LeastPlayerLevels = 3;
    private const double LeastFit = 0.3d;

    /// <summary>
    /// Every block type in either pass, with its count now and its change since the first pass, biggest first. A type
    /// that has gone reads zero now, and one that's new changed by all of it.
    /// </summary>
    public static List<BlockTypeChange> BlockTypeChanges(IReadOnlyList<StoredBlockType> first, IReadOnlyList<StoredBlockType> latest)
    {
        Dictionary<string, long> before = first.GroupBy(row => row.Name, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Sum(row => (long)row.Blocks), StringComparer.Ordinal);
        Dictionary<string, long> now = latest.GroupBy(row => row.Name, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Sum(row => (long)row.Blocks), StringComparer.Ordinal);

        return now.Keys.Union(before.Keys, StringComparer.Ordinal)
            .Select(name => new BlockTypeChange(name, now.GetValueOrDefault(name), now.GetValueOrDefault(name) - before.GetValueOrDefault(name)))
            .OrderByDescending(row => row.Now)
            .ThenBy(row => row.Name, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>What history can answer about a list, biggest first.</summary>
    public List<WindowRow> List(string serverId, HistoryDimension list, DateTime from, DateTime to) =>
        ToRows(store.Groups(serverId, list, from, to));

    /// <summary>The same for several lists, reading history once.</summary>
    public Dictionary<HistoryDimension, List<WindowRow>> Lists(string serverId, IReadOnlyCollection<HistoryDimension> lists, DateTime from, DateTime to)
    {
        ILookup<HistoryDimension, StoredGroup> rows = store.GroupsOf(serverId, lists, from, to).ToLookup(row => row.Dimension);

        return lists.Distinct().ToDictionary(list => list, list => ToRows(rows[list].ToList()));
    }

    /// <summary>The same from rows already read.</summary>
    public static List<WindowRow> ToRows(List<StoredGroup> rows)
    {
        // Rows come in time order, which is how they're stored, and a total's rows are together. Rows that don't are put in order.
        if (!InTimeOrder(rows))
            rows = [.. rows.OrderBy(row => row.Time)];

        // Lag keeps totals twice as often, and a short range can mix both rates, so each counts for the time it stands for.
        List<DateTime> times = TotalTimes(rows);
        Dictionary<DateTime, double> weightOf = SampleRate.Weights(times);
        var weights = new double[times.Count];
        double all = 0d;

        for (int at = 0; at < times.Count; at++)
        {
            weights[at] = weightOf[times[at]];
            all += weights[at];
        }

        // Two grids can share a name, so anything with an id is told apart by it.
        var found = new Dictionary<GroupIdentity, Totals>();
        var list = new List<Totals>();
        int total = -1;
        DateTime totalTime = default;

        foreach (StoredGroup row in rows)
        {
            if (total < 0 || row.Time != totalTime)
            {
                total = times.BinarySearch(row.Time);
                totalTime = row.Time;
            }

            var identity = new GroupIdentity(row);

            if (!found.TryGetValue(identity, out Totals? totals))
            {
                totals = new Totals(list.Count);
                found[identity] = totals;
                list.Add(totals);
            }

            totals.Add(row, total, weights);
        }

        var result = new List<(WindowRow Row, int Order)>(list.Count);

        foreach (Totals totals in list)
            result.Add((totals.Finish(weights, all), totals.Order));

        // Biggest first, and rows that tie stay in the order they turned up.
        result.Sort(static (first, second) =>
        {
            int byTime = second.Row.TotalMs.CompareTo(first.Row.TotalMs);

            if (byTime != 0)
                return byTime;

            int byBytes = second.Row.BytesPerSecond.CompareTo(first.Row.BytesPerSecond);
            return byBytes != 0 ? byBytes : first.Order.CompareTo(second.Order);
        });

        var ordered = new List<WindowRow>(result.Count);

        foreach ((WindowRow row, _) in result)
            ordered.Add(row);

        return ordered;
    }

    private static bool InTimeOrder(List<StoredGroup> rows)
    {
        for (int at = 1; at < rows.Count; at++)
        {
            if (rows[at].Time < rows[at - 1].Time)
                return false;
        }

        return true;
    }

    // The time of each total, once, in order.
    private static List<DateTime> TotalTimes(List<StoredGroup> rows)
    {
        var times = new List<DateTime>();

        foreach (StoredGroup row in rows)
        {
            if (times.Count == 0 || row.Time != times[times.Count - 1])
                times.Add(row.Time);
        }

        return times;
    }

    // What one row of a list adds up to over the range: each total's figures counted for the time that total stands for.
    private sealed class Totals(int order)
    {
        private int _total = -1;
        private double _main;
        private double _worker;
        private double _calls;
        private double _bytes;
        private double _alloc;
        private bool _measured;

        private double _mainSum;
        private double _workerSum;
        private double _callsSum;
        private double _bytesSum;
        private double _allocSum;
        private double _allocSeen;
        private double _seen;
        private float _peak;
        private bool _any;
        private StoredGroup? _latest;

        public int Order { get; } = order;

        public void Add(StoredGroup row, int total, double[] weights)
        {
            if (total != _total)
            {
                Close(weights);
                _total = total;
            }

            _main += row.MainMs;
            _worker += row.WorkerMs;
            _calls += row.CallsPerFrame;
            _bytes += row.BytesPerSecond;

            if (row.AllocKb is { } alloc)
            {
                _alloc += alloc;
                _measured = true;
            }

            // NaN counts as less than any other time.
            if (!_any || row.PeakMs > _peak || (float.IsNaN(_peak) && !float.IsNaN(row.PeakMs)))
                _peak = row.PeakMs;

            _any = true;
            _latest = row;
        }

        public WindowRow Finish(double[] weights, double all)
        {
            Close(weights);

            StoredGroup latest = _latest!;

            return new WindowRow(
                latest.Name,
                latest.Key,
                _mainSum / _seen,
                _workerSum / _seen,
                _peak,
                _callsSum / _seen,
                _seen / all)
            {
                BytesPerSecond = _bytesSum / _seen,
                Blocks = latest.Blocks,
                Grids = latest.Grids,

                // Only totals that measured allocations count, so a range where the setting was switched on part way doesn't read low.
                AllocKb = _allocSeen > 0d ? _allocSum / _allocSeen : null,
            };
        }

        // A total's rows are together, and each total's figures are added up before they're weighted.
        private void Close(double[] weights)
        {
            if (_total < 0)
                return;

            double weight = weights[_total];

            _mainSum += _main * weight;
            _workerSum += _worker * weight;
            _callsSum += _calls * weight;
            _bytesSum += _bytes * weight;
            _seen += weight;

            if (_measured)
            {
                _allocSum += (float)_alloc * weight;
                _allocSeen += weight;
            }

            _main = _worker = _calls = _bytes = _alloc = 0d;
            _measured = false;
            _total = -1;
        }
    }

    public WindowSummary Summarize(string serverId, DateTime from, DateTime to) =>
        Summarize(from, to, store.Points(serverId, from, to, int.MaxValue));

    /// <summary>The same, from points already read.</summary>
    public static WindowSummary Summarize(DateTime from, DateTime to, List<HistoryPoint> points)
    {
        if (points.Count == 0)
            return new WindowSummary(from, to, 0d, 0d, 0d, 0d, new double[FrameParts.All.Length], 0);

        var parts = new double[FrameParts.All.Length];
        var split = new double[FrameParts.All.Length];

        foreach (HistoryPoint point in points)
        {
            FrameParts.Split(point, split);

            for (int part = 0; part < parts.Length; part++)
                parts[part] += split[part] / points.Count;
        }

        return new WindowSummary(
            from,
            to,
            points.Average(point => point.SimSpeed),
            points.Average(point => HistoryScopes.Frame < point.Scopes.Length ? point.Scopes[HistoryScopes.Frame] : 0f),
            points.Max(point => point.FrameMax),
            points.Average(FrameParts.Available),
            parts,
            points.Count)
        {
            Seconds = points.Sum(point => point.Seconds),
            Frames = points.Sum(point => (long)point.SimulatedFrames),
        };
    }

    /// <summary>Sets frame time against players online, from census passes and the timings nearest them.</summary>
    public CapacityReport Capacity(string serverId, DateTime from, DateTime to)
    {
        List<HistoryPoint> points = store.Points(serverId, from, to, int.MaxValue);
        List<StoredCensus> census = store.Census(serverId, from, to);

        if (points.Count == 0 || census.Count == 0)
            return new CapacityReport([], null);

        var samples = new List<(int Players, double FrameMs, double WorstMs)>(census.Count);
        int index = 0;

        foreach (StoredCensus row in census)
        {
            if (row.Row.KnownPlayers is not { } players)
                continue;

            while (index + 1 < points.Count && points[index + 1].Time <= row.Time)
                index++;

            HistoryPoint point = points[index];

            // An idle cluster node counts but sends no seconds, so the last one before it says nothing about this moment.
            if ((row.Time - point.Time).Duration() > s_mostApart)
                continue;

            double frame = HistoryScopes.Frame < point.Scopes.Length ? point.Scopes[HistoryScopes.Frame] : 0d;
            samples.Add(((int)players, frame, point.FrameP99));
        }

        if (samples.Count == 0)
            return new CapacityReport([], null);

        int most = samples.Max(sample => sample.Players);
        int step = Math.Max(1, (int)Math.Ceiling((most + 1) / (double)CapacityBands));

        List<CapacityRow> rows = samples
            .GroupBy(sample => sample.Players / step)
            .OrderBy(band => band.Key)
            .Select(band => new CapacityRow(band.Key * step, (band.Key * step) + step - 1, band.Average(sample => sample.FrameMs), band.Max(sample => sample.WorstMs), band.Count()))
            .ToList();

        return new CapacityReport(rows, PlayersAtBudget(samples));
    }

    // Long ranges have a row a minute, dated from the minute's start.
    private static readonly TimeSpan s_mostApart = TimeSpan.FromSeconds(90);

    private static int PlayerLevels(List<(int Players, double FrameMs, double WorstMs)> samples)
    {
        var levels = new HashSet<int>();

        foreach ((int Players, double FrameMs, double WorstMs) sample in samples)
            levels.Add(sample.Players);

        return levels.Count;
    }

    // A line through scattered points always gives a number, so this only speaks when the line fits.
    private static int? PlayersAtBudget(List<(int Players, double FrameMs, double WorstMs)> samples)
    {
        if (samples.Count < LeastCapacitySamples || PlayerLevels(samples) < LeastPlayerLevels)
            return null;

        double meanX = samples.Average(sample => sample.Players);
        double meanY = samples.Average(sample => sample.FrameMs);
        double sumXY = samples.Sum(sample => (sample.Players - meanX) * (sample.FrameMs - meanY));
        double sumXX = samples.Sum(sample => (sample.Players - meanX) * (sample.Players - meanX));
        double sumYY = samples.Sum(sample => (sample.FrameMs - meanY) * (sample.FrameMs - meanY));

        if (sumXX <= 0d || sumYY <= 0d)
            return null;

        double slope = sumXY / sumXX;
        double fit = sumXY * sumXY / (sumXX * sumYY);

        if (slope <= 0d || fit < LeastFit)
            return null;

        // Over budget with nobody on would put the limit below zero.
        return Math.Max(0, (int)((FrameParts.BudgetMs - (meanY - (slope * meanX))) / slope));
    }

    /// <summary>One list from two stretches, biggest change first. A row only one has comes last, with no change.</summary>
    public static List<ComparedRow> Compare(IEnumerable<WindowRow> before, IEnumerable<WindowRow> after)
    {
        // Rows with an id join on it, so two grids with one name stay two grids.
        static string IdentityOf(WindowRow row) => row.Key != 0L ? "#" + row.Key.ToString(System.Globalization.CultureInfo.InvariantCulture) : row.Name;

        List<WindowRow> first = before.ToList();
        List<WindowRow> second = after.ToList();

        // One renamed in between goes by the name it has in the second stretch.
        Dictionary<string, string> names = first.Concat(second).GroupBy(IdentityOf, StringComparer.Ordinal).ToDictionary(row => row.Key, row => row.Last().Name, StringComparer.Ordinal);

        return RunComparison.Join(first.ToDictionary(IdentityOf, row => row.TotalMs, StringComparer.Ordinal), second.ToDictionary(IdentityOf, row => row.TotalMs, StringComparer.Ordinal), identity => names[identity]);
    }
}
