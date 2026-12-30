using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// Blocks of 100 m with streets of 10 m between them, and streets of 8 m behind the homes. A plot is twice as deep as wide.
public class HomePlotsTests
{
    private static readonly Point Middle = new(510, 510);
    private static readonly Border Site = Grids.Rectangle(10, 10, 1010, 1010);
    private static readonly HomesWanted Apartments = new("apartments", 300, 1200, HomesOnAPlot: 30);
    private static readonly HomesWanted Villas = new("villas", 30, 700, HomesOnAPlot: 1);

    private sealed record Village(VillageGround Ground, IReadOnlyList<ServicePlot> Services, IReadOnlyList<GridStreet> Streets, HomePlacement Homes)
    {
        public IEnumerable<GridStreet> AllStreets => Streets.Concat(Homes.StreetsBehind);
    }

    private static HomesWanted Townhomes(int homes) => new("townhomes", homes, 200, HomesOnAPlot: 1);

    private static Village Build(
        IReadOnlyList<HomesWanted> wanted, int blocks = 1, IReadOnlyList<ServiceWanted>? services = null, Border? border = null,
        Func<int, int, Ground>? ground = null, Func<TerrainGrid, StreetFrame>? frame = null, Func<int, int, double>? height = null,
        double streetInsideBlocks = 10)
    {
        var grid = Grids.Build(35, 35, 30, height ?? ((_, _) => 0), ground: ground);
        var village = new VillageGround(frame?.Invoke(grid) ?? StreetFrame.Straight(Middle, 0), border ?? Site, grid);
        var blockGrid = new BlockGrid(village, 100, 10, 1600, DemoAssumptions.Block);
        var taken = blockGrid.Outward().Take(blocks).ToList();
        var roundTheBlocks = VillageStreets.RoundTheBlocks(village, blockGrid, taken, streetInsideBlocks);
        var placed = ServicePlots.Place(village, blockGrid, taken, [BlockSlot.Middle], roundTheBlocks, services ?? [], streetInsideBlocks, 2).Placed;
        var streets = VillageStreets.WithCrossings(village, blockGrid, taken, roundTheBlocks, placed, streetInsideBlocks);
        var homes = HomePlots.Place(
            village, blockGrid, taken, placed, streets, wanted, streetInsideBlocks, leastStreetMetres: 8, depthToWidthRatio: 2, DemoAssumptions.Home);
        return new Village(village, placed, streets, homes);
    }

    private static bool Fronts(StreetRectangle plot, GridStreet street)
    {
        var strip = street.Strip;
        return street.RunsAlong
            ? (Same(plot.Across, strip.EndAcross) || Same(plot.EndAcross, strip.Across)) && plot.Along >= strip.Along - 1e-6 && plot.EndAlong <= strip.EndAlong + 1e-6
            : (Same(plot.Along, strip.EndAlong) || Same(plot.EndAlong, strip.Along)) && plot.Across >= strip.Across - 1e-6 && plot.EndAcross <= strip.EndAcross + 1e-6;
    }

    private static bool Same(double one, double other) => Math.Abs(one - other) < 1e-6;

    private static void ShouldStandApart(Village village)
    {
        var plots = village.Homes.Placed.Select(home => home.OnTheGround).Concat(village.Services.Select(service => service.OnTheGround)).ToList();
        plots.SelectMany((plot, index) => plots.Skip(index + 1).Where(plot.Overlaps)).Should().BeEmpty();
    }

    [Fact]
    public void Homes_stand_side_by_side_along_a_street()
    {
        Build([Townhomes(4)]).Homes.Placed.Select(home => home.InTheGrid).Should().Equal(
            new StreetRectangle(-50, -50, 20, 10), new StreetRectangle(-50, -40, 20, 10),
            new StreetRectangle(-50, -30, 20, 10), new StreetRectangle(-50, -20, 20, 10));
    }

