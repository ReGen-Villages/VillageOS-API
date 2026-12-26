namespace vos.Service.Stomata.Services;

public sealed record DaysSun(
    double NoonHeightDegrees, double? SunriseBearingDegrees, double? SunsetBearingDegrees, double? SunriseHour, double? SunsetHour);

// The method of the United States National Oceanic and Atmospheric Administration's solar calculator, after Meeus, Astronomical Algorithms.
public static class SunPath
{
    // The sun's middle is this far under the horizon when its upper edge touches it: its radius and the air's bending of light.
    private const double HeightAtTheHorizonDegrees = -0.833;
    private const double DegreesAnHour = 15;
    private const double JulianDayBeforeTheFirstDate = 1721425.5;
    private const double JulianDayOfTheYear2000 = 2451545;
    private const double DaysACentury = 36525;

    public static DaysSun On(DateOnly day, double latitude, double longitude, TimeSpan? utcOffset)
    {
        var noon = NoonHour(day, longitude, 12 - longitude / DegreesAnHour);
        var noonHeight = 90 - Math.Abs(latitude - SunAt(day, noon).DeclinationDegrees);
        if (Crossing(day, latitude, longitude, noon, -1) is not { } rise || Crossing(day, latitude, longitude, noon, 1) is not { } set)
            return new(noonHeight, null, null, null, null);
        return new(noonHeight, rise.BearingDegrees, set.BearingDegrees, rise.Hour + utcOffset?.TotalHours, set.Hour + utcOffset?.TotalHours);
    }

    private static double NoonHour(DateOnly day, double longitude, double atHour) =>
        12 - longitude / DegreesAnHour - SunAt(day, atHour).EquationOfTimeMinutes / 60;

    // The declination moves during the day, so the crossing is worked out again at the hour the step before gave.
    private static (double Hour, double BearingDegrees)? Crossing(DateOnly day, double latitude, double longitude, double noon, int side)
    {
        var hour = noon;
        for (var step = 0; step < 3; step++)
        {
            var declination = SunAt(day, hour).DeclinationDegrees;
            var cosineOfHourAngle = (Sine(HeightAtTheHorizonDegrees) - Sine(latitude) * Sine(declination)) / (Cosine(latitude) * Cosine(declination));
            if (!(Math.Abs(cosineOfHourAngle) <= 1)) return null;
            hour = NoonHour(day, longitude, hour) + side * Degrees(Math.Acos(cosineOfHourAngle)) / DegreesAnHour;
        }

        var cosineOfBearing = (Sine(SunAt(day, hour).DeclinationDegrees) - Sine(latitude) * Sine(HeightAtTheHorizonDegrees))
            / (Cosine(latitude) * Cosine(HeightAtTheHorizonDegrees));
        var fromNorth = Degrees(Math.Acos(Math.Clamp(cosineOfBearing, -1, 1)));
        return (hour, side < 0 ? fromNorth : 360 - fromNorth);
    }

    private static (double DeclinationDegrees, double EquationOfTimeMinutes) SunAt(DateOnly day, double universalHour)
    {
        var century = (day.DayNumber + JulianDayBeforeTheFirstDate + universalHour / 24 - JulianDayOfTheYear2000) / DaysACentury;
        var meanLongitude = (280.46646 + century * (36000.76983 + century * 0.0003032)) % 360;
        var meanAnomaly = 357.52911 + century * (35999.05029 - 0.0001537 * century);
        var eccentricity = 0.016708634 - century * (0.000042037 + 0.0000001267 * century);
        var equationOfCentre = Sine(meanAnomaly) * (1.914602 - century * (0.004817 + 0.000014 * century))
            + Sine(2 * meanAnomaly) * (0.019993 - 0.000101 * century) + Sine(3 * meanAnomaly) * 0.000289;
        var moonsNode = 125.04 - 1934.136 * century;
        var apparentLongitude = meanLongitude + equationOfCentre - 0.00569 - 0.00478 * Sine(moonsNode);
        var tilt = 23 + (26 + (21.448 - century * (46.815 + century * (0.00059 - century * 0.001813))) / 60) / 60 + 0.00256 * Cosine(moonsNode);
        var declination = Degrees(Math.Asin(Sine(tilt) * Sine(apparentLongitude)));
        var halfTilt = Math.Pow(Sine(tilt / 2) / Cosine(tilt / 2), 2);
        var equationOfTime = 4 * Degrees(
            halfTilt * Sine(2 * meanLongitude) - 2 * eccentricity * Sine(meanAnomaly)
            + 4 * eccentricity * halfTilt * Sine(meanAnomaly) * Cosine(2 * meanLongitude)
            - 0.5 * halfTilt * halfTilt * Sine(4 * meanLongitude) - 1.25 * eccentricity * eccentricity * Sine(2 * meanAnomaly));
        return (declination, equationOfTime);
    }

    private static double Sine(double degrees) => Math.Sin(degrees * Math.PI / 180);

    private static double Cosine(double degrees) => Math.Cos(degrees * Math.PI / 180);

    private static double Degrees(double radians) => radians * 180 / Math.PI;
}
