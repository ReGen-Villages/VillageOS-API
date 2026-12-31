using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// The site is 1,000 m wide and its village stands in the middle, with one entrance in the south and one in the north.
public class VillageFacilitiesTests
{
    private static readonly Point Middle = new(510, 510);
    private static readonly VillageGround Site = new(
        StreetFrame.Straight(Middle, 0), Grids.Rectangle(10, 10, 1010, 1010), Grids.Build(35, 35, 30, (_, _) => 0));

    private static readonly FacilitiesWanted Facilities = new(
        HubsAtEntrances: [1], HubSquareMetresEach: 2_000,
        [new("digester", 1_000, TechnicalPlace.Downwind), new("water treatment", 1_500, TechnicalPlace.BesideTheVillage)],
        [new("processing", 3_000)], [new("soil", 5)], Downwind: new Point(Middle.East + 1_000, Middle.North),
        new FacilityAssumptions(
            new HubAssumptions(FarthestFromItsEntranceMetres: 320, LongestSideMetres: 130),
            new TechnicalAssumptions(FarthestFromTheVillageMetres: 900, LowestOrHighestWithinMetres: 400, FromHomesMetres: 100, LaneMetres: 8),
            new GreenhouseAssumptions(BayWidthMetres: 32, BayLengthMetres: 96, LandUnderBaysShare: 0.75)));

    private static DrawnVillage Draw(FacilitiesWanted? facilities, params KeepClear[] reservoirs)
    {
        var park = new ServiceWanted("park", 4_000, VillageZone.OutsideTheCore, null);
        var wanted = new VillageWanted(
            [new HomesWanted("townhomes", 100, 200, HomesOnAPlot: 1)], [], [new BesideWanted(park, null)], Neighbourhoods: 1,
            Entrances: [new Point(455, 20), new Point(565, 1000)]) { Facilities = facilities };
        return VillageLayout.Draw(Site with { Reservoirs = reservoirs }, wanted, DemoAssumptions.Layout);
    }

    private static List<GroundRectangle> PlotsOf(DrawnFacilities drawn) =>
    [
        .. drawn.Hubs.Placed.Select(hub => hub.OnTheGround), .. drawn.Technical.Placed.Select(plot => plot.OnTheGround),
        .. drawn.FoodBuildings.Placed.Select(building => building.OnTheGround), .. drawn.Greenhouses.Placed.Select(bay => bay.OnTheGround),
        .. drawn.Lanes.SelectMany(lane => lane.Pieces),
    ];

    [Fact]
    public void Everything_wanted_is_drawn_and_shares_no_ground()
    {
        var village = Draw(Facilities);

        var drawn = village.Facilities!;
        drawn.Hubs.Placed.Should().ContainSingle();
        drawn.Technical.Placed.Should().HaveCount(2);
        drawn.FoodBuildings.Placed.Should().ContainSingle();
        drawn.Greenhouses.Placed.Should().HaveCount(5);
        village.Services.Should().ContainSingle();
        PlotOverlaps.Count(
            [.. village.Homes.Select(home => home.OnTheGround), .. village.Services.Select(service => service.OnTheGround), .. PlotsOf(drawn)]).Should().Be(0);
    }

    [Fact]
    public void The_ground_that_is_taken_holds_every_plot_every_street_and_every_lane()
    {
        var village = Draw(Facilities);

        HashSet<GroundRectangle> expected =
        [
            .. village.Homes.Select(home => home.OnTheGround), .. village.Services.Select(service => service.OnTheGround),
            .. PlotsOf(village.Facilities!), .. village.Streets.Except(village.Facilities!.Lanes).SelectMany(street => street.Pieces),
        ];
        expected.SetEquals(village.PlotsAndStreets).Should().BeTrue();
    }

    [Fact]
    public void Nothing_reaches_into_a_block()
    {
        var village = Draw(Facilities);

        var blocks = village.Blocks.Select(block => new GroundRectangle(
            new Point(block.Outline.Average(corner => corner.East), block.Outline.Average(corner => corner.North)), village.BlockSideMetres, village.BlockSideMetres, 0));
        blocks.SelectMany(block => PlotsOf(village.Facilities!).Where(block.Overlaps)).Should().BeEmpty();
    }

    [Fact]
    public void A_hub_stands_near_the_entrance_it_is_wanted_at()
    {
        var hub = Draw(Facilities).Facilities!.Hubs.Placed.Single();

        hub.Entrance.Should().Be(1);
        hub.OnTheGround.Middle.DistanceTo(new Point(565, 1000)).Should().BeLessThan(320);
    }

    [Fact]
    public void What_would_stand_at_a_reservoir_stands_elsewhere()
    {
        var plant = Draw(Facilities).Facilities!.Technical.Placed.Single(plot => plot.Wanted.Facility == "digester").OnTheGround;

        var village = Draw(Facilities, new KeepClear(plant.Middle, 20));

        PlotsOf(village.Facilities!).Where(plot => plot.DistanceTo(plant.Middle) < 20).Should().BeEmpty();
        village.Facilities!.Technical.Placed.Should().HaveCount(2);
    }

    [Fact]
    public void A_lane_is_one_of_the_villages_streets()
    {
        var village = Draw(Facilities);

        village.Facilities!.Lanes.Should().NotBeEmpty().And.BeSubsetOf(village.Streets);
    }

    [Fact]
    public void The_village_itself_is_the_same_with_and_without_them()
    {
        var (with, without) = (Draw(Facilities), Draw(null));

        without.Facilities.Should().BeNull();
        with.Homes.Should().Equal(without.Homes);
        with.Blocks.Select(block => block.Slot).Should().Equal(without.Blocks.Select(block => block.Slot));
    }
}
