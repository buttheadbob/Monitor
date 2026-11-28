#nullable enable
using System;
using System.Collections.Generic;

namespace SenX.Monitor.Api;

/// <summary>
/// How a server plugin on Magnetar reaches Monitor: through PluginSdk's plugin message channel, by topic, with JSON in
/// and JSON out. Nothing of Monitor's is compiled in or loaded, so copy these records, or just their JSON shapes, into
/// your own plugin. Send each request to Monitor's <see cref="PluginId"/> on your own node, with
/// PluginCluster.Current.RequestAsync, and a timeout of up to 30 seconds, the channel's longest. Every reply is
/// a <see cref="MonitorMessageReply{T}"/>. Enum values go as their names, and times are UTC. Since <see cref="IMonitorServerApi.Version"/> 5.
/// </summary>
public static class MonitorTopics
{
    /// <summary>Monitor's plugin id, which the channel addresses it by: the id in its MagnetarHub manifest.</summary>
    public const string PluginId = "f58cf508-46b1-4964-9836-fd42429adbe0";

    /// <summary>
    /// The version of these topics a plugin was built against. It's a constant, so it's copied into the plugin when it's
    /// built and stays the same when Monitor is updated. The version that's installed is in each reply's
    /// <see cref="MonitorMessageReply{T}.Version"/>, and in <see cref="IMonitorServerApi.Version"/>: check those.
    /// </summary>
    public const int Version = 5;

    /// <summary>No request body. Answers a <see cref="MonitorLatest"/>, or null until there are figures.</summary>
    public const string Latest = "latest";

    /// <summary>No request body. Answers a <see cref="MonitorStatus"/>.</summary>
    public const string Status = "status";

    /// <summary>A <see cref="MonitorRequest"/>. Answers a <see cref="MonitorReply"/>. A run can come back pending.</summary>
    public const string Request = "request";

    /// <summary>No request body. Answers a list of <see cref="MonitorPlayerNow"/>.</summary>
    public const string Players = "players";

    /// <summary>No request body. Answers a list of <see cref="MonitorFactionNow"/>.</summary>
    public const string Factions = "factions";

    /// <summary>A <see cref="MonitorTopRequest"/>. Answers a list of <see cref="MonitorRow"/>.</summary>
    public const string Top = "top";

    /// <summary>A <see cref="MonitorSamplesRequest"/>. Answers a list of <see cref="MonitorSample"/>.</summary>
    public const string Samples = "samples";

    /// <summary>A <see cref="MonitorRange"/>. Answers a <see cref="MonitorHistory"/>.</summary>
    public const string History = "history";

    /// <summary>A <see cref="MonitorCostsRequest"/>. Answers a <see cref="MonitorReply"/>.</summary>
    public const string Costs = "costs";

    /// <summary>A <see cref="MonitorCostHistoryRequest"/>. Answers a list of <see cref="MonitorCostPoint"/>.</summary>
    public const string CostHistory = "cost-history";

    /// <summary>A <see cref="MonitorChartRequest"/>. Answers a PNG file's bytes in base64, and on Magnetar always null.</summary>
    public const string ChartImage = "chart-image";

    /// <summary>A <see cref="MonitorRange"/>. Answers a list of <see cref="MonitorEvent"/>, newest first.</summary>
    public const string Events = "events";

    /// <summary>A <see cref="MonitorCompareRequest"/>. Answers a <see cref="MonitorComparison"/>.</summary>
    public const string Compare = "compare";

    /// <summary>A <see cref="MonitorRunOptions"/>. Answers a <see cref="MonitorReply"/>, or pending while it runs.</summary>
    public const string Measure = "measure";

    /// <summary>No request body. Answers a <see cref="MonitorRunProgress"/>, or null when no run is going.</summary>
    public const string CurrentRun = "current-run";

    /// <summary>No request body. Answers a list of <see cref="MonitorSavedRun"/>, newest first.</summary>
    public const string SavedRuns = "saved-runs";

    /// <summary>A <see cref="MonitorSavedRunRequest"/>. Answers a <see cref="MonitorReply"/>.</summary>
    public const string SavedRun = "saved-run";

    /// <summary>No request body. Answers a list of <see cref="MonitorIncident"/>, which is empty on Magnetar.</summary>
    public const string Incidents = "incidents";

