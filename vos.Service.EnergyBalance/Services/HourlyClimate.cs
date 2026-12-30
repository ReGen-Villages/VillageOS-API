using vos.Service.Shared;

namespace vos.Service.EnergyBalance.Services;

public sealed record SiteOnEarth(double LatitudeDegrees, double LongitudeDegrees, double ElevationMetres, TimeSpan OffsetFromUniversalTime);

// Radiation in watts per square metre on level ground, wind in metres per second, temperature in degrees Celsius.
public sealed record SiteReadings(
    IReadOnlyList<Reading> Global, IReadOnlyList<Reading> Direct, IReadOnlyList<Reading> Wind, IReadOnlyList<Reading> Temperature);

public sealed record ClimateAssumptions(
    double RooftopTiltDegrees, double CropsTiltDegrees, SkyAssumptions Sky, TurbineCurve Turbine, AirAssumptions Air);

public readonly record struct ClimateHour(
    int Year, int HourOfDay, double RooftopWattsPerSquareMetre, double CropsWattsPerSquareMetre, double WindShareOfRatedPower);

public static class HourlyClimate
{
    private const int HoursOfACompleteYear = 8700;
    private static readonly TimeSpan FromTheMiddleOfTheHourToItsEnd = TimeSpan.FromMinutes(30);

    // A reading is the mean of the hour that ends at its time. Null when no year is complete.
    public static IReadOnlyList<ClimateHour>? Of(SiteReadings readings, SiteOnEarth site, ClimateAssumptions assumptions, int yearsRequested)
    {
        var direct = ByTime(readings.Direct);
        var wind = ByTime(readings.Wind);
        var temperature = ByTime(readings.Temperature);

        var years = readings.Global
            .Where(reading => direct.ContainsKey(reading.At) && wind.ContainsKey(reading.At) && temperature.ContainsKey(reading.At))
            .DistinctBy(reading => reading.At)
            .GroupBy(reading => LocalMiddleOf(reading.At).Year)
            .Where(year => year.Count() >= HoursOfACompleteYear)
            .OrderBy(year => year.Key)
            .TakeLast(yearsRequested)
            .ToList();
        if (years.Count == 0) return null;

        return [.. years.SelectMany(year => year.OrderBy(reading => reading.At)).Select(HourOf)];

        DateTime LocalMiddleOf(DateTime end) => end - FromTheMiddleOfTheHourToItsEnd + site.OffsetFromUniversalTime;

        ClimateHour HourOf(Reading global)
        {
            var local = LocalMiddleOf(global.At);
            var sun = SunPosition.At(global.At - FromTheMiddleOfTheHourToItsEnd, site.LatitudeDegrees, site.LongitudeDegrees);
            return new ClimateHour(
                local.Year,
                local.Hour,
                OnPanel(assumptions.RooftopTiltDegrees),
                OnPanel(assumptions.CropsTiltDegrees),
                WindPower.ShareOfRatedPower(
                    wind[global.At], temperature[global.At], site.ElevationMetres, assumptions.Turbine, assumptions.Air));

            double OnPanel(double tiltDegrees) => PanelRadiation.WattsPerSquareMetre(
                global.Value, direct[global.At], sun, tiltDegrees, site.LatitudeDegrees, assumptions.Sky);
        }
    }

    private static Dictionary<DateTime, double> ByTime(IReadOnlyList<Reading> readings)
    {
        var byTime = new Dictionary<DateTime, double>(readings.Count);
        foreach (var reading in readings) byTime[reading.At] = reading.Value;
        return byTime;
    }
}
