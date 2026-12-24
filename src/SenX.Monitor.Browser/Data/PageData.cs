namespace SenX.Monitor.Browser.Data;

/// <summary>Asks for what the page shows outside its tab. <paramref name="Server"/> is the picked server's history id, if one is picked, or <see cref="All"/>.</summary>
public sealed record PageRequest(string? Server)
{
    /// <summary>Every connected server together. It's in addresses people have bookmarked.</summary>
    public const string All = "all";
}

/// <summary>What the picked entry of the server list is.</summary>
public enum PageShows
{
    /// <summary>One server, with every tab.</summary>
    Server,

    /// <summary>Every connected server together.</summary>
    AllServers,

    /// <summary>One cluster, whose nodes run one world between them.</summary>
    Universe,
}

/// <summary>A server in the picker. <paramref name="Id"/> is what its history is kept under.</summary>
public sealed record PageServer(string Id, string Name, string Cluster);

/// <summary>Whether the reader may control servers, change Monitor's settings, and manage Discord.</summary>
public sealed record PageRights(bool Control, bool Settings, bool Discord);

public sealed record PageView
{
    public IReadOnlyList<PageServer> Connected { get; init; } = [];

    /// <summary>Clusters with a node connected, each to be shown as the one world it runs.</summary>
    public IReadOnlyList<PageServer> Universes { get; init; } = [];

    /// <summary>What <see cref="Server"/> is: a server, or several of them together.</summary>
    public PageShows Shows { get; init; }

    /// <summary>Servers with history here that aren't connected now.</summary>
    public IReadOnlyList<PageServer> Offline { get; init; } = [];

    /// <summary>The server on show: the one asked for when it's connected or has history, or else the first. Empty when there is none.</summary>
    public string Server { get; init; } = string.Empty;

    /// <summary>When the server on show was last heard from, if it's offline.</summary>
    public DateTime? OfflineSince { get; init; }

    /// <summary>Why the server on show isn't answering, or null when it is.</summary>
    public string? Problem { get; init; }

    /// <summary>What to say when the server answers and its count of grids and players has stopped, or null.</summary>
    public string? CountStopped { get; init; }

    /// <summary>When the lag going on now began, or null when there is none.</summary>
    public DateTime? LagSince { get; init; }

    /// <summary>The incident that lag belongs to, or null.</summary>
    public string? LagIncident { get; init; }

    public int RetentionDays { get; init; }

    /// <summary>What the reader may do, so the page leaves out what they can't. Quasar checks each request again.</summary>
    public PageRights Rights { get; init; } = new(false, false, false);
}
