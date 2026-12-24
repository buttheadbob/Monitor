using Microsoft.JSInterop;
using SenX.Monitor.Browser.Data;

namespace SenX.Monitor.Browser.Services;

/// <summary>
/// Asks Monitor's worker side for what a page shows, and to change things. Quasar carries the request, and checks who is
/// asking before Monitor sees it. A request that fails throws <see cref="JSException"/>.
/// </summary>
internal readonly struct MonitorClient(IJSRuntime js)
{
    // Part of what Quasar itself says when an operation's own deadline passes.
    private const string OutOfTime = "deadline expired";

    private static readonly TimeSpan s_onTheWay = TimeSpan.FromSeconds(10);

    public ValueTask<PageView> PageAsync(string? server, CancellationToken cancellationToken) =>
        AskAsync<PageView>(MonitorOperations.PageRead, new PageRequest(server), cancellationToken);

    /// <summary>For an operation of <see cref="MonitorOperations"/>, with the request it takes.</summary>
    public ValueTask<TAnswer> AskAsync<TAnswer>(string operation, object request, CancellationToken cancellationToken) =>
        AskAsync<TAnswer>(operation, request, LimitOf(operation), cancellationToken);

    /// <summary>
    /// A connection can go dead without an error, and then the browser waits for minutes. An answer that takes longer than
    /// <paramref name="limit"/> counts as failed, so the page can say so and ask again.
    /// </summary>
    internal async ValueTask<TAnswer> AskAsync<TAnswer>(string operation, object request, TimeSpan limit, CancellationToken cancellationToken)
    {
        using var late = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        late.CancelAfter(limit);

        try
        {
            return await js.InvokeAsync<TAnswer>("quasarSdk.request", late.Token, MonitorOperations.PluginId, operation, request);
        }
        catch (OperationCanceledException exception) when (late.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new JSException("Quasar took too long to answer.", exception);
        }
    }

    /// <summary>
    /// A little over the deadline the operation has on the server, which the browser can't read, so an answer that says
    /// it ran out of time there still gets here.
    /// </summary>
    internal static TimeSpan LimitOf(string operation) => s_onTheWay + operation switch
    {
        MonitorOperations.CapacityRead or MonitorOperations.CompareRead => TimeSpan.FromMinutes(2),
        MonitorOperations.GridProfile or MonitorOperations.RunBegin or MonitorOperations.PatchesRead or MonitorOperations.AuditBegin
            or MonitorOperations.AuditRead or MonitorOperations.InsideFind or MonitorOperations.InsideBegin or MonitorOperations.InsideRead => TimeSpan.FromMinutes(1),
        _ => TimeSpan.FromSeconds(30),
    };

    /// <summary>
    /// What to say when something didn't start. Without an answer in time nobody knows whether it did, and saying it didn't
    /// would have the reader start it twice.
    /// </summary>
    public static string NotStarted(string didnt, string mayHave, JSException problem) =>
        problem.InnerException is OperationCanceledException || problem.Message.Contains(OutOfTime, StringComparison.OrdinalIgnoreCase)
            ? mayHave + " Quasar took too long to answer."
            : didnt + " " + Reason(problem);

    /// <summary>What went wrong, in one line. The rest of a browser error is a stack trace.</summary>
    public static string Reason(JSException problem)
    {
        string text = problem.Message.Trim();
        int end = text.IndexOf('\n', StringComparison.Ordinal);
        return end < 0 ? text : text[..end].TrimEnd();
    }
}