    // Round the edge: 8 on the side the street behind enters by, 10 on the side opposite and 6 on each of the others.
    // Along the 60 m of the street behind: 6 on one side, and 4 on the side it is entered from.
    [Fact]
    public void A_block_without_services_has_homes_round_its_edge_and_a_second_row_on_a_street_behind_them()
    {
        var village = Build([Townhomes(1000)], blocks: 2);

        village.Homes.Placed.Count(home => home.Block == new BlockSlot(0, -1)).Should().Be(40);
        village.Homes.StreetsBehind.Select(street => street.LengthMetres).Should().Equal(46, 60);
        village.Homes.StreetsBehind.Should().OnlyContain(street => street.WidthMetres == 8);
        village.Homes.StreetsBehind.Sum(street => street.LandSquareMetres).Should().BeApproximately(106 * 8, 1e-6);
    }

    [Fact]
    public void No_street_is_laid_behind_homes_when_none_would_stand_at_it()
    {
        Build([Townhomes(60)], blocks: 2, services: [new("hotel", 10_000, VillageZone.InTheCore, null)]).Homes.StreetsBehind.Should().HaveCount(2);
        Build([Townhomes(20)], blocks: 2, services: [new("hotel", 10_000, VillageZone.InTheCore, null)]).Homes.StreetsBehind.Should().BeEmpty();
    }

    // The border leaves one row of blocks. Homes stand only at the 10 m streets between them, and an apartment plot is 47 m deep there.
    [Fact]
    public void No_street_runs_behind_homes_where_one_stands_across_the_middle_of_the_block()
    {
        var border = Grids.Rectangle(10, Middle.North - 57, 1010, Middle.North + 57);

        var village = Build([Apartments with { Homes = 30_000 }, Townhomes(100)], blocks: 4, border: border, streetInsideBlocks: 6);

        village.Homes.Placed.Should().Contain(home => home.Block == new BlockSlot(0, -1) && home.InTheGrid.Along < 0 && home.InTheGrid.EndAlong > 0);
        var block = new StreetRectangle(-50, -160, 100, 100);
        village.Homes.StreetsBehind.Should().NotContain(street => block.Overlaps(street.Strip));
    }

    [Fact]
    public void Every_home_fronts_a_street_that_is_drawn_also_where_the_border_cuts_the_streets()
    {
        var border = Grids.Rectangle(Middle.East - 200, Middle.North - 55, Middle.East + 135, Middle.North + 200);

        var village = Build([Apartments, Townhomes(200), Villas], blocks: 4, border: border);

        village.Homes.Placed.Should().NotBeEmpty();
        village.Homes.Placed.Should().OnlyContain(home => village.AllStreets.Any(street => Fronts(home.InTheGrid, street)));
        village.Homes.Placed.SelectMany(home => home.OnTheGround.Corners).Should().OnlyContain(corner => border.Holds(corner));
        ShouldStandApart(village);
    }

    [Fact]
    public void A_street_narrower_than_every_home_needs_has_no_homes_at_it()
    {
        var village = Build([Townhomes(1000)], blocks: 9, streetInsideBlocks: 6);

        var narrow = village.Streets.Where(street => street.WidthMetres < 8).ToList();
        narrow.Should().NotBeEmpty();
        village.Homes.Placed.Should().NotBeEmpty();
        village.Homes.Placed.Should().OnlyContain(home => village.AllStreets.Except(narrow).Any(street => Fronts(home.InTheGrid, street)));
    }

    [Fact]
    public void Homes_fill_the_ground_beside_a_service_in_its_block()
    {
        var village = Build([Townhomes(1000)], services: [new("community centre", 4500, VillageZone.InTheCore, null)]);

        village.Homes.Placed.Should().NotBeEmpty();
        ShouldStandApart(village);
    }

    [Fact]
    public void An_apartment_building_is_one_plot_and_the_last_one_holds_the_homes_that_are_left()
    {
        var homes = Build([Apartments with { Homes = 70 }], blocks: 2).Homes;

        homes.Placed.Select(home => home.Homes).Should().Equal(30, 30, 10);
        homes.Placed.Should().OnlyContain(home => Math.Abs(home.InTheGrid.SquareMetres - 1200) < 1e-6);
        homes.Missing.Should().BeEmpty();
    }

    [Fact]
    public void Homes_that_do_not_fit_are_counted_for_each_kind()
    {
        var homes = Build([Apartments with { Homes = 3000 }, Townhomes(1000)]).Homes;

        homes.Missing.Select(missing => missing.Wanted.Kind).Should().Equal("apartments", "townhomes");
        foreach (var missing in homes.Missing)
            (missing.Homes + homes.Placed.Where(home => home.Wanted == missing.Wanted).Sum(home => home.Homes)).Should().Be(missing.Wanted.Homes);
    }

