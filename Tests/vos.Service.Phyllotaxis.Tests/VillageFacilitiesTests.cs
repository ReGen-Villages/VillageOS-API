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

    private static FacilitiesWanted WithReservoirsAfterTheVillage(double builtRadiusMetres) =>
        Facilities with { ReservoirsAfterTheVillage = new(Middle, builtRadiusMetres, RadiusMetres: 40, Held: 2, DemoAssumptions.Reservoir) };

    private static DrawnVillage Draw(FacilitiesWanted? facilities, params KeepClear[] reservoirs) => DrawOn(Site, facilities, reservoirs);

    private static DrawnVillage DrawOn(VillageGround site, FacilitiesWanted? facilities, params KeepClear[] reservoirs)
    {
        var park = new ServiceWanted("park", 4_000, VillageZone.OutsideTheCore, null);
        var wanted = new VillageWanted(
            [new HomesWanted("townhomes", 100, 200, HomesOnAPlot: 1)], [], [new BesideWanted(park, null)], Neighbourhoods: 1,
            Entrances: [new Point(455, 20), new Point(565, 1000)]) { Facilities = facilities };
        return VillageLayout.Draw(site with { Reservoirs = reservoirs }, wanted, DemoAssumptions.Layout);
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

        BlocksOf(village).SelectMany(block => PlotsOf(village.Facilities!).Where(block.Overlaps)).Should().BeEmpty();
    }

    private static List<GroundRectangle> BlocksOf(DrawnVillage village) =>
    [
        .. village.Blocks.Select(block => new GroundRectangle(
            new Point(block.Outline.Average(corner => corner.East), block.Outline.Average(corner => corner.North)), village.BlockSideMetres, village.BlockSideMetres, 0)),
    ];

    // Small places to keep clear stand 70 m apart on both sides of a strip as wide as one block. No block fits between them, and a plot of 50 m does.
    private static DrawnVillage DrawALongVillage(FacilitiesWanted facilities)
    {
        var keptClear = from side in new[] { -1, 1 }
                        from column in Enumerable.Range(0, 7)
                        from row in Enumerable.Range(-8, 16)
                        select new KeepClear(new Point(Middle.East + side * (75 + 70 * column), Middle.North + 35 + 70 * row), 10);
        var wanted = new VillageWanted([new HomesWanted("townhomes", 160, 200, HomesOnAPlot: 1)], [], [], Neighbourhoods: 1, Entrances: []) { Facilities = facilities };
        var village = VillageLayout.Draw(Site with { Reservoirs = [.. keptClear] }, wanted, DemoAssumptions.Layout);

        village.Blocks.Should().HaveCountGreaterThan(3).And.OnlyContain(block => block.Slot.Across == 0);
        return village;
    }

    private static double FarthestCornerFromTheMiddle(DrawnVillage village) => BlocksOf(village).SelectMany(block => block.Corners).Max(Middle.DistanceTo);

    [Fact]
    public void Bug10879_Plants_stand_on_the_free_ground_beside_a_long_village()
    {
        var plants = Enumerable.Range(1, 6).Select(number => new TechnicalWanted($"plant {number}", 1_500, TechnicalPlace.BesideTheVillage));

        var village = DrawALongVillage(Facilities with { HubsAtEntrances = [], Technical = [.. plants], FoodBuildings = [], Greenhouses = [] });

        var middles = village.Facilities!.Technical.Placed.Select(plot => plot.OnTheGround.Middle).ToList();
        middles.Should().HaveCount(6).And.OnlyContain(middle => BlocksOf(village).Min(block => block.DistanceTo(middle)) < 80);
        middles.Should().Contain(middle => middle.DistanceTo(Middle) < FarthestCornerFromTheMiddle(village));
    }

    [Fact]
    public void Bug10879_A_plant_that_smells_stands_downwind_beside_a_long_village_and_keeps_its_distance_from_every_home()
    {
        var digester = new TechnicalWanted("digester", 1_000, TechnicalPlace.Downwind);
        var downwind = new Point(Middle.East + 250, Middle.North);

        var village = DrawALongVillage(Facilities with
        {
            HubsAtEntrances = [], Technical = [digester], FoodBuildings = [], Greenhouses = [], Downwind = downwind,
        });

        var plot = village.Facilities!.Technical.Placed.Should().ContainSingle().Subject.OnTheGround;
        plot.Middle.DistanceTo(downwind).Should().BeLessThan(30);
        downwind.DistanceTo(Middle).Should().BeLessThan(FarthestCornerFromTheMiddle(village) - 30);
        village.Homes.Should().OnlyContain(home => home.OnTheGround.DistanceTo(plot) >= 100);
    }

    [Fact]
    public void Bug10879_Greenhouses_stand_on_the_free_ground_beside_a_long_village()
    {
        var village = DrawALongVillage(Facilities with { HubsAtEntrances = [], Technical = [], FoodBuildings = [], Greenhouses = [new("soil", 40)] });

        village.Facilities!.Greenhouses.Placed.Should().Contain(bay => bay.OnTheGround.Middle.DistanceTo(Middle) < FarthestCornerFromTheMiddle(village));
        BlocksOf(village).SelectMany(block => PlotsOf(village.Facilities!).Where(block.Overlaps)).Should().BeEmpty();
    }

    private static FacilitiesWanted WithTwelvePlants => Facilities with
    {
        Technical = [.. Enumerable.Range(1, 12).Select(number => new TechnicalWanted($"plant {number}", 1_500, TechnicalPlace.BesideTheVillage))],
    };

    [Fact]
    public void Bug10879_The_parks_beside_the_village_stand_where_they_would_without_any_plants()
    {
        var withoutPlants = Draw(Facilities with { Technical = [] });

        var village = Draw(WithTwelvePlants);

        withoutPlants.Services.Should().ContainSingle();
        village.Services.Should().Equal(withoutPlants.Services);
        village.Facilities!.Technical.Placed.Should().HaveCount(12);
        PlotOverlaps.Count(
            [.. village.Homes.Select(home => home.OnTheGround), .. village.Services.Select(service => service.OnTheGround), .. PlotsOf(village.Facilities!)]).Should().Be(0);
    }

    [Fact]
    public void With_the_plants_first_a_plant_takes_the_ground_the_park_would_have()
    {
        var parkWithoutPlants = Draw(Facilities with { Technical = [] }).Services.Should().ContainSingle().Subject.OnTheGround;

        var village = Draw(WithTwelvePlants with { PlantsBeforeParks = true });

        village.Facilities!.Technical.Placed.Should().HaveCount(12).And.Contain(plant => plant.OnTheGround.Overlaps(parkWithoutPlants));
        PlotOverlaps.Count([.. village.Services.Select(service => service.OnTheGround), .. PlotsOf(village.Facilities!)]).Should().Be(0);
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
    public void Without_the_wish_no_reservoir_is_placed_with_the_village()
    {
        Draw(Facilities).Facilities!.ReservoirsAfterTheVillage.Should().BeNull();
    }

    private static VillageGround SiteLowestAt(Point lowest) =>
        Site with { Grid = Grids.Build(35, 35, 30, (column, row) => 0.01 * new Point(30 * column, 30 * row).DistanceTo(lowest)) };

    // So many bays that they surround the village, and a reservoir near it has to take the ground of some.
    private static readonly IReadOnlyList<GreenhousesWanted> GreenhousesAllRound = [new("soil", 60)];

    [Fact]
    public void Reservoirs_placed_after_the_village_take_ground_before_the_greenhouses_and_keep_their_distance_from_everything_drawn()
    {
        var site = SiteLowestAt(new Point(Middle.East - 250, Middle.North));
        var before = DrawOn(site, Facilities with { Greenhouses = GreenhousesAllRound });

        var village = DrawOn(site, WithReservoirsAfterTheVillage(builtRadiusMetres: 0) with { Greenhouses = GreenhousesAllRound });

        var reservoirs = village.Facilities!.ReservoirsAfterTheVillage!;
        reservoirs.Should().HaveCount(3);
        before.Facilities!.Greenhouses.Placed.Should().Contain(greenhouse => greenhouse.OnTheGround.DistanceTo(reservoirs[0].Centre) < 70);
        village.Facilities.Greenhouses.Placed.Should().HaveCount(60);
        reservoirs.Take(2).SelectMany(reservoir => village.PlotsAndStreets.Where(piece => piece.DistanceTo(reservoir.Centre) < 70)).Should().BeEmpty();
        village.Homes.Should().Equal(before.Homes);
        village.Facilities.Hubs.Placed.Should().Equal(before.Facilities.Hubs.Placed);
        village.Facilities.Technical.Placed.Select(plot => plot.OnTheGround).Should().Equal(before.Facilities.Technical.Placed.Select(plot => plot.OnTheGround));
    }

    [Fact]
    public void Places_that_no_reservoir_stands_on_take_no_ground_from_the_greenhouses()
    {
        var site = SiteLowestAt(new Point(Middle.East - 250, Middle.North));
        var spareOnly = WithReservoirsAfterTheVillage(builtRadiusMetres: 0) with { Greenhouses = GreenhousesAllRound };
        spareOnly = spareOnly with { ReservoirsAfterTheVillage = spareOnly.ReservoirsAfterTheVillage! with { Held = 0 } };

        var drawn = DrawOn(site, spareOnly).Facilities!;

        drawn.ReservoirsAfterTheVillage.Should().HaveCount(3);
        drawn.Greenhouses.Placed.Should().Equal(DrawOn(site, Facilities with { Greenhouses = GreenhousesAllRound }).Facilities!.Greenhouses.Placed);
    }

    [Fact]
    public void Reservoirs_placed_after_the_village_stand_outside_the_built_circle_where_there_is_room()
    {
        var site = SiteLowestAt(new Point(Middle.East - 250, Middle.North));
        IReadOnlyList<ReservoirPlace> PlacesWith(double builtRadiusMetres) =>
            DrawOn(site, WithReservoirsAfterTheVillage(builtRadiusMetres)).Facilities!.ReservoirsAfterTheVillage!;

        PlacesWith(builtRadiusMetres: 0)[0].Centre.DistanceTo(Middle).Should().BeLessThan(350 + 70);
        PlacesWith(builtRadiusMetres: 350).Should().HaveCount(3).And.OnlyContain(reservoir => reservoir.Centre.DistanceTo(Middle) > 350 + 70);
    }

    [Fact]
    public void Where_the_built_circle_covers_the_site_they_stand_on_ground_inside_it_that_the_village_left_free()
    {
        var village = Draw(WithReservoirsAfterTheVillage(builtRadiusMetres: 900));

        var reservoirs = village.Facilities!.ReservoirsAfterTheVillage!;
        reservoirs.Should().HaveCount(3);
        reservoirs.Take(2).SelectMany(reservoir => village.PlotsAndStreets.Where(piece => piece.DistanceTo(reservoir.Centre) < 70)).Should().BeEmpty();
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
