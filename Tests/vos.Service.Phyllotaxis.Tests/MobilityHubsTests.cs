using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// The entrance lies on the southern border at 500 m east, and its street of 10 m runs north from there.
public class MobilityHubsTests
{
    private static readonly HubAssumptions Demo = new(FarthestFromItsEntranceMetres: 320, LongestSideMetres: 130);
    private static readonly EntranceStreet South = new(1, new Point(500, 10), Street.Along([new Point(500, 10), new Point(500, 700)], 10));

    private static HubPlacement Place(double squareMetresEach, IReadOnlyList<EntranceStreet>? entrances = null, params GroundRectangle[] standing)
    {
        entrances ??= [South];
        var village = new VillageGround(StreetFrame.Straight(new Point(510, 510), 0), Grids.Rectangle(10, 10, 1010, 1010), Grids.Build(35, 35, 30, (_, _) => 0));
        var ground = new FreeGround(village, [.. standing, .. entrances.SelectMany(entrance => entrance.Street?.Pieces ?? [])]);
        return MobilityHubs.Place(ground, entrances, squareMetresEach, Demo);
    }

    [Fact]
    public void A_hub_stands_at_its_entrance_with_its_long_side_at_the_street()
    {
        var hub = Place(5_000).Placed.Should().ContainSingle().Subject;

        hub.Entrance.Should().Be(1);
        hub.OnTheGround.WidthMetres.Should().BeApproximately(100, 1e-9);
        hub.OnTheGround.DepthMetres.Should().BeApproximately(50, 1e-9);
        Math.Abs(hub.OnTheGround.Middle.East - 500).Should().BeApproximately(5 + 25, 1e-9);
        hub.OnTheGround.Middle.North.Should().BeApproximately(10 + 50, 1e-9);
    }

    [Fact]
    public void A_large_hub_is_deeper_and_no_longer_than_the_longest_side()
    {
        var hub = Place(12_700).Placed.Should().ContainSingle().Subject.OnTheGround;

        hub.WidthMetres.Should().BeApproximately(130, 1e-9);
        (hub.WidthMetres * hub.DepthMetres).Should().BeApproximately(12_700, 1e-6);
    }

    [Fact]
    public void A_hub_that_would_be_longer_than_the_longest_side_on_both_sides_is_not_placed()
    {
        var placement = Place(20_000);

        placement.Placed.Should().BeEmpty();
        placement.EntrancesWithoutRoom.Should().Equal(1);
    }

    [Fact]
    public void A_hub_moves_along_its_street_past_what_stands_there()
    {
        var hub = Place(5_000, standing: new GroundRectangle(new Point(500, 60), 100, 200, 0)).Placed.Should().ContainSingle().Subject.OnTheGround;

        (hub.Middle.North - hub.WidthMetres / 2).Should().BeInRange(110 - 0.01, 115 + 0.01);
    }

    // The street turns east at 110 m north, and the ground on both sides of its first part is taken.
    [Fact]
    public void A_hub_stands_past_the_bend_of_its_street()
    {
        var bent = South with { Street = Street.Along([new Point(500, 10), new Point(500, 110), new Point(900, 110)], 10) };

        var hub = Place(5_000, [bent], new GroundRectangle(new Point(500, 60), 100, 200, 0)).Placed.Should().ContainSingle().Subject.OnTheGround;

        hub.Middle.North.Should().BeApproximately(110 + 5 + 25, 1e-9);
        hub.Middle.East.Should().BeInRange(501, 560);
    }

    [Fact]
    public void No_hub_stands_past_the_end_of_its_street()
    {
        var ending = South with { Street = Street.Along([new Point(500, 10), new Point(500, 110)], 10) };

        var placement = Place(5_000, [ending], new GroundRectangle(new Point(500, 60), 100, 200, 0));

        placement.Placed.Should().BeEmpty();
        placement.EntrancesWithoutRoom.Should().Equal(1);
    }

    [Fact]
    public void A_hub_without_room_near_its_entrance_is_named_and_not_put_farther_away()
    {
        var placement = Place(5_000, standing: new GroundRectangle(new Point(500, 185), 350, 200, 0));

        placement.Placed.Should().BeEmpty();
        placement.EntrancesWithoutRoom.Should().Equal(1);
    }

    [Fact]
    public void An_entrance_without_a_street_has_no_hub()
    {
        Place(5_000, [South with { Street = null }]).EntrancesWithoutRoom.Should().Equal(1);
    }

    [Fact]
    public void Hubs_of_entrances_that_lie_close_together_do_not_overlap()
    {
        var beside = new EntranceStreet(2, new Point(560, 10), Street.Along([new Point(560, 10), new Point(560, 700)], 10));

        var hubs = Place(5_000, [South, beside]).Placed;

        hubs.Select(hub => hub.Entrance).Should().Equal(1, 2);
        PlotOverlaps.Count([.. hubs.Select(hub => hub.OnTheGround)]).Should().Be(0);
    }
}
