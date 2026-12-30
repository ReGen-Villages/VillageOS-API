using FluentAssertions;
using vos.Service.Watershed.Terrain;
using Xunit;
using static vos.Service.Watershed.Tests.GuidelineRain;

namespace vos.Service.Watershed.Tests;

// The expected figures were worked out on the same rain by a separate implementation of the same method, outside this code.
public class StormBasinTests
{
    private static readonly RunoffInputs Runoff = new(0.2, 0.85, 0.15, 0.6, 0.05, 0.05, 10, 130, 0.002, 0.003);
    private static readonly StormBasinInputs Basin = new(1.4, 1.05, null);
    private static readonly DesignStormRain OneInFiveYears = new(1, Table(OneInFive));
    private static readonly DesignStormRain OneInHundredYears = new(1.25, Table(OneInHundred));

    private static DrainedLand Land(double hectares, double pavedShare) => new(hectares * 10_000 * pavedShare, hectares * 10_000 * (1 - pavedShare), 0.01);

    [Theory]
    [InlineData(14, 0.6, 1269.0785782697, 45, 0.2568099018)]
    [InlineData(50, 0.6, 5385.7033535607, 45, 0.6161976707)]
    [InlineData(1, 0.4, 40.8480268315, 15, 0.0324306859)]
    public void The_storage_is_the_most_water_a_storm_of_any_length_leaves_behind(
        double hectares, double pavedShare, double storage, double decidingMinutes, double openGroundOutflow)
    {
        var basin = StormBasin.Of(Land(hectares, pavedShare), Runoff, Basin, OneInFiveYears);

        basin.StorageCubicMetres.Should().BeApproximately(storage, 1e-6);
        basin.DecidingStormMinutes.Should().Be(decidingMinutes);
        basin.OpenGroundOutflowCubicMetresPerSecond.Should().BeApproximately(openGroundOutflow, 1e-9);
    }

    [Fact]
    public void A_rarer_storm_needs_more_storage()
    {
        StormBasin.Of(Land(14, 0.6), Runoff, Basin, OneInHundredYears).StorageCubicMetres.Should().BeApproximately(4282.0384768087, 1e-6);
    }

    [Fact]
    public void A_stated_limit_takes_the_place_of_the_open_grounds_flow_which_is_still_told()
    {
        var open = StormBasin.Of(Land(14, 0.6), Runoff, Basin, OneInFiveYears);
        var limited = StormBasin.Of(Land(14, 0.6), Runoff, Basin with { StatedLargestOutflowCubicMetresPerSecond = 0.1 }, OneInFiveYears);

        limited.StorageCubicMetres.Should().BeGreaterThan(open.StorageCubicMetres);
        limited.OpenGroundOutflowCubicMetresPerSecond.Should().Be(open.OpenGroundOutflowCubicMetresPerSecond);
    }

    [Fact]
    public void Where_all_the_water_may_leave_no_storage_is_needed_and_no_storm_decides()
    {
        var basin = StormBasin.Of(Land(14, 0.6), Runoff, Basin with { StatedLargestOutflowCubicMetresPerSecond = 100 }, OneInFiveYears);

        (basin.StorageCubicMetres, basin.DecidingStormMinutes).Should().Be((0, null));
    }

    [Fact]
    public void Without_land_that_drains_to_it_no_storage_is_needed()
    {
        StormBasin.Of(new(0, 0, 0.01), Runoff, Basin, OneInFiveYears).Should().Be(new StormBasin(0, null, 0));
    }
}
