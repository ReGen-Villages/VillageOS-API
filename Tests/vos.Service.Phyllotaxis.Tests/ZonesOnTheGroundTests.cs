using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.Geometry;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// The site is 1 km square, from 10 to 1010, and the middle block of the village lies round its middle.
public class ZonesOnTheGroundTests
{
    private const double EdgeOfTheWestHalf = 507;
    private static readonly Point Middle = new(510, 510);

    private static ZoneOnTheGround Zone(
        double west = 0, double south = 0, double east = 1020, double north = 1020, double toTheBorder = 0, double toAStreet = 0, params LandUse[] notAllowed) =>
        new(new PlaneShape([new PlanePolygon([new(west, south), new(east, south), new(east, north), new(west, north)], [])]), notAllowed.ToHashSet(), toTheBorder, toAStreet);

    private static VillageGround Site(params ZoneOnTheGround[] zones) => Site(halfSideMetres: 500, zones);

    private static VillageGround Site(double halfSideMetres, params ZoneOnTheGround[] zones) => new(
        StreetFrame.Straight(Middle, 0),
        Grids.Rectangle(Middle.East - halfSideMetres, Middle.North - halfSideMetres, Middle.East + halfSideMetres, Middle.North + halfSideMetres),
        Grids.Build(35, 35, 30, (_, _) => 0)) { Zones = zones };

    private static GroundRectangle Plot(double east, double north, double side = 40) => new(new Point(east, north), side, side, 0);

    private static DrawnVillage Draw(VillageGround site, int homes, FacilitiesWanted? facilities = null) => VillageLayout.Draw(
        site,
        new VillageWanted(
            [new HomesWanted("townhomes", homes, 200, HomesOnAPlot: 1) { BuildingFootprintOnAPlotSquareMetres = 104 }], [], [], Neighbourhoods: 1, Entrances: [])
            { Facilities = facilities },
        DemoAssumptions.Layout);

    [Fact]
    public void A_use_that_a_zone_does_not_allow_has_no_plot_there_and_every_other_use_has()
    {
        var ground = Site(Zone(east: 500, notAllowed: LandUse.Homes));

        ground.Allows(Plot(300, 500), LandUse.Homes).Should().BeFalse();
        ground.Allows(Plot(300, 500), LandUse.Parks).Should().BeTrue();
        ground.Allows(Plot(300, 500)).Should().BeTrue("a street may cross the zone");
        ground.Allows(Plot(700, 500), LandUse.Homes).Should().BeTrue();
    }

    [Fact]
    public void A_plot_that_reaches_into_a_zone_with_one_side_is_judged_by_that_zone()
    {
        var ground = Site(Zone(east: 500, notAllowed: LandUse.Homes));

        ground.Allows(Plot(515, 500), LandUse.Homes).Should().BeFalse();
        ground.Allows(Plot(525, 500), LandUse.Homes).Should().BeTrue();
    }

    // The plot is 40 m wide and the border lies at 10.
    [Theory]
    [InlineData(39, LandUse.Homes, false)]
    [InlineData(41, LandUse.Homes, true)]
    [InlineData(39, LandUse.TechnicalFacilities, false)]
    [InlineData(39, LandUse.Parks, true)]
    public void A_building_keeps_the_distance_of_its_zone_to_the_border_and_a_park_does_not(double east, LandUse use, bool isAllowed)
    {
        Site(Zone(toTheBorder: 10)).Allows(Plot(east, 500), use).Should().Be(isAllowed);
    }

    [Fact]
    public void Each_part_of_the_site_keeps_the_distance_of_its_own_zone()
    {
        var ground = Site(Zone(north: 500, toTheBorder: 10), Zone(south: 500, toTheBorder: 30));

        ground.Allows(Plot(45, 300), LandUse.Homes).Should().BeTrue();
        ground.Allows(Plot(45, 700), LandUse.Homes).Should().BeFalse();
    }

    [Fact]
    public void Where_two_zones_overlap_both_hold()
    {
        var ground = Site(Zone(toTheBorder: 30), Zone(notAllowed: LandUse.Services));

        ground.Allows(Plot(45, 500), LandUse.Homes).Should().BeFalse();
        ground.Allows(Plot(500, 500), LandUse.Services).Should().BeFalse();
        ground.Allows(Plot(500, 500), LandUse.Homes).Should().BeTrue();
    }

