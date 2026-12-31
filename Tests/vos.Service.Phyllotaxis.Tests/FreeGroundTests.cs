using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

public class FreeGroundTests
{
    private static FreeGround Of(Func<int, int, Ground>? ground = null, params GroundRectangle[] standing) => new(Site(ground), standing);

    private static FreeGround Of(Func<int, int, Ground> ground, KeepClear reservoir) => new(Site(ground) with { Reservoirs = [reservoir] }, []);

    private static VillageGround Site(Func<int, int, Ground>? ground) =>
        new(StreetFrame.Straight(new Point(510, 510), 0), Grids.Rectangle(10, 10, 1010, 1010), Grids.Build(35, 35, 30, (_, _) => 0, ground: ground));

    private static GroundRectangle Plot(double east, double north, double side = 40, double bearing = 0) => new(new Point(east, north), side, side, bearing);

    [Fact]
    public void A_plot_that_shares_ground_with_one_that_stands_is_not_free()
    {
        Of(standing: Plot(500, 500)).IsFree(Plot(530, 500)).Should().BeFalse();
    }

    [Fact]
    public void A_plot_that_only_touches_one_that_stands_is_free()
    {
        Of(standing: Plot(500, 500)).IsFree(Plot(540, 500)).Should().BeTrue();
    }

    [Fact]
    public void Ground_that_was_taken_is_no_longer_free()
    {
        var ground = Of();
        ground.IsFree(Plot(500, 500)).Should().BeTrue();

        ground.Take(Plot(520, 520));

        ground.IsFree(Plot(500, 500)).Should().BeFalse();
    }

    [Fact]
    public void A_plot_over_the_border_is_not_free()
    {
        Of().IsFree(Plot(1000, 500)).Should().BeFalse();
    }

    [Theory]
    [InlineData(Ground.Floods, false, false)]
    [InlineData(Ground.Floods, true, true)]
    [InlineData(Ground.ProtectedZone, true, false)]
    [InlineData(Ground.Unstable, true, false)]
    public void Only_what_may_stand_in_water_is_free_on_ground_that_floods(Ground kind, bool mayFlood, bool isFree)
    {
        Of((_, _) => kind).IsFree(Plot(500, 500), mayFlood).Should().Be(isFree);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_plot_that_reaches_a_reservoir_is_free_even_one_that_may_stand_in_water(bool mayFlood)
    {
        var ground = Of((_, _) => mayFlood ? Ground.Floods : Ground.Buildable, new KeepClear(new Point(500, 500), 50));

        ground.IsFree(Plot(569, 500), mayFlood).Should().BeFalse();
        ground.IsFree(Plot(571, 500), mayFlood).Should().BeTrue();
    }

    [Theory]
    [InlineData(619, false)]
    [InlineData(621, true)]
    public void A_circle_has_room_where_nothing_stands_within_it(double east, bool hasRoom)
    {
        Of(standing: Plot(500, 500)).HasRoomRound(new Point(east, 500), 100).Should().Be(hasRoom);
    }

    [Fact]
    public void A_plot_that_reaches_ground_kept_clear_afterwards_is_no_longer_free()
    {
        var ground = Of();
        ground.IsFree(Plot(569, 500)).Should().BeTrue();

        ground.KeepClearOf([new KeepClear(new Point(500, 500), 50)]);

        ground.IsFree(Plot(569, 500)).Should().BeFalse();
        ground.IsFree(Plot(571, 500)).Should().BeTrue();
    }

    [Fact]
    public void The_same_plots_are_free_as_when_each_is_compared_with_every_one_that_stands()
    {
        var random = new Random(1);
        GroundRectangle Any(double longest) => new(
            new Point(random.Next(200, 800), random.Next(200, 800)), 5 + random.NextDouble() * longest, 5 + random.NextDouble() * 60, random.Next(0, 360));
        var standing = Enumerable.Range(0, 60).Select(_ => Any(300)).ToArray();
        var ground = Of(standing: standing);
        var asked = Enumerable.Range(0, 500).Select(_ => Any(60)).ToList();

        var free = asked.Select(plot => ground.IsFree(plot)).ToList();

        free.Should().Equal(asked.Select(plot => !standing.Any(plot.Overlaps)));
        free.Should().Contain(true).And.Contain(false);
    }
}
