using FluentAssertions;
using vos.Service.Ecotone.Checks;
using Xunit;
using static vos.Service.Ecotone.Tests.RecordedVillage;

namespace vos.Service.Ecotone.Tests;

public class EmergencyRoutesReferenceTests
{
    [Theory]
    [MemberData(nameof(Numbers), MemberType = typeof(RecordedVillage))]
    public void Routes_drives_single_ways_and_dead_ends_agree_with_NetworkX(int village)
    {
        var reference = All[village];
        var expected = reference.Expected;
        var streets = reference.DrawnStreets();
        var underWater = reference.StreetsUnderWater.Select(street => new StreetLine(streets[street])).ToList();

        var routes = EmergencyRoutes.Of(
            streets, [.. reference.Entrances.Select(PointOf)],
            [.. reference.Plots.Select(plot => new HomesOnAPlot(PointOf(plot.Point), [PointOf(plot.Point)], plot.Homes))], PointOf(reference.Station),
            point => underWater.Any(line => line.NearestTo(point).MetresAway < 0.1), new(8, 40, 60, reference.LongestShortDeadEndMetres));

        routes.PlotsNotReached.Should().Equal(expected.PlotsNotReached);
        routes.HomesReached.Should().Be(expected.HomesReached);
        routes.MeanRouteMetres.Should().BeApproximately(expected.MeanRouteMetres, 0.01);
        routes.LongestRouteMetres.Should().BeApproximately(expected.LongestRouteMetres, 0.01);
        routes.LongestDriveFromTheStationMetres.Should().BeApproximately(expected.LongestDriveFromTheStationMetres, 0.01);
        routes.HomesBehindOneStreet.Should().Be(expected.HomesBehindOneStreet);
        routes.HomesInAShortDeadEnd.Should().Be(expected.HomesInAShortDeadEnd);
        routes.HomesThatDependOnOneEntrance.Should().Be(expected.HomesThatDependOnOneEntrance);
        routes.LongestDeadEndMetres.Should().BeApproximately(expected.LongestDeadEndMetres, 0.01);
        routes.HomesCutOffByTheStorm.Should().Be(expected.HomesCutOffByTheStorm);
    }
}
