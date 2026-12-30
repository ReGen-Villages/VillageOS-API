using FluentAssertions;
using vos.Service.Ecotone.Checks;
using vos.Service.Shared.Geometry;
using Xunit;

namespace vos.Service.Ecotone.Tests;

// The tables are made up for these tests and are no code's figures.
public class FireWaterTests
{
    private static readonly FireFlowStep[] Table = [new(2_000, 80, 2), new(5_000, 140, 2), new(9_000, 200, 3), new(20_000, 400, 4)];

    private static readonly HydrantSpacingStep Near = new(100, 1, 160, 80);

    private static FireWater WaterFor(bool sprinklers, params BuildingToProtect[] buildings) =>
        FireWater.Of(buildings, new(new(300, 50, 1), Table, sprinklers, 0.2, 50));

    private static BuildingToProtect Home(double? area) => new(true, area);

    private static BuildingToProtect Service(double? area) => new(false, area);

    private static Street Straight(double fromX, double toX, double y = 0) => new([new(fromX, y), new(toX, y)], 8);

    private static HydrantPlaces Places(HydrantSpacingStep rule, IReadOnlyList<Street> streets, params PlanePoint[] plots) =>
        HydrantPlaces.Of(streets, plots, 40, 8, rule);

    [Theory]
    [InlineData(300, 50, 1)]
    [InlineData(301, 80, 2)]
    [InlineData(6_000, 200, 3)]
    public void A_small_home_needs_the_least_water_and_a_larger_one_follows_the_table(double area, double flow, double hours)
    {
        WaterFor(true, Home(area)).Should().Be(new FireWater(flow, hours, 0));
    }

    [Theory]
    [InlineData(false, 400, 4)]
    [InlineData(true, 80, 2)]
    public void Sprinklers_take_the_flow_down_to_their_share_and_the_hours_follow_the_lower_flow(bool sprinklers, double flow, double hours)
    {
        WaterFor(sprinklers, Service(15_000)).Should().Be(new FireWater(flow, hours, 0));
    }

    [Fact]
    public void Sprinklers_never_take_the_flow_below_the_least()
    {
        WaterFor(true, Service(1_000)).LitresPerSecond.Should().Be(50);
    }

    [Fact]
    public void A_building_larger_than_the_table_takes_its_last_row()
    {
        WaterFor(false, Service(50_000)).Should().Be(new FireWater(400, 4, 0));
    }

    [Fact]
    public void The_building_that_asks_for_most_decides()
    {
        WaterFor(false, Home(200), Service(3_000), Home(300)).Should().Be(new FireWater(140, 2, 0));
    }

    [Fact]
    public void A_building_of_unknown_area_is_counted_and_the_others_decide()
    {
        WaterFor(false, Home(200), Service(null)).Should().Be(new FireWater(50, 1, 1));
        WaterFor(false, Service(null)).Should().Be(new FireWater(null, null, 1));
    }

    [Theory]
    [InlineData(100, 160)]
    [InlineData(101, 120)]
    [InlineData(999, 100)]
    public void The_spacing_follows_the_flow(double flow, double spacing)
    {
        FireWater.SpacingFor(flow, [new(150, 2, 120, 60), new(100, 1, 160, 80), new(300, 5, 100, 50)])!.Value.SpacingMetres.Should().Be(spacing);
    }

    [Fact]
    public void Without_a_table_neither_the_flow_nor_the_spacing_is_known()
    {
        FireWater.Of([Home(200), Service(null)], null).Should().Be(new FireWater(null, null, 1));
        FireWater.SpacingFor(100, []).Should().BeNull();
        FireWater.SpacingFor(null, [Near]).Should().BeNull();
    }

    [Fact]
    public void Hydrants_stand_at_the_spacing_along_a_street()
    {
        var places = Places(Near, [Straight(0, 320)], new PlanePoint(10, 20), new PlanePoint(290, 20));

        places.Hydrants.Should().Equal(new PlanePoint(80, 0), new PlanePoint(240, 0));
        places.LongestDistanceMetres.Should().BeApproximately(70, 1e-6);
    }

    [Fact]
    public void A_plot_too_far_along_the_streets_gets_a_hydrant_before_it_though_one_is_near_in_a_straight_line()
    {
        var places = Places(
            Near, [Straight(0, 160), new Street([new(160, 0), new(160, 40), new(60, 40)], 8)], new PlanePoint(80, -10), new PlanePoint(80, 50));

        places.Hydrants.Should().HaveCount(2).And.Contain(new PlanePoint(80, 40));
        places.LongestDistanceMetres.Should().Be(0);
    }

    [Fact]
    public void A_village_has_at_least_the_number_of_hydrants_the_rule_asks_for()
    {
        Places(Near with { LeastHydrants = 3 }, [Straight(0, 160)], new PlanePoint(10, 10), new PlanePoint(100, 10), new PlanePoint(150, 10))
            .Hydrants.Should().HaveCount(3);
    }

    [Fact]
    public void Streets_that_are_not_joined_each_get_their_hydrants()
    {
        Places(Near, [Straight(0, 50), Straight(0, 50, y: 500)], new PlanePoint(20, 10), new PlanePoint(20, 510))
            .Hydrants.Should().BeEquivalentTo([new PlanePoint(20, 0), new PlanePoint(20, 500)]);
    }

    [Fact]
    public void No_hydrant_stands_on_a_street_too_narrow_for_one_and_its_homes_are_served_from_the_street_it_meets()
    {
        var narrow = new Street([new(100, 0), new(100, 150)], 6);

        var places = Places(Near with { SpacingMetres = 500 }, [Straight(0, 200), narrow], new PlanePoint(110, 60), new PlanePoint(110, 140));

        places.Hydrants.Should().Equal(new PlanePoint(100, 0));
        places.LongestDistanceMetres.Should().BeApproximately(140, 1e-6);
    }

    [Fact]
    public void Where_no_street_is_wide_enough_there_is_no_hydrant_and_the_distance_is_unknown()
    {
        Places(Near, [new Street([new(0, 0), new(200, 0)], 6)], new PlanePoint(20, 10)).Should().BeEquivalentTo(new HydrantPlaces([], null));
    }

    [Fact]
    public void Without_a_plot_on_a_street_the_distance_is_unknown()
    {
        Places(Near, [], new PlanePoint(20, 10)).Should().BeEquivalentTo(new HydrantPlaces([], null));
    }
}
