using FluentAssertions;
using vos.Service.Shared.Geometry;
using Xunit;

namespace vos.Service.Shared.Tests.Geometry;

public class PlaneRectangleTests
{
    private static readonly PlaneRectangle FacingEast = new(new(100, 50), 20, 10, 90);

    [Fact]
    public void The_width_runs_along_the_bearing_and_the_depth_to_its_right()
    {
        CornersOf(FacingEast).Should().Equal((90, 55), (110, 55), (110, 45), (90, 45));
        CornersOf(FacingEast with { BearingDegrees = 0 }).Should().Equal((95, 40), (95, 60), (105, 60), (105, 40));
    }

    [Theory]
    [InlineData(109, 54, 0, true)]
    [InlineData(111, 50, 0, false)]
    [InlineData(111, 50, 2, true)]
    [InlineData(100, 56, 0, false)]
    [InlineData(100, 56, 2, true)]
    public void A_point_is_inside_up_to_the_margin(double x, double y, double margin, bool inside) =>
        FacingEast.Encloses(new(x, y), margin).Should().Be(inside);

    [Fact]
    public void A_building_takes_the_proportions_of_its_plot_and_never_leaves_it()
    {
        FacingEast.ShrunkTo(50).Should().Be(FacingEast with { WidthMetres = 10, DepthMetres = 5 });
        FacingEast.ShrunkTo(500).Should().Be(FacingEast);
    }

    private static IEnumerable<(double, double)> CornersOf(PlaneRectangle rectangle) =>
        rectangle.Corners.Select(corner => (Math.Round(corner.X, 6), Math.Round(corner.Y, 6)));
}
