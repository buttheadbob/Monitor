using System.Globalization;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Components;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// What the Patches and Inside tabs ask a running server for. A server Monitor doesn't know gets null, and one that's
/// offline or doesn't answer says so in the problem. Quasar has checked who may do what before any of this is called.
/// </summary>
public sealed class MonitorLiveReads
{
    private const int MostSeconds = 120;
    private const int MostMethods = 8;
    internal const int LongestText = 512;
    private const string Offline = "The server is offline. This needs it running.";

    // Far more than a server with every plugin there is has, so one that keeps answering can't fill the worker's memory.
    private const int MostPatched = 20_000;

    // Longer than any method's id. The server would be sent the whole of it otherwise.
    private const int LongestId = 4_000;

    private readonly IMonitorServers _servers;
    private readonly HistoryStore _store;
    private readonly MonitorRequestLog _requests;

    public MonitorLiveReads(IMonitorServers servers, HistoryStore store, IMonitorLogger logger)
    {
        _servers = servers;
        _store = store;
        _requests = new MonitorRequestLog(logger);
    }

    /// <summary>Which plugins patch what, and the last audit.</summary>
    public Task<PatchesView?> PatchesAsync(ServerRequest request, CancellationToken cancellationToken) =>
        AskAsync(request.Server, problem => new PatchesView { Problem = problem }, async server =>
        {
            var methods = new List<PatchedMethod>();
            List<LostCall> lost;

            while (true)
            {
                PatchListResponse page = await _servers.ListPatchesAsync(server.Id, new PatchListRequest { Skip = methods.Count }, cancellationToken).ConfigureAwait(false);
                lost = page.LostSites.ConvertAll(site => new LostCall(site.Site, site.Method, site.Patched, site.Expected, site.TakenBy));
                methods.AddRange(page.Methods.Select(method => new PatchedMethod(method.Method, method.Patches.ConvertAll(patch => new MethodPatch(patch.Plugin, patch.Kind)))));

                if (page.Methods.Count == 0 || methods.Count >= Math.Min(page.Total, MostPatched))
                    break;
            }

            return new PatchesView
            {
                Methods = methods,
                Lost = lost,
                Audit = ToView(await _servers.AuditResultAsync(server.Id, new AuditResultRequest(), cancellationToken).ConfigureAwait(false)),
            };
        });

    /// <summary>Starts an audit, and notes in the log who asked for it.</summary>
    public Task<LiveStarted?> StartAuditAsync(AuditRequest request, string reader, CancellationToken cancellationToken) =>
        BeginAsync(request.Server, async server =>
        {
            var start = new AuditStartRequest { Methods = [.. (request.Methods ?? []).Where(id => id is { Length: > 0 and <= LongestId }).Distinct(StringComparer.Ordinal).Take(MostMethods)], Seconds = Math.Clamp(request.Seconds, 1, MostSeconds) };

            if (start.Methods.Count == 0)
                return new LiveStarted(false, 0, "Pick a method to audit first.");

            _requests.Note(reader, "audit " + Number(start.Methods.Count) + " patched methods on " + server.Name + " for " + Number(start.Seconds) + " s");
            AuditStartResponse started = await _servers.StartAuditAsync(server.Id, start, cancellationToken).ConfigureAwait(false);

            return new LiveStarted(started.Started, start.Seconds, started.Started ? null : started.Message ?? "The audit didn't start.");
        });

    public Task<AuditView?> AuditAsync(ServerRequest request, CancellationToken cancellationToken) =>
        AskAsync(request.Server, problem => new AuditView { Problem = problem }, async server =>
            ToView(await _servers.AuditResultAsync(server.Id, new AuditResultRequest(), cancellationToken).ConfigureAwait(false)));

    /// <summary>Methods to start looking inside whose names have the text. It takes the server a game frame.</summary>
    public Task<InsideFound?> SearchAsync(InsideSearch request, CancellationToken cancellationToken) =>
        AskAsync(request.Server, problem => new InsideFound(problem, []), async server =>
        {
            DrillRootsResponse found = await _servers.DrillRootsAsync(server.Id, new DrillRootsRequest { Text = Short(request.Text) }, cancellationToken).ConfigureAwait(false);

            return new InsideFound(null, found.Roots.ConvertAll(root => new InsideMethod(root.Id, root.Name, root.Owner)));
        });

