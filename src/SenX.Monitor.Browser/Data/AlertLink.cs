#nullable enable
using System;

namespace SenX.Monitor.Browser.Data;

/// <summary>The address of Quasar that alerts link to. The page checks it before it's sent, and the worker before it's saved.</summary>
public static class AlertLink
{
    public const string NotAWebAddress = "That isn't a full web address. It must start with https:// or http://, such as https://quasar.example.com/.";
    public const string NoSignIn = "Leave the user name and password out of the address. It goes into every alert.";
    public const string NoQuery = "Leave out anything after a ? or #. Use only the address Quasar opens at.";
    public const string NotAWebhook = "That's a Discord webhook. It goes in the Webhook URL box: anyone who has it can post, and this address goes into every alert.";

    /// <summary>
    /// Why an address can't be used for links, or null with <paramref name="saved"/> set to it, ending in a slash.
    /// Only an absolute https:// or http:// address with a host is taken.
    /// </summary>
    public static string? Problem(string address, out string? saved)
    {
        saved = null;

        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || uri.Host.Length == 0)
            return NotAWebAddress;

        if (uri.UserInfo.Length > 0)
            return NoSignIn;

        if (IsDiscord(uri.Host) && uri.AbsolutePath.IndexOf("/webhooks/", StringComparison.OrdinalIgnoreCase) >= 0)
            return NotAWebhook;

        if (uri.Query.Length > 0 || uri.Fragment.Length > 0)
            return NoQuery;

        string path = uri.GetLeftPart(UriPartial.Path);
        saved = path[path.Length - 1] == '/' ? path : path + "/";
        return null;
    }

    private static bool IsDiscord(string host) => IsOrUnder(host, "discord.com") || IsOrUnder(host, "discordapp.com");

    private static bool IsOrUnder(string host, string domain) =>
        host.Equals(domain, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);
}
