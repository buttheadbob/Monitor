using Microsoft.AspNetCore.Components.Authorization;

namespace SenX.Monitor.Services;

/// <summary>
/// Writes who asked Monitor, from its page, to change a live server: a look inside or an audit. It is a note, which the
/// Debug logs setting never hides, the same as a plugin's request, because a record of who rebuilt methods on a live
/// server has to be there whatever it says.
/// </summary>
internal sealed class MonitorRequestLog(IMonitorLogger logger)
{
    /// <summary>Who asked, when the page can't tell who is signed in.</summary>
    public const string PageName = "Monitor's page";

    /// <summary>Writes a line such as "Sam asked Monitor to audit 3 patched methods on Main for 10 s."</summary>
    public void Note(string requestedBy, string what) => logger.LogNote("{RequestedBy} asked Monitor to {What}.", requestedBy, what);

    /// <summary>The name of whoever is signed in to the page, or <see cref="PageName"/>.</summary>
    public static async Task<string> WhoAsync(AuthenticationStateProvider authentication)
    {
        AuthenticationState state = await authentication.GetAuthenticationStateAsync().ConfigureAwait(false);
        return state.User.Identity?.Name is { Length: > 0 } name ? name : PageName;
    }
}
