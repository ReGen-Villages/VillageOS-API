using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// Blocks of 100 m, 10 m apart, each cut into quarters of 45 m by streets of 10 m that cross in its middle. A plot is twice as deep as wide where it can be.
public class ServicePlotsTests
{
    private static readonly Point Middle = new(510, 510);
    private static readonly Border Site = Grids.Rectangle(10, 10, 1010, 1010);

    private static ServicePlacement Place(
        IReadOnlyList<ServiceWanted> wanted, int blocks = 9, int neighbourhoods = 1, Func<int, int, Ground>? ground = null,
        Func<TerrainGrid, StreetFrame>? frame = null, Func<int, int, double>? height = null)
    {
        var grid = Grids.Build(35, 35, 30, height ?? ((_, _) => 0), ground: ground);
        var village = new VillageGround(frame?.Invoke(grid) ?? StreetFrame.Straight(Middle, 0), Site, grid);
        var blockGrid = new BlockGrid(village, 100, 10, 1600, DemoAssumptions.Block);
        var taken = blockGrid.Outward().Take(blocks).ToList();
        return ServicePlots.Place(
            village, blockGrid, taken, blockGrid.NeighbourhoodsOf(taken, neighbourhoods).Centres, VillageStreets.RoundTheBlocks(village, blockGrid, taken, 10),
            wanted, streetInsideBlocksMetres: 10, depthToWidthRatio: 2);
    }

    private static ServiceWanted Core(string service, double squareMetres) => new(service, squareMetres, VillageZone.InTheCore, null);

    private static double[] SidesOf(ServicePlot plot) => [.. new[] { plot.InTheGrid.LengthAlong, plot.InTheGrid.LengthAcross }.Order()];

    [Fact]
    public void A_community_centre_too_large_for_a_quarter_keeps_its_full_size_and_gets_half_a_block()
    {
        var plot = Place([Core("community centre", 4500)]).Placed.Should().ContainSingle().Subject;

        plot.Block.Should().Be(BlockSlot.Middle);
        SidesOf(plot).Should().Equal(45, 100);
        (plot.OnTheGround.WidthMetres * plot.OnTheGround.DepthMetres).Should().BeApproximately(4500, 1e-9);
    }

    [Fact]
    public void A_service_that_fits_a_quarter_stands_in_one()
    {
        var plot = Place([Core("school", 800)]).Placed.Should().ContainSingle().Subject;

        SidesOf(plot).Should().Equal(20, 40);
        plot.InTheGrid.Should().Be(new StreetRectangle(-50, -50, 20, 40));
    }

    [Fact]
    public void A_quarter_is_filled_before_half_a_block_is_taken()
    {
        SidesOf(Place([Core("square", 2025)]).Placed[0]).Should().Equal(45, 45);
        SidesOf(Place([Core("square", 2070)]).Placed[0]).Should().Equal(45, 46);
    }

    [Fact]
    public void A_service_as_large_as_a_block_gets_it_and_a_larger_one_is_not_placed()
    {
        SidesOf(Place([Core("hotel", 10_000)]).Placed[0]).Should().Equal(100, 100);

        var tooLarge = Core("hotel", 10_100);
        var placement = Place([tooLarge]);
        placement.Placed.Should().BeEmpty();
        placement.NotPlaced.Should().Equal(tooLarge);
    }

    [Fact]
    public void Small_services_share_a_quarter()
    {
        var plots = Place([Core("daycare", 800), Core("library", 800)]).Placed;

        plots.Select(plot => plot.InTheGrid).Should().Equal(new StreetRectangle(-50, -50, 20, 40), new StreetRectangle(-30, -50, 20, 40));
    }

