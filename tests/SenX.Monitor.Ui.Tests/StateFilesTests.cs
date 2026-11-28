using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

public sealed class StateFilesTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));

    public StateFilesTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Theory]
    [InlineData("eu", "eu")]
    [InlineData("eu1", "eu1")]
    [InlineData("eu_1", "eu_1")]
    [InlineData("12", "12")]
    public void An_id_of_lowercase_letters_digits_and_underscores_is_its_own_folder(string id, string folder)
    {
        Assert.Equal(folder, StateFiles.FolderFor(id));
    }

    [Theory]
    [InlineData("EU", "eu")]
    [InlineData("Main", "main")]
    [InlineData("EU1", "eu1")]
    [InlineData("EU-1", "eu_1")]
    [InlineData("Cluster/Slot-1", "cluster_slot_1")]
    public void Ids_that_differ_only_by_case_never_share_a_folder(string upper, string lower)
    {
        // Windows reads these as the same folder, so they have to differ whatever the case.
        Assert.NotEqual(StateFiles.FolderFor(upper), StateFiles.FolderFor(lower), StringComparer.OrdinalIgnoreCase);
    }

    private static readonly string[] s_capitalVariants = ["EU", "Eu", "eU", "eu"];

    [Fact]
    public void Ids_that_differ_in_which_letters_are_capitals_each_get_a_folder_of_their_own()
    {
        string[] folders = s_capitalVariants.Select(StateFiles.FolderFor).ToArray();

        Assert.Equal(folders.Length, folders.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [InlineData("nul")]
    [InlineData("con")]
    [InlineData("aux")]
    [InlineData("prn")]
    [InlineData("com1")]
    [InlineData("lpt9")]
    public void A_name_Windows_keeps_for_a_device_is_never_a_folder_name(string id)
    {
        string folder = StateFiles.FolderFor(id);

        Assert.NotEqual(id, folder, StringComparer.Ordinal);
        Assert.StartsWith(id + "-", folder, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("console")]
    [InlineData("com10")]
    [InlineData("comx")]
    public void A_name_that_only_starts_like_a_device_name_stays_as_it_is(string id)
    {
        Assert.Equal(id, StateFiles.FolderFor(id));
    }

    [Fact]
    public void The_empty_id_has_a_folder_no_other_id_can_have()
    {
        string empty = StateFiles.FolderFor(string.Empty);

        Assert.Equal("-", empty);

        foreach (string id in new[] { "_none", "-", "_", "a", "A", "-_", "--", "none" })
            Assert.NotEqual(empty, StateFiles.FolderFor(id), StringComparer.Ordinal);
    }

    [Fact]
    public void Old_folders_named_by_an_id_with_a_capital_take_the_new_name_and_other_folders_stay()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "EU1"));
        StateFiles.Write(Path.Combine(_directory, "EU1", "position.json"), "{}");
        Directory.CreateDirectory(Path.Combine(_directory, "Main", "runs"));
        Directory.CreateDirectory(Path.Combine(_directory, "Logs"));
        Directory.CreateDirectory(Path.Combine(_directory, "eu2"));
        StateFiles.Write(Path.Combine(_directory, "eu2", "position.json"), "{}");

        Assert.True(StateFiles.AdoptLegacyFolders(_directory));

        Assert.False(Directory.Exists(Path.Combine(_directory, "EU1")));
        Assert.True(File.Exists(Path.Combine(_directory, StateFiles.FolderFor("EU1"), "position.json")));
        Assert.True(Directory.Exists(Path.Combine(_directory, StateFiles.FolderFor("Main"), "runs")));

        // Not a server folder, and not named with a capital: neither is touched.
        Assert.True(Directory.Exists(Path.Combine(_directory, "Logs")));
        Assert.True(File.Exists(Path.Combine(_directory, "eu2", "position.json")));
    }

    [Fact]
    public void Adopting_runs_once_for_a_data_folder_and_never_overwrites_a_folder_that_is_there()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "EU1"));
        StateFiles.Write(Path.Combine(_directory, "EU1", "position.json"), "{}");
        string target = Path.Combine(_directory, StateFiles.FolderFor("EU1"));
        Directory.CreateDirectory(target);
        StateFiles.Write(Path.Combine(target, "keep.txt"), "mine");

        Assert.True(StateFiles.AdoptLegacyFolders(_directory));
        Assert.False(StateFiles.AdoptLegacyFolders(_directory));

        Assert.True(Directory.Exists(Path.Combine(_directory, "EU1")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(target, "keep.txt")));
    }

    [Fact]
    public void A_written_file_is_whole_and_leaves_no_unfinished_copy()
    {
        string path = Path.Combine(_directory, "settings.json");

        StateFiles.Write(path, "{\"a\":1}");
        StateFiles.Write(path, "{\"a\":2}");

        Assert.Equal("{\"a\":2}", File.ReadAllText(path));
        Assert.False(File.Exists(path + StateFiles.Unfinished));
    }

#if NET
    [UnixOnlyFact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void On_a_system_with_file_modes_a_written_file_is_for_its_owner_alone()
    {
        string path = Path.Combine(_directory, "secret.json");

        StateFiles.Write(path, "{}");

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
    }
#endif
}
