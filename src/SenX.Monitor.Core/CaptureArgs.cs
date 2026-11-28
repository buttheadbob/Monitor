#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace SenX.Monitor.Core;

/// <summary>Which options make sense for a command, beyond how long and how many.</summary>
[System.Flags]
public enum CaptureOptions
{
    None = 0,

    /// <summary>Its rows belong to a grid or an owner, so it can be limited to one.</summary>
    Filters = 1,

    Gps = 2,
    Details = 4,

    /// <summary>Its rows can be ranked by what they allocate.</summary>
    Alloc = 8,

    /// <summary>Its rows hold grids' own updates, so --noblocks leaves rows to show. Block and script lists don't.</summary>
    GridsOnly = 16,
}

/// <summary>Options for a lag-finding command, such as "--secs=30 --top=5 --this".</summary>
public sealed class CaptureArgs
{
    public const int DefaultSeconds = 10;
    public const int MaxSeconds = 600;

    /// <summary>The most a read from history can cover, because rollups last about an hour.</summary>
    public const int MaxWindowSeconds = 3600;

    public const int DefaultTop = 10;
    public const int MaxTop = 50;

    public int Seconds { get; private set; } = DefaultSeconds;

    public int Top { get; private set; } = DefaultTop;

    /// <summary>True when the caller gave --top, so a reply mustn't shorten its lists.</summary>
    public bool TopGiven { get; private set; }

    /// <summary>How many options were given, so a follow-up can refuse ones it would ignore.</summary>
    public int OptionsGiven { get; private set; }

    /// <summary>Only this grid. Zero means every grid.</summary>
    public long GridId { get; private set; }

    /// <summary>Only the grid the caller is controlling.</summary>
    public bool This { get; private set; }

    public string? Player { get; private set; }

    public string? Faction { get; private set; }

    /// <summary>Only blocks whose class name contains this.</summary>
    public string? BlockType { get; private set; }

    /// <summary>Only the grids' own updates, leaving out their blocks.</summary>
    public bool NoBlocks { get; private set; }

    /// <summary>Adds owner and faction to each grid.</summary>
    public bool Details { get; private set; }

    /// <summary>Sends the caller a GPS marker for each grid.</summary>
    public bool Gps { get; private set; }

    /// <summary>Ranks rows by what they allocate, with "Who allocates" on.</summary>
    public bool Alloc { get; private set; }

    /// <summary>A cluster from the last physics result to list the grids of.</summary>
    public int? Inspect { get; private set; }

    /// <summary>A cluster from the last physics result to go to.</summary>
    public int? TakeMe { get; private set; }

    /// <summary>Finishes going to clusters, clearing their GPS markers.</summary>
    public bool TakeMeDone { get; private set; }

    /// <summary>True when this limits what a run counts.</summary>
    public bool Narrows => GridId != 0L || This || Player != null || Faction != null || NoBlocks || BlockType != null;

    /// <summary>Why --noblocks is refused where every row is a block.</summary>
    public const string NoBlocksProblem = "--noblocks leaves out every block, so this list would be empty. It works with grids, players and factions.";

    /// <summary>Says why these options don't suit a command. A filter that can't apply must not be quietly ignored.</summary>
    public string? ProblemWith(CaptureOptions allowed)
    {
        if (Narrows && !allowed.Has(CaptureOptions.Filters))
            return "This list can't be limited to a grid, player, faction or block type, because its rows aren't tied to one.";

        // Every row of a block or script list is a block, so leaving blocks out would always answer "Nothing recorded".
        if (NoBlocks && !allowed.Has(CaptureOptions.GridsOnly))
            return NoBlocksProblem;

        if (Gps && !allowed.Has(CaptureOptions.Gps))
            return "--gps only works with grids.";

        if (Details && !allowed.Has(CaptureOptions.Details))
            return "--details only works with grids and diagnose.";

        return Alloc && !allowed.Has(CaptureOptions.Alloc)
            ? "--alloc works with grids, blocktypes, blocks, players, factions, scripts, session, entities, logic, callbacks and mods."
            : null;
    }

