namespace ApiConsumer.Browser;

/// <summary>What the page and the plugin send each other. Both sides use these, and neither has a type of Monitor's.</summary>
public static class SampleOperations
{
    public const string PluginId = "senx.monitor.sample";
    public const string Servers = "sample.servers";
    public const string Grids = "sample.grids";
    public const string Measure = "sample.measure";

    /// <summary>Quasar's policy for seeing a server's figures.</summary>
    public const string CanView = "CanView";
}

public sealed record NoInput;

/// <summary><paramref name="Installed"/> is false when Monitor is missing or disabled.</summary>
public sealed record SampleServers(bool Installed, IReadOnlyList<SampleServer> Servers);

/// <summary><paramref name="SimSpeed"/> is null until Monitor has collected something.</summary>
public sealed record SampleServer(string Id, string Name, double? SimSpeed);

public sealed record SampleAsk(string Server);

public sealed record SampleReply(string Summary, IReadOnlyList<SampleRow> Rows);

public sealed record SampleRow(string Name, double Ms);
