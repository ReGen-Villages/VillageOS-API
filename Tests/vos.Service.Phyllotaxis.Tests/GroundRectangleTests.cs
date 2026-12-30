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
}