    [Fact]
    public void A_plot_on_free_ground_is_judged_by_its_use()
    {
        var free = new FreeGround(Site(Zone(notAllowed: LandUse.FoodProduction)), []);

        free.IsFree(Plot(500, 500), LandUse.FoodProduction).Should().BeFalse();
        free.IsFree(Plot(500, 500), LandUse.TechnicalFacilities).Should().BeTrue();
        free.IsFree(Plot(500, 500)).Should().BeTrue();
    }

    [Fact]
    public void All_homes_stand_in_the_half_of_the_site_that_allows_them()
    {
        var village = Draw(Site(Zone(east: EdgeOfTheWestHalf, notAllowed: LandUse.Homes)), homes: 200);

        village.HomesMissing.Should().BeEmpty();
        village.Homes.SelectMany(home => home.OnTheGround.Corners).Should().OnlyContain(corner => corner.East >= EdgeOfTheWestHalf);
    }

    [Fact]
    public void No_home_is_drawn_where_the_whole_site_does_not_allow_homes()
    {
        var village = Draw(Site(Zone(notAllowed: LandUse.Homes)), homes: 20);

        village.Homes.Should().BeEmpty();
        village.HomesMissing.Should().ContainSingle().Which.Homes.Should().Be(20);
    }

    // The site is 130 m wide, so its homes reach the border where no distance is asked for.
    [Fact]
    public void No_home_is_drawn_nearer_to_the_border_than_the_distance_of_the_zone()
    {
        static double NearestToTheBorder(DrawnVillage village) => village.Homes.SelectMany(home => home.OnTheGround.Corners)
            .Min(corner => Math.Min(65 - Math.Abs(corner.East - Middle.East), 65 - Math.Abs(corner.North - Middle.North)));

        NearestToTheBorder(Draw(Site(halfSideMetres: 65), homes: 1000)).Should().BeLessThan(20);
        NearestToTheBorder(Draw(Site(halfSideMetres: 65, Zone(toTheBorder: 20)), homes: 1000)).Should().BeGreaterThanOrEqualTo(20 - 1e-6);
    }

    // The plot is 10 m wide and 20 m deep, and the home covers 104 m² of it, so 9.6 m are left in front of the home.
    [Theory]
    [InlineData(9, 4)]
    [InlineData(10, 0)]
    public void A_home_takes_a_plot_only_where_it_fits_behind_the_distance_to_the_street(double toAStreet, int homes)
    {
        Draw(Site(Zone(toAStreet: toAStreet)), homes: 4).Homes.Should().HaveCount(homes);
    }

    [Fact]
    public void The_distance_to_the_street_holds_only_in_its_own_zone()
    {
        var village = Draw(Site(Zone(east: EdgeOfTheWestHalf, toAStreet: 10)), homes: 100);

        village.HomesMissing.Should().BeEmpty();
        village.Homes.SelectMany(home => home.OnTheGround.Corners).Should().OnlyContain(corner => corner.East >= EdgeOfTheWestHalf);
    }

    [Fact]
    public void What_stands_round_the_village_keeps_to_the_zones()
    {
        var facilities = new FacilitiesWanted(
            [], 0, [new("wastewater", 900, TechnicalPlace.BesideTheVillage)], [new("dairy", 900)], [new("soil", 3)], Downwind: null,
            new FacilityAssumptions(new(60, 60), new(300, 600, 50, 6), new(10, 40, 0.5)))
        {
            ReservoirsAfterTheVillage = new ReservoirsWanted(Middle, 50, 20, 1, DemoAssumptions.Reservoir),
        };
        var west = Zone(east: EdgeOfTheWestHalf, notAllowed: [LandUse.TechnicalFacilities, LandUse.FoodProduction, LandUse.Reservoirs]);

        var drawn = Draw(Site(west), homes: 20, facilities: facilities).Facilities!;

        drawn.Technical.NotPlaced.Should().BeEmpty();
        drawn.FoodBuildings.NotPlaced.Should().BeEmpty();
        drawn.Greenhouses.NotPlaced.Should().BeEmpty();
        drawn.ReservoirsAfterTheVillage.Should().NotBeEmpty().And.OnlyContain(reservoir => reservoir.Centre.East >= EdgeOfTheWestHalf + 20);
        drawn.Technical.Placed.Select(plot => plot.OnTheGround).Concat(drawn.OnFoodLand).SelectMany(plot => plot.Corners)
            .Should().OnlyContain(corner => corner.East >= EdgeOfTheWestHalf);
    }
}
