using System.Globalization;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Components;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// What the Runs tab shows and asks for, on the worker side for the browser. A server Monitor doesn't know gets null.
/// Quasar has checked who may start and delete runs before any of this is called.
/// </summary>
public sealed class MonitorRunReads(IMonitorServers servers, HistoryStore store, MonitorRuns runs)
{
    public const int MostSeconds = 600;

    /// <summary>The saved runs, newest first. <paramref name="reader"/> is who's asking, so their own runs can be told apart.</summary>
    public RunsView? List(ServerRequest request, string reader) => Known(request.Server) is { } server ? Now(server, reader) : null;

    /// <summary>One run in full, or null when it's gone.</summary>
    public async Task<RunView?> ReadAsync(RunRequest request, CancellationToken cancellationToken)
    {
        if (Known(request.Server) is not { } server)
            return null;

        return await runs.LoadAsync(server, request.Id, cancellationToken).ConfigureAwait(false) is { } run ? RunViews.Of(run, NameOf(server)) : null;
    }

    /// <summary>What two runs found, side by side, or null when either is gone.</summary>
    public async Task<ComparedView?> CompareAsync(RunCompareRequest request, CancellationToken cancellationToken)
    {
        if (Known(request.Server) is not { } server
            || await runs.LoadAsync(server, request.Before, cancellationToken).ConfigureAwait(false) is not { } before
            || await runs.LoadAsync(server, request.After, cancellationToken).ConfigureAwait(false) is not { } after)
            return null;

        return new ComparedView
        {
            Figures =
            [
                new("Sim speed", Two(before.SimSpeed, after.SimSpeed, "0.00")),
                new("Frame average", Two(before.AverageFrameMs, after.AverageFrameMs, "0.0") + " ms"),
                new("Frame worst", Two(before.WorstFrameMs, after.WorstFrameMs, "0.0") + " ms"),
            ],
            Lists = ReportText.Lists
                .Where(entry => entry.List != RunLists.Clusters)
                .Select(entry => new ComparedList(entry.Title, RunViews.GroupOf(entry.List), ToRows(RunComparison.Compare(before, after, entry.List))))
                .Where(list => list.Rows.Count > 0)
                .ToList(),
        };
    }

    /// <summary>Starts a run in the name of <paramref name="reader"/>. A server that can't start one says so in the note.</summary>
    public async Task<RunStarted?> StartAsync(RunStart request, string reader, CancellationToken cancellationToken)
    {
        if (Known(request.Server) is not { } known)
            return null;

        if (servers.Connected().FirstOrDefault(row => row.HistoryId == known) is not { } server)
            return new RunStarted("The server is offline, so a run can't start.", Now(known, reader));

        long grid = 0L;

        if (!string.IsNullOrEmpty(request.Grid) && !long.TryParse(request.Grid, NumberStyles.Integer, CultureInfo.InvariantCulture, out grid))
            return new RunStarted("That isn't a grid's id, so the run didn't start.", Now(known, reader));

        // It would be looked for among every name on the game thread, and no name is this long.
        if (TooLong(request.Player) || TooLong(request.Faction) || TooLong(request.BlockType))
            return new RunStarted("That name is too long, so the run didn't start.", Now(known, reader));

        string? note;

        try
        {
            note = await runs.StartAsync(
                server,
                new RunStartRequest
                {
                    Seconds = Math.Clamp(request.Seconds, 1, MostSeconds),
                    Clusters = request.Clusters,
                    GridId = grid,
                    Player = request.Player,
                    Faction = request.Faction,
                    BlockType = request.BlockType,
                },
                cancellationToken,
                reader).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A dropped connection fails in more ways than the channel's own, and an answer can come too late while the run goes on.
            note = MonitorLiveReads.NoStart(exception, "the run") + " (" + exception.Message + ")";
        }

        return new RunStarted(note, Now(known, reader));
    }

    public RunsView? Delete(RunRequest request, string reader)
    {
        if (Known(request.Server) is not { } server)
            return null;

        runs.Delete(server, request.Id);
        return Now(server, reader);
    }

    /// <summary>Rows as the browser gets them, without a number JSON has no way to write.</summary>
    internal static List<ComparedCost> ToRows(IEnumerable<ComparedRow> rows) =>
        rows.Select(row => new ComparedCost(row.Name, Finite(row.Before), Finite(row.After), Finite(row.Change))).ToList();

    internal static string Two(double before, double after, string format) => PageText.Num(before, format) + " to " + PageText.Num(after, format);

    private static double? Finite(double? value) => value is { } number && double.IsFinite(number) ? number : null;

    private static bool TooLong(string? name) => name?.Length > MonitorLiveReads.LongestText;

    private RunsView Now(string server, string reader)
    {
        (string RequestedBy, DateTime Ends)? current = runs.Current(server);
        bool running = runs.Running(server);

        return new RunsView
        {
            Online = servers.Connected().Any(row => row.HistoryId == server),
            Running = running,
            RunningMine = running && current is { } mine && mine.RequestedBy == reader,
            RunningBy = current?.RequestedBy ?? string.Empty,
            Ends = current?.Ends,
            Problem = runs.Problem(server),
            Indexed = runs.Indexed,
            Rows = runs.List(server).ConvertAll(run => new SavedRun(
                run.Id,
                run.Time,
                StartedBy(run),
                RunViews.Number(run.Seconds),
                RunViews.Number(run.SimSpeed),
                RunViews.Number(run.AverageFrameMs),
                !run.ByLagTrip && run.RequestedBy == reader)),
        };
    }

    private static string StartedBy(SavedRunInfo run)
    {
        if (run.ByLagTrip)
            return "Lag";

        return run.RequestedBy.Length > 0 ? run.RequestedBy : "-";
    }

    private string? Known(string server) => ServerChoice.Known(server, servers.Connected(), store.KnownServers());

    private string NameOf(string server) => store.KnownServers().Find(row => row.Id == server)?.Name ?? server;
}
