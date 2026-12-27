using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>
/// Monitor's licence, the AGPL, and uPlot's, MIT, both ask to be in every copy, so each package Monitor builds must carry Monitor's own and uPlot's.
/// Torch's zip is built by its project, and Quasar keeps the repository with the static files beside it.
/// </summary>
public sealed class PackagingTests
{
    private const string MitGrant = "Permission is hereby granted, free of charge";
    private const string Agpl = "GNU AFFERO GENERAL PUBLIC LICENSE";

    private static string RepoRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Monitor.slnx")))
                return folder.FullName;
        }

        throw new DirectoryNotFoundException("Monitor.slnx wasn't found above " + AppContext.BaseDirectory);
    }

    // MSBuild paths use backslashes, which mean nothing on Linux, where the gate runs these too.
    private static string FromProject(string project, string include) =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!, include.Replace('\\', Path.DirectorySeparatorChar)));

    [Fact]
    public void The_torch_zip_carries_monitors_licence_and_uplots()
    {
        string root = RepoRoot();
        string project = Path.Combine(root, "src", "SenX.Monitor.Torch", "SenX.Monitor.Torch.csproj");
        XElement pack = XDocument.Load(project).Root!.Elements("Target").Single(target => (string?)target.Attribute("Name") == "PackTorchPlugin");

        var notices = pack.Descendants("PluginNotice")
            .ToDictionary(item => (string)item.Attribute("ZipName")!, item => FromProject(project, (string)item.Attribute("Include")!), StringComparer.Ordinal);

        Assert.Equal(Path.Combine(root, "LICENSE"), notices["LICENSE"]);
        Assert.Equal(Path.Combine(root, "src", "SenX.Monitor", "wwwroot", "lib", "uplot", "LICENSE"), notices["uPlot-LICENSE"]);
        Assert.Contains(pack.Elements("Copy"), copy => ((string?)copy.Attribute("SourceFiles"))?.Contains("@(PluginNotice)", StringComparison.Ordinal) == true);

        Assert.Contains(Agpl, File.ReadAllText(notices["LICENSE"]), StringComparison.Ordinal);
        Assert.Contains(MitGrant, File.ReadAllText(notices["uPlot-LICENSE"]), StringComparison.Ordinal);
    }

    [Fact]
    public void The_quasar_packages_static_files_hold_uplots_licence()
    {
        string root = RepoRoot();
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "quasar-plugin.json")));
        string assets = manifest.RootElement.GetProperty("staticAssets").GetString()!;

        Assert.Contains(MitGrant, File.ReadAllText(Path.Combine(root, assets, "lib", "uplot", "LICENSE")), StringComparison.Ordinal);
        Assert.Contains(Agpl, File.ReadAllText(Path.Combine(root, "LICENSE")), StringComparison.Ordinal);
    }
}
