using System.Globalization;
using SenX.Monitor.Browser.Data;
using SenX.Monitor.Components;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>What the Incidents tab shows, read on the worker side for the browser. A server Monitor doesn't know gets null.</summary>
public sealed class MonitorIncidentReads(IMonitorServers servers, HistoryStore store, MonitorIncidents incidents)
{
    public List<IncidentRow>? List(ServerRequest request) =>
        ServerChoice.Known(request.Server, servers.Connected(), store.KnownServers()) is { } server
            ? incidents.List(server).ConvertAll(ToRow)
            : null;

    /// <summary>An incident with its evidence, or null when the server isn't known or no longer has it.</summary>
    public IncidentView? Read(IncidentRequest request)
    {
        List<KnownServer> known = store.KnownServers();

        if (ServerChoice.Known(request.Server, servers.Connected(), known) is not { } server || incidents.Load(server, request.Id) is not { } incident)
            return null;

        string name = known.Find(row => row.Id == server)?.Name ?? server;

        return new IncidentView
        {
            Id = incident.Id,
            Opened = incident.Opened,
            Closed = incident.Closed,
            Reason = MonitorIncidents.ReasonOf(incident),
            Outcome = ReportText.HowItEnded(incident) + " Lowest sim speed " + PageText.Num(incident.LowestSim, "0.00")
                + ", worst frame " + PageText.Num(incident.WorstFrameMs, "0.0") + " ms.",
            Unusual = incident.Unusual,
            Evidence = incident.Evidence.ConvertAll(evidence => ToView(incident, evidence, name)),
            Worst = WorstOf(incident),
            CopyText = ReportText.Fenced(ReportText.ForIncident(incident, name)),
        };
    }

    private static IncidentRow ToRow(IncidentInfo incident) => new(
        incident.Id,
        incident.Opened,
        incident.Reason,
        Lasted(incident),
        incident.Length?.TotalSeconds,
        RunViews.Number(incident.LowestSim),
        RunViews.Number(incident.WorstFrameMs));

    private static string Lasted(IncidentInfo incident)
    {
        if (incident.Length is not { } length)
            return "Still going";

        string time = PageText.Lasted(length);

        return incident.ClosedBy switch
        {
            MonitorIncidents.Recovered => time,
            MonitorIncidents.EndedByRestart => time + ", ended by a restart",
            MonitorIncidents.EndedIdle => time + ", until the node went idle",
            _ => incident.ClosedBy,
        };
    }

    private static EvidenceView ToView(StoredIncident incident, IncidentEvidence evidence, string server)
    {
        if (evidence.Report is not { } report)
        {
            return new EvidenceView
            {
                Time = evidence.Time,
                Found = evidence.Lost != null ? "evidence lost" : "still gathering",
                Waiting = evidence.Lost == null,
                Problem = evidence.Lost,
            };
        }

        if (report.State == RunState.Failed)
        {
            return new EvidenceView
            {
                Time = evidence.Time,
                Found = "no evidence",
                Problem = "Monitor could not gather the evidence for this lag. The error is in the server log.",
            };
        }

        return new EvidenceView
        {
            Time = evidence.Time,
            Found = MonitorIncidents.ReasonOf(incident, report),
            NoRun = report.NoRun,
            Frames = report.Frames.ConvertAll(ToFrame),
            SlowCalls = report.Run == null ? RunViews.SlowCalls(report.SlowCalls) : [],
            Run = report.Run is { } run ? RunViews.Of(run, server) : null,
        };
    }

    private static SlowFrame ToFrame(IncidentFrame frame)
    {
        (string name, double ms) = FrameParts.Biggest(frame);

        return new SlowFrame(
            name + " " + PageText.Num(ms, "0.0") + " ms",
            frame.Collection < 0 ? "-" : "Gen " + frame.Collection.ToString(CultureInfo.InvariantCulture),
            RunViews.Number(frame.Ms));
    }

    // The piece with the slowest frame opens by itself. Lost and failed pieces have nothing to read.
    private static int WorstOf(StoredIncident incident)
    {
        int worst = -1;
        double worstMs = -1d;

        for (int index = 0; index < incident.Evidence.Count; index++)
        {
            if (incident.Evidence[index].Report is not { } report)
                continue;

            double ms = Math.Max(report.Frames.Count > 0 ? report.Frames.Max(frame => frame.Ms) : 0d, report.Run?.WorstFrameMs ?? 0d);

            if (ms > worstMs)
            {
                worstMs = ms;
                worst = index;
            }
        }

        return worst < 0 && incident.Evidence.Count > 0 ? 0 : worst;
    }
}
