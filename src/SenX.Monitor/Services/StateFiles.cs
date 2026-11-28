#nullable enable
using System.Collections.Concurrent;
using System.Globalization;

namespace SenX.Monitor.Services;

/// <summary>How the host's own state goes on disk.</summary>
internal static class StateFiles
{
    /// <summary>The ending of a file still being written.</summary>
    public const string Unfinished = ".writing";

    // No other id can make this: a name made from a real id is at least a letter, digit or underscore long.
    private const string EmptyId = "-";
    private const uint HashStart = 2166136261U;
    private const uint HashStep = 16777619U;

    /// <summary>
    /// Writes a whole file so a crash leaves the old one or the new one, never half of each. A torn settings file
    /// would read as defaults, and a torn position would collect everything again and repeat old alerts. It's pushed
    /// to the disk before it takes the old one's place, though a power cut has only been reasoned about, not tried.
    /// </summary>
    public static void Write(string path, string text) => Write(path, System.Text.Encoding.UTF8.GetBytes(text));

    /// <summary>
    /// The same for bytes, such as a chart image. One write at a time to a file, so two saves of the same file can't both
    /// open its unfinished copy, where the second would fail. Other files are written meanwhile.
    /// </summary>
    public static void Write(string path, byte[] bytes)
    {
        string writing = path + Unfinished;

        lock (WritingLock(path))
        {
            // One left by a crash keeps the mode it was made with, so it's removed and made again.
            File.Delete(writing);

#if NET
            // Owner only where the file system has owners. A settings file holds a webhook address, which is a secret.
            var options = new FileStreamOptions
            {
                Mode = FileMode.Create,
                Access = FileAccess.Write,
                Share = FileShare.None,
            };

            // Windows has no such modes, and setting one there throws.
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

            using (var stream = new FileStream(writing, options))
#else
            using (var stream = new FileStream(writing, FileMode.Create, FileAccess.Write, FileShare.None))
#endif
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
                File.Replace(writing, path, null);
            else
                File.Move(writing, path);
        }
    }

    // The same file is never written twice at once, but one slow disk write doesn't hold up every other file. Paths
    // share a lock by a hash of their name, so there's a fixed number of them.
    private static readonly object[] s_writing = Enumerable.Range(0, 16).Select(_ => new object()).ToArray();

    private static object WritingLock(string path) =>
        s_writing[(StringComparer.OrdinalIgnoreCase.GetHashCode(path) & int.MaxValue) % s_writing.Length];

    /// <summary>
    /// A folder name for a server. Anything that isn't a letter or digit can't go in a path, and a short hash keeps
    /// names like EU-1 and EU_1 apart, because the two would otherwise share a folder and delete each other's history.
    /// So does a capital: EU and eu are one folder on Windows, so an id with a capital in it gets the hash too.
    /// An empty id must never mean the folder above, which holds every server's data. A name Windows keeps for a device,
    /// such as nul or com1, gets the hash as well, because a folder can't be made with it.
    /// </summary>
    public static string FolderFor(string serverId)
    {
        if (serverId.Length == 0)
            return EmptyId;

        string plain = string.Concat(serverId.Select(c => char.IsLetterOrDigit(c) ? c : '_'));

        if (plain == serverId && !HasCapital(plain) && !IsDeviceName(plain))
            return plain;

        uint hash = HashStart;

        foreach (char c in serverId)
            hash = unchecked((hash ^ c) * HashStep);

        return plain + "-" + hash.ToString("x8", CultureInfo.InvariantCulture);
    }

    private static bool IsDeviceName(string name) =>
        name is "con" or "prn" or "aux" or "nul"
        || (name.Length == 4 && (name.StartsWith("com", StringComparison.Ordinal) || name.StartsWith("lpt", StringComparison.Ordinal)) && name[3] is >= '0' and <= '9');

    private static bool HasCapital(string text) => !string.Equals(text, text.ToLowerInvariant(), StringComparison.Ordinal);

    private static readonly ConcurrentDictionary<string, byte> s_adopted = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Renames the server folders an earlier version made. An id of letters and digits with a capital in it used to be its
    /// own folder name, and now gets a hash, so the old folder would look like a server nobody had history for. Only a
    /// folder named like that and holding Monitor's own files is moved, and only once for each data folder. True when it ran.
    /// </summary>
    public static bool AdoptLegacyFolders(string directory)
    {
        // One at a time, so a caller that arrives while the folders are being renamed waits for the renaming to end, and
        // can't make the new folder first, which would leave the old one where nothing looks.
        lock (s_adopting)
        {
            if (!s_adopted.TryAdd(directory, 0) || !Directory.Exists(directory))
                return false;

            string[] folders;

            try
            {
                folders = Directory.GetDirectories(directory);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A folder that can't be listed is no reason to stop what asked, and it's tried again at the next start.
                s_adopted.TryRemove(directory, out _);
                return false;
            }

            foreach (string folder in folders)
            {
                string name = Path.GetFileName(folder);

                if (name.Length == 0 || !name.All(c => char.IsLetterOrDigit(c) || c == '_') || !HasCapital(name) || !IsServerFolder(folder))
                    continue;

                string target = Path.Combine(directory, FolderFor(name));

                try
                {
                    if (!Directory.Exists(target))
                        Directory.Move(folder, target);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // It stays where it was, and is tried again the next time Quasar starts.
                    s_adopted.TryRemove(directory, out _);
                }
            }

            return true;
        }
    }

    private static readonly object s_adopting = new();

    private static bool IsServerFolder(string folder) =>
        File.Exists(Path.Combine(folder, "position.json"))
        || Directory.Exists(Path.Combine(folder, "incidents"))
        || Directory.Exists(Path.Combine(folder, "runs"))
        || Directory.Exists(Path.Combine(folder, "seconds"))
        || Directory.Exists(Path.Combine(folder, "minutes"));
}
