using SenX.Monitor.Contracts;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>
/// The companion names these as text, because it can't reference a plugin the loader compiles under a name of its
/// own. So nothing but this notices if one side changes, and on a server that reads as the plugin not being there.
/// </summary>
public sealed class CompanionTests
{
    private static Task<string> SourceAsync(string path)
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            string file = Path.Combine(folder.FullName, path);

            if (File.Exists(file))
                return File.ReadAllTextAsync(file);
        }

        throw new FileNotFoundException(path);
    }

    [Fact]
    public async Task The_companion_answers_to_the_id_the_quasar_plugin_asks_for()
    {
        Assert.Contains($"Id = \"{MonitorProtocol.PluginId}\"", await SourceAsync("src/SenX.Monitor.QuasarCompanion/MonitorCompanion.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_bridge_is_where_the_companion_looks()
    {
        string companion = await SourceAsync("src/SenX.Monitor.QuasarCompanion/MonitorCompanion.cs");
        string bridge = await SourceAsync("src/SenX.Monitor.Magnetar/QuasarBridge.cs");

        Assert.Contains("BridgeType = \"SenX.Monitor.Magnetar.QuasarBridge\"", companion, StringComparison.Ordinal);
        Assert.Contains("BridgeMethod = \"AnswerAsync\"", companion, StringComparison.Ordinal);
        Assert.Contains("namespace SenX.Monitor.Magnetar;", bridge, StringComparison.Ordinal);
        Assert.Contains("public static class QuasarBridge", bridge, StringComparison.Ordinal);
        Assert.Contains("public static async Task<string> AnswerAsync(string? operation, string? payloadJson)", bridge, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_without_the_plugin_is_told_how_to_fix_it()
    {
        string companion = await SourceAsync("src/SenX.Monitor.QuasarCompanion/MonitorCompanion.cs");

        Assert.Contains("throw new InvalidOperationException(NotRunning)", companion, StringComparison.Ordinal);
        Assert.Contains("isn't running on this server", companion, StringComparison.Ordinal);
        Assert.Contains("as a dev folder with Monitor.xml", companion, StringComparison.Ordinal);
        Assert.Contains("turn it on in this server's config, and restart the server", companion, StringComparison.Ordinal);
        Assert.Contains("check the server's log for a Monitor build error", companion, StringComparison.Ordinal);

        // The manifest it names is the one Magnetar loads.
        Assert.Contains("<Id>f58cf508-46b1-4964-9836-fd42429adbe0</Id>", await SourceAsync("Monitor.xml"), StringComparison.Ordinal);
    }
}
