using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// The village reaches 100 m from its middle, and a street crosses the site from south to north.
public class FoodPlotsTests
{
    private static readonly Point Middle = new(1500, 1500);
    private static readonly Street NorthSouth = Street.Along([new Point(1500, 20), new Point(1500, 2960)], 10);
    private static readonly GreenhouseAssumptions Demo = new(BayWidthMetres: 32, BayLengthMetres: 96, LandUnderBaysShare: 0.75);

    private static (FreeGround Free, TerrainGrid Grid, VillageDrawnSoFar Village) Site(
        Func<int, int, Ground>? ground = null, IReadOnlyList<Street>? streets = null, Border? border = null)
    {
        streets ??= [NorthSouth];
        var village = new VillageGround(
            StreetFrame.Straight(Middle, 0), border ?? Grids.Rectangle(10, 10, 2970, 2970), Grids.Build(100, 100, 30, (_, _) => 0, ground: ground));
        return (new FreeGround(village, streets.SelectMany(street => street.Pieces)), village.Grid, new VillageDrawnSoFar(Middle, 100, [], streets));
    }

    [Fact]
    public void The_food_buildings_stand_together_near_the_village_at_a_street_or_a_lane()
    {
        var (free, grid, village) = Site();

        var placed = FoodBuildings.Place(free, grid, village, [new("processing", 20_000), new("storage", 5_000)], laneMetres: 8).Placed;

        placed.Select(building => building.Wanted.Building).Should().Equal("processing", "storage");
        placed.Should().OnlyContain(building => Math.Abs(building.OnTheGround.WidthMetres * building.OnTheGround.DepthMetres - building.Wanted.SquareMetres) < 1e-6);
        placed[0].OnTheGround.Middle.DistanceTo(Middle).Should().BeInRange(99.99, 250);
        placed[1].OnTheGround.DistanceTo(placed[0].OnTheGround).Should().BeLessThan(60);
        PlotOverlaps.Count([.. placed.Select(building => building.OnTheGround)]).Should().Be(0);
    }

    [Theory]
    [InlineData(true, WhyNoPlot.NoRoom)]
    [InlineData(false, WhyNoPlot.NoWay)]
    public void A_food_building_without_a_place_is_named_with_the_reason(bool floods, WhyNoPlot because)
    {
        var (free, grid, village) = Site((_, _) => floods ? Ground.Floods : Ground.Buildable, floods ? null : []);
        var storage = new FoodBuildingWanted("storage", 5_000);

        FoodBuildings.Place(free, grid, village, [storage], laneMetres: 8).NotPlaced.Should().Equal(new FoodBuildingMissing(storage, because));
    }

    [Fact]
    public void Greenhouses_stand_outside_the_village_nearest_first_with_the_first_kind_nearest()
    {
        var (free, grid, village) = Site();

        var placed = Greenhouses.Place(free, grid, village, bearingDegrees: 0, [new("soil", 6), new("water", 4)], Demo).Placed;

        placed.Select(bay => bay.Kind).Should().Equal([.. Enumerable.Repeat("soil", 6), .. Enumerable.Repeat("water", 4)]);
        placed.Should().OnlyContain(bay => bay.OnTheGround.WidthMetres == 32 && bay.OnTheGround.DepthMetres == 96);
        var distances = placed.Select(bay => bay.OnTheGround.Middle.DistanceTo(Middle)).ToList();
        distances.Should().BeInAscendingOrder().And.OnlyContain(metres => metres >= 100 && metres < 500);
        PlotOverlaps.Count([.. placed.Select(bay => bay.OnTheGround)]).Should().Be(0);
    }

    // A bay of 32 by 96 m on three quarters of its land has 4,096 square metres.
    [Fact]
    public void The_ground_between_the_bays_is_the_share_of_the_land_that_they_leave()
    {
        var (free, grid, village) = Site(streets: []);

        var bays = Greenhouses.Place(free, grid, village, bearingDegrees: 0, [new("soil", 40)], Demo).Placed.Select(bay => bay.OnTheGround.Middle).ToList();

        double SmallestStep(Func<Point, double> along) =>
            bays.SelectMany(one => bays.Select(other => Math.Abs(along(one) - along(other)))).Where(metres => metres > 0.01).Min();
        (SmallestStep(bay => bay.East) * SmallestStep(bay => bay.North)).Should().BeApproximately(4_096, 0.01);
    }

    [Fact]
    public void Bays_stand_along_the_streets_of_the_village()
    {
        var (free, grid, village) = Site();

        Greenhouses.Place(free, grid, village, bearingDegrees: 30, [new("soil", 3)], Demo).Placed.Should().OnlyContain(bay => bay.OnTheGround.BearingDegrees == 30);
    }

    [Fact]
    public void Bays_that_find_no_ground_are_counted_by_their_kind()
    {
        var (free, grid, village) = Site(border: Grids.Rectangle(1350, 1350, 1650, 1650));

        var placement = Greenhouses.Place(free, grid, village, bearingDegrees: 0, [new("soil", 200), new("water", 5)], Demo);

        placement.NotPlaced.Should().Equal(new GreenhousesWanted("soil", 200 - placement.Placed.Count), new GreenhousesWanted("water", 5));
    }
}
