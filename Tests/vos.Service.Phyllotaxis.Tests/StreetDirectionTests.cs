using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

public class StreetDirectionTests
{
    private static readonly Point Middle = new(200, 100);
    private static readonly Border LyingEastWest = Grids.Rectangle(0, 0, 400, 200);

    [Fact]
    public void Along_the_border_the_streets_run_with_the_long_side_of_a_site()
    {
        StreetDirection.AlongTheBorder(LyingEastWest).Should().Be(90);
        StreetDirection.AlongTheBorder(Grids.Rectangle(0, 0, 200, 400)).Should().Be(0);
    }

    [Fact]
    public void Along_the_border_of_a_turned_site_the_streets_turn_with_it()
    {
        var turned = StreetFrame.Straight(Middle, 30);
        var border = new Border([.. new StreetPoint[] { new(-200, -100), new(200, -100), new(200, 100), new(-200, 100) }.Select(turned.ToGround)]);

        StreetDirection.AlongTheBorder(border).Should().Be(30);
    }

    [Fact]
    public void The_streets_run_towards_the_first_entrance_when_one_is_marked()
    {
        StreetDirection.OfTheGrid(Middle, new Point(300, 200), windFromDegrees: 10, LyingEastWest).Should().BeApproximately(45, 1e-9);
    }

    [Fact]
    public void Without_an_entrance_the_streets_run_along_the_wind()
    {
        StreetDirection.OfTheGrid(Middle, null, windFromDegrees: 310, LyingEastWest).Should().BeApproximately(130, 1e-9);
    }

    [Fact]
    public void Without_an_entrance_or_a_wind_the_streets_run_along_the_border()
    {
        StreetDirection.OfTheGrid(Middle, null, windFromDegrees: null, LyingEastWest).Should().Be(90);
    }
}