    /// <summary>Uses a shorter list when the caller didn't ask for a length, such as for game chat.</summary>
    public void DefaultTopTo(int top)
    {
        if (!TopGiven)
            Top = top;
    }

    /// <summary>True when an option only makes sense for the physics command.</summary>
    public bool ForPhysicsOnly => Inspect.HasValue || TakeMe.HasValue || TakeMeDone;

    /// <summary>Reads options for a command that reads history, which only takes how far back to look.</summary>
    public static CaptureArgs? ParseWindow(IReadOnlyList<string> words, out string? error)
    {
        var args = new CaptureArgs();
        error = null;

        for (int at = 0; at < words.Count; at++)
        {
            string word = words[at];

            if (!word.StartsWith("--secs=", System.StringComparison.OrdinalIgnoreCase))
            {
                if (IsWhole(word))
                    error = "Write it as --secs=" + word + ".";
                else if (string.Equals(word, "--secs", System.StringComparison.OrdinalIgnoreCase) && at + 1 < words.Count && IsWhole(words[at + 1]))
                    error = SpaceNotEquals(word, words[at + 1]);
                else
                    error = "This only takes --secs=N, because it reads history for the whole server.";

                return null;
            }

            if (!int.TryParse(word.Substring("--secs=".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int seconds) || seconds < 1 || seconds > MaxWindowSeconds)
            {
                error = "--secs must be from 1 to " + MaxWindowSeconds.ToString(CultureInfo.InvariantCulture) + ".";
                return null;
            }

            args.Seconds = seconds;
        }

        return args;
    }

    private static bool IsWhole(string word) => long.TryParse(word, NumberStyles.Integer, CultureInfo.InvariantCulture, out long _);

    private static string SpaceNotEquals(string option, string value) => "Write " + option + "=" + value + ", with = and no space.";

    // Options that need a value after =. Names are left out, because the words after them are the name.
    private static bool TakesValue(string lower) =>
        lower == "--secs" || lower == "--top" || lower == "--grid" || lower == "--entity" || lower == "--block" || lower == "--inspect" || lower == "--takeme";

    private static bool IsName(string option)
    {
        string lower = option.ToLowerInvariant();
        return lower == "--player" || lower == "--faction";
    }

    // The words after a name option, up to the next option, are part of the name. Quotes around it are dropped.
    private static string NameFrom(IReadOnlyList<string> words, ref int at, string value)
    {
        while (at + 1 < words.Count && !words[at + 1].StartsWith("--", System.StringComparison.Ordinal))
            value += " " + words[++at];

        return value.Trim().Trim('"').Trim();
    }

    // A flag is on when it's there. "--gps=off" would otherwise turn it on, the opposite of what was typed.
    private static string? NoValue(string name, int equals) =>
        equals < 0 ? null : name + " doesn't take a value. Leave it out to keep it off, or write just " + name + ".";

    /// <summary>
    /// Reads options. An option that isn't known is an error, so a typo can't quietly measure the wrong thing.
    /// <paramref name="takes"/> is the command's own options, such as "--secs=N --top=N", for that error to list.
    /// </summary>
    public static CaptureArgs? Parse(IReadOnlyList<string> words, out string? error, string? takes = null)
    {
        var args = new CaptureArgs();
        error = null;

        for (int at = 0; at < words.Count; at++)
        {
            string word = words[at];
            int equals = word.IndexOf('=', 0);
            string name = equals < 0 ? word : word.Substring(0, equals);
            string value = equals < 0 ? string.Empty : word.Substring(equals + 1);

            if (word.StartsWith("--", System.StringComparison.Ordinal))
                args.OptionsGiven++;

            // "--secs 30" splits into two words, and the second would only be called not an option.
            if (equals < 0 && TakesValue(name.ToLowerInvariant()) && at + 1 < words.Count && !words[at + 1].StartsWith("--", System.StringComparison.Ordinal))
            {
                error = SpaceNotEquals(name, words[at + 1]);
                return null;
            }

            // Names can have spaces, and chat splits words on them: "--player=Player One" arrives as two words.
            if (IsName(name))
                value = NameFrom(words, ref at, value);

            switch (name.ToLowerInvariant())
            {
                case "--secs":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seconds) || seconds < 1 || seconds > MaxSeconds)
                        error = "--secs must be from 1 to " + MaxSeconds.ToString(CultureInfo.InvariantCulture) + ".";
                    else
                        args.Seconds = seconds;
                    break;

                case "--top":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int top) || top < 1 || top > MaxTop)
                        error = "--top must be from 1 to " + MaxTop.ToString(CultureInfo.InvariantCulture) + ".";
                    else
                    {
                        args.Top = top;
                        args.TopGiven = true;
                    }

