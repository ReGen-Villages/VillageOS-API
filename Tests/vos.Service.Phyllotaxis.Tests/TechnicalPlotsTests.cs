using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// The village is one block of 200 by 200 m, where two streets cross that run from border to border.
public class TechnicalPlotsTests
{
    private static readonly Point Middle = new(1500, 1500);
    private static readonly GroundRectangle Block = new(Middle, 200, 200, 0);
    private static readonly TechnicalAssumptions Demo = new(
        FarthestFromTheVillageMetres: 900, LowestOrHighestWithinMetres: 400, FromHomesMetres: 300, LaneMetres: 8);
    private static readonly IReadOnlyList<GroundRectangle> Homes = [new(new Point(1550, 1550), 60, 60, 0), new(new Point(1450, 1450), 60, 60, 0)];
    private static readonly IReadOnlyList<Street> Crossing =
        [Street.Along([new Point(1500, 20), new Point(1500, 2960)], 10), Street.Along([new Point(20, 1500), new Point(2960, 1500)], 10)];

    private static TechnicalPlacement Place(
        IReadOnlyList<TechnicalWanted> wanted, Point? downwind = null, Func<int, int, double>? height = null, Func<int, int, Ground>? ground = null,
        IReadOnlyList<Street>? streets = null, GroundRectangle? block = null)
    {
        streets ??= Crossing;
        block ??= Block;
        var village = new VillageGround(
            StreetFrame.Straight(Middle, 0), Grids.Rectangle(10, 10, 2970, 2970), Grids.Build(100, 100, 30, height ?? ((_, _) => 0), ground: ground));
        var free = new FreeGround(village, [.. Homes, block, .. streets.SelectMany(street => street.Pieces)]);
        return TechnicalPlots.Place(free, village, new VillageDrawnSoFar(Middle, [block], Homes, streets), wanted, downwind, Demo);
    }

    private static TechnicalWanted Wanted(TechnicalPlace place, double squareMetres = 2_000, string facility = "facility") => new(facility, squareMetres, place);

    [Fact]
    public void A_plant_stands_at_the_edge_of_the_village_at_its_full_size()
    {
        var plot = Place([Wanted(TechnicalPlace.BesideTheVillage)]).Placed.Should().ContainSingle().Subject.OnTheGround;

        Block.DistanceTo(plot.Middle).Should().BeInRange(0, 40);
        (plot.WidthMetres * plot.DepthMetres).Should().BeApproximately(2_000, 1e-6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(75)]
    public void The_long_side_of_a_plot_runs_along_the_side_of_the_nearest_block(double bearing)
    {
        var block = Block with { BearingDegrees = bearing };

        var plot = Place([Wanted(TechnicalPlace.BesideTheVillage)], block: block).Placed.Should().ContainSingle().Subject.OnTheGround;

        plot.WidthMetres.Should().BeGreaterThan(plot.DepthMetres);
        ((plot.BearingDegrees - bearing) % 90).Should().BeApproximately(0, 1e-9);
        double MetresFromTheSide(double alongTheWidth, double alongTheDepth) =>
            Math.Min(block.DistanceTo(plot.At(alongTheWidth, alongTheDepth)), block.DistanceTo(plot.At(-alongTheWidth, -alongTheDepth)));
        MetresFromTheSide(0, 0.5).Should().BeLessThan(MetresFromTheSide(0.5, 0));
    }

    // The ground rises to the east, and the block is 1,400 m long from south to north and 100 m wide.
    [Fact]
    public void How_far_a_plot_may_stand_from_the_village_counts_from_the_nearest_block()
    {
        var placed = Place(
            [Wanted(TechnicalPlace.LowestGround), Wanted(TechnicalPlace.HighestGround)], height: (column, _) => column,
            block: new GroundRectangle(Middle, 1400, 100, 0)).Placed;

        placed.Select(plot => plot.OnTheGround.Middle.East).Should().SatisfyRespectively(
            basin => basin.Should().BeInRange(1050, 1150), mesh => mesh.Should().BeInRange(1850, 1950));
    }

    [Theory]
    [InlineData(1000, 0)]
    [InlineData(0, -1000)]
    [InlineData(200, 0)]
    [InlineData(0, -200)]
    public void A_plant_that_smells_stands_downwind_and_clear_of_every_home(double east, double north)
    {
        var plot = Place([Wanted(TechnicalPlace.Downwind)], new Point(Middle.East + east, Middle.North + north)).Placed.Should().ContainSingle().Subject.OnTheGround;

        ((plot.Middle.East - Middle.East) * east + (plot.Middle.North - Middle.North) * north).Should().BePositive();
        Homes.Should().OnlyContain(home => home.DistanceTo(plot) >= 300);
    }

    [Fact]
    public void Without_a_known_wind_a_plant_that_smells_has_no_place()
    {
        var wanted = Wanted(TechnicalPlace.Downwind);

        Place([wanted]).NotPlaced.Should().Equal(new TechnicalPlotMissing(wanted, WhyNoPlot.WindNotKnown));
    }

    // The ground rises to the east.
    [Fact]
    public void The_basin_takes_the_lowest_ground_and_the_fog_mesh_the_highest_within_their_distance()
    {
        var placed = Place([Wanted(TechnicalPlace.LowestGround), Wanted(TechnicalPlace.HighestGround)], height: (column, _) => column).Placed;

        placed.Select(plot => plot.OnTheGround.Middle.East).Should().SatisfyRespectively(
            basin => basin.Should().BeInRange(1000, 1100), mesh => mesh.Should().BeInRange(1900, 2000));
    }

    [Fact]
    public void Only_the_basin_stands_on_ground_that_floods()
    {
        var plant = Wanted(TechnicalPlace.BesideTheVillage);

        var placement = Place([Wanted(TechnicalPlace.LowestGround), plant], ground: (_, _) => Ground.Floods);

        placement.Placed.Should().ContainSingle().Which.Wanted.Place.Should().Be(TechnicalPlace.LowestGround);
        placement.NotPlaced.Should().Equal(new TechnicalPlotMissing(plant, WhyNoPlot.NoRoom));
    }

    [Fact]
    public void A_plant_that_no_street_or_lane_reaches_is_not_placed()
    {
        var wanted = Wanted(TechnicalPlace.BesideTheVillage);

        Place([wanted], streets: []).NotPlaced.Should().Equal(new TechnicalPlotMissing(wanted, WhyNoPlot.NoWay));
    }

    [Fact]
    public void Plants_and_their_lanes_do_not_overlap()
    {
        var wanted = Enumerable.Range(0, 8).Select(number => Wanted(TechnicalPlace.BesideTheVillage, 1_000 + 500 * number, $"facility {number}")).ToList();

        var placed = Place(wanted).Placed;

        placed.Should().HaveCount(8);
        placed.Should().Contain(plot => plot.Lane != null);
        PlotOverlaps.Count(
            [.. Homes, .. placed.Select(plot => plot.OnTheGround), .. placed.Select(plot => plot.Lane).OfType<Street>().SelectMany(lane => lane.Pieces)]).Should().Be(0);
    }

    [Theory]
    [InlineData(100, 0, 40)]
    [InlineData(90, 100, 50)]
    [InlineData(30, 30, 0)]
    public void The_distance_between_two_plots_is_that_of_their_nearest_points(double east, double north, double expected)
    {
        var plot = new GroundRectangle(new Point(0, 0), 60, 60, 0);

        plot.DistanceTo(plot with { Middle = new Point(east, north) }).Should().BeApproximately(expected, 1e-9);
    }
}
