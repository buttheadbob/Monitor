using SenX.Monitor.Magnetar.Reporting;
using VRageMath;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>--takeme and --takeme=done: where an admin lands in gravity, and what going back does when they're seated.</summary>
public class TakeMeTests
{
    private static readonly BoundingBoxD s_box = new(new Vector3D(-5d, -2d, -10d), new Vector3D(5d, 2d, 10d));

    [Fact]
    public void In_gravity_an_admin_lands_a_few_metres_above_the_top_of_the_grid()
    {
        MatrixD world = MatrixD.CreateTranslation(100d, 50d, 0d);

        Vector3D spot = ClusterReport.AboveTop(world, s_box, Vector3D.Up, 4d);

        AssertNear(new Vector3D(100d, 56d, 0d), spot);
    }

    [Fact]
    public void A_grid_on_its_side_has_its_top_where_its_side_now_points_up()
    {
        // Turned so the grid's own right points up, its top is half its width above its middle.
        MatrixD world = MatrixD.CreateRotationZ(MathHelper.PiOver2);

        Vector3D spot = ClusterReport.AboveTop(world, s_box, Vector3D.Up, 3d);

        AssertNear(new Vector3D(0d, 8d, 0d), spot);
    }

    [Fact]
    public void Up_is_away_from_the_planet_whichever_way_that_is()
    {
        Vector3D up = Vector3D.Normalize(new Vector3D(1d, 0d, 0d));

        Vector3D spot = ClusterReport.AboveTop(MatrixD.Identity, s_box, up, 4d);

        AssertNear(new Vector3D(9d, 0d, 0d), spot);
    }

    [Theory]
    [InlineData(true, true, false, (int)ClusterReport.BackStep.Move)]
    [InlineData(true, true, true, (int)ClusterReport.BackStep.StaySeated)]
    [InlineData(false, true, true, (int)ClusterReport.BackStep.NoSpot)]
    [InlineData(true, false, false, (int)ClusterReport.BackStep.MarkersOnly)]
    [InlineData(false, false, false, (int)ClusterReport.BackStep.MarkersOnly)]
    [InlineData(false, true, false, (int)ClusterReport.BackStep.NoSpot)]
    public void Going_back_while_seated_keeps_the_spot_for_later(bool hasSpot, bool hasCharacter, bool seated, int step)
    {
        Assert.Equal((ClusterReport.BackStep)step, ClusterReport.PlanBack(hasSpot, hasCharacter, seated));
    }

    [Fact]
    public void A_seated_admin_is_told_how_to_get_back()
    {
        Assert.Equal("Leave your seat first, then --takeme=done brings you back.", ClusterReport.StillSeated);
    }

    [Fact]
    public void Going_somewhere_says_a_new_cluster_list_forgets_the_way_back()
    {
        Assert.Equal("--takeme=N goes to another. --takeme=done brings you back, unless you run physics or diagnose again first.", ClusterReport.AfterTakeMe);
    }

    [Fact]
    public void Going_back_with_no_spot_says_why_there_is_none()
    {
        Assert.Equal(
            "Your Monitor GPS markers are removed. There's no spot to take you back to: a new physics or diagnose run, a respawn or leaving the server forgets it.",
            ClusterReport.NoSpotToGoBack);
    }

    [Fact]
    public void A_dead_character_is_told_it_needs_a_living_one()
    {
        Assert.Equal("You need a living character to do that.", ClusterReport.NeedsLivingCharacter);
    }

    private static readonly Vector3D s_before = new(1d, 2d, 3d);

    [Fact]
    public void Only_the_first_takeme_says_where_an_admin_came_from()
    {
        var spots = new ReturnSpots();

        spots.Remember(5L, 50UL, 500UL, 7L, s_before);
        spots.Remember(5L, 50UL, 500UL, 7L, new Vector3D(9d, 9d, 9d));

        Assert.True(spots.TryGet(5L, 7L, out Vector3D back));
        AssertNear(s_before, back);
    }

    [Fact]
    public void A_respawned_admins_spot_is_dropped()
    {
        var spots = new ReturnSpots();
        spots.Remember(5L, 50UL, 500UL, 7L, s_before);

        // A new character has a new entity id.
        Assert.False(spots.TryGet(5L, 8L, out _));
        Assert.Equal(0, spots.Count);
    }

    [Fact]
    public void Tidying_drops_the_spots_of_admins_who_disconnected_died_or_respawned()
    {
        var spots = new ReturnSpots();
        spots.Remember(1L, 10UL, 100UL, 11L, s_before);
        spots.Remember(2L, 20UL, 200UL, 22L, s_before);
        spots.Remember(3L, 30UL, 300UL, 33L, s_before);
        spots.Remember(4L, 40UL, 400UL, 44L, s_before);

        // 100 is still in the same living character, 200 disconnected, 300 is dead, 400 respawned.
        spots.Tidy(steamId => steamId switch
        {
            100UL => 11L,
            400UL => 45L,
            _ => 0L,
        });

        Assert.Equal(1, spots.Count);
        Assert.True(spots.TryGet(1L, 11L, out _));
    }

    [Fact]
    public void A_new_cluster_list_drops_the_spots_taken_from_the_old_one()
    {
        var spots = new ReturnSpots();
        spots.Remember(1L, 10UL, 100UL, 11L, s_before);
        spots.Remember(2L, 20UL, 200UL, 22L, s_before);

        spots.ForgetCaller(10UL);

        Assert.False(spots.TryGet(1L, 11L, out _));
        Assert.True(spots.TryGet(2L, 22L, out _));
    }

    [Fact]
    public void Going_back_uses_the_spot_once()
    {
        var spots = new ReturnSpots();
        spots.Remember(1L, 10UL, 100UL, 11L, s_before);

        Assert.True(spots.TryGet(1L, 11L, out _));
        spots.Remove(1L);

        Assert.False(spots.TryGet(1L, 11L, out _));
    }

    private static void AssertNear(Vector3D expected, Vector3D actual)
    {
        Assert.True(Vector3D.Distance(expected, actual) < 0.0001d, "Expected " + expected + " but got " + actual + ".");
    }
}
