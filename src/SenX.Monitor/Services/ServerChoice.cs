namespace SenX.Monitor.Services;

/// <summary>
/// Which server a page may show. An id from the address or the server picker comes from the browser, so it's only taken
/// when it's a connected server or one with history here. Anything else is ignored before it reaches a store, a tab or
/// the collector, so nobody can make Monitor keep anything for a made-up server.
/// </summary>
public static class ServerChoice
{
    /// <summary>True when <paramref name="wanted"/> stands for a cluster with a node connected.</summary>
    public static bool IsUniverse(string? wanted, IReadOnlyList<MonitorServer> connected) =>
        !string.IsNullOrEmpty(wanted) && connected.Any(server => string.Equals(server.UniverseId, wanted, StringComparison.Ordinal));

    /// <summary>
    /// The id as Monitor already holds it, when <paramref name="wanted"/> is a connected server's history id or a known
    /// server's id, or null when it's neither.
    /// </summary>
    public static string? Known(string? wanted, IReadOnlyList<MonitorServer> connected, IReadOnlyList<KnownServer> known)
    {
        if (string.IsNullOrEmpty(wanted))
            return null;

        foreach (MonitorServer server in connected)
        {
            if (string.Equals(server.HistoryId, wanted, StringComparison.Ordinal))
                return server.HistoryId;
        }

        foreach (KnownServer server in known)
        {
            if (string.Equals(server.Id, wanted, StringComparison.Ordinal))
                return server.Id;
        }

        return null;
    }
}
