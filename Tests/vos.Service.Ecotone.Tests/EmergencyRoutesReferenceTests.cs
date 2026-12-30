using System.Text.Json;
using FluentAssertions;
using vos.Service.Ecotone.Checks;
using vos.Service.Shared.Geometry;
using Xunit;

namespace vos.Service.Ecotone.Tests;

// The cases are written by tools/infrastructure-reference-cases/route_cases.py.
public class EmergencyRoutesReferenceTests
{
    [Theory]
    [MemberData(nameof(Villages))]
    public void Routes_single_ways_and_dead_ends_agree_with_NetworkX(int village)
    {
        var reference = Read()[village];
        var expected = reference.Expected;
        var streets = reference.Streets.Select(line => new Street([.. line.Select(PointOf)], 8)).ToList();
        var underWater = reference.StreetsUnderWater.Select(street => new StreetLine(streets[street])).ToList();

        var routes = EmergencyRoutes.Of(
            streets, [.. reference.Entrances.Select(PointOf)],
            [.. reference.Plots.Select(plot => new HomesOnAPlot(PointOf(plot.Point), [PointOf(plot.Point)], plot.Homes))], station: null,
            point => underWater.Any(line => line.NearestTo(point).MetresAway < 0.1), new(8, 40, 60, reference.LongestShortDeadEndMetres));

        routes.PlotsNotReached.Should().Equal(expected.PlotsNotReached);
        routes.HomesReached.Should().Be(expected.HomesReached);
        routes.MeanRouteMetres.Should().BeApproximately(expected.MeanRouteMetres, 0.01);
        routes.LongestRouteMetres.Should().BeApproximately(expected.LongestRouteMetres, 0.01);
        routes.HomesBehindOneStreet.Should().Be(expected.HomesBehindOneStreet);
        routes.HomesInAShortDeadEnd.Should().Be(expected.HomesInAShortDeadEnd);
        routes.HomesThatDependOnOneEntrance.Should().Be(expected.HomesThatDependOnOneEntrance);
        routes.LongestDeadEndMetres.Should().BeApproximately(expected.LongestDeadEndMetres, 0.01);
        routes.HomesCutOffByTheStorm.Should().Be(expected.HomesCutOffByTheStorm);
    }

    public static TheoryData<int> Villages()
    {
        var villages = new TheoryData<int>();
        for (var village = 0; village < Read().Length; village++) villages.Add(village);
        return villages;
    }

    private static PlanePoint PointOf(double[] point) => new(point[0], point[1]);

    private static Village[] Read() => JsonSerializer.Deserialize<Cases>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReferenceCases", "routes.json")), JsonSerializerOptions.Web)!.Villages;

    private sealed record Cases(Village[] Villages);

    private sealed record Plot(double[] Point, int Homes);

    private sealed record Village(
        double[][][] Streets, double[][] Entrances, Plot[] Plots, int[] StreetsUnderWater, double LongestShortDeadEndMetres, Expected Expected);

    private sealed record Expected(
        int[] PlotsNotReached, int HomesReached, double MeanRouteMetres, double LongestRouteMetres, int HomesBehindOneStreet, int HomesInAShortDeadEnd,
        int HomesThatDependOnOneEntrance, double LongestDeadEndMetres, int HomesCutOffByTheStorm);
}
