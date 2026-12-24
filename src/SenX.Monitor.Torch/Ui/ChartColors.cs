#nullable enable
using System.Windows.Media;
using SenX.Monitor.Components.Charts;

namespace SenX.Monitor.Torch.Ui;

/// <summary>
/// What the colour names the chart data uses look like here. They're the hues of the
/// page's stylesheet, so a series reads the same on Quasar and Torch, stepped midway between its
/// light and dark ones, so they work on any theme.
/// </summary>
internal static class ChartPaints
{
    private static readonly Dictionary<string, Brush> s_brushes = new(StringComparer.Ordinal)
    {
        ["monitor-c-physics"] = Solid(Rgb(0xC4, 0x34, 0x50)),
        ["monitor-c-network"] = Solid(Rgb(0xF0, 0x9A, 0x20)),
        ["monitor-c-session"] = Solid(Rgb(0x30, 0x50, 0xF0)),
        ["monitor-c-other"] = Solid(Rgb(0xA8, 0xAE, 0xBC)),
        ["monitor-c-idle"] = Solid(Rgb(0x5A, 0x90, 0x10)),
        ["monitor-c-0"] = Solid(Rgb(0x38, 0xB8, 0xF0)),
        ["monitor-c-1"] = Solid(Rgb(0xDC, 0x64, 0x40)),
        ["monitor-c-2"] = Solid(Rgb(0x8A, 0x78, 0xFF)),
        ["monitor-c-3"] = Solid(Rgb(0xBC, 0x2C, 0xB4)),
        ["monitor-c-4"] = Solid(Rgb(0x90, 0xC0, 0x70)),
        ["monitor-c-5"] = Solid(Rgb(0x74, 0x7E, 0x9C)),
        ["monitor-c-6"] = Solid(Rgb(0x8A, 0x58, 0x14)),
        ["monitor-c-7"] = Solid(Rgb(0x2A, 0x7C, 0x74)),
    };

    // The dashed pen for a board's markers, one per colour, so drawing a chart makes none.
    private static readonly Dictionary<string, Pen> s_markerPens = MarkerPens();

    // Rank colours are worked out from their number, as the page does, and kept once made, so drawing makes none after
    // the first time. The most a chart ranks is a few dozen, and a rank past what's kept is made each time instead.
    private const int MostRanksKept = 256;
    private static readonly SolidColorBrush?[] s_ranks = new SolidColorBrush?[MostRanksKept];

    public static Brush Of(string name)
    {
        if (s_brushes.TryGetValue(name, out Brush? brush))
            return brush;

        return ChartColors.TryRank(name, out int rank) ? Rank(rank) : s_brushes["monitor-c-5"];
    }

    private static SolidColorBrush Rank(int rank)
    {
        if (rank >= MostRanksKept)
            return RankBrush(rank);

        // A frozen brush can be shared by any thread, so two threads making the same one at once only waste one.
        return s_ranks[rank] ??= RankBrush(rank);
    }

    private static SolidColorBrush RankBrush(int rank)
    {
        int rgb = ChartColors.RankRgb(rank);
        return Solid(Rgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF)));
    }

    public static Pen MarkerPen(string name) => s_markerPens.TryGetValue(name, out Pen? pen) ? pen : s_markerPens["monitor-c-5"];

    private static Dictionary<string, Pen> MarkerPens()
    {
        var dash = new DashStyle([3d, 3d], 0d);
        dash.Freeze();
        var pens = new Dictionary<string, Pen>(StringComparer.Ordinal);

        foreach (KeyValuePair<string, Brush> brush in s_brushes)
        {
            var pen = new Pen(brush.Value, 1d) { DashStyle = dash };
            pen.Freeze();
            pens[brush.Key] = pen;
        }

        return pens;
    }

    private static Color Rgb(byte red, byte green, byte blue) => Color.FromRgb(red, green, blue);

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
