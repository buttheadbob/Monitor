using System.Globalization;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Components;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// What Monitor's page shows, read on the worker side for the browser. A server's id in a request comes from the
/// browser, so it's only used when it's a connected server or one with history here.
/// </summary>
public sealed class MonitorPageReads(
    IMonitorServers servers,
    HistoryStore store,
    MonitorCollector collector,
    MonitorIncidents incidents,
    MonitorSettings settings,
    MonitorBaselines baselines)
{
    private const int EventRows = 20;
    private const int JumpRows = 20;
    private const int NewCostsShown = 5;
    private const int NowSeconds = 30;

    /// <summary>The servers to pick from, and how the picked one is doing. Asking keeps that server's history fresh.</summary>
    public PageView Page(PageRequest request)
    {
        IReadOnlyList<MonitorServer> connected = servers.Connected();
        HashSet<string> online = connected.Select(server => server.HistoryId).ToHashSet(StringComparer.Ordinal);
        List<KnownServer> known = store.KnownServers();
        List<KnownServer> offline = known.Where(server => !online.Contains(server.Id)).ToList();

        string shown = ServerChoice.Known(request.Server, connected, known)
            ?? (IsTogether(request.Server, connected) ? request.Server : null)
            ?? (connected.Count > 0 ? connected[0].HistoryId : null)
            ?? offline.FirstOrDefault()?.Id
            ?? string.Empty;

        List<PageServer> universes = connected.Where(server => server.ClusterId.Length > 0)
            .DistinctBy(server => server.UniverseId, StringComparer.Ordinal)
            .Select(server => new PageServer(server.UniverseId, MonitorFleetReads.NameOf(server), string.Empty))
            .ToList();

        if (IsTogether(shown, connected))
            return new PageView
            {
                Shows = shown == PageRequest.All ? PageShows.AllServers : PageShows.Universe,
                Universes = universes,
                Connected = connected.Select(server => ToPage(server.HistoryId, server.Name, server.Cluster)).ToList(),
                Offline = offline.ConvertAll(server => ToPage(server.Id, server.Name, server.Cluster)),
                Server = shown,
                RetentionDays = settings.RetentionDays,
            };

        if (online.Contains(shown))
            collector.Watch(shown);

        KnownServer? gone = offline.Find(server => server.Id == shown);
        DateTime? lagSince = shown.Length > 0 ? incidents.OpenSince(shown) : null;

        return new PageView
        {
            Universes = universes,
            Connected = connected.Select(server => ToPage(server.HistoryId, server.Name, server.Cluster)).ToList(),
            Offline = offline.ConvertAll(server => ToPage(server.Id, server.Name, server.Cluster)),
            Server = shown,
            OfflineSince = gone == null ? null : store.Latest(shown)?.Time ?? gone.LastSeen,
            Problem = shown.Length > 0 ? collector.Problem(shown) : null,
            CountStopped = online.Contains(shown) && store.CensusStopped(shown) ? MonitorFleetReads.CountStopped : null,
            LagSince = lagSince,
            LagIncident = lagSince == null ? null : incidents.List(shown).Find(incident => incident.Closed == null)?.Id,
            RetentionDays = settings.RetentionDays,
        };
    }

    /// <summary>The Overview tab's figures, or null when the server is neither connected nor known.</summary>
    public OverviewView? Overview(OverviewRequest request)
    {
        IReadOnlyList<MonitorServer> connected = servers.Connected();

        if (ServerChoice.Known(request.Server, connected, store.KnownServers()) is not { } server)
            return null;

        // One that's offline shows the last it sent, under a notice that says it's offline.
        bool old = connected.FirstOrDefault(row => row.HistoryId == server) is { } reached && collector.OutOfDate(reached);
        DateTime started = store.StartedUtc(server);
        DateTime now = DateTime.UtcNow;
        int minutes = Math.Clamp(request.Minutes, 1, settings.RetentionDays * 24 * 60);
        bool idle = !old && store.Idle(server);
        DateTime? newest = store.Latest(server)?.Time;
        HistoryPoint? latest = old ? null : store.CurrentPoint(server);
        HistoryCensus? census = old ? null : store.CurrentCensus(server);
        List<StoredMarker> markers = store.Markers(server, now.AddMinutes(-minutes), now);
        List<HistoryPoint> last = idle || old ? [] : store.Points(server, now.AddSeconds(-NowSeconds), now, 60).FindAll(point => point.Time >= started);
        double[] parts = latest == null ? [] : FrameParts.Split(latest);

        return new OverviewView
        {
            Latest = newest,
            Idle = idle,
            SimSpeed = last.Count == 0 ? null : Finite(last.Average(point => point.SimSpeed)),
            AvailableMs = last.Count == 0 ? null : Finite(last.Average(FrameParts.Available)),
            AvailableAtWorstMs = last.Count == 0 ? null : Finite(last.Min(FrameParts.AvailableAtWorst)),
            FrameP99Ms = Finite(latest?.FrameP99),
            SentKb = Finite(latest?.SentKb),
            Players = census?.KnownPlayers,
            PingMs = Finite(census?.PingMean),
            Grids = census?.Grids,
            Blocks = census?.Blocks,
            Pcu = census?.Pcu,
            MemoryMb = census?.WorkingSetMb,
            GcMode = store.GcMode(server),
            NotRunning = settings.Triggers.NotRunning,
            MainThread = parts.Select((value, index) => new OverviewSlice(FrameParts.All[index].Name, FrameParts.All[index].Color, Finite(value) ?? 0d)).ToList(),
            Unusual = baselines.UnusualNow(server),
            NewCosts = baselines.NewCosts(server).Take(NewCostsShown).Select(Describe).ToList(),
            ThreadChanges = markers.Where(marker => marker.Kind == StoredMarkerKind.ThreadJump).Take(JumpRows).Select(ToEvent).ToList(),
            Events = markers.Where(marker => marker.Kind != StoredMarkerKind.ThreadJump).Take(EventRows).Select(ToEvent).ToList(),
        };
    }

    // More than one server on one page: all of them, or one cluster's.
    private static bool IsTogether(string? wanted, IReadOnlyList<MonitorServer> connected) =>
        connected.Count > 0 && (wanted == PageRequest.All || ServerChoice.IsUniverse(wanted, connected));

    // A server without a name would be an empty line in the picker, so it goes by its id.
    private static PageServer ToPage(string id, string name, string cluster) => new(id, string.IsNullOrWhiteSpace(name) ? id : name, cluster);

    private static OverviewEvent ToEvent(StoredMarker marker) => new(marker.Time, marker.Text);

    // JSON has no way to write these, and one of them would fail the whole answer.
    private static double? Finite(double? value) => value is { } number && double.IsFinite(number) ? number : null;

    private static string Describe(NewCost cost) => cost.List + " " + cost.Name + " " + PageText.Num(cost.NowMs, "0.0") + " ms/f"
        + (cost.NormalMs is { } normal ? ", usually " + PageText.Num(normal, "0.0") : ", not seen before");
}
