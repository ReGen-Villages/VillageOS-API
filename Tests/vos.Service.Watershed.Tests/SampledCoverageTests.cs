using System.Text.Json;
using FluentAssertions;
using vos.Service.Watershed.SiteLayers;
using vos.Service.Watershed.Terrain;
using Xunit;

namespace vos.Service.Watershed.Tests;

public sealed record SampledCoverage(
    string Name, double[][] Site, string Type, double[][] Points, double SiteHectares,
    double? HectaresInside, double? ShareOfSitePercent, double? MetresInside, bool? CrossesBorder, double DistanceFromSiteMetres)
{
    public static IReadOnlyList<SampledCoverage> Recorded { get; } = JsonSerializer.Deserialize<SampledCoverage[]>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Recorded", "sampled-coverage.json")),
        new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    public override string ToString() => Name;
}

// The recorded figures were worked out by a separate implementation, outside this code, that samples the site on a grid of
// points at least 2 m apart and each line in pieces of at most 5 m.
public class SampledCoverageTests
{
    private const double SampledLinePieceMetres = 5;

    private static readonly string[] SampledOnlyFromTheLinesOwnPoints = ["a line passing a corner"];

    public static TheoryData<SampledCoverage> Fixtures
    {
        get
        {
            var fixtures = new TheoryData<SampledCoverage>();
            foreach (var fixture in SampledCoverage.Recorded)
                fixtures.Add(fixture);
            return fixtures;
        }
    }

    private static IReadOnlyList<Position> Positions(double[][] latitudesAndLongitudes) =>
        [.. latitudesAndLongitudes.Select(pair => new Position(pair[0], pair[1]))];

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Each_figure_agrees_with_the_sampled_recording_within_its_sampling(SampledCoverage sampled)
    {
        var border = Positions(sampled.Site);
        var frame = LocalFrame.Around(border);
        var site = new PlaneShape([new PlanePolygon([.. border.Select(frame.At)], [])]);
        var points = Positions(sampled.Points).Select(frame.At).ToArray();

        if (sampled.Type == "polygon")
        {
            var covered = SiteLayerCoverage.OfShape(site, new PlaneShape([new PlanePolygon(points, [])]));
            covered.HectaresInside.Should().BeApproximately(sampled.HectaresInside!.Value, 0.01 * sampled.SiteHectares);
            covered.ShareOfSitePercent.Should().BeApproximately(sampled.ShareOfSitePercent!.Value, 1);
            covered.DistanceFromSiteMetres.Should().BeApproximately(sampled.DistanceFromSiteMetres, 1e-6);
            return;
        }

        var line = SiteLayerCoverage.OfLines(site, [new PlaneLine(points)]);
        line.MetresInside.Should().BeApproximately(sampled.MetresInside!.Value, SampledLinePieceMetres);
        line.CrossesBorder.Should().Be(sampled.CrossesBorder!.Value);
        if (SampledOnlyFromTheLinesOwnPoints.Contains(sampled.Name))
            line.DistanceFromSiteMetres.Should().BeLessThan(sampled.DistanceFromSiteMetres);
        else
            line.DistanceFromSiteMetres.Should().BeApproximately(sampled.DistanceFromSiteMetres, 1e-6);
    }
}
