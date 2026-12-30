using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// Blocks of 100 m. Streets inside a block and round the village are 10 m wide.
public class VillageStreetsTests
{
    private static readonly Point Middle = new(510, 510);
    private static readonly Border Site = Grids.Rectangle(10, 10, 1010, 1010);

    private static (VillageGround Ground, BlockGrid Blocks, IReadOnlyList<Block> Taken) Village(int blocks, double streetBetweenBlocks = 10, Border? border = null)
    {
        var ground = new VillageGround(StreetFrame.Straight(Middle, 0), border ?? Site, Grids.Build(35, 35, 30, (_, _) => 0));
        var blockGrid = new BlockGrid(ground, 100, streetBetweenBlocks, 1600, DemoAssumptions.Block);
        return (ground, blockGrid, blockGrid.Outward().Take(blocks).ToList());
    }

    private static IReadOnlyList<GridStreet> Streets(int blocks, double streetBetweenBlocks = 10, Border? border = null, params ServiceWanted[] services)
    {
        var (ground, blockGrid, taken) = Village(blocks, streetBetweenBlocks, border);
        var roundTheBlocks = VillageStreets.RoundTheBlocks(ground, blockGrid, taken, streetInsideBlocksMetres: 10);
        var placed = ServicePlots.Place(ground, blockGrid, taken, [BlockSlot.Middle], roundTheBlocks, services, 10, 2).Placed;
        return VillageStreets.WithCrossings(ground, blockGrid, taken, roundTheBlocks, placed, streetInsideBlocksMetres: 10);
    }

    private static IEnumerable<GridStreet> Inside(IEnumerable<GridStreet> streets, double along, double across) =>
        streets.Where(street =>
            street.Strip.Along >= along - 50 && street.Strip.EndAlong <= along + 50 && street.Strip.Across >= across - 50 && street.Strip.EndAcross <= across + 50);

    [Fact]
    public void One_block_has_a_street_on_each_side_and_two_that_cross_in_its_middle()
    {
        var streets = Streets(1);

        streets.Should().HaveCount(6);
        streets.Should().OnlyContain(street => street.WidthMetres == 10);
        Inside(streets, 0, 0).Select(street => street.LengthMetres).Should().Equal(100, 100);
        streets.Sum(street => street.LandSquareMetres).Should().BeApproximately(120 * 120 - 100 * 100 + 1900, 1e-6);
    }

    [Fact]
    public void Streets_run_on_past_several_blocks_and_their_crossings_are_counted_once()
    {
        var streets = Streets(9);

        streets.Should().HaveCount(10);
        streets.Count(street => Math.Abs(street.LengthMetres - 340) < 1e-6).Should().Be(8);
        streets.Sum(street => street.LandSquareMetres).Should().BeApproximately(340 * 340 - 9 * 100 * 100 + 1900, 1e-6);
    }

    [Fact]
    public void A_street_between_the_blocks_of_a_village_with_neighbourhoods_is_wider_than_the_others()
    {
        var streets = Streets(2, streetBetweenBlocks: 15);

        streets.Should().ContainSingle(street => street.WidthMetres == 15).Which.Strip.Across.Should().Be(-65);
        streets.Where(street => street.WidthMetres != 15).Should().OnlyContain(street => street.WidthMetres == 10);
    }

    [Fact]
    public void Half_a_block_for_one_service_closes_the_street_that_would_cross_it()
    {
        var inside = Inside(Streets(1, services: new ServiceWanted("community centre", 4500, VillageZone.InTheCore, null)), 0, 0).ToList();

        inside.Select(street => street.LengthMetres).Order().Should().Equal(50, 100);
        inside.Sum(street => street.LandSquareMetres).Should().BeApproximately(1450, 1e-6);
    }

    [Fact]
    public void A_whole_block_for_one_service_has_no_street_inside()
    {
        Inside(Streets(1, services: new ServiceWanted("hotel", 10_000, VillageZone.InTheCore, null)), 0, 0).Should().BeEmpty();
    }

    [Fact]
    public void Beyond_the_middle_block_only_a_block_with_a_service_has_streets_that_cross()
    {
        Inside(Streets(2), 0, -110).Should().BeEmpty();
        Inside(Streets(2, services: new ServiceWanted("school", 800, VillageZone.BesideTheCore, null)), 0, -110).Should().HaveCount(2);
    }

    [Fact]
    public void No_street_leaves_the_site()
    {
        var border = Grids.Rectangle(Middle.East - 200, Middle.North - 55, Middle.East + 135, Middle.North + 200);
        var ground = Village(4, border: border).Ground;

        var streets = Streets(4, border: border);

        streets.Should().NotBeEmpty();
        streets.SelectMany(street => street.OnTheGround(ground.Frame).Line).Should().OnlyContain(point => border.Holds(point));
        streets.Select(street => street.Strip).Should().OnlyContain(strip => strip.EndAcross <= 135 && strip.Along >= -55);
    }

    [Fact]
    public void An_entrance_is_joined_to_the_nearest_street_of_the_village()
    {
        var (ground, _, _) = Village(1);

        var street = VillageStreets.FromAnEntrance(ground, new Point(455, 20), Streets(1), widthMetres: 15, keptClearCostFactor: 40)!;

        street.Line.Should().Equal(new Point(455, 20), new Point(455, 450));
        street.WidthMetres.Should().Be(15);
        street.LengthMetres.Should().Be(430);
        street.LandSquareMetres.Should().Be(430 * 15);
    }

    [Fact]
    public void A_block_apart_is_joined_to_the_village_by_a_street_between_the_sides_that_face_each_other()
    {
        var (ground, blocks, _) = Village(1);

        var street = VillageStreets.ToABlockApart(ground, blocks, new Block(new BlockSlot(0, 2), 1, BlockSlot.Middle), widthMetres: 10, keptClearCostFactor: 40)!;

        street.Line.Should().Equal(new Point(560, 510), new Point(680, 510));
    }
}
