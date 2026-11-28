using System;
using System.Collections.Generic;

namespace LagNotes;

// Copies of the parts of Monitor's records this plugin reads, from src/SenX.Monitor.Api in Monitor's source. JSON
// matches by name, so a copy only needs the properties it uses, and fields Monitor adds later are skipped.

/// <summary>Every reply from Monitor's topics. Ok false means it couldn't answer, and Error says why.</summary>
internal sealed class MonitorMessageReply<T>
{
    public int Version { get; set; }

    public bool Ok { get; set; }

    /// <summary>A run is still going. Its result follows on the runs-finished and saved-run topics.</summary>
    public bool Pending { get; set; }

    public string? Error { get; set; }

    public T? Result { get; set; }
}

internal sealed class MonitorFrame
{
    public double SimSpeed { get; set; }

    public double AverageFrameMs { get; set; }

    public double WorstFrameMs { get; set; }

    public double AvailableMs { get; set; }
}

/// <summary>The "latest" topic's answer.</summary>
internal sealed class MonitorLatest
{
    public DateTime Time { get; set; }

    public MonitorFrame Frame { get; set; } = new();

    public double FrameP99 { get; set; }
}

/// <summary>
/// The "status" topic's answer. Started is when the world last finished loading, so uptime is the time since then, and
/// HistoryReach is how far back history goes.
/// </summary>
internal sealed class MonitorStatus
{
    public bool Connected { get; set; }

    public DateTime? Started { get; set; }

    public DateTime? LastData { get; set; }

    public bool RunGoing { get; set; }

    public TimeSpan HistoryReach { get; set; }
}

/// <summary>What the "measure" topic takes. Lists go as their names, such as "Grids".</summary>
internal sealed class MonitorRunOptions
{
    public string RequestedBy { get; set; } = string.Empty;

    public int Seconds { get; set; } = 10;

    public List<string> Lists { get; set; } = [];
}

/// <summary>The reply to a run or a request. State is "Finished", "Refused" or "Failed".</summary>
internal sealed class MonitorReply
{
    public string State { get; set; } = string.Empty;

    public string? Message { get; set; }

    public TimeSpan? RetryAfter { get; set; }

    public MonitorFrame? Frame { get; set; }

    public List<MonitorListReply> Lists { get; set; } = [];
}

internal sealed class MonitorListReply
{
    public string List { get; set; } = string.Empty;

    public List<MonitorRow> Rows { get; set; } = [];
}

/// <summary>One row. MainMs is game thread time, which is the time that slows the frame.</summary>
internal sealed class MonitorRow
{
    public string Name { get; set; } = string.Empty;

    public double MainMs { get; set; }

    public string Thread { get; set; } = string.Empty;
}

/// <summary>What the "find-methods" topic takes: part of a method's name.</summary>
internal sealed class MonitorFindMethodsRequest
{
    public string Text { get; set; } = string.Empty;
}

/// <summary>A method Monitor can look inside. Name is the type and method, such as "MyCubeGrid.UpdateAfterSimulation".</summary>
internal sealed class MonitorMethod
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Owner { get; set; } = string.Empty;
}

/// <summary>
/// What the "look-inside" topic takes. Monitor keeps a result that took longer than one reply for whoever asked, so
/// asking again with the same MethodId and RequestedBy gets it. Seconds is 1 to 120.
/// </summary>
internal sealed class MonitorLookInsideRequest
{
    public string MethodId { get; set; } = string.Empty;

    public int Seconds { get; set; }

    public string RequestedBy { get; set; } = string.Empty;
}

/// <summary>What a method was found to call. State is "Finished", "Refused" or "Failed". Times are per frame.</summary>
internal sealed class MonitorInside
{
    public string State { get; set; } = string.Empty;

    public string? Message { get; set; }

    public string Method { get; set; } = string.Empty;

    public string Owner { get; set; } = string.Empty;

    public int Seconds { get; set; }

    public double MainMs { get; set; }

    /// <summary>Game thread time in the method itself, not in what it calls.</summary>
    public double SelfMs { get; set; }

    /// <summary>What it calls. These are Monitor's MonitorInsideRow, and the parts read here have a MonitorRow's names.</summary>
    public List<MonitorRow> Rows { get; set; } = [];
}

/// <summary>What the "runs-finished" topic takes: the cursor from its last answer, or zero the first time.</summary>
internal sealed class MonitorRunsFinishedRequest
{
    public long After { get; set; }
}

internal sealed class MonitorRunsFinished
{
    public long Cursor { get; set; }

    public List<MonitorRunFinished> Runs { get; set; } = [];

    public bool Missed { get; set; }
}

internal sealed class MonitorRunFinished
{
    public string RunId { get; set; } = string.Empty;
}