    [Fact]
    public void Half_a_block_is_taken_from_quarters_nothing_stands_in_and_its_rest_stays_free_for_others()
    {
        var plots = Place([Core("daycare", 800), Core("place of worship", 2700), Core("square", 1800)]).Placed;

        plots.Should().OnlyContain(plot => plot.Block == BlockSlot.Middle);
        SidesOf(plots[1]).Should().Equal(45, 60);
        plots[0].OnTheGround.Overlaps(plots[1].OnTheGround).Should().BeFalse();
        plots[2].InTheGrid.LengthAcross.Should().Be(45);
        plots[2].InTheGrid.LengthAlong.Should().Be(40);
    }

    [Fact]
    public void Every_service_touches_a_street()
    {
        var plots = Place([.. Enumerable.Range(1, 12).Select(number => Core($"shop {number}", 200))]).Placed;

        double[] streetsAt = [-50, -5, 5, 50];
        plots.Should().HaveCount(12);
        plots.Select(plot => plot.InTheGrid).Should().OnlyContain(plot =>
            streetsAt.Contains(plot.Along) || streetsAt.Contains(plot.Along + plot.LengthAlong)
            || streetsAt.Contains(plot.Across) || streetsAt.Contains(plot.Across + plot.LengthAcross));
    }

    [Fact]
    public void A_service_beside_the_core_keeps_out_of_the_middle_block_while_another_has_room()
    {
        var school = new ServiceWanted("school", 800, VillageZone.BesideTheCore, null);

        Place([school]).Placed[0].Block.Should().Be(new BlockSlot(0, -1));
        Place([school], blocks: 1).Placed[0].Block.Should().Be(BlockSlot.Middle);
    }

    [Fact]
    public void Services_outside_the_core_take_the_farthest_blocks_first_and_the_middle_one_last()
    {
        var wanted = Enumerable.Range(1, 9).Select(number => new ServiceWanted($"{number}", 10_000, VillageZone.OutsideTheCore, null)).ToList();

        Place(wanted).Placed.Select(plot => plot.Block.StepsSquared).Should().Equal(2, 2, 2, 2, 1, 1, 1, 1, 0);
    }

    [Fact]
    public void A_service_of_a_neighbourhood_stands_in_the_block_at_its_centre()
    {
        var plots = Place(
            [new("market", 697, VillageZone.InTheCore, 1), new("market", 697, VillageZone.InTheCore, 2)], neighbourhoods: 2).Placed;

        plots.Select(plot => plot.Block).Should().Equal(BlockSlot.Middle, new BlockSlot(-1, -1));
    }

    // Column 16 lies 30 m west of the middle: under both western quarters of the middle block.
    [Fact]
    public void A_service_keeps_off_ground_kept_clear()
    {
        var plot = Place([Core("square", 1800)], ground: (column, _) => column == 16 ? Ground.Floods : Ground.Buildable).Placed[0];

        plot.Block.Should().Be(BlockSlot.Middle);
        plot.InTheGrid.Across.Should().BeGreaterThanOrEqualTo(5);
    }

    [Fact]
    public void On_bent_streets_services_keep_their_size_and_do_not_overlap()
    {
        var wanted = new double[] { 4500, 2640, 1800, 800, 800, 1200, 697, 697, 500, 200, 200, 4000 }.Select((size, number) => Core($"{number}", size)).ToList();

        var placement = Place(
            wanted, height: (column, row) => 0.1 * column * 30 + 0.02 * row * 30 + 5 * Math.Sin(row / 4.0),
            frame: grid => StreetFrame.AlongContours(grid, Middle, 0, 480, DemoAssumptions.ContourStreet));

        placement.NotPlaced.Should().BeEmpty();
        placement.Placed.Should().OnlyContain(plot =>
            Math.Abs(plot.OnTheGround.WidthMetres * plot.OnTheGround.DepthMetres - plot.Wanted.SquareMetres) < 1e-6);
        var plots = placement.Placed.Select(plot => plot.OnTheGround).ToList();
        plots.SelectMany((plot, index) => plots.Skip(index + 1).Where(plot.Overlaps)).Should().BeEmpty();
        plots.SelectMany(plot => plot.Corners).Should().OnlyContain(corner => Site.Holds(corner));
    }
}
