using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// Blocks of 100 m with streets of 10 m between them.
public class ParksAndSportTests
{
    private static readonly Point Middle = new(510, 510);

    private static ServicePlacement Beside(
        double squareMetres, int blocks = 1, BlockSlot near = default, Border? border = null, Func<int, int, Ground>? ground = null, params Street[] streetsOutside)
    {
        var village = new VillageGround(
            StreetFrame.Straight(Middle, 0), border ?? Grids.Rectangle(10, 10, 1010, 1010), Grids.Build(35, 35, 30, (_, _) => 0, ground: ground));
        var blockGrid = new BlockGrid(village, 100, 10, 1600, DemoAssumptions.Block);
        var taken = blockGrid.Outward().Take(blocks).ToList();
        return BesideTheVillage.Place(village, blockGrid, taken, [(Sport(squareMetres), near)], [.. streetsOutside.SelectMany(street => street.Pieces)]);
    }

    private static ServiceWanted Sport(double squareMetres) => new("sport", squareMetres, VillageZone.OutsideTheCore, null);

    [Fact]
    public void Playgrounds_and_the_parks_inside_the_village_are_shared_out_over_its_neighbourhoods()
    {
        var wanted = ParksAndPlaygrounds.InsideTheVillage(parksSquareMetres: 24_000, playgroundsSquareMetres: 3000, neighbourhoods: 2, DemoAssumptions.Park);

        wanted.Should().HaveCount(12);
        wanted.Where(plot => plot.Service == "Playground").Should().HaveCount(6).And.OnlyContain(plot => Math.Abs(plot.SquareMetres - 500) < 1e-9);
        wanted.Where(plot => plot.Service == "Park").Should().HaveCount(6).And.OnlyContain(plot => Math.Abs(plot.SquareMetres - 2800) < 1e-9);
        wanted.Count(plot => plot.Neighbourhood == 2).Should().Be(6);
    }

    [Fact]
    public void The_parks_beside_the_village_are_the_land_that_is_left()
    {
        ParksAndPlaygrounds.BesideTheVillage(24_000, DemoAssumptions.Park).SquareMetres.Should().BeApproximately(7200, 1e-9);
    }

    [Fact]
    public void Land_larger_than_a_block_fills_free_blocks_and_the_rest_lies_against_the_village()
    {
        Beside(12_500).Placed.Select(plot => plot.InTheGrid).Should().Equal(
            new StreetRectangle(-50, -160, 100, 100), new StreetRectangle(60, -50, 25, 100));
    }

    [Fact]
    public void The_free_block_nearest_to_the_school_is_taken()
    {
        Beside(10_000, blocks: 9, near: new BlockSlot(0, 1)).Placed[0].Block.Should().Be(new BlockSlot(0, 2));
    }

    // Column 13 lies 120 m west of the middle, in the free block that is first in turn.
    [Fact]
    public void Ground_kept_clear_is_not_used()
    {
        Beside(10_000, ground: (column, _) => column == 13 ? Ground.ProtectedZone : Ground.Buildable).Placed[0].Block.Should().Be(new BlockSlot(1, 0));
    }

    [Fact]
    public void A_street_from_an_entrance_is_not_built_over()
    {
        var fromTheWest = Street.Along([new Point(20, 510), new Point(450, 510)], 15);

        Beside(10_000, streetsOutside: fromTheWest).Placed[0].Block.Should().Be(new BlockSlot(1, 0));
    }

    [Fact]
    public void Land_that_finds_no_free_block_is_reported()
    {
        var placement = Beside(12_500, border: Grids.Rectangle(Middle.East - 165, Middle.North - 55, Middle.East + 55, Middle.North + 55));

        placement.Placed.Should().ContainSingle().Which.Block.Should().Be(new BlockSlot(0, -1));
        placement.NotPlaced.Should().Equal(Sport(2500));
    }
}
