using FluentAssertions;
using vos.Service.Ecotone.Checks;
using vos.Service.Shared.Geometry;
using Xunit;

namespace vos.Service.Ecotone.Tests;

public class WildfireRingTests
{
    private static readonly PlanePoint[] Village = Square(0, 200);

    private static PlanePoint[] Square(double from, double to) => [new(from, from), new(to, from), new(to, to), new(from, to)];

    private static PlanePolygon Site(double from, double to) => new(Square(from, to), []);

    [Fact]
    public void The_ring_is_as_wide_as_asked_along_each_side_and_round_each_corner()
    {
        var ring = WildfireRing.Of([.. Village, new(100, 100), new(100, 0)], 30, Site(-500, 500))!;

        ring.SquareMetres.Should().BeApproximately(800 * 30 + Math.PI * 900, 20);
        ring.SquareMetresOutsideTheSite.Should().BeApproximately(0, 1e-3);
        ring.Shape.Outer.Should().OnlyContain(point => point.X >= -30.001 && point.X <= 230.001 && point.Y >= -30.001 && point.Y <= 230.001);
    }

    [Fact]
    public void The_part_beyond_the_sites_border_is_measured()
    {
        WildfireRing.Of(Village, 30, new([new(0, -500), new(500, -500), new(500, 500), new(0, 500)], []))!
            .SquareMetresOutsideTheSite.Should().BeApproximately(200 * 30 + Math.PI * 900 / 2, 10);
    }

    [Fact]
    public void Without_a_width_or_a_village_there_is_no_ring()
    {
        WildfireRing.Of(Village, 0, Site(-500, 500)).Should().BeNull();
        WildfireRing.Of([], 30, Site(-500, 500)).Should().BeNull();
    }
}