    /// <summary>A <see cref="MonitorFindMethodsRequest"/>. Answers a list of <see cref="MonitorMethod"/>.</summary>
    public const string FindMethods = "find-methods";

    /// <summary>A <see cref="MonitorLookInsideRequest"/>. Answers a <see cref="MonitorInside"/>, or pending while it runs.</summary>
    public const string LookInside = "look-inside";

    /// <summary>No request body. Answers a list of <see cref="MonitorPatchedMethod"/>.</summary>
    public const string Patches = "patches";

    /// <summary>A <see cref="MonitorAuditRequest"/>. Answers a <see cref="MonitorAudit"/>, or pending while it runs.</summary>
    public const string Audit = "audit";

    /// <summary>
    /// A <see cref="MonitorRunsFinishedRequest"/>. Answers <see cref="MonitorRunsFinished"/>: the runs that finished after
    /// the cursor you pass, the place of the run finished event. Ask again with the cursor it gives back.
    /// </summary>
    public const string RunsFinished = "runs-finished";
}

/// <summary>
/// Every reply on Monitor's topics. <see cref="Ok"/> false means Monitor couldn't answer, and <see cref="Error"/> says
/// why in words. <see cref="Pending"/> means a run or a look inside is still going: its result follows on
/// <see cref="MonitorTopics.SavedRun"/>, <see cref="MonitorTopics.RunsFinished"/>, or by asking the same again.
/// A normal "no", such as a refused run, is an answer, inside <see cref="Result"/>.
/// </summary>
public sealed record MonitorMessageReply<T>
{
    public int Version { get; init; }

    public bool Ok { get; init; }

    public bool Pending { get; init; }

    public string? Error { get; init; }

    public T? Result { get; init; }
}

/// <summary>The costliest rows of a list. <see cref="Count"/> is from 1 to 50.</summary>
public sealed record MonitorTopRequest(MonitorList List, int Count);

/// <summary>Background totals across a range. Empty lists means every list. <see cref="Top"/> is from 1 to 20.</summary>
public sealed record MonitorSamplesRequest(DateTime From, DateTime To, IReadOnlyCollection<MonitorList> Lists, int Top);

/// <summary>What was costing time across a range. Empty lists means all of them.</summary>
public sealed record MonitorCostsRequest(DateTime From, DateTime To, IReadOnlyCollection<MonitorList> Lists);

/// <summary>One row of a list over time: by <see cref="Id"/> when it's given, otherwise by <see cref="Name"/>.</summary>
public sealed record MonitorCostHistoryRequest(MonitorList List, string? Name, long? Id, DateTime From, DateTime To);

/// <summary>One chart as a PNG. Width is from 320 to 1920 and height from 200 to 1080.</summary>
public sealed record MonitorChartRequest(MonitorChart Chart, DateTime From, DateTime To, int Width, int Height);

/// <summary>Two stretches of history side by side. Empty lists means all of them.</summary>
public sealed record MonitorCompareRequest(MonitorRange Before, MonitorRange After, IReadOnlyCollection<MonitorList> Lists);

/// <summary>A finished run, by id or null for the newest. Empty lists means all of them.</summary>
public sealed record MonitorSavedRunRequest(string? Id, IReadOnlyCollection<MonitorList> Lists);

/// <summary>Methods that can be looked inside, by part of their name.</summary>
public sealed record MonitorFindMethodsRequest(string Text);

/// <summary>Times what a method calls. <see cref="Seconds"/> is 1 to 120.</summary>
public sealed record MonitorLookInsideRequest(string MethodId, int Seconds, string RequestedBy);

/// <summary>Splits what up to 8 patched methods cost. The same limits apply as for looking inside.</summary>
public sealed record MonitorAuditRequest(IReadOnlyCollection<string> Methods, int Seconds, string RequestedBy);

/// <summary>The runs finished after <see cref="After"/>, a cursor from the last answer. Zero the first time.</summary>
public sealed record MonitorRunsFinishedRequest(long After);

/// <summary>
/// Runs that finished, oldest first, and the cursor to ask from next time. Monitor keeps the last 32, so a plugin that
/// asks less often than that many runs finish misses some, and <see cref="Missed"/> says so.
/// </summary>
public sealed record MonitorRunsFinished(long Cursor, IReadOnlyList<MonitorRunFinished> Runs, bool Missed);
