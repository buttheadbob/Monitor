using System.Text.Json;

namespace SenX.Monitor.Services;

/// <summary>
/// How the shared services turn state into JSON and back, on System.Text.Json. The Torch build has its own copy over
/// Newtonsoft, which Torch already loads, so the services never name a JSON library themselves. A file that isn't
/// valid JSON throws <see cref="InvalidDataException"/> from either.
/// </summary>
internal static class StateJson
{
    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value);

    public static T? Deserialize<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(exception.Message, exception);
        }
    }
}