    [Fact]
    public void Kinds_are_mixed_and_denser_ones_stand_nearer_the_middle()
    {
        var homes = Build([Apartments, Townhomes(100), Villas], blocks: 9).Homes;

        homes.Missing.Should().BeEmpty();
        homes.Placed[0].Wanted.Should().Be(Apartments);
        homes.Placed.Where(home => home.Block == BlockSlot.Middle).Select(home => home.Wanted).Distinct().Should().HaveCountGreaterThan(1);
        double FromTheMiddle(HomesWanted kind) => homes.Placed.Where(home => home.Wanted == kind).Average(home => home.InTheGrid.Middle.DistanceTo(new(0, 0)));
        FromTheMiddle(Apartments).Should().BeLessThan(FromTheMiddle(Villas));
    }

    // Column 16 lies 30 m west of the middle.
    [Fact]
    public void No_home_stands_on_ground_kept_clear()
    {
        var village = Build([Townhomes(1000)], blocks: 9, ground: (column, _) => column == 16 ? Ground.Floods : Ground.Buildable);

        village.Homes.Placed.Should().NotBeEmpty();
        village.Homes.Placed.SelectMany(home => home.OnTheGround.Corners.Append(home.OnTheGround.Middle))
            .Should().OnlyContain(point => !village.Ground.Grid.IsKeptClear(point));
    }

    [Fact]
    public void On_bent_streets_homes_keep_their_size_and_do_not_overlap()
    {
        var village = Build(
            [Apartments, Townhomes(100), Villas], blocks: 9, services: [new("community centre", 4500, VillageZone.InTheCore, null)],
            height: (column, row) => 0.1 * column * 30 + 0.02 * row * 30 + 5 * Math.Sin(row / 4.0),
            frame: grid => StreetFrame.AlongContours(grid, Middle, 0, 480, DemoAssumptions.ContourStreet));

        village.Homes.Placed.Should().NotBeEmpty();
        village.Homes.Placed.Should().OnlyContain(home =>
            Math.Abs(home.OnTheGround.WidthMetres * home.OnTheGround.DepthMetres - home.Wanted.PlotSquareMetres) < 1e-6);
        ShouldStandApart(village);
    }

    [Fact]
    public void On_bent_streets_the_middle_of_every_homes_front_lies_at_its_street()
    {
        var village = Build(
            [Apartments, Townhomes(100), Villas], blocks: 9,
            height: (column, row) => 0.1 * column * 30 + 0.02 * row * 30 + 5 * Math.Sin(row / 4.0),
            frame: grid => StreetFrame.AlongContours(grid, Middle, 0, 480, DemoAssumptions.ContourStreet));

        double FromItsStreet(HomePlot home) => new[] { (-0.5, 0.0), (0.5, 0.0), (0.0, -0.5), (0.0, 0.5) }.Min(side =>
        {
            var plot = home.InTheGrid;
            var edge = new StreetPoint(plot.Middle.Along + side.Item1 * plot.LengthAlong, plot.Middle.Across + side.Item2 * plot.LengthAcross);
            var isAtAStreet = village.AllStreets.Any(street => Fronts(plot, street) && street.RunsAlong == (side.Item1 == 0)
                && (street.RunsAlong ? Same(edge.Across, street.Strip.Across) || Same(edge.Across, street.Strip.EndAcross)
                    : Same(edge.Along, street.Strip.Along) || Same(edge.Along, street.Strip.EndAlong)));
            return isAtAStreet ? village.Ground.Frame.ToGround(edge).DistanceTo(home.OnTheGround.At(side.Item1, side.Item2)) : double.MaxValue;
        });

        village.Homes.Placed.Should().NotBeEmpty();
        village.Homes.Placed.Max(FromItsStreet).Should().BeLessThan(0.01);
    }

    [Fact]
    public void The_same_village_is_drawn_twice()
    {
        HomePlacement Drawn() => Build([Apartments, Townhomes(100), Villas], blocks: 9).Homes;

        Drawn().Placed.Should().Equal(Drawn().Placed);
    }
}
