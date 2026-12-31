using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// A street of 10 m runs north at 500 m east, and a plot of 40 by 40 m stands east of it with its west side at 580 m.
public class AccessLanesTests
{
    private const double LaneMetres = 8;

    private static readonly Street NorthSouth = Street.Along([new Point(500, 100), new Point(500, 900)], 10);
    private static readonly GroundRectangle Plot = new(new Point(600, 500), 40, 40, 0);

    private static Access? Reach(GroundRectangle plot, Func<int, int, Ground>? ground = null, IReadOnlyList<Street>? streets = null, params GroundRectangle[] standing)
    {
        var village = new VillageGround(
            StreetFrame.Straight(new Point(510, 510), 0), Grids.Rectangle(10, 10, 1010, 1010), Grids.Build(35, 35, 30, (_, _) => 0, ground: ground));
        streets ??= [NorthSouth];
        return AccessLanes.To(plot, new FreeGround(village, [.. standing, .. streets.SelectMany(street => street.Pieces)]), streets, LaneMetres);
    }

    [Fact]
    public void A_plot_at_a_street_needs_no_lane()
    {
        Reach(Plot with { Middle = new Point(526, 500) }).Should().Be(new Access(null));
    }

    [Fact]
    public void A_lane_runs_from_the_side_of_the_plot_to_the_edge_of_the_street()
    {
        var lane = Reach(Plot)!.Lane!;

        lane.Line.Should().Equal(new Point(580, 500), new Point(505, 500));
        lane.WidthMetres.Should().Be(8);
        lane.LandSquareMetres.Should().BeApproximately(75 * 8, 1e-9);
    }

    [Fact]
    public void A_lane_leaves_another_part_of_the_side_when_something_stands_before_its_middle()
    {
        var lane = Reach(Plot, standing: new GroundRectangle(new Point(540, 500), 20, 20, 0))!.Lane!;

        lane.Line[0].North.Should().Match(north => Math.Abs(north - 484) < 1e-9 || Math.Abs(north - 516) < 1e-9);
    }

    [Fact]
    public void A_plot_behind_others_has_no_way()
    {
        Reach(Plot, standing: new GroundRectangle(new Point(540, 500), 200, 20, 0)).Should().BeNull();
    }

    [Fact]
    public void No_lane_runs_along_a_side_that_does_not_face_the_street()
    {
        Reach(Plot, standing: new GroundRectangle(new Point(540, 500), 39, 20, 0)).Should().BeNull();
    }

    [Theory]
    [InlineData(20)]
    [InlineData(45)]
    [InlineData(70)]
    public void The_lane_of_a_plot_turned_against_its_street_touches_the_plot_and_shares_no_ground_with_it(double bearingDegrees)
    {
        var plot = Plot with { BearingDegrees = bearingDegrees };

        var lane = Reach(plot)!.Lane!.Pieces.Should().ContainSingle().Subject;

        PlotOverlaps.SharedSquareMetres(plot, lane).Should().BeLessThan(1e-6);
        plot.DistanceTo(lane).Should().BeLessThan(0.01);
    }

    // What stands there closes the way from the plot's corner nearest to the street, so the lane leaves the middle of the side.
    [Fact]
    public void A_lane_from_the_middle_of_a_turned_side_touches_the_plot_and_shares_no_ground_with_it()
    {
        var plot = Plot with { BearingDegrees = 20 };

        var lane = Reach(plot, standing: new GroundRectangle(new Point(540, 485), 20, 20, 0))!.Lane!.Pieces.Should().ContainSingle().Subject;

        lane.Middle.North.Should().BeApproximately(plot.At(0, -0.5).North, 1e-9);
        PlotOverlaps.SharedSquareMetres(plot, lane).Should().BeLessThan(1e-6);
        plot.DistanceTo(lane).Should().BeLessThan(0.01);
    }

    // Its corner lies half a metre from the street.
    [Fact]
    public void A_turned_plot_with_its_corner_at_a_street_needs_no_lane()
    {
        Reach(new GroundRectangle(new Point(505 + 14.2 + 0.5, 500), 20, 20, 45)).Should().Be(new Access(null));
    }

    // Column 18 lies 540 m east.
    [Fact]
    public void No_lane_crosses_ground_kept_clear()
    {
        Reach(Plot, ground: (column, _) => column == 18 ? Ground.ProtectedZone : Ground.Buildable).Should().BeNull();
    }

    [Fact]
    public void The_nearest_street_is_joined()
    {
        var east = Street.Along([new Point(660, 100), new Point(660, 900)], 10);

        Reach(Plot, streets: [NorthSouth, east])!.Lane!.Line.Should().Equal(new Point(620, 500), new Point(655, 500));
    }

    [Fact]
    public void Without_a_street_there_is_no_way()
    {
        Reach(Plot, streets: []).Should().BeNull();
    }
}
