namespace SenX.Monitor.Components;

/// <summary>
/// The wiki sections behind the "?" next to the Advanced measurements. Fixed addresses only: none is built from input,
/// so renaming a wiki section is a change here and nowhere else.
/// </summary>
public static class HelpLinks
{
    private const string Advanced = "https://github.com/buttheadbob/Monitor/wiki/Advanced";

    public const string NotRunning = Advanced + "#not-running";

    public const string WhoAllocates = Advanced + "#who-allocates";

    public const string NotAvailable = Advanced + "#not-available";
}
