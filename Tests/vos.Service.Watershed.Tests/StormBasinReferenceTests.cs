using System.Text.Json;
using FluentAssertions;
using vos.Service.Watershed.Terrain;
using Xunit;

namespace vos.Service.Watershed.Tests;

// The cases are written by tools/infrastructure-reference-cases/basin_cases.py.
public class StormBasinReferenceTests
{
    private static readonly RunoffInputs Runoff = new(0.2, 0.85, 0.15, 0.6, 0.05, 0.05, 10, 130, 0.002, 0.003);

    [Theory]
    [MemberData(nameof(Basins))]
    public void The_storage_and_the_storm_that_decides_it_agree_with_EPA_SWMM(
        string storm, double hectares, double roofAndPavingShare, double largestOutflow, double storage, double decidingMinutes)
    {
        var rain = storm == nameof(GuidelineRain.OneInFive) ? GuidelineRain.OneInFive : GuidelineRain.OneInHundred;
        var squareMetres = hectares * 10_000;

        var basin = StormBasin.Of(
            new(squareMetres * roofAndPavingShare, squareMetres * (1 - roofAndPavingShare), 0.01), Runoff, new(1.4, 1, largestOutflow),
            new(1, GuidelineRain.Table(rain)));

        basin.StorageCubicMetres.Should().BeApproximately(storage, storage * 0.01);
        basin.DecidingStormMinutes.Should().Be(decidingMinutes);
    }

    public static TheoryData<string, double, double, double, double, double> Basins()
    {
        var basins = new TheoryData<string, double, double, double, double, double>();
        foreach (var basin in JsonSerializer.Deserialize<Cases>(
                     File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReferenceCases", "basins.json")), JsonSerializerOptions.Web)!.Basins)
            basins.Add(
                basin.Storm, basin.Hectares, basin.RoofAndPavingShare, basin.LargestOutflowCubicMetresPerSecond, basin.StorageCubicMetres, basin.DecidingStormMinutes);
        return basins;
    }

    private sealed record Cases(Basin[] Basins);

    private sealed record Basin(
        string Storm, double Hectares, double RoofAndPavingShare, double LargestOutflowCubicMetresPerSecond, double StorageCubicMetres, double DecidingStormMinutes);
}
