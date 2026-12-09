using System.Text.Json;
using vos.Service.Watershed.Terrain;

namespace vos.Service.Watershed.Tests;

// The recorded answers were worked out from the recorded heights by a separate implementation of the same method, outside
// this code, once at the true cell size and once with the cell rounded to a whole metre.
public sealed record ReferenceParcel(
    int Columns, int Rows, double CellSizeMetres, double[] Heights, bool[] Inside,
    RecordedAnswer AtWholeMetreCell, RecordedAnswerWithGrids AtTrueCell, ReferenceProfiles Profiles)
{
    public static ReferenceParcel Recorded { get; } = JsonSerializer.Deserialize<ReferenceParcel>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Recorded", "reference-parcel.json")),
        new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    public TerrainSurface Surface => new(Columns, Rows, CellSizeMetres, Heights, Inside);

    public static double RoundedAsRecorded(double value) => Math.Round(value * 10, MidpointRounding.AwayFromZero) / 10;
}

public record RecordedAnswer(RecordedStatistics Stats, RecordedSlopeClass[] SlopeClasses, RecordedRose Rose);

public sealed record RecordedAnswerWithGrids(
    RecordedStatistics Stats, RecordedSlopeClass[] SlopeClasses, RecordedRose Rose,
    double[] SlopePercent, double[] AspectDegrees, double[] DrainageCells, double[] HollowDepthMetres)
    : RecordedAnswer(Stats, SlopeClasses, Rose);

public sealed record RecordedStatistics(
    int Cells, double AreaHa, double Min, double Max, double Mean, double SlopeMean, double SlopeMedian, double SlopeP90,
    int DepressionCells, double DepressionHa, RecordedLowest Lowest, double CellHa);

public sealed record RecordedLowest(int K, double Z);

public sealed record RecordedSlopeClass(string Id, double? Max, double Pct, double Ha);

public sealed record RecordedRose(string[] Dirs, double[] Pct, double FlatPct);

public sealed record ReferenceProfiles(ReferenceProfile WestToEast, ReferenceProfile SouthToNorth);

public sealed record ReferenceProfile(double SpacingMetres, double SiteFromMetres, double SiteToMetres, double[] Heights);
