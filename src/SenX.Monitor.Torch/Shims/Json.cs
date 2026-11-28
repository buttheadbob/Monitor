#nullable enable
using Newtonsoft.Json;

namespace SenX.Monitor.Services;

/// <summary>
/// The Torch build's copy of StateJson, over the Newtonsoft that Torch already loads. Only this plugin reads these
/// files, so they don't have to match what Quasar's build writes.
/// </summary>
internal static class StateJson
{
    public static string Serialize<T>(T value) => JsonConvert.SerializeObject(value);

    public static T? Deserialize<T>(string json)
    {
        try
        {
            return JsonConvert.DeserializeObject<T>(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(exception.Message, exception);
        }
    }
}
