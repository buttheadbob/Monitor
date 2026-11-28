using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using PluginSdk.Clustering;

namespace LagNotes;

/// <summary>
/// Asks Monitor on this server through PluginSdk's plugin message channel: JSON to one of Monitor's topics, JSON back.
/// Nothing of Monitor's is loaded, so this works, and says so, when Monitor isn't installed.
/// </summary>
internal static class MonitorChannel
{
    /// <summary>Monitor's plugin id, the one in its MagnetarHub manifest. The channel addresses plugins by it.</summary>
    public const string MonitorId = "f58cf508-46b1-4964-9836-fd42429adbe0";

    // The channel waits 30 seconds at most. Monitor answers a longer run as pending, and the result follows.
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerSettings s_json = new()
    {
        Converters = { new StringEnumConverter() },
        DateTimeZoneHandling = DateTimeZoneHandling.Utc,
    };

    /// <summary>
    /// Monitor's reply to one topic. When Monitor isn't there or didn't answer, the reply has <c>Ok</c> false and says why,
    /// so callers only ever look at one shape.
    /// </summary>
    public static Task<MonitorMessageReply<T>> AskAsync<T>(string topic, object? request, CancellationToken cancellationToken) =>
        AskAsync<T>(PluginCluster.Current, topic, request, cancellationToken);

    /// <summary>The same, on a channel of your choosing, such as PluginSdk's standalone one in a test.</summary>
    internal static async Task<MonitorMessageReply<T>> AskAsync<T>(IPluginClusterProvider? channel, string topic, object? request, CancellationToken cancellationToken)
    {
        // A server with no plugin services at all has no Monitor to ask either.
        if (channel == null)
            return Failed<T>("Monitor isn't running on this server.");

        // Monitor runs in this process, so the request goes to this node.
        NodeContext node = channel.Context;
        var here = new PluginTarget { Kind = PluginTargetKind.Node, Node = node.Node, Incarnation = node.Incarnation };
        byte[] payload = Encoding.UTF8.GetBytes(request == null ? "{}" : JsonConvert.SerializeObject(request, s_json));

        PluginResult result = await channel.RequestAsync(MonitorId, here, topic, payload, Guid.NewGuid(), s_timeout, cancellationToken).ConfigureAwait(false);

        return result.Code switch
        {
            PluginResultCode.Success => JsonConvert.DeserializeObject<MonitorMessageReply<T>>(Encoding.UTF8.GetString(result.Payload ?? []), s_json)
                                        ?? Failed<T>("Monitor's reply was empty."),
            PluginResultCode.Unsupported => Failed<T>("Monitor isn't installed on this server, or it's an older version without topics."),
            PluginResultCode.Timeout => Failed<T>("Monitor didn't answer in time."),
            _ => Failed<T>("Monitor couldn't be asked: " + result.Code + "."),
        };
    }

    private static MonitorMessageReply<T> Failed<T>(string error) => new() { Ok = false, Error = error };
}
