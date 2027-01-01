using FluentAssertions;
using vos.Service.Ecotone.Checks;
using vos.Service.Shared.Geometry;
using Xunit;

namespace vos.Service.Ecotone.Tests;

public class EmergencyRoutesTests
{
    private static readonly PlanePoint WestEntrance = new(0, 0);
    private static readonly PlanePoint EastEntrance = new(400, 0);
    private static readonly Street MainStreet = StreetOf(12, (0, 0), (400, 0));

    private static Street StreetOf(double widthMetres, params (double X, double Y)[] line) =>
        new([.. line.Select(corner => new PlanePoint(corner.X, corner.Y))], widthMetres);

    private static HomesOnAPlot HomesAt(double x, double y, int homes = 1) =>
        new(new(x, y), [new(x - 5, y - 5), new(x + 5, y - 5), new(x + 5, y + 5), new(x - 5, y + 5)], homes);

    private static EmergencyRoutes RoutesOf(
        IReadOnlyList<Street> streets, IReadOnlyList<PlanePoint> entrances, IReadOnlyList<HomesOnAPlot> plots, PlanePoint? station = null,
        Func<PlanePoint, bool>? isUnderWater = null) =>
        EmergencyRoutes.Of(streets, entrances, plots, station, isUnderWater ?? (_ => false), new(8, 40, 60, 44));

    [Fact]
    public void A_route_runs_along_the_streets_to_the_nearest_point_before_the_home()
    {
        var routes = RoutesOf([MainStreet, StreetOf(8, (200, 0), (200, 100))], [WestEntrance], [HomesAt(103, 20), HomesAt(220, 90, homes: 3)]);

        routes.HomesReached.Should().Be(4);
        routes.PlotsNotReached.Should().BeEmpty();
        routes.LongestRouteMetres.Should().BeApproximately(290, 1e-6);
        routes.MeanRouteMetres.Should().BeApproximately((103 + 3 * 290) / 4d, 1e-6);
    }

    [Fact]
    public void The_nearest_of_two_entrances_starts_the_route()
    {
        RoutesOf([MainStreet], [WestEntrance, EastEntrance], [HomesAt(300, 20)]).LongestRouteMetres.Should().BeApproximately(100, 1e-6);
    }

