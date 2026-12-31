using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

public class GroundRectangleTests
{
    [Fact]
    public void Its_width_runs_along_its_bearing()
    {
        new GroundRectangle(new Point(100, 100), WidthMetres: 40, DepthMetres: 10, BearingDegrees: 0).Corners
            .Should().BeEquivalentTo(new[] { new Point(95, 80), new Point(95, 120), new Point(105, 120), new Point(105, 80) });
    }

    [Theory]
    [InlineData(10, 0, 0, false)]
    [InlineData(9.5, 0, 0, true)]
    [InlineData(0, 20, 0, false)]
    [InlineData(0, 19.5, 0, true)]
    [InlineData(14, 0, 90, true)]
    [InlineData(15, 0, 90, false)]
    [InlineData(14, 14, 45, true)]
    [InlineData(15, 15, 45, false)]
    public void Two_rectangles_that_only_touch_do_not_overlap(double east, double north, double bearing, bool overlaps)
    {
        var first = new GroundRectangle(new Point(0, 0), WidthMetres: 20, DepthMetres: 10, BearingDegrees: 0);
        var second = new GroundRectangle(new Point(east, north), WidthMetres: 20, DepthMetres: 10, bearing);

        first.Overlaps(second).Should().Be(overlaps);
        second.Overlaps(first).Should().Be(overlaps);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(17)]
    [InlineData(45)]
    [InlineData(133)]
    public void It_is_nearer_than_a_distance_exactly_where_its_nearest_edge_is(double bearing)
    {
        var plot = new GroundRectangle(new Point(0, 0), WidthMetres: 60, DepthMetres: 14, bearing);
        var points = (from east in Enumerable.Range(-20, 41)
                      from north in Enumerable.Range(-20, 41)
                      select new Point(east * 5, north * 5)).ToList();

        points.Where(point => plot.IsNearerThan(50, point)).Should().NotBeEmpty().And.Equal(points.Where(point => plot.DistanceTo(point) < 50));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(45)]
    [InlineData(133)]
    public void It_is_nearer_to_another_than_a_distance_exactly_where_their_nearest_points_are(double bearing)
    {
        var home = new GroundRectangle(new Point(0, 0), WidthMetres: 60, DepthMetres: 14, BearingDegrees: 20);
        var plots = (from east in Enumerable.Range(-14, 29)
                     from north in Enumerable.Range(-14, 29)
                     select new GroundRectangle(new Point(east * 10, north * 10), WidthMetres: 45, DepthMetres: 22, bearing)).ToList();

        plots.Where(plot => home.IsNearerThan(50, plot)).Should().NotBeEmpty().And.Equal(plots.Where(plot => home.DistanceTo(plot) < 50));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(17)]
    [InlineData(45)]
    [InlineData(90)]
    [InlineData(133)]
    public void Two_rectangles_overlap_exactly_where_they_share_ground(double bearing)
    {
        var street = new GroundRectangle(new Point(0, 0), WidthMetres: 100, DepthMetres: 10, BearingDegrees: 20);
        var plots = (from east in Enumerable.Range(-12, 25)
                     from north in Enumerable.Range(-12, 25)
                     select new GroundRectangle(new Point(east * 7, north * 7), WidthMetres: 45, DepthMetres: 12, bearing)).ToList();

        var sharing = plots.Where(plot => PlotOverlaps.SharedSquareMetres(street, plot) > 2).ToList();
        var apart = plots.Where(plot => PlotOverlaps.SharedSquareMetres(street, plot) == 0).ToList();

        sharing.Should().NotBeEmpty().And.OnlyContain(plot => street.Overlaps(plot) && plot.Overlaps(street));
        apart.Should().NotBeEmpty().And.OnlyContain(plot => !street.Overlaps(plot) && !plot.Overlaps(street));
    }
}
