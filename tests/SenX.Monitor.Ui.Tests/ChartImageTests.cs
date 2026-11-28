using System.Globalization;
using System.IO.Compression;
using SenX.Monitor.Api;
using SenX.Monitor.Components.Charts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

public sealed class ChartImageTests
{
    private const int Width = 640;
    private const int Height = 320;
    private const int BackgroundRed = 0x18;

    private static readonly double[] s_times = Enumerable.Range(0, 120).Select(i => 1793000000d + (i * 60d)).ToArray();

    private static double?[] Steady(double value) => s_times.Select(_ => (double?)value).ToArray();

    private static ChartData Line(params double?[][] lines) =>
        new("c", " ms", false, null, 0d, s_times, lines.Select((values, index) => new ChartLine("Line " + index.ToString(CultureInfo.InvariantCulture), ChartColors.At(index), values)).ToList());

    private static async Task<byte[]> DrawAsync(ChartData chart, int width = Width, int height = Height) =>
        (await ChartImage.RenderAsync(chart, "Title", width, height, []))!;

    private sealed record Decoded(int Columns, int Rows, byte[] Pixels)
    {
        public (byte Red, byte Green, byte Blue) At(int x, int y)
        {
            int at = ((y * Columns) + x) * 3;
            return (Pixels[at], Pixels[at + 1], Pixels[at + 2]);
        }
    }

    // A reader of its own, so this proves the file against the format and not against the code that wrote it.
    private static async Task<Decoded> DecodeAsync(byte[] file)
    {
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, file.Take(8).ToArray());

        int at = 8;
        int width = 0;
        int height = 0;
        await using var packed = new MemoryStream();
        var kinds = new List<string>();

        while (at < file.Length)
        {
            int length = (file[at] << 24) | (file[at + 1] << 16) | (file[at + 2] << 8) | file[at + 3];
            string kind = System.Text.Encoding.ASCII.GetString(file, at + 4, 4);

            uint crc = 0xFFFFFFFFU;

            for (int i = at + 4; i < at + 8 + length; i++)
            {
                crc ^= file[i];

                for (int bit = 0; bit < 8; bit++)
                    crc = (crc & 1U) != 0U ? 0xEDB88320U ^ (crc >> 1) : crc >> 1;
            }

            int end = at + 8 + length;
            uint stored = (uint)((file[end] << 24) | (file[end + 1] << 16) | (file[end + 2] << 8) | file[end + 3]);
            Assert.Equal(crc ^ 0xFFFFFFFFU, stored);

            if (kind == "IHDR")
            {
                width = (file[at + 8] << 24) | (file[at + 9] << 16) | (file[at + 10] << 8) | file[at + 11];
                height = (file[at + 12] << 24) | (file[at + 13] << 16) | (file[at + 14] << 8) | file[at + 15];
                Assert.Equal(8, file[at + 16]);
                Assert.Equal(2, file[at + 17]);
            }
            else if (kind == "IDAT")
            {
                await packed.WriteAsync(file.AsMemory(at + 8, length));
            }

            kinds.Add(kind);
            at = end + 4;
        }

        Assert.Equal(["IHDR", "IDAT", "IEND"], kinds);

        packed.Position = 0L;
        await using var inflate = new ZLibStream(packed, CompressionMode.Decompress);
        await using var raw = new MemoryStream();
        await inflate.CopyToAsync(raw);

        byte[] rows = raw.ToArray();
        int rowBytes = width * 3;
        Assert.Equal((rowBytes + 1) * height, rows.Length);

        var pixels = new byte[rowBytes * height];

        for (int y = 0; y < height; y++)
        {
            Assert.Equal(2, rows[y * (rowBytes + 1)]);

            for (int i = 0; i < rowBytes; i++)
                pixels[(y * rowBytes) + i] = (byte)(rows[(y * (rowBytes + 1)) + 1 + i] + (y == 0 ? 0 : pixels[((y - 1) * rowBytes) + i]));
        }

