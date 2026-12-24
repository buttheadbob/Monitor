namespace SenX.Monitor.Browser.Components;

/// <summary>For a table's name column: a long name stops with an ellipsis so the figures stay in view, and its tooltip has all of it.</summary>
internal static class TableText
{
    public static string NameClass<T>(T row) => "monitor-name";

    public static Dictionary<string, object> Whole(string name) => new Dictionary<string, object>(StringComparer.Ordinal) { ["title"] = name };

    /// <summary>For the row on show, so it's told apart by more than its colour.</summary>
    public static Dictionary<string, object>? Current(bool current) => current ? s_current : null;

    private static readonly Dictionary<string, object> s_current = new(StringComparer.Ordinal) { ["aria-current"] = "true" };
}
