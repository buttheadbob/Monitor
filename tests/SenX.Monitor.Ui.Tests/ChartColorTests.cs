using System.Globalization;
using System.Text.RegularExpressions;
using SenX.Monitor.Tests;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>Lines on one chart have to be told apart, whatever theme an admin picks.</summary>
public sealed partial class ChartColorTests
{
    // What the charts are drawn on in a light theme and a dark one.
    private const int LightSurface = 0xFFFFFF;
    private const int DarkSurface = 0x1C1C1C;

    [GeneratedRegex("""^(?<dark>\[data-theme="dark"\] )?\.monitor-c-(?<name>[a-z0-9]+) \{ --monitor-color: #(?<value>[0-9a-f]{6}); \}\r?$""", RegexOptions.Multiline, matchTimeoutMilliseconds: 5000)]
    private static partial Regex Rule { get; }

    private static async Task<Dictionary<string, int>> ColorsAsync(bool dark) =>
        Rule.Matches(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "monitor.css")))
            .Where(match => match.Groups["dark"].Success == dark)
            .ToDictionary(match => match.Groups["name"].Value, match => int.Parse(match.Groups["value"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture), StringComparer.Ordinal);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task No_two_chart_colours_look_alike_in_either_theme(bool dark) => ColorDistance.AssertToldApart(await ColorsAsync(dark));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Every_chart_colour_stands_out_from_the_page(bool dark) =>
        Assert.All(await ColorsAsync(dark), color => Assert.True(ColorDistance.Contrast(color.Value, dark ? DarkSurface : LightSurface) >= 3d, color.Key + " is too close to the page's own colour."));
}
