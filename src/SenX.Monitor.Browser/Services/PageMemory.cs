using SenX.Monitor.Browser.Data;

namespace SenX.Monitor.Browser.Services;

/// <summary>
/// What the page keeps for each server while its tabs change: what Inside and Patches last found, and one of their
/// timings that's still going. It lasts as long as the page is open.
/// </summary>
public sealed class PageMemory
{
    private readonly Dictionary<string, InsideMemory> _inside = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PatchesMemory> _patches = new(StringComparer.Ordinal);

    public InsideMemory Inside(string server) => For(_inside, server);

    public PatchesMemory Patches(string server) => For(_patches, server);

    private static T For<T>(Dictionary<string, T> all, string server)
        where T : new()
    {
        if (!all.TryGetValue(server, out T? memory))
            all[server] = memory = new T();

        return memory;
    }
}

/// <summary>Something that measures a server for a set time, and what's known of it.</summary>
public abstract class TimedMemory
{
    public string? Message { get; set; }

    /// <summary>When the timing going now ends on this browser's clock, or null when none is going.</summary>
    public DateTime? Until { get; set; }

    /// <summary>True from the click until the server has said it began or didn't, so a second click does nothing.</summary>
    public bool Starting { get; set; }

    public bool Busy => Starting || Until != null;

    /// <summary>How many times in a row the result couldn't be read. The server still has it, so a few tries follow.</summary>
    public int FailedReads { get; set; }

    /// <summary>When the last question got no answer from the server, which <see cref="Message"/> says, so it's worth asking again. Null once it's answered.</summary>
    public DateTime? Unanswered { get; set; }

    /// <summary>The last timing's result couldn't be read, and the server may still have it.</summary>
    public bool ResultLeft { get; set; }

    /// <summary>The tab waiting for the result, by its closing token. One that has closed no longer counts.</summary>
    public CancellationToken? FollowedBy { get; set; }
}

public sealed class InsideMemory : TimedMemory
{
    public string? Search { get; set; } = string.Empty;

    public int Seconds { get; set; } = 10;

    public bool Searched { get; set; }

    /// <summary>Which request from another tab was last searched for, so coming back doesn't do it again.</summary>
    public int AskedVersion { get; set; }

    public IReadOnlyList<InsideMethod> Found { get; set; } = [];

    /// <summary>The methods looked inside on the way to this one, which is last.</summary>
    public List<InsideMethod> Trail { get; } = [];

    public InsideView? Result { get; set; }
}

public sealed class PatchesMemory : TimedMemory
{
    /// <summary>Null until the server has said what's patched.</summary>
    public PatchesView? View { get; set; }

    /// <summary>When <see cref="View"/> was read, or null while there is none.</summary>
    public DateTime? Read { get; set; }

    public AuditView Audit { get; set; } = new();

    public HashSet<string> Chosen { get; } = new(StringComparer.Ordinal);

    public string? Filter { get; set; } = string.Empty;

    public int Seconds { get; set; } = 30;
}
