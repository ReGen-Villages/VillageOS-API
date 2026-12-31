using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// 21 by 21 cells of 30 m. The way runs from the west side of the site to its east side.
public class StreetRouteTests
{
    private static readonly Point From = new(30, 300);
    private static readonly Point To = new(570, 300);
    private static readonly Border Site = Grids.Rectangle(-10, -10, 610, 610);

    private static VillageGround On(Func<int, int, Ground>? ground = null, Border? border = null)
    {
        var site = border ?? Site;
        return new(
            StreetFrame.Straight(new Point(300, 300), 0), site,
            Grids.Build(21, 21, 30, (_, _) => 0, ground: ground, inside: (column, row) => site.Holds(new Point(column * 30, row * 30))));
    }

    private static IReadOnlyList<Point> Samples(IReadOnlyList<Point> line) =>
    [
        .. line.Zip(line.Skip(1)).SelectMany(piece => Enumerable.Range(1, 49).Select(step =>
            new Point(piece.First.East + (piece.Second.East - piece.First.East) * step / 50, piece.First.North + (piece.Second.North - piece.First.North) * step / 50))),
    ];

    [Fact]
    public void Over_clear_ground_a_street_runs_straight()
    {
        StreetRoute.Between(On(), From, To, 40).Should().Equal(From, To);
    }

    [Fact]
    public void A_street_goes_round_ground_kept_clear()
    {
        var ground = On((column, row) => column == 10 && row < 16 ? Ground.Floods : Ground.Buildable);

        var line = StreetRoute.Between(ground, From, To, 40)!;

        line[0].Should().Be(From);
        line[^1].Should().Be(To);
        Samples(line).Should().OnlyContain(point => ground.Allows(point));
    }

    [Fact]
    public void A_street_crosses_ground_kept_clear_where_there_is_no_way_round()
    {
        var ground = On((column, _) => column == 10 ? Ground.Floods : Ground.Buildable);

        var line = StreetRoute.Between(ground, From, To, 40)!;

        line[^1].Should().Be(To);
        Samples(line).Should().Contain(point => ground.Grid.IsKeptClear(point));
    }

    [Fact]
    public void A_street_goes_round_a_reservoir()
    {
        var ground = On() with { Reservoirs = [new KeepClear(new Point(300, 300), 100)] };

        var line = StreetRoute.Between(ground, From, To, 40)!;

        line[0].Should().Be(From);
        line[^1].Should().Be(To);
        Samples(line).Should().OnlyContain(point => ground.Allows(point));
    }

    // The site is 70 m wide, and the reservoir reaches across it.
    [Fact]
    public void A_street_crosses_the_place_of_a_reservoir_where_there_is_no_way_round()
    {
        var ground = On(border: Grids.Rectangle(-10, 265, 610, 335)) with { Reservoirs = [new KeepClear(new Point(300, 300), 100)] };

        var line = StreetRoute.Between(ground, From, To, 40)!;

        line[^1].Should().Be(To);
        Samples(line).Should().Contain(point => !ground.Allows(point)).And.OnlyContain(point => ground.Border.Holds(point));
    }

    [Fact]
    public void A_street_stays_inside_a_site_with_a_notch()
    {
        var border = new Border([new(-10, -10), new(610, -10), new(610, 610), new(350, 610), new(350, 130), new(250, 130), new(250, 610), new(-10, 610)]);

        Samples(StreetRoute.Between(On(border: border), From, To, 40)!).Should().OnlyContain(point => border.Holds(point));
    }

    [Fact]
    public void There_is_no_way_to_a_point_outside_the_site()
    {
        StreetRoute.Between(On(border: Grids.Rectangle(-10, -10, 300, 610)), From, To, 40).Should().BeNull();
    }
}
