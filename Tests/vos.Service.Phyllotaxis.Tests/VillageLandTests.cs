using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using vos.Service.Phyllotaxis.Services;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

public class VillageLandTests
{
    private static readonly Point Middle = new(510, 510);

    private static DrawnVillage Draw(
        double bearingDegrees = 0, IReadOnlyList<ServiceWanted>? services = null, IReadOnlyList<BesideWanted>? beside = null, IReadOnlyList<Point>? entrances = null) =>
        VillageLayout.Draw(
            new VillageGround(StreetFrame.Straight(Middle, bearingDegrees), Grids.Rectangle(10, 10, 1010, 1010), Grids.Build(35, 35, 30, (_, _) => 0)),
            new VillageWanted([new("townhomes", 4, 200, HomesOnAPlot: 1)], services ?? [], beside ?? [], Neighbourhoods: 1, Entrances: entrances ?? []),
            DemoAssumptions.Layout with { LongestBlockSideMetres = 100 });

    // One block of 100 m with a street of 10 m round it is 120 m square, and the streets that cross in it lie on the block's own land.
    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public void The_land_of_a_street_inside_a_block_is_counted_once(double bearingDegrees)
    {
        var village = Draw(bearingDegrees);

        village.Blocks.Should().ContainSingle();
        village.Streets.Sum(street => street.LandSquareMetres).Should().BeApproximately(4_400 + 1_900, 1);
        VillageLand.SquareMetresOf(village).Should().BeApproximately(14_400, 1);
    }

    // The hotel fills the middle block, so the homes stand in a second one: 230 by 120 m, and 5,000 square metres of sport beside it.
    [Fact]
    public void What_stands_beside_the_blocks_is_part_of_the_villages_land()
    {
        IReadOnlyList<ServiceWanted> hotel = [new("hotel", 10_000, VillageZone.InTheCore, null)];

        var village = Draw(services: hotel, beside: [new(new("sport", 5_000, VillageZone.OutsideTheCore, null), null)]);

        village.Blocks.Should().HaveCount(2);
        village.ServicesNotPlaced.Should().BeEmpty();
        VillageLand.SquareMetresOf(village).Should().BeApproximately(27_600 + 5_000, 1);
    }

    [Fact]
    public void A_street_from_an_entrance_adds_the_land_it_does_not_share_with_the_street_it_joins()
    {
        var (without, with) = (Draw(), Draw(entrances: [new(510, 10)]));
        var added = with.Streets.Sum(street => street.LandSquareMetres) - without.Streets.Sum(street => street.LandSquareMetres);

        added.Should().BeGreaterThan(0);
        VillageLand.SquareMetresOf(with).Should().BeInRange(14_400 + added - 100, 14_400 + added - 1);
    }
}
