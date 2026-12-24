namespace SenX.Monitor.Browser.Services;

/// <summary>
/// Monitor's own addresses, relative to Quasar's, so they also work when Quasar is opened through a hosted panel, which
/// puts its own part in front.
/// </summary>
public static class BrowserRoutes
{
    public const string Assets = "_quasar/plugins/senx.monitor/";

    public const string Charts = "api/monitor/charts";

    public const string Board = "monitor/board";
}
