using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

public class PlotOverlapsTests
{
    private static GroundRectangle Plot(double east, double north, double bearing = 0) => new(new Point(east, north), WidthMetres: 20, DepthMetres: 10, bearing);

    [Fact]
    public void The_ground_two_plots_share_is_measured()
    {
        PlotOverlaps.SharedSquareMetres(Plot(0, 0), Plot(4, 5)).Should().BeApproximately(6 * 15, 1e-9);
        PlotOverlaps.SharedSquareMetres(Plot(0, 0), Plot(0, 0, 90)).Should().BeApproximately(100, 1e-9);
        PlotOverlaps.SharedSquareMetres(Plot(0, 0), Plot(10, 0)).Should().BeApproximately(0, 1e-9);
        PlotOverlaps.SharedSquareMetres(Plot(0, 0), Plot(500, 0)).Should().Be(0);
    }

    [Fact]
    public void Each_pair_that_shares_ground_is_counted_and_plots_that_touch_are_not()
    {
        PlotOverlaps.Count([Plot(0, 0), Plot(10, 0), Plot(20, 0)]).Should().Be(0);
        PlotOverlaps.Count([Plot(0, 0), Plot(4, 0), Plot(12, 0)]).Should().Be(2);
    }
}
