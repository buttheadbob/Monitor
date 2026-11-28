using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// What one open page keeps while its tabs change: the last Inside and Patches results for each server, and a
/// drill-down or audit that's still timing. It lasts as long as the page's connection, and no longer.
/// </summary>
public sealed class MonitorPageState
{
    private readonly Dictionary<string, InsideState> _inside = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PatchesState> _patches = new(StringComparer.Ordinal);

    public InsideState Inside(string serverId)
    {
        if (!_inside.TryGetValue(serverId, out InsideState? state))
            _inside[serverId] = state = new InsideState();

        return state;
    }

    public PatchesState Patches(string serverId)
    {
        if (!_patches.TryGetValue(serverId, out PatchesState? state))
            _patches[serverId] = state = new PatchesState();

        return state;
    }
}

/// <summary>The Inside tab for one server.</summary>
public sealed class InsideState
{
    public List<DrillRoot> Roots { get; set; } = [];

    public DrillResultResponse? Result { get; set; }

    public List<(string Id, string Name)> Trail { get; } = [];

    public string Search { get; set; } = string.Empty;

    /// <summary>What another tab last sent here, so coming back doesn't search for it again.</summary>
    public string? StartedWith { get; set; }

    public bool Searched { get; set; }

    public string? Message { get; set; }

    public int Seconds { get; set; } = 10;

    /// <summary>When the drill-down going now ends its timing, if one is going.</summary>
    public DateTime? Until { get; set; }

    /// <summary>
    /// True from the click until the server has answered that it started, or didn't. It is set before anything waits, so a
    /// second click in that time is turned away, which `Until` can't do because it is only set once the answer is back.
    /// </summary>
    public bool Starting { get; set; }

    /// <summary>
    /// The tab waiting for that drill-down's result, by its closing token, so coming back to the server doesn't wait
    /// twice. A tab that has closed no longer counts, even before its wait has noticed.
    /// </summary>
    internal CancellationToken? FollowedBy { get; set; }
}

/// <summary>The Patches tab for one server.</summary>
public sealed class PatchesState
{
    public bool Loaded { get; set; }

    public List<PatchedMethodRow> Methods { get; set; } = [];

    public List<LostSiteRow> Lost { get; set; } = [];

    public AuditResultResponse? Audit { get; set; }

    public HashSet<string> Chosen { get; } = new(StringComparer.Ordinal);

    public string Filter { get; set; } = string.Empty;

    public int Seconds { get; set; } = 30;

    public string? Message { get; set; }

    /// <summary>When the audit going now ends its timing, if one is going.</summary>
    public DateTime? Until { get; set; }

    /// <summary>
    /// True from the click until the server has answered that it started, or didn't. It is set before anything waits, so a
    /// second click in that time is turned away, which `Until` can't do because it is only set once the answer is back.
    /// </summary>
    public bool Starting { get; set; }

    /// <summary>
    /// The tab waiting for that audit's result, by its closing token, so coming back to the server doesn't wait twice.
    /// A tab that has closed no longer counts, even before its wait has noticed.
    /// </summary>
    internal CancellationToken? FollowedBy { get; set; }
}
