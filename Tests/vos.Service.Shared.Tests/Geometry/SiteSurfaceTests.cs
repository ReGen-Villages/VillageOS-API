using System.Text.Json;
using FluentAssertions;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.Service.Shared.Tests.Geometry;

// Three columns and two rows, 10 m apart.
public class SiteSurfaceTests
{
    private const double Unknown = double.NaN;

    private readonly Dictionary<string, SnapshotProperty> _grids = [];

    public SiteSurfaceTests() => Hold("terrainHeightGrid", [0, 10, Unknown, 4, 14, 20]);

    [Theory]
    [InlineData(0, 0, 0d)]
    [InlineData(5, 0, 5d)]
    [InlineData(5, 5, 7d)]
    [InlineData(10, 0, 10d)]
    [InlineData(20, 10, 20d)]
    [InlineData(15, 0, null)]
    [InlineData(-1, 0, null)]
    [InlineData(21, 10, null)]
    public void The_height_between_grid_points_follows_from_the_points_round_it(double x, double y, double? height)
    {
        if (height is { } known) Surface()!.HeightAt(new(x, y)).Should().BeApproximately(known, 1e-9);
        else Surface()!.HeightAt(new(x, y)).Should().BeNull();
    }

    [Fact]
    public void Ground_is_under_water_where_water_flows_or_stands_deeper_than_allowed()
    {
        Hold("runoffClassOneInHundredBuiltOverGrid", [0, 2, 1, 0, 0, 0]);
        Hold("standingWaterOneInHundredBuiltOverGrid", [0, 0, 0, 0.25, 0.5, 0]);

        var surface = Surface()!;

        new PlanePoint[] { new(0, 0), new(12, 3), new(20, 0), new(0, 10), new(9, 9), new(20, 10) }.Select(surface.IsUnderWater)
            .Should().Equal(false, true, false, false, true, false);
        surface.IsUnderWater(new(200, 0)).Should().BeFalse();
        surface.KnowsTheStorm.Should().BeTrue();
    }

    [Theory]
    [InlineData(5, 0, true)]
    [InlineData(4.9, 0, false)]
    [InlineData(20, 5, true)]
    [InlineData(20, 4.9, false)]
    public void Halfway_between_two_grid_points_the_eastern_or_northern_one_decides_whether_ground_is_under_water(double x, double y, bool underWater)
    {
        Hold("runoffClassOneInHundredBuiltOverGrid", [0, 2, 0, 0, 0, 2]);

        Surface()!.IsUnderWater(new(x, y)).Should().Be(underWater);
    }

    [Fact]
    public void A_storm_grid_that_is_laid_out_otherwise_is_not_read()
    {
        Hold("runoffClassOneInHundredBuiltOverGrid", [2, 2, 2, 2, 2, 2]);
        Hold("standingWaterOneInHundredBuiltOverGrid", [1, 1], rows: 1, columns: 2);

        Surface()!.KnowsTheStorm.Should().BeFalse();
    }

    [Fact]
    public void Without_heights_there_is_no_surface()
    {
        _grids.Clear();

        Surface().Should().BeNull();
        SiteSurface.Of(null, new HashSet<double>(), 0.3).Should().BeNull();
    }

    private void Hold(string property, double[] values, int rows = 2, int columns = 3) => _grids[property] = new(
        JsonSerializer.SerializeToElement(new StoredGrid(47, 8, 10, 0.00009, 0.00013, rows, columns, values).Written()), null, null);

    private SiteSurface? Surface() =>
        SiteSurface.Of(new SnapshotThing(Guid.NewGuid(), "Willow Bend", false, _grids, null, [], null), new HashSet<double> { 2 }, 0.3);
}
