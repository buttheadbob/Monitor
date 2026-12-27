#nullable enable
using System.Collections.Generic;

namespace SenX.Monitor.Contracts;

/// <summary>
/// Players type the names of grids, scripts and themselves, and the game sets no limit on some of them. One is repeated on
/// every row it's on, so a very long one could fill a reply, a file or a chart.
/// </summary>
public static class GameNames
{
    /// <summary>The most of one name that's kept.</summary>
    public const int Longest = 200;

    /// <summary>The most of a run's text that's kept. A row can name a grid and all its owners.</summary>
    public const int LongestText = 2000;

    /// <summary>A name, cut if it's too long, and never between the two halves of one character.</summary>
    public static string Short(string name) => Cut(name, Longest);

    /// <summary>Cuts the names in a run. A server whose Monitor is older sends them whole.</summary>
    public static void Shorten(RunResultResponse run)
    {
        run.RequestedBy = Short(run.RequestedBy);
        Shorten(run.Rows);
        Shorten(run.SlowCalls);
    }

    /// <summary>Cuts the names in slow calls.</summary>
    public static void Shorten(List<SlowCallRow> calls)
    {
        foreach (SlowCallRow call in calls)
            call.Name = Cut(call.Name, LongestText);
    }

    private static void Shorten(List<RunRow> rows)
    {
        foreach (RunRow row in rows)
        {
            row.Name = Cut(row.Name, row.List is RunLists.Players or RunLists.Factions ? Longest : LongestText);

            if (row.PlainName != null)
                row.PlainName = Cut(row.PlainName, Longest);

            if (row.Gps != null)
                row.Gps = row.Gps.Length > LongestText ? null : row.Gps;

            if (row.Members != null)
            {
                for (int at = 0; at < row.Members.Count; at++)
                    row.Members[at] = Cut(row.Members[at], LongestText);
            }

            if (row.TopGrids != null)
                Shorten(row.TopGrids);
        }
    }

    private static string Cut(string text, int longest)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= longest)
            return text;

        return text.Substring(0, char.IsHighSurrogate(text[longest - 1]) ? longest - 1 : longest);
    }
}
