using System.Text.Json;
using vos.Service.Ecotone.Checks;
using vos.Service.Shared.Geometry;
using Xunit;

namespace vos.Service.Ecotone.Tests;

// The villages are written by tools/infrastructure-reference-cases/route_cases.py.
internal sealed record RecordedVillage(
    double[][][] Streets, double[][] Entrances, RecordedPlot[] Plots, double[] Station, int[] StreetsUnderWater, double LongestShortDeadEndMetres,
    RecordedRoutes Expected)
{
    public static RecordedVillage[] All { get; } = JsonSerializer.Deserialize<Cases>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReferenceCases", "routes.json")), JsonSerializerOptions.Web)!.Villages;

    public static TheoryData<int> Numbers()
    {
        var numbers = new TheoryData<int>();
        for (var village = 0; village < All.Length; village++) numbers.Add(village);
        return numbers;
    }

    public List<Street> DrawnStreets() => [.. Streets.Select(line => new Street([.. line.Select(PointOf)], 8))];

    public static PlanePoint PointOf(double[] point) => new(point[0], point[1]);

    private sealed record Cases(RecordedVillage[] Villages);
}

internal sealed record RecordedPlot(double[] Point, int Homes);

internal sealed record RecordedRoutes(
    int[] PlotsNotReached, int HomesReached, double MeanRouteMetres, double LongestRouteMetres, double? LongestDriveFromTheStationMetres,
    int HomesBehindOneStreet, int HomesInAShortDeadEnd, int HomesThatDependOnOneEntrance, double LongestDeadEndMetres, int HomesCutOffByTheStorm);