        return new Decoded(width, height, pixels);
    }

    [Fact]
    public async Task A_plain_chart_has_no_shade_under_its_lines()
    {
        ChartData shaded = Line(Steady(5d));
        ChartData plain = shaded with { Plain = true };

        Decoded withShade = await DecodeAsync(await DrawAsync(shaded));
        Decoded without = await DecodeAsync(await DrawAsync(plain));

        // A row well under the line and above the axis, across the middle half: only grid lines aren't background.
        const int Row = (Height / 2) + 40;
        static int Bare(Decoded image) => Enumerable.Range(Width / 4, Width / 2).Count(x => image.At(x, Row) == ((byte)0x18, (byte)0x1B, (byte)0x1F));

        Assert.True(Bare(without) > (Width / 2) - 20, "plain: " + Bare(without).ToString(CultureInfo.InvariantCulture));
        Assert.True(Bare(withShade) < 20, "shaded: " + Bare(withShade).ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(3d, new[] { 0d, 1d, 2d, 3d })]
    [InlineData(1d, new[] { 0d, 1d })]
    [InlineData(12d, new[] { 0d, 2d, 4d, 6d, 8d, 10d, 12d })]
    public void A_count_steps_by_whole_numbers(double top, double[] expected)
    {
        var ticks = new double[8];
        int count = ChartImage.Ticks(top, whole: true, ticks);

        Assert.Equal(expected, ticks.Take(count));
    }

    [Fact]
    public void A_measurement_keeps_its_fine_steps()
    {
        var ticks = new double[8];
        int count = ChartImage.Ticks(3d, whole: false, ticks);

        Assert.Equal([0d, 0.5d, 1d, 1.5d, 2d, 2.5d, 3d], ticks.Take(count));
    }

    [Fact]
    public async Task A_picture_is_a_valid_png_of_the_size_asked_for()
    {
        Decoded image = await DecodeAsync(await DrawAsync(Line(Steady(5d))));

        Assert.Equal(Width, image.Columns);
        Assert.Equal(Height, image.Rows);
        Assert.Equal(BackgroundRed, image.At(0, 0).Red);
    }

    [Theory]
    [InlineData(10, 10, ChartImage.LeastWidth, ChartImage.LeastHeight)]
    [InlineData(99999, 99999, ChartImage.MostWidth, ChartImage.MostHeight)]
    public async Task A_size_is_kept_within_limits(int width, int height, int expectedWidth, int expectedHeight)
    {
        Decoded image = await DecodeAsync(await DrawAsync(Line(Steady(5d)), width, height));

        Assert.Equal(expectedWidth, image.Columns);
        Assert.Equal(expectedHeight, image.Rows);
    }

    [Fact]
    public async Task Nothing_to_draw_is_null()
    {
        Assert.Null(await ChartImage.RenderAsync(new ChartData("c", string.Empty, false, null, 0d, [], []), "Title", Width, Height, []));
        Assert.Null(await ChartImage.RenderAsync(new ChartData("c", string.Empty, false, null, 0d, [1d], [new ChartLine("A", "monitor-c-0", [1d])]), "Title", Width, Height, []));
    }

    [Fact]
    public async Task Rank_colours_are_drawn_each_in_its_own_colour()
    {
        // A chart of block types ranks its lines, and each rank is its own colour, as on the page, not the grey for an unknown name.
        static ChartData Ranked(params string[] colours) =>
            new("c", " ms", true, null, 0d, s_times, colours.Select((colour, index) => new ChartLine("Type " + index.ToString(CultureInfo.InvariantCulture), colour, Steady(2d))).ToList());

        byte[] distinct = await DrawAsync(Ranked(ChartColors.Rank(0), ChartColors.Rank(1)));
        byte[] same = await DrawAsync(Ranked(ChartColors.Rank(0), ChartColors.Rank(0)));
        byte[] unknown = await DrawAsync(Ranked("no-such-colour", "no-such-colour"));

        Assert.NotEqual(distinct, same);
        Assert.NotEqual(same, unknown);
    }

    [Fact]
    public void A_rank_colour_matches_the_page()
    {
        // hsl(200 62% 58%), hsl(337.5 62% 70%) and hsl(115 62% 48%), as CSS converts them.
        Assert.Equal(0x51AAD6, ChartColors.RankRgb(0));
        Assert.Equal(0xE283A7, ChartColors.RankRgb(1));
        Assert.Equal(0x3BC62F, ChartColors.RankRgb(2));
        Assert.True(ChartColors.TryRank(ChartColors.Rank(42), out int rank));
        Assert.Equal(42, rank);
        Assert.False(ChartColors.TryRank("monitor-rank-", out _));
        Assert.False(ChartColors.TryRank("monitor-c-1", out _));
    }

    [Fact]
    public async Task A_line_is_really_drawn()
    {
        byte[] drawn = await DrawAsync(Line(Steady(5d)));
        byte[] higher = await DrawAsync(Line(Steady(9d)));

        Assert.NotEqual(drawn, higher);
    }

    [Fact]
    public async Task A_gap_leaves_the_chart_empty_there()
    {
        double?[] broken = Steady(5d);

        for (int i = 40; i < 80; i++)
            broken[i] = null;

        Decoded solid = await DecodeAsync(await DrawAsync(Line(Steady(5d))));
        Decoded gap = await DecodeAsync(await DrawAsync(Line(broken)));

        const int Column = Width / 2;
        int differs = 0;

        for (int y = 0; y < Height; y++)
        {
            if (solid.At(Column, y) != gap.At(Column, y))
                differs++;
        }

        Assert.True(differs > 20, differs.ToString(CultureInfo.InvariantCulture) + " pixels differ.");
    }

    [Fact]
    public async Task A_bad_number_is_a_gap_and_not_a_failure()
    {
        double?[] values = Steady(5d);
        values[10] = double.NaN;
        values[11] = double.PositiveInfinity;

        Assert.NotNull(await ChartImage.RenderAsync(Line(values), "Title", Width, Height, []));
    }

    [Fact]
    public async Task An_all_zero_chart_still_draws()
    {
        Decoded image = await DecodeAsync(await DrawAsync(Line(Steady(0d))));

        Assert.Equal(Width, image.Columns);
    }

    [Fact]
    public async Task Text_outside_ascii_doesnt_fail()
    {
        var chart = new ChartData("c", " ms", false, null, 0d, s_times, [new ChartLine("Мой корабль 飞船 \t", "monitor-c-0", Steady(1d))]);

        Assert.NotNull(await ChartImage.RenderAsync(chart, "Ñame", Width, Height, []));
    }

    [Fact]
    public async Task A_legend_too_long_for_the_picture_is_cut_and_not_drawn_outside()
    {
        var lines = Enumerable.Range(0, 40).Select(i => new ChartLine(new string('x', 60) + i.ToString(CultureInfo.InvariantCulture), ChartColors.At(i), Steady(i + 1d))).ToList();

        Decoded image = await DecodeAsync((await ChartImage.RenderAsync(new ChartData("c", " ms", true, null, 0d, s_times, lines), "Title", ChartImage.LeastWidth, ChartImage.LeastHeight, []))!);

        Assert.Equal(ChartImage.LeastHeight, image.Rows);
    }

    [Fact]
    public async Task Every_chart_has_a_picture_or_says_it_has_nothing()
    {
        string directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));

        try
        {
            var settings = new MonitorSettings(directory);
            var store = new HistoryStore(directory, settings, NoLog.Instance);
            var charts = new ChartBuilder(store, new ScriptedServers());
            DateTime to = DateTime.UtcNow;

            foreach (MonitorChart chart in Enum.GetValues<MonitorChart>())
                Assert.Null(await ChartImages.RenderAsync(charts, "nobody", chart, to.AddHours(-1d), to, Width, Height));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}
