namespace SenX.Monitor.Browser.Data;

/// <summary>One plugin's patch on a method. <paramref name="Kind"/> is Harmony's word for it.</summary>
public sealed record MethodPatch(string Plugin, string Kind);

public sealed record PatchedMethod(string Method, IReadOnlyList<MethodPatch> Patches);

/// <summary>Calls Monitor can't time, because another plugin rewrote the method they're in.</summary>
public sealed record LostCall(string Call, string Method, int Timed, int Expected, string TakenBy);

public sealed record PatchesView
{
    /// <summary>Why the server's patches couldn't be read, or null.</summary>
    public string? Problem { get; init; }

    public IReadOnlyList<PatchedMethod> Methods { get; init; } = [];

    public IReadOnlyList<LostCall> Lost { get; init; } = [];

    public AuditView Audit { get; init; } = new();
}

public sealed record AuditRequest(string Server, IReadOnlyList<string> Methods, int Seconds);

/// <summary>What one patched method cost per frame, added up across threads.</summary>
public sealed record AuditedMethod(string Method, string Plugins, double CallsPerFrame, double PrefixMs, double OriginalMs, double PostfixMs);

public sealed record AuditView
{
    public string? Problem { get; init; }

    /// <summary>True while an audit goes on, and then there are no rows.</summary>
    public bool Running { get; init; }

    /// <summary>How long the audit measured, or 0 when there hasn't been one.</summary>
    public int Seconds { get; init; }

    public IReadOnlyList<AuditedMethod> Rows { get; init; } = [];
}

/// <summary>Whether something that changes a live server for a while began, and for how long.</summary>
public sealed record LiveStarted(bool Started, int Seconds, string? Problem)
{
    /// <summary>True when it didn't begin because the server was away, so <see cref="Problem"/> is over once that's back.</summary>
    public bool Offline { get; init; }
}

public sealed record InsideSearch(string Server, string? Text);

/// <summary>A method that can be looked inside. <paramref name="Whose"/> is the game, a plugin or a mod.</summary>
public sealed record InsideMethod(string Id, string Name, string Whose);

public sealed record InsideFound(string? Problem, IReadOnlyList<InsideMethod> Methods);

public sealed record InsideRequest(string Server, string Id, string Name, int Seconds);

/// <summary>One thing a method calls. <paramref name="Id"/> is empty when it can't be looked inside.</summary>
public sealed record InsideCall(string Id, string Name, string Whose, double CallsPerFrame, double MainMs, double WorkerMs, double PeakMs, string Thread, double MainPercent);

/// <summary>What a method spent its time on, per frame.</summary>
public sealed record InsideView
{
    public string? Problem { get; init; }

    /// <summary>True while the timing goes on.</summary>
    public bool Running { get; init; }

    /// <summary>False when there is no result.</summary>
    public bool Finished { get; init; }

    public double CallsPerFrame { get; init; }

    public double MainMs { get; init; }

    public double WorkerMs { get; init; }

    public double SelfMs { get; init; }

    public double PeakMs { get; init; }

    public double TimingMs { get; init; }

    /// <summary>What a reader has to know before trusting the figures.</summary>
    public IReadOnlyList<string> Notices { get; init; } = [];

    public IReadOnlyList<InsideCall> Calls { get; init; } = [];
}