                    break;

                case "--grid":
                case "--entity":
                    if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long grid) || grid == 0L)
                        error = name + " needs a grid's entity id. !monitor grids --details shows each grid's id.";
                    else
                        args.GridId = grid;
                    break;

                case "--player":
                    if (value.Length == 0)
                        error = "--player needs a name.";
                    else
                        args.Player = value;
                    break;

                case "--faction":
                    if (value.Length == 0)
                        error = "--faction needs a tag.";
                    else
                        args.Faction = value;
                    break;

                case "--block":
                    if (value.Length == 0)
                        error = "--block needs part of a block class name, such as --block=Drill.";
                    else
                        args.BlockType = value;
                    break;

                case "--this":
                    args.This = true;
                    error = NoValue(name, equals);
                    break;

                case "--noblocks":
                    args.NoBlocks = true;
                    error = NoValue(name, equals);
                    break;

                case "--details":
                case "--detail":
                    args.Details = true;
                    error = NoValue(name, equals);
                    break;

                case "--gps":
                    args.Gps = true;
                    error = NoValue(name, equals);
                    break;

                case "--alloc":
                case "--allocs":
                    args.Alloc = true;
                    error = NoValue(name, equals);
                    break;

                case "--inspect":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int inspect) || inspect < 0)
                        error = "--inspect needs a cluster number from the last result.";
                    else
                        args.Inspect = inspect;
                    break;

                case "--takeme":
                    if (value.Equals("done", System.StringComparison.OrdinalIgnoreCase))
                        args.TakeMeDone = true;
                    else if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int takeMe) || takeMe < 0)
                        error = "--takeme needs a cluster number from the last result, or done.";
                    else
                        args.TakeMe = takeMe;
                    break;

                default:
                    if (!word.StartsWith("--", System.StringComparison.Ordinal))
                        error = "'" + word + "' isn't an option. Options start with --, for example --secs=30.";
                    else if (string.IsNullOrEmpty(takes))
                        error = "Unknown option '" + word + "'.";
                    else
                        error = "Unknown option '" + word + "'. This command takes " + takes + ".";
                    break;
            }

            if (error != null)
                return null;
        }

        if (args.NoBlocks && args.BlockType != null)
        {
            error = "--block and --noblocks can't be used together.";
            return null;
        }

        return args;
    }

    /// <summary>
    /// The words typed after a command on Torch. Torch finds where they start by searching the whole line for the first one,
    /// so the "on" of "monitor everything on" is found in "monitor", and the rest of the command arrives as words too.
    /// </summary>
    public static string[] WordsAfter(string command, IReadOnlyList<string> words)
    {
        for (int start = 0; start < command.Length; start++)
        {
            string[] tail = command.Substring(start).Split(' ');

            if (StartsWith(words, tail))
                return From(words, tail.Length);
        }

        return From(words, 0);
    }

    private static bool StartsWith(IReadOnlyList<string> words, string[] start)
    {
        if (start.Length > words.Count)
            return false;

        for (int at = 0; at < start.Length; at++)
        {
            if (!string.Equals(words[at], start[at], StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    private static string[] From(IReadOnlyList<string> words, int first)
    {
        var rest = new string[words.Count - first];

        for (int at = 0; at < rest.Length; at++)
            rest[at] = words[first + at];

        return rest;
    }
}
