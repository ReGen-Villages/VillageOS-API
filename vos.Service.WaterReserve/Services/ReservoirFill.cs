namespace vos.Service.WaterReserve.Services;

// RoofRainToReservoirsShare is the part of all roof rain that arrives, after what the roofs lose.
public sealed record ReservoirCatchment(
    double LandHectares,
    double LandCurveNumber,
    double ShapedHectares,
    double ShapedCurveNumber,
    double StreetsAndParkingHectares,
    double StreetDepressionStorageMillimetres,
    double CollectionEfficiencyShare,
    double RoofHectares,
    double RoofRainToReservoirsShare);

public sealed record ReservoirDemand(double VolumeCubicMetres, double EvaporationCubicMetresPerYear, int MostYearsSimulated);

public sealed record WaterImport(double CubicMetresPerYear, double Years)
{
    public static readonly WaterImport None = new(0, 0);
}

public sealed record YearsToFill(double? Median, double? TwentiethPercentile, double? EightiethPercentile, int StartsThatNeverFill);

public sealed class ReservoirFill
{
    private const double CubicMetresPerHectareMillimetre = 10;
    private const int DaysOfARate = 365;
    private const double DaysPerYear = 365.25;

    private readonly RainRecord _rain;
    private readonly double[] _yieldByDay;

    public ReservoirFill(RainRecord rain, ReservoirCatchment catchment)
    {
        _rain = rain;
        _yieldByDay = [.. rain.Days.Select(day => YieldCubicMetres(day.Millimetres, catchment))];
        YieldMeanCubicMetresPerYear = _yieldByDay.Sum() / rain.YearsRead;
    }

    public double YieldMeanCubicMetresPerYear { get; }

    public double OverflowMeanCubicMetresPerYear(ReservoirDemand demand) =>
        Math.Max(0, YieldMeanCubicMetresPerYear - demand.EvaporationCubicMetresPerYear);

    public YearsToFill YearsToFill(ReservoirDemand demand, WaterImport import)
    {
        // A start that never fills ranks after every one that does, so leaving it out cannot make the fill look shorter.
        var years = _rain.StartsOfYears.Select(start => YearsFrom(start, demand, import))
            .OrderBy(filled => filled ?? double.PositiveInfinity).ToList();
        return new YearsToFill(
            years[Rank.Of(0.5, years.Count)], years[Rank.Of(0.2, years.Count)], years[Rank.Of(0.8, years.Count)],
            years.Count(filled => filled is null));
    }

    private double? YearsFrom(int start, ReservoirDemand demand, WaterImport import)
    {
        var importPerDay = import.CubicMetresPerYear / DaysOfARate;
        var importDays = import.Years * DaysOfARate;
        var evaporationPerDay = demand.EvaporationCubicMetresPerYear / DaysOfARate;
        var mostDays = demand.MostYearsSimulated * DaysOfARate;

        var held = 0.0;
        for (var day = 0; day < mostDays; day++)
        {
            held += _yieldByDay[(start + day) % _yieldByDay.Length] + (day < importDays ? importPerDay : 0) - evaporationPerDay;
            if (held >= demand.VolumeCubicMetres) return (day + 1) / DaysPerYear;
            held = Math.Max(0, held);
        }
        return null;
    }

    private static double YieldCubicMetres(double rainMillimetres, ReservoirCatchment catchment)
    {
        var overGround = catchment.LandHectares * CurveNumberRunoff.Millimetres(rainMillimetres, catchment.LandCurveNumber)
            + catchment.ShapedHectares * CurveNumberRunoff.Millimetres(rainMillimetres, catchment.ShapedCurveNumber)
            + catchment.StreetsAndParkingHectares * StreetRunoff.Millimetres(rainMillimetres, catchment.StreetDepressionStorageMillimetres);
        var offRoofs = catchment.RoofHectares * rainMillimetres * catchment.RoofRainToReservoirsShare;
        return CubicMetresPerHectareMillimetre * (overGround * catchment.CollectionEfficiencyShare + offRoofs);
    }
}
