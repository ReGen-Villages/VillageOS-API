using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// Blocks of 100 m with streets of 10 m between them. The streets run north, so a slot counts blocks to the north and to the
// east, and the block next to the middle one covers 60 to 160 m from the middle.
public class BlockGridTests
{
    private static readonly Point Middle = new(510, 510);

    private static BlockGrid Laid(
        Border border, double longestWalkMetres = 1600, Func<int, int, Ground>? ground = null, params KeepClear[] reservoirs) =>
        new(
            new VillageGround(StreetFrame.Straight(Middle, 0), border, Grids.Build(35, 35, 30, (_, _) => 0, ground: ground)) { Reservoirs = reservoirs },
            100, 10, longestWalkMetres, DemoAssumptions.Block);

    private static Border FromTheMiddle(double west, double south, double east, double north) =>
        Grids.Rectangle(Middle.East - west, Middle.North - south, Middle.East + east, Middle.North + north);

    private static BlockSlot[] SlotsOf(IEnumerable<Block> blocks) => [.. blocks.Select(block => block.Slot)];

    [Fact]
    public void Blocks_grow_outward_from_the_middle_one_nearest_first()
    {
        var blocks = Laid(FromTheMiddle(500, 500, 500, 500)).Outward().Take(6);

        SlotsOf(blocks).Should().Equal(
            new BlockSlot(0, 0), new BlockSlot(0, -1), new BlockSlot(1, 0), new BlockSlot(0, 1), new BlockSlot(-1, 0), new BlockSlot(-1, -1));
    }

    [Fact]
    public void A_square_site_that_holds_three_blocks_on_each_side_gets_nine_whole_ones()
    {
        var blocks = Laid(FromTheMiddle(165, 165, 165, 165)).Outward().ToList();

        blocks.Should().HaveCount(9);
        blocks.Should().OnlyContain(block => Math.Abs(block.InsideShare - 1) < 1e-9 && block.JoinedAcrossFrom == null);
    }

    [Fact]
    public void A_block_stands_a_street_away_from_the_next()
    {
        var grid = Laid(FromTheMiddle(500, 500, 500, 500));

        grid.OutlineOf(new BlockSlot(1, 0)).Should().BeEquivalentTo(
            new[] { new Point(460, 570), new Point(560, 570), new Point(560, 670), new Point(460, 670) });
    }

    [Fact]
    public void A_block_the_border_cuts_counts_for_the_part_inside_and_is_drawn_up_to_the_border()
    {
        var grid = Laid(FromTheMiddle(55, 55, 135, 55));

        var cut = grid.Outward().Last();

        cut.Slot.Should().Be(new BlockSlot(0, 1));
        cut.InsideShare.Should().BeApproximately(0.75, 1e-9);
        grid.OutlineOf(cut.Slot).Max(corner => corner.East).Should().BeApproximately(645, 1e-9);
    }

    [Fact]
    public void A_block_mostly_outside_the_border_is_taken_after_whole_ones_farther_away()
    {
        var blocks = Laid(FromTheMiddle(275, 55, 80, 55)).Outward();

        SlotsOf(blocks).Should().Equal(new BlockSlot(0, 0), new BlockSlot(0, -1), new BlockSlot(0, -2), new BlockSlot(0, 1));
    }

    [Fact]
    public void A_block_with_hardly_any_ground_inside_the_border_is_not_taken()
    {
        SlotsOf(Laid(FromTheMiddle(55, 55, 64, 55)).Outward()).Should().Equal(new BlockSlot(0, 0));
    }

    [Fact]
    public void No_block_reaches_past_the_longest_walk()
    {
        Laid(FromTheMiddle(500, 500, 500, 500), longestWalkMetres: 170).Outward().Should().HaveCount(5);
    }

    // Column 17 is the middle. Column 21 lies 120 m east of it, under two of the five lines across which the block is sampled.
    [Fact]
    public void A_block_partly_on_ground_kept_clear_is_taken_after_the_clear_ones()
    {
        var blocks = Laid(FromTheMiddle(275, 55, 165, 55), ground: (column, _) => column == 21 ? Ground.Floods : Ground.Buildable).Outward();

        SlotsOf(blocks).Should().Equal(new BlockSlot(0, 0), new BlockSlot(0, -1), new BlockSlot(0, -2), new BlockSlot(0, 1));
    }

