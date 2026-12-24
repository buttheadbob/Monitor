using System.Security.Claims;
using System.Text.Json;
using Quasar.Plugin.Abstractions.Operations;

namespace PreviewHost;

/// <summary>
/// Answers what the pages ask for, as Quasar's operation endpoint does, but for anyone: the preview has nothing to protect.
/// </summary>
internal static class PreviewOperations
{
    public static void MapPreviewOperations(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/preview/operations/{plugin}/{operation}", AnswerAsync).DisableAntiforgery();

    private static async Task<IResult> AnswerAsync(string plugin, string operation, JsonElement request, IEnumerable<QuasarOperation> operations, IServiceProvider services, CancellationToken cancellationToken)
    {
        QuasarOperation? asked = operations.FirstOrDefault(known => known.PluginId == plugin && known.OperationId == operation);

        if (asked == null)
            return Results.Text("The preview has no operation named " + operation + ".", statusCode: 404);

        var caller = new QuasarOperationContext(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Preview")], "preview")), services) { Kind = asked.Kind };

        // The same deadline and the same answers to an error as Quasar's, so a page meets here what it would meet there.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        if (asked.Kind == QuasarOperationKind.Json)
            deadline.CancelAfter(asked.Metadata.Deadline ?? QuasarOperationMetadata.DefaultDeadline);

        try
        {
            return Results.Json(await asked.InvokeAsync(caller, request, deadline.Token));
        }
        catch (QuasarOperationException problem)
        {
            return Results.Text(problem.Message, statusCode: problem.StatusCode);
        }
        catch (JsonException)
        {
            return Results.Text("Invalid operation request.", statusCode: 400);
        }
        catch (ArgumentException)
        {
            return Results.Text("Invalid operation input.", statusCode: 400);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Results.Text("The operation deadline expired; a write outcome may be unknown.", statusCode: 504);
        }
    }
}
