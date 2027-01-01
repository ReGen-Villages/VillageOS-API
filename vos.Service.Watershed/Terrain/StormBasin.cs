namespace vos.Service.Watershed.Terrain;

// The land that drains to the basin, without the basin's own surface.
public sealed record DrainedLand(double RoofAndPavingSquareMetres, double PlantedSquareMetres, double Slope)
{
    public double SquareMetres => RoofAndPavingSquareMetres + PlantedSquareMetres;
}

public sealed record StormBasinInputs(double FlowPathPerSideOfTheLand, double OversizeFactor, double? StatedLargestOutflowCubicMetresPerSecond);

public sealed record StormBasin(double StorageCubicMetres, double? DecidingStormMinutes, double OpenGroundOutflowCubicMetresPerSecond)
{
    private const double SecondsAnHourByMillimetresAMetre = 3.6e6;

    // For a storm of each length, the water that arrives less what may leave. The outflow is that of the open ground before the village, unless a limit is stated.
    public static StormBasin Of(DrainedLand land, RunoffInputs runoff, StormBasinInputs basin, DesignStormRain storm)
    {
        var area = land.SquareMetres;
        if (area <= 0) return new(0, null, 0);

        double Raised(double coefficient) => Math.Min(1, coefficient * storm.RunoffCoefficientMultiplier);
        var village = Raised((land.RoofAndPavingSquareMetres * runoff.RoofAndPavingCoefficient + land.PlantedSquareMetres * runoff.PlantedGroundCoefficient) / area);
        var openGroundMinutes = TimeOfConcentration.MinutesOver(
            basin.FlowPathPerSideOfTheLand * Math.Sqrt(area), Math.Max(runoff.SmallestOverlandSlope, land.Slope), runoff, storm.Rain);
        var openGroundOutflow = Raised(runoff.OpenGroundCoefficient) * storm.Rain.MillimetresPerHourOver(openGroundMinutes) * area / SecondsAnHourByMillimetresAMetre;
        var outflow = basin.StatedLargestOutflowCubicMetresPerSecond ?? openGroundOutflow;

        double Held(double minutes) => village * storm.Rain.MillimetresPerHourOver(minutes) * (minutes / 60) / 1000 * area - outflow * minutes * 60;
        var deciding = storm.Rain.DurationsMinutes.Where(minutes => minutes >= runoff.ShortestTimeOfConcentrationMinutes)
            .Select(minutes => (Minutes: minutes, CubicMetres: Held(minutes)))
            .Where(length => length.CubicMetres > 0)
            .OrderByDescending(length => length.CubicMetres).Take(1).ToList();
        return deciding.Count > 0
            ? new(deciding[0].CubicMetres * basin.OversizeFactor, deciding[0].Minutes, openGroundOutflow)
            : new(0, null, openGroundOutflow);
    }
}
