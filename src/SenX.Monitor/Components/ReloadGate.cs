namespace SenX.Monitor.Components;

/// <summary>
/// Whether a tab reads its figures again. The page also draws a tab again for reasons of its own, such as its notices
/// changing, and a tab that read again then would move while Live is off. So a tab reads again only when its server,
/// its range or the page's tick changed.
/// </summary>
internal sealed class ReloadGate
{
    private string? _server;
    private int _rangeMinutes;
    private int _tick;

    /// <summary>True the first time, and whenever one of these differs from the last time it was true.</summary>
    public bool Due(string server, int rangeMinutes, int tick)
    {
        if (_server == server && _rangeMinutes == rangeMinutes && _tick == tick)
            return false;

        _server = server;
        _rangeMinutes = rangeMinutes;
        _tick = tick;
        return true;
    }
}
