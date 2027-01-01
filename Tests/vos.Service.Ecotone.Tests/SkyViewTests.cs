using FluentAssertions;
using vos.Service.Ecotone.Checks;
using vos.Service.Shared.Geometry;
using Xunit;

namespace vos.Service.Ecotone.Tests;

public class SkyViewTests
{
    private static readonly Street[] Streets = [new([new(0, 0), new(100, 0)], 8)];

    private static Building Block(double fromX, double toX, double fromY, double toY, double height) =>
        new([new(fromX, fromY), new(toX, fromY), new(toX, toY), new(fromX, toY)], height);

    [Fact]
    public void In_a_street_lined_without_a_gap_the_share_is_that_of_the_canyon_formula()
    {
        SkyView.ShareSeenFromTheStreets(Streets, [Block(-3_000, 3_000, 10, 20, 6.4), Block(-3_000, 3_000, -20, -10, 6.4)])
            .Should().BeApproximately(1 / Math.Sqrt(1 + 0.64 * 0.64), 0.002);
    }

    [Fact]
    public void Gaps_between_the_buildings_let_more_of_the_sky_be_seen()
    {
        var lined = SkyView.ShareSeenFromTheStreets(Streets, [Block(-100, 200, 10, 20, 6.4)]);
        var withAGap = SkyView.ShareSeenFromTheStreets(Streets, [Block(-100, 40, 10, 20, 6.4), Block(60, 200, 10, 20, 6.4)]);

        withAGap.Should().BeGreaterThan(lined!.Value).And.BeLessThan(1);
    }

    [Fact]
    public void Without_buildings_all_of_the_sky_is_seen()
    {
        SkyView.ShareSeenFromTheStreets(Streets, []).Should().BeApproximately(1, 1e-12);
    }

    [Fact]
    public void Without_streets_the_share_is_unknown()
    {
        SkyView.ShareSeenFromTheStreets([], []).Should().BeNull();
    }
}
