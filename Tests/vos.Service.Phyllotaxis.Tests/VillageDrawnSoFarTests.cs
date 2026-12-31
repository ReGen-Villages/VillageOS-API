using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

public class VillageDrawnSoFarTests
{
    private static readonly Point Middle = new(0, 0);

    [Fact]
    public void Each_place_names_its_nearest_block_and_how_far_it_is()
    {
        var (first, second) = (new GroundRectangle(Middle, 100, 100, 0), new GroundRectangle(new Point(300, 0), 100, 100, 0));
        var village = new VillageDrawnSoFar(Middle, [first, second], [], []);
        var (inABlock, besideTheSecond, besideTheFirst) = (new Point(310, 10), new Point(380, 0), new Point(0, 70));

        village.OutsideTheBlocksNearestFirst([inABlock, besideTheSecond, besideTheFirst])
            .Should().Equal(new PlaceBesideABlock(besideTheFirst, first, 20), new PlaceBesideABlock(besideTheSecond, second, 30));
    }

    [Theory]
    [InlineData(37)]
    [InlineData(61)]
    public void Places_in_a_row_along_a_block_are_tried_from_its_middle_outwards(double bearing)
    {
        var block = new GroundRectangle(Middle, 200, 100, bearing);
        var fromTheMiddleOutwards = Enumerable.Range(0, 20).Select(step => block.At(0.02 * step, 0.7)).ToList();

        new VillageDrawnSoFar(Middle, [block], [], []).OutsideTheBlocksNearestFirst(Enumerable.Reverse(fromTheMiddleOutwards))
            .Select(place => place.Middle).Should().Equal(fromTheMiddleOutwards);
    }
}