    /// <summary>Starts timing what a method calls, and notes in the log who asked for it.</summary>
    public Task<LiveStarted?> StartInsideAsync(InsideRequest request, string reader, CancellationToken cancellationToken) =>
        BeginAsync(request.Server, async server =>
        {
            if (string.IsNullOrEmpty(request.Id) || request.Id.Length > LongestId)
                return new LiveStarted(false, 0, "Pick a method to look inside first.");

            var start = new DrillStartRequest { Id = request.Id, Seconds = Math.Clamp(request.Seconds, 1, MostSeconds) };

            // The id is what the server goes by. The name is the page's word for it, so the log has both.
            _requests.Note(reader, "look inside " + Short(request.Name) + " (" + Short(request.Id) + ") on " + server.Name + " for " + Number(start.Seconds) + " s");
            DrillStartResponse started = await _servers.StartDrillAsync(server.Id, start, cancellationToken).ConfigureAwait(false);

            return new LiveStarted(started.Started, start.Seconds, started.Started ? null : started.Message ?? "It didn't start.");
        });

    public Task<InsideView?> InsideAsync(ServerRequest request, CancellationToken cancellationToken) =>
        AskAsync(request.Server, problem => new InsideView { Problem = problem }, async server =>
            ToView(await _servers.DrillResultAsync(server.Id, new DrillResultRequest(), cancellationToken).ConfigureAwait(false)));

    // A start that got no answer can still have gone through, only too late to say so.
    private Task<LiveStarted?> BeginAsync(string wanted, Func<MonitorServer, Task<LiveStarted>> ask) =>
        AskAsync(wanted, problem => new LiveStarted(false, 0, problem) { Offline = problem == Offline }, ask, exception => NoStart(exception, "it"));

    /// <summary>What to say of a start that failed. Quasar and the server refuse with one kind of exception, and any other leaves it open whether it began.</summary>
    internal static string NoStart(Exception exception, string what) =>
        exception is InvalidOperationException and not ObjectDisposedException
            ? "The server couldn't do that."
            : "The server didn't answer, so " + what + " may or may not have started.";

    private async Task<T?> AskAsync<T>(string wanted, Func<string, T> failed, Func<MonitorServer, Task<T>> ask, Func<Exception, string>? why = null)
        where T : class
    {
        IReadOnlyList<MonitorServer> connected = _servers.Connected();

        if (ServerChoice.Known(wanted, connected, _store.KnownServers()) is not { } known)
            return null;

        if (connected.FirstOrDefault(row => row.HistoryId == known) is not { } server)
            return failed(Offline);

        try
        {
            return await ask(server).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A dropped connection fails in more ways than the channel's own.
            return failed((why?.Invoke(exception) ?? "The server didn't answer.") + " (" + exception.Message + ")");
        }
    }

    private static AuditView ToView(AuditResultResponse audit) => audit.State switch
    {
        RunState.Running => new AuditView { Running = true },
        RunState.Finished => new AuditView
        {
            Seconds = audit.Seconds,
            Rows = audit.Rows.ConvertAll(row => new AuditedMethod(
                row.Method + (row.Transpiled ? " (transpiled)" : string.Empty),
                row.Problem ?? string.Join(", ", row.Plugins),
                RunViews.Number(row.CallsPerFrame),
                RunViews.Number(row.PrefixMs),
                RunViews.Number(row.OriginalMs),
                RunViews.Number(row.PostfixMs))),
        },
        _ => new AuditView(),
    };

    private static InsideView ToView(DrillResultResponse result)
    {
        if (result.State == RunState.Running)
            return new InsideView { Running = true };

        if (result.State != RunState.Finished)
            return new InsideView();

        var notices = new List<string>();

        if (result.CallsPerFrame == 0d)
            notices.Add("It never ran in that time, or the compiler built it into whatever calls it. Try looking inside the caller.");

        if (result.EndedEarly)
            notices.Add("It stopped early, because timing this was costing the server too much.");
        else if (result.Inflated)
            notices.Add("Timing added enough here that these figures read high.");

        if (result.SkippedSites > 0)
            notices.Add(PageText.Count(result.SkippedSites) + " calls were left out, because this makes too many different ones to track.");

        return new InsideView
        {
            Finished = true,
            CallsPerFrame = RunViews.Number(result.CallsPerFrame),
            MainMs = RunViews.Number(result.MainMs),
            WorkerMs = RunViews.Number(result.WorkerMs),
            SelfMs = RunViews.Number(result.SelfMs),
            PeakMs = RunViews.Number(result.PeakMs),
            TimingMs = RunViews.Number(result.TimingMsPerFrame),
            Notices = notices,
            Calls = result.Rows.ConvertAll(row => new InsideCall(
                row.Id,
                row.Name,
                row.Owner,
                RunViews.Number(row.CallsPerFrame),
                RunViews.Number(row.MainMs),
                RunViews.Number(row.WorkerMs),
                RunViews.Number(row.PeakMs),
                ThreadTags.Name(Api.MonitorThreads.Of(row.MainMs, row.WorkerMs)),
                RunViews.Number(ThreadTags.MainPercent(row.MainMs, row.WorkerMs)))),
        };
    }

    private static string Short(string? text) => text is { Length: > LongestText } ? text[..LongestText] : text ?? string.Empty;

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
