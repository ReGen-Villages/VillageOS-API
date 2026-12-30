using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// 61 by 61 cells of 30 m with the village in the middle, at 900 m east and north.
public class StreetFrameTests
{
    private const double ReachMetres = 780;
    private static readonly Point Middle = new(900, 900);

    private static TerrainGrid Hill(Func<double, double, double> heightEastAndNorthOfTheMiddle) =>
        Grids.Build(61, 61, 30, (column, row) => heightEastAndNorthOfTheMiddle(column * 30 - 900, row * 30 - 900));

    private static StreetFrame AlongTheContoursOf(TerrainGrid grid) =>
        StreetFrame.AlongContours(grid, Middle, 0, ReachMetres, DemoAssumptions.ContourStreet);

    [Theory]
    [InlineData(0, 900, 1000)]
    [InlineData(90, 1000, 900)]
    [InlineData(180, 900, 800)]
    public void A_point_along_the_streets_lies_on_their_bearing_from_the_middle(double bearing, double east, double north)
    {
        var ground = StreetFrame.Straight(Middle, bearing).ToGround(new StreetPoint(100, 0));

        ground.East.Should().BeApproximately(east, 1e-9);
        ground.North.Should().BeApproximately(north, 1e-9);
    }

    [Fact]
    public void A_point_across_the_streets_lies_to_the_right_of_their_bearing()
    {
        var ground = StreetFrame.Straight(Middle, 90).ToGround(new StreetPoint(0, 100));

        ground.East.Should().BeApproximately(900, 1e-9);
        ground.North.Should().BeApproximately(800, 1e-9);
    }

    [Fact]
    public void A_point_taken_to_the_ground_and_back_is_the_same_point()
    {
        var point = StreetFrame.Straight(Middle, 37).FromGround(StreetFrame.Straight(Middle, 37).ToGround(new StreetPoint(120, -45)));

        point.Along.Should().BeApproximately(120, 1e-9);
        point.Across.Should().BeApproximately(-45, 1e-9);
    }

    // The ground rises 10 % eastwards and 1 % northwards, so a level line moves 1 m west for every 10 m north.
    [Theory]
    [InlineData(-300)]
    [InlineData(-100)]
    [InlineData(200)]
    [InlineData(300)]
    public void On_a_tilted_plane_a_contour_street_runs_level(double along)
    {
        var grid = Hill((east, north) => 0.1 * east + 0.01 * north);

        var ground = AlongTheContoursOf(grid).ToGround(new StreetPoint(along, 20));

        ground.East.Should().BeApproximately(920 - along / 10, 1e-6);
        ground.North.Should().BeApproximately(900 + along, 1e-6);
        grid.HeightAt(ground).Should().BeApproximately(2, 1e-6);
    }

    [Fact]
    public void A_contour_street_is_moved_by_no_more_than_the_most_shift()
    {
        var steeplyTurned = Hill((east, north) => 0.1 * east + 0.1 * north);

        var ground = AlongTheContoursOf(steeplyTurned).ToGround(new StreetPoint(300, 0));

        ground.East.Should().BeApproximately(850, 1e-6);
    }

    [Fact]
    public void On_flat_ground_contour_streets_are_straight()
    {
        var ground = AlongTheContoursOf(Hill((_, _) => 12)).ToGround(new StreetPoint(250, 80));

        ground.Should().Be(new Point(980, 1150));
    }

    [Fact]
    public void Heights_that_are_not_known_at_the_edge_leave_the_other_contour_streets_level()
    {
        var grid = Hill((east, north) => north < -600 ? double.NaN : 0.1 * east + 0.01 * north);
        var frame = AlongTheContoursOf(grid);

        var heights = new[] { -200, 0, 300 }.Select(along => grid.HeightAt(frame.ToGround(new StreetPoint(along, 20)))).ToList();

        heights.Should().OnlyContain(height => Math.Abs(height - heights[0]) < 1e-6);
    }

    [Fact]
    public void A_point_on_bent_streets_taken_to_the_ground_and_back_is_the_same_point()
    {
        var frame = AlongTheContoursOf(Hill((east, north) => 0.08 * east + 6 * Math.Sin(north / 120) + 4 * Math.Cos(east / 90)));

        foreach (var along in new[] { -400, -150, 0, 210, 390 })
            foreach (var across in new[] { -350, -40, 0, 130, 420 })
            {
                var back = frame.FromGround(frame.ToGround(new StreetPoint(along, across)));
                back.Along.Should().BeApproximately(along, 0.01);
                back.Across.Should().BeApproximately(across, 0.01);
            }
    }

    [Fact]
    public void A_height_between_cells_is_read_in_proportion_to_its_distance_from_each()
    {
        var grid = Grids.Build(2, 2, 30, (column, row) => 10 * column + 100 * row);

        grid.HeightAt(new Point(15, 7.5)).Should().BeApproximately(30, 1e-9);
        grid.HeightAt(new Point(-60, 90)).Should().BeApproximately(100, 1e-9);
    }
}