    [Fact]
    public void A_village_that_ground_kept_clear_cuts_off_goes_on_beyond_it_and_says_where_it_joins()
    {
        var blocks = Laid(FromTheMiddle(55, 55, 385, 55), ground: (column, _) => column is >= 19 and <= 22 ? Ground.ProtectedZone : Ground.Buildable)
            .Outward().ToList();

        SlotsOf(blocks).Should().Equal(new BlockSlot(0, 0), new BlockSlot(0, 2), new BlockSlot(0, 3));
        blocks.Select(block => block.JoinedAcrossFrom).Should().Equal(null, new BlockSlot(0, 0), null);
    }

    // The street round the block to the west begins 340 m east, and the reservoir reaches 40 m to the east of its middle.
    [Theory]
    [InlineData(299, true)]
    [InlineData(301, false)]
    public void A_block_is_taken_only_where_neither_it_nor_the_street_round_it_reaches_a_reservoir(double reservoirEast, bool isTaken)
    {
        var blocks = Laid(FromTheMiddle(500, 500, 500, 500), reservoirs: new KeepClear(new Point(reservoirEast, 510), 40)).Outward();

        SlotsOf(blocks).Contains(new BlockSlot(0, -1)).Should().Be(isTaken);
    }

    // The reservoir lies in the block next to the middle one and reaches under too few of the points at which a block is sampled to keep it clear.
    [Fact]
    public void A_village_goes_on_beyond_a_reservoir_and_never_takes_the_block_it_lies_in()
    {
        var blocks = Laid(FromTheMiddle(55, 55, 385, 55), reservoirs: new KeepClear(new Point(620, 510), 15)).Outward().ToList();

        SlotsOf(blocks).Should().Equal(new BlockSlot(0, 0), new BlockSlot(0, 2), new BlockSlot(0, 3));
        blocks.Select(block => block.JoinedAcrossFrom).Should().Equal(null, new BlockSlot(0, 0), null);
    }

    [Fact]
    public void A_village_of_one_neighbourhood_has_every_block_in_it()
    {
        var grid = Laid(FromTheMiddle(165, 165, 165, 165));

        grid.NeighbourhoodsOf([.. grid.Outward()], 1).NumberOfEachBlock.Should().OnlyContain(number => number == 1);
    }

    [Fact]
    public void The_second_neighbourhood_centres_on_the_farthest_whole_block_and_takes_the_blocks_nearest_to_it()
    {
        var grid = Laid(FromTheMiddle(55, 55, 385, 55));
        var blocks = grid.Outward().ToList();

        SlotsOf(blocks).Should().Equal(new BlockSlot(0, 0), new BlockSlot(0, 1), new BlockSlot(0, 2), new BlockSlot(0, 3));
        var neighbourhoods = grid.NeighbourhoodsOf(blocks, 2);
        neighbourhoods.Centres.Should().Equal(new BlockSlot(0, 0), new BlockSlot(0, 3));
        neighbourhoods.NumberOfEachBlock.Should().Equal(1, 1, 2, 2);
    }

    // Five blocks in a row. The middle of the last one, 440 m east, floods, so the fourth is the centre and takes the third with it.
    [Fact]
    public void A_neighbourhood_does_not_centre_on_a_block_with_ground_kept_clear_in_its_middle()
    {
        var border = FromTheMiddle(55, 55, 495, 55);
        IReadOnlyList<int> Numbers(BlockGrid grid) => grid.NeighbourhoodsOf([.. grid.Outward()], 2).NumberOfEachBlock;

        Numbers(Laid(border)).Should().Equal(1, 1, 1, 2, 2);
        Numbers(Laid(border, ground: (column, row) => (column, row) == (32, 17) ? Ground.Floods : Ground.Buildable)).Should().Equal(1, 1, 2, 2, 2);
    }

    [Fact]
    public void There_are_no_more_neighbourhoods_than_blocks()
    {
        var grid = Laid(FromTheMiddle(55, 55, 165, 55));

        grid.NeighbourhoodsOf([.. grid.Outward()], 5).NumberOfEachBlock.Should().Equal(1, 2);
    }
}
