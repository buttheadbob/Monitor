#nullable enable
using System.Globalization;

namespace SenX.Monitor.Components.Charts;

/// <summary>One slice of a donut.</summary>
public sealed record ChartSlice(string Name, string Color, double Value);

/// <summary>Colours that mean the same thing on every chart, as on the old dashboards.</summary>
public static class ChartColors
{
    public const string Physics = "monitor-c-physics";
    public const string Network = "monitor-c-network";
    public const string Session = "monitor-c-session";

    /// <summary>Entities, in a colour well apart from session components.</summary>
    public const string Entities = "monitor-c-4";

    /// <summary>Replication, in a colour well apart from network.</summary>
    public const string Replication = "monitor-c-3";
    public const string Other = "monitor-c-other";
    public const string Idle = "monitor-c-idle";
    public const string Good = "monitor-c-idle";
    public const string Bad = "monitor-c-physics";

    /// <summary>A join hitch, which is the game loading voxel files, so it shares no colour with a cause such as network.</summary>
    public const string Join = "monitor-c-0";

    /// <summary>A thread jump, in a colour no other marker uses.</summary>
    public const string ThreadJump = "monitor-c-6";

    private const int Cycle = 8;

    /// <summary>How many colours <see cref="At"/> has before it starts again.</summary>
    public const int Count = Cycle;

    /// <summary>A colour by position, for a few lines that mustn't share one.</summary>
    public static string At(int index) => "monitor-c-" + (index % Cycle).ToString(CultureInfo.InvariantCulture);

    /// <summary>The start of every <see cref="Rank"/> colour's name.</summary>
    public const string RankPrefix = "monitor-rank-";

    /// <summary>
    /// A colour by rank that never comes round again, for a chart with more lines than the palette has colours. The
    /// browser works each one out from its number, a step round the colour wheel apart from the one before.
    /// </summary>
    public static string Rank(int rank) => RankPrefix + Math.Max(rank, 0).ToString(System.Globalization.CultureInfo.InvariantCulture);

    // The same steps as the page's rankColor in monitor-charts.js, so a band is the same colour on Quasar, Torch and a picture.
    private const double GoldenAngle = 137.508d;
    private const double RankSaturation = 0.62d;
    private static readonly double[] s_rankLightness = [0.58d, 0.70d, 0.48d];

    /// <summary>The rank in a <see cref="Rank"/> colour's name, or false for any other name. Makes nothing, so drawing can call it.</summary>
    public static bool TryRank(string? name, out int rank)
    {
        rank = 0;

        if (name == null || name.Length <= RankPrefix.Length || !name.StartsWith(RankPrefix, StringComparison.Ordinal))
            return false;

        for (int i = RankPrefix.Length; i < name.Length; i++)
        {
            char digit = name[i];

            // More digits than any chart has lines would overflow, and isn't a name Rank gives.
            if (digit < '0' || digit > '9' || rank > (int.MaxValue - 9) / 10)
                return false;

            rank = (rank * 10) + (digit - '0');
        }

        return true;
    }

    /// <summary>The colour a <see cref="Rank"/> stands for as 0xRRGGBB, worked out as the browser does.</summary>
    public static int RankRgb(int rank)
    {
        rank = Math.Max(rank, 0);
        double hue = (200d + (rank * GoldenAngle)) % 360d;
        double lightness = s_rankLightness[rank % s_rankLightness.Length];

        // CSS's hsl(), from its specification.
        double chroma = RankSaturation * Math.Min(lightness, 1d - lightness);

        int Channel(double n)
        {
            double k = (n + (hue / 30d)) % 12d;
            double value = lightness - (chroma * Math.Max(-1d, Math.Min(Math.Min(k - 3d, 9d - k), 1d)));
            return (int)Math.Round(value * 255d, MidpointRounding.AwayFromZero);
        }

        return (Channel(0d) << 16) | (Channel(8d) << 8) | Channel(4d);
    }

    /// <summary>A colour for something with no meaning of its own, stable for a given name.</summary>
    public static string For(string name) => At(Preferred(name));

    /// <summary>
    /// A colour for each of the names on one chart, in the order they're shown. A name gets the colour <see cref="For"/>
    /// gives it, or the next free one if another name has that, so no two share one until all are in use. The first ones,
    /// as many as there are colours, pick in the order of their names, so two that change places keep their colours.
    /// </summary>
    public static List<string> Apart(IEnumerable<string> names)
    {
        List<string> shown = names.ToList();
        var colors = new string[shown.Count];
        var taken = new bool[Cycle];

        foreach (int at in Enumerable.Range(0, Math.Min(Cycle, shown.Count)).OrderBy(at => shown[at], StringComparer.Ordinal).Concat(Enumerable.Range(0, shown.Count).Skip(Cycle)))
        {
            int color = Preferred(shown[at]);

            for (int step = 0; step < Cycle; step++)
            {
                int next = (color + step) % Cycle;

                if (taken[next])
                    continue;

                color = next;
                break;
            }

            taken[color] = true;
            colors[at] = At(color);
        }

        return [.. colors];
    }

    private static int Preferred(string name)
    {
        // Not string.GetHashCode, which changes between runs, so a series keeps its colour after a restart.
        int hash = 17;
        foreach (char c in name)
            hash = unchecked((hash * 31) + c);

        return (hash & int.MaxValue) % Cycle;
    }
}
