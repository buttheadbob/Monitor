#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Xunit;

namespace SenX.Monitor.Tests;

/// <summary>
/// How different two colours look, for the Quasar page's chart colours and the Torch page's: the distance in Björn
/// Ottosson's OKLab, times 100. Under about 5 is hard to tell apart in a thin line.
/// </summary>
internal static class ColorDistance
{
    // What someone without red cones, and someone without green ones, sees of a colour (Machado, Oliveira and Fernandes, 2009).
    private static readonly double[] s_noRed = [0.152286d, 1.052583d, -0.204868d, 0.114503d, 0.786281d, 0.099216d, -0.003882d, -0.048116d, 1.051998d];
    private static readonly double[] s_noGreen = [0.367322d, 0.860646d, -0.227968d, 0.280085d, 0.672501d, 0.047413d, -0.01182d, 0.04294d, 0.968881d];

    /// <summary>Checks every pair of a chart palette, by its names and 0xRRGGBB values.</summary>
    public static void AssertToldApart(IReadOnlyDictionary<string, int> colors)
    {
        Assert.Equal(13, colors.Count);
        string[] names = [.. colors.Keys];

        for (int i = 0; i < names.Length; i++)
        {
            for (int j = i + 1; j < names.Length; j++)
            {
                // The first four are the usual cluster's nodes, all on one chart, and need to be further apart.
                bool nodes = IsUsualNode(names[i]) && IsUsualNode(names[j]);
                double[] one = Linear(colors[names[i]]);
                double[] other = Linear(colors[names[j]]);
                double apart = Apart(one, other);
                double colourBlind = Math.Min(Apart(Seen(one, s_noRed), Seen(other, s_noRed)), Apart(Seen(one, s_noGreen), Seen(other, s_noGreen)));

                Assert.True(apart >= (nodes ? 15d : 10d), names[i] + " and " + names[j] + " are only " + Text(apart) + " apart.");
                Assert.True(colourBlind >= (nodes ? 8d : 5d), names[i] + " and " + names[j] + " are only " + Text(colourBlind) + " apart for a colour-blind reader.");
            }
        }
    }

    /// <summary>The contrast between two colours, as the web's accessibility rules work it out.</summary>
    public static double Contrast(int first, int second)
    {
        double one = Luminance(Linear(first));
        double other = Luminance(Linear(second));
        return (Math.Max(one, other) + 0.05d) / (Math.Min(one, other) + 0.05d);
    }

    // Red, green and blue in a colour written as one number.
    private static readonly int[] s_shifts = [16, 8, 0];

    private static bool IsUsualNode(string name) => name is "0" or "1" or "2" or "3";

    private static string Text(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    private static double Luminance(double[] rgb) => (0.2126d * rgb[0]) + (0.7152d * rgb[1]) + (0.0722d * rgb[2]);

    private static double[] Linear(int rgb) =>
        [.. s_shifts.Select(shift =>
        {
            double value = ((rgb >> shift) & 0xFF) / 255d;
            return value <= 0.04045d ? value / 12.92d : Math.Pow((value + 0.055d) / 1.055d, 2.4d);
        })];

    private static double[] Seen(double[] rgb, double[] matrix) =>
        [.. Enumerable.Range(0, 3).Select(row => Math.Min(1d, Math.Max(0d, (matrix[row * 3] * rgb[0]) + (matrix[(row * 3) + 1] * rgb[1]) + (matrix[(row * 3) + 2] * rgb[2]))))];

    private static double Apart(double[] first, double[] second)
    {
        double[] one = OkLab(first);
        double[] other = OkLab(second);
        return 100d * Math.Sqrt(one.Zip(other, (a, b) => (a - b) * (a - b)).Sum());
    }

    private static double[] OkLab(double[] rgb)
    {
        double l = Math.Pow((0.4122214708d * rgb[0]) + (0.5363325363d * rgb[1]) + (0.0514459929d * rgb[2]), 1d / 3d);
        double m = Math.Pow((0.2119034982d * rgb[0]) + (0.6806995451d * rgb[1]) + (0.1073969566d * rgb[2]), 1d / 3d);
        double s = Math.Pow((0.0883024619d * rgb[0]) + (0.2817188376d * rgb[1]) + (0.6299787005d * rgb[2]), 1d / 3d);

        return
        [
            (0.2104542553d * l) + (0.793617785d * m) - (0.0040720468d * s),
            (1.9779984951d * l) - (2.428592205d * m) + (0.4505937099d * s),
            (0.0259040371d * l) + (0.7827717662d * m) - (0.808675766d * s),
        ];
    }
}
