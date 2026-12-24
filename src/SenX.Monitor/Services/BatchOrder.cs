#nullable enable
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// Which parts of a batch go together. The worker fills a batch with seconds first and gives what's left to the rest, so
/// in a backlog the seconds run ahead of the markers for a few batches, or a few markers slip in ahead of the seconds.
/// </summary>
internal static class BatchOrder
{
    /// <summary>
    /// Takes markers out of a batch that are later than what else has come, so the next pull asks for them again. That way
    /// they're stored with the seconds around them, and a Quasar that restarts in between still gets them.
    /// </summary>
    public static void HoldEarlyMarkers(HistoryBatch batch)
    {
        // Skipped ones could be among those taken out, and then the next pull wouldn't start where it should.
        if (batch.MarkersSkipped > 0 || batch.Rollups.Count + batch.Census.Count == 0)
            return;

        long whole = Math.Min(Seconds(batch), Counts(batch));
        int first = batch.Markers.FindIndex(marker => marker.UnitsSinceStart > whole);

        if (first >= 0)
            batch.Markers.RemoveRange(first, batch.Markers.Count - first);
    }

    /// <summary>Up to when nothing is missing: every second, count and marker from before then has come. All there is when nothing more waits.</summary>
    public static long WholeUntil(HistoryBatch batch) => Math.Min(Math.Min(Seconds(batch), Counts(batch)), Markers(batch));

    private static long Seconds(HistoryBatch batch) => Until(batch.NextRollup >= batch.RollupHead, batch.Rollups, row => row.UnitsSinceStart);

    private static long Counts(HistoryBatch batch) => Until(batch.NextCensus >= batch.CensusHead, batch.Census, row => row.UnitsSinceStart);

    private static long Markers(HistoryBatch batch) => Until(batch.NextMarkers >= batch.MarkerHead, batch.Markers, row => row.UnitsSinceStart);

    private static long Until<T>(bool all, List<T> rows, Func<T, long> time)
    {
        if (all)
            return long.MaxValue;

        return rows.Count > 0 ? time(rows[rows.Count - 1]) : 0L;
    }
}
