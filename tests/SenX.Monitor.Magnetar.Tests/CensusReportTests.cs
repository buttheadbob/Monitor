using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Reporting;
using SenX.Monitor.Magnetar.World;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>!monitor census, and what the census's block types are called.</summary>
public sealed class CensusReportTests
{
    private static readonly CensusRecord s_row = new()
    {
        Grids = 1250U,
        StaticGrids = 400U,
        Blocks = 2_345_678U,
        Pcu = 9_876_543U,
        ConcealedGrids = 300U,
        ConcealedBlocks = 456_789U,
    };

    private static List<(string Name, uint Blocks)> Types() =>
    [
        (BlockTypeNames.SimpleBlocks, 1_900_000U),
        (BlockTypeNames.OtherTypes, 12U),
        ("Assembler", 900U),
        ("Refinery", 450U),
        ("ConveyorConnector", 120_000U),
        ("LargeGatlingTurret", 3_000U),
        ("Thrust", 40_000U),
        ("Reactor", 800U),
        ("BatteryBlock", 7_000U),
        ("SolarPanel", 6_000U),
        ("Cockpit", 2_000U),
        ("CargoContainer", 15_000U),
        ("InteriorLight", 30_000U),
        ("ShipConnector", 1_000U),
    ];

    // The pages as one text, a newline between each, as string.Join("\n", pages) would give.
    private static string Joined(IEnumerable<string> pages) => string.Concat(pages.Select((page, index) => index == 0 ? page : "\n" + page));

    private static ChatReport Report() => CensusReport.Build(s_row, Types(), "25 s");

    [Fact]
    public void It_says_how_many_grids_are_stations_and_how_many_move()
    {
        string page = Joined(Report().Render(ChatStyle.InGame));

        Assert.Contains("Grids 1,250", page, StringComparison.Ordinal);
        Assert.Contains("Stations 400", page, StringComparison.Ordinal);
        Assert.Contains("Ships and other moving grids 850", page, StringComparison.Ordinal);
        Assert.Contains("Blocks 2,345,678", page, StringComparison.Ordinal);
        Assert.Contains("PCU 9,876,543", page, StringComparison.Ordinal);
        Assert.Contains("Concealed grids 300", page, StringComparison.Ordinal);
        Assert.Contains("Armor and simple blocks 1,900,000", page, StringComparison.Ordinal);
    }

    [Fact]
    public void It_lists_the_ten_most_common_types_biggest_first()
    {
        string page = Joined(Report().Render(ChatStyle.Discord));
        List<string> rows = page.Split('\n').Where(line => line.StartsWith("> `", System.StringComparison.Ordinal)).Skip(1).ToList();

        Assert.Equal(CensusReport.TypesShown, rows.Count);
        Assert.EndsWith("ConveyorConnector", rows[0], StringComparison.Ordinal);
        Assert.EndsWith("Thrust", rows[1], StringComparison.Ordinal);
        Assert.DoesNotContain(rows, row => row.EndsWith(BlockTypeNames.SimpleBlocks, StringComparison.Ordinal) || row.EndsWith(BlockTypeNames.OtherTypes, StringComparison.Ordinal));
        Assert.DoesNotContain(rows, row => row.EndsWith("Reactor", StringComparison.Ordinal) || row.EndsWith("Refinery", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_line_fits_game_chat()
    {
        foreach (string page in Report().Render(ChatStyle.InGame))
        {
            foreach (string line in page.Split('\n'))
                Assert.True(line.Length <= ChatReport.InGameLineWidth, line.Length.ToString(CultureInfo.InvariantCulture) + ": " + line);
        }
    }

    [Fact]
    public void Every_line_stands_alone_for_a_bot_that_splits_on_newlines()
    {
        foreach (string line in Report().Render(ChatStyle.Discord).SelectMany(page => page.Split('\n')))
        {
            Assert.False(line.StartsWith("```", System.StringComparison.Ordinal), line);
            Assert.Equal(0, line.Count(c => c == '`') % 2);
        }
    }

    [Fact]
    public void A_world_with_no_types_still_answers()
    {
        string page = Joined(CensusReport.Build(s_row, [], "25 s").Render(ChatStyle.InGame));

        Assert.Contains("Grids 1,250", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Most common block types", page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CensusOwnership.Alone, null)]
    [InlineData(CensusOwnership.Known, "These are this node's own.")]
    [InlineData(CensusOwnership.Unknown, "The cluster couldn't say")]
    [InlineData(CensusOwnership.WorldAuthority, "World Authority")]
    public void On_a_cluster_it_says_whose_these_are(CensusOwnership ownership, string? note)
    {
        CensusRecord row = s_row;
        row.Ownership = (uint)ownership;
        string page = Joined(CensusReport.Build(row, [], "25 s").Render(ChatStyle.Discord));

        foreach (string each in new[] { "These are this node's own.", "The cluster couldn't say", "World Authority" })
            Assert.Equal(each == note, page.Contains(each, StringComparison.Ordinal));
    }

    [Fact]
    public void Before_the_first_pass_it_says_when_one_comes()
    {
        Assert.Equal("No census yet. One runs every 30 seconds.", CensusReport.NoCensusYet);
    }

    private sealed class MyObjectBuilder_TestAssembler
    {
    }

    [Fact]
    public void A_type_is_named_without_the_games_prefix()
    {
        const long key = 0x7F00ABCD0000L;
        CensusTypes.Note(key, typeof(MyObjectBuilder_TestAssembler));

        Assert.Equal("TestAssembler", CensusTypes.NameOf(key));
        Assert.Equal("TestAssembler", LagReport.NameFor(HistoryDimension.BlockCounts, key, 0L));
    }

    [Fact]
    public void A_type_seen_again_in_a_later_pass_makes_no_new_name()
    {
        // The census starts its type table again each pass, on the game thread, so this is called every 30 seconds.
        const long key = 0x7F00ABCE0000L;
        Assert.True(GcProbe.CanReadThreadAllocation);
        CensusTypes.Note(key, typeof(MyObjectBuilder_TestAssembler));
        CensusTypes.Note(key, typeof(MyObjectBuilder_TestAssembler));

        long before = GcProbe.AllocatedOnThread();
        for (int pass = 0; pass < 100; pass++)
            CensusTypes.Note(key, typeof(MyObjectBuilder_TestAssembler));

        Assert.Equal(0L, GcProbe.AllocatedOnThread() - before);
    }

    [Fact]
    public void The_shared_rows_have_names_of_their_own()
    {
        Assert.Equal(BlockTypeNames.SimpleBlocks, CensusTypes.NameOf(Census.SimpleBlocksKey));
        Assert.Equal(BlockTypeNames.OtherTypes, CensusTypes.NameOf(Census.OtherTypesKey));
    }

    [Fact]
    public void A_type_never_seen_still_has_a_name()
    {
        Assert.Equal("(type 7f00dead0000)", CensusTypes.NameOf(0x7F00DEAD0000L));
    }

    [Fact]
    public void Faction_names_need_no_session()
    {
        // Reports can be built while the session loads or unloads, when the game has no session to ask.
        Assert.Null(Sandbox.Game.World.MySession.Static);
        Assert.Equal("<no faction>", LagReport.FactionOfOwner(123L));
        Assert.Equal("(faction 5)", LagReport.NameFor(HistoryDimension.Factions, 5L, 0L));
        Assert.Equal("(identity 7)", LagReport.OwnerName(7L));
    }
}