    [Fact]
    public void A_home_on_a_street_too_narrow_for_a_fire_engine_is_not_reached()
    {
        var routes = RoutesOf([MainStreet, StreetOf(6, (200, 0), (200, 200))], [WestEntrance], [HomesAt(100, 20), HomesAt(210, 150)]);

        routes.PlotsNotReached.Should().Equal(1);
        routes.HomesReached.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_street_that_ends_at_the_edge_of_another_is_joined_to_it_whichever_is_named_first(bool theEndingStreetFirst)
    {
        var sideStreet = StreetOf(8, (200, 6), (200, 100));

        RoutesOf(theEndingStreetFirst ? [sideStreet, MainStreet] : [MainStreet, sideStreet], [WestEntrance], [HomesAt(210, 80)])
            .LongestRouteMetres.Should().BeApproximately(280, 1e-6);
    }

    [Fact]
    public void A_street_that_ends_well_before_another_is_not_joined_to_it()
    {
        RoutesOf([MainStreet, StreetOf(8, (200, 9), (200, 100))], [WestEntrance], [HomesAt(210, 80)]).HomesReached.Should().Be(0);
    }

    [Fact]
    public void Homes_on_a_side_street_with_one_way_in_are_behind_one_street_and_it_is_a_dead_end()
    {
        var routes = RoutesOf(
            [MainStreet, StreetOf(8, (200, 0), (200, 150))], [WestEntrance, EastEntrance], [HomesAt(100, 20, homes: 2), HomesAt(210, 120, homes: 5)]);

        routes.HomesBehindOneStreet.Should().Be(5);
        routes.LongestDeadEndMetres.Should().BeApproximately(120, 1e-6);
    }

    [Theory]
    [InlineData(40, 0, 5)]
    [InlineData(50, 5, 0)]
    public void Homes_in_a_dead_end_short_enough_to_need_no_turnaround_are_counted_apart(double lastHomeAt, int behindOneStreet, int inAShortDeadEnd)
    {
        var routes = RoutesOf(
            [MainStreet, StreetOf(8, (200, 0), (200, 60))], [WestEntrance, EastEntrance],
            [HomesAt(100, 20), HomesAt(210, 30, homes: 2), HomesAt(210, lastHomeAt, homes: 3)]);

        (routes.HomesBehindOneStreet, routes.HomesInAShortDeadEnd).Should().Be((behindOneStreet, inAShortDeadEnd));
    }

    [Fact]
    public void The_reach_from_a_street_runs_to_the_farthest_corner_of_a_building()
    {
        RoutesOf([MainStreet], [WestEntrance], [HomesAt(100, 20), HomesAt(200, 30)]).LongestReachFromAStreetMetres.Should().BeApproximately(35, 1e-6);
    }

    [Fact]
    public void A_loop_leaves_no_home_behind_one_street_and_no_dead_end()
    {
        var routes = RoutesOf(
            [MainStreet, StreetOf(8, (100, 0), (100, 150), (300, 150), (300, 0))], [WestEntrance, EastEntrance],
            [HomesAt(110, 100), HomesAt(200, 160), HomesAt(200, 10)]);

        routes.HomesBehindOneStreet.Should().Be(0);
        routes.LongestDeadEndMetres.Should().Be(0);
    }

    [Fact]
    public void Homes_on_a_loop_that_hangs_on_one_street_are_behind_it_though_the_loop_is_no_dead_end()
    {
        var routes = RoutesOf(
            [MainStreet, StreetOf(8, (200, 0), (200, 100)), StreetOf(8, (200, 100), (300, 100), (300, 200), (200, 200), (200, 100))],
            [WestEntrance, EastEntrance], [HomesAt(50, 20), HomesAt(310, 150, homes: 4)]);

        routes.HomesBehindOneStreet.Should().Be(4);
        routes.LongestDeadEndMetres.Should().Be(0);
    }

    [Fact]
    public void The_road_in_from_the_only_entrance_puts_no_home_behind_one_street()
    {
        var routes = RoutesOf(
            [MainStreet, StreetOf(8, (200, 0), (200, 100), (400, 100), (400, 0))], [WestEntrance], [HomesAt(300, 20), HomesAt(300, 110)]);

        routes.HomesBehindOneStreet.Should().Be(0);
        routes.HomesThatDependOnOneEntrance.Should().Be(2);
    }

    [Fact]
    public void Homes_depend_on_an_entrance_when_the_others_do_not_lead_to_them()
    {
        var elsewhere = StreetOf(8, (0, 500), (400, 500));

        RoutesOf([MainStreet, elsewhere], [WestEntrance, EastEntrance, new(0, 500)], [HomesAt(200, 20, homes: 7), HomesAt(200, 510, homes: 2)])
            .HomesThatDependOnOneEntrance.Should().Be(2);
    }

    [Fact]
    public void The_storm_cuts_homes_off_and_the_shortest_wet_street_to_them_has_to_be_raised()
    {
        var plots = new[] { HomesAt(50, 20), HomesAt(300, 20, homes: 3) };
        bool IsUnderWater(PlanePoint point) => point.X is > 100 and < 200;

        var one = RoutesOf([MainStreet], [WestEntrance], plots, isUnderWater: IsUnderWater);
        var two = RoutesOf([MainStreet], [WestEntrance, EastEntrance], plots, isUnderWater: IsUnderWater);

        one.HomesCutOffByTheStorm.Should().Be(3);
        one.StreetToRaiseMetres.Should().BeApproximately(100, 25);
        (two.HomesCutOffByTheStorm, two.StreetToRaiseMetres).Should().Be((0, 0));
    }

    [Fact]
    public void A_street_raised_for_one_home_counts_as_dry_for_the_next()
    {
        var streets = new[] { StreetOf(8, (0, 0), (60, 0)), StreetOf(8, (0, 0), (0, 60)), StreetOf(8, (60, 0), (0, 60)) };

        RoutesOf(streets, [new(0, 0)], [HomesAt(65, 0), HomesAt(0, 65)], isUnderWater: point => Math.Min(point.X, point.Y) < 1)
            .StreetToRaiseMetres.Should().BeApproximately(60, 1e-6);
    }

    // Raising the four streets that meet in the middle would be enough, with 140 metres.
    [Fact]
    public void The_street_to_raise_is_enough_to_join_every_home_and_can_be_longer_than_the_least()
    {
        const double Bend = 29.489578808;
        var streets = new[]
        {
            StreetOf(8, (-35, 0), (35, 0)), StreetOf(8, (0, 35), (0, -35)),
            StreetOf(8, (-35, 0), (-Bend, Bend), (0, 35)), StreetOf(8, (0, 35), (Bend, Bend), (35, 0)),
            StreetOf(8, (35, 0), (Bend, -Bend), (0, -35)), StreetOf(8, (0, -35), (-Bend, -Bend), (-35, 0)),
        };

        RoutesOf(streets, [new(-35, 0)], [HomesAt(0, 45), HomesAt(0, -45), HomesAt(45, 0)], isUnderWater: _ => true)
            .StreetToRaiseMetres.Should().BeApproximately(180, 1e-3);
    }

    [Fact]
    public void The_drive_is_measured_from_the_station()
    {
        RoutesOf([MainStreet], [WestEntrance], [HomesAt(20, 20), HomesAt(300, 20)], station: new(250, -20))
            .LongestDriveFromTheStationMetres.Should().BeApproximately(230, 1e-6);
    }

    [Fact]
    public void Without_a_station_the_drive_is_unknown()
    {
        RoutesOf([MainStreet], [WestEntrance], [HomesAt(20, 20)]).LongestDriveFromTheStationMetres.Should().BeNull();
    }

    [Fact]
    public void Without_an_entrance_no_home_is_reached_and_the_routes_are_unknown()
    {
        var routes = RoutesOf([MainStreet], [], [HomesAt(20, 20)]);

        routes.PlotsNotReached.Should().Equal(0);
        (routes.MeanRouteMetres, routes.LongestRouteMetres).Should().Be((null, null));
    }

    [Fact]
    public void A_village_without_streets_reaches_no_home()
    {
        var routes = RoutesOf([], [WestEntrance], [HomesAt(20, 20)]);

        (routes.HomesReached, routes.EntrancesJoined).Should().Be((0, 0));
    }

    [Fact]
    public void An_entrance_far_from_every_street_is_not_joined()
    {
        RoutesOf([MainStreet], [WestEntrance, new(200, 90)], [HomesAt(20, 20)]).EntrancesJoined.Should().Be(1);
    }
}
