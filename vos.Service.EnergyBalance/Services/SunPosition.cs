namespace vos.Service.EnergyBalance.Services;

// The azimuth is counted from north, clockwise.
public readonly record struct SunPosition(double ZenithCosine, double AzimuthRadians)
{
    private const double DaysInYear = 365;
    private const double MinutesPerDegree = 4;

    // The low-accuracy solar equations of the National Oceanic and Atmospheric Administration's Global Monitoring Laboratory.
    public static SunPosition At(DateTime universalTime, double latitudeDegrees, double longitudeDegrees)
    {
        var minutes = universalTime.TimeOfDay.TotalMinutes;
        var year = 2 * Math.PI / DaysInYear * (universalTime.DayOfYear - 1 + (minutes / 60 - 12) / 24);
        var equationOfTimeMinutes = 229.18 * (0.000075 + 0.001868 * Math.Cos(year) - 0.032077 * Math.Sin(year)
            - 0.014615 * Math.Cos(2 * year) - 0.040849 * Math.Sin(2 * year));
        var declination = 0.006918 - 0.399912 * Math.Cos(year) + 0.070257 * Math.Sin(year) - 0.006758 * Math.Cos(2 * year)
            + 0.000907 * Math.Sin(2 * year) - 0.002697 * Math.Cos(3 * year) + 0.00148 * Math.Sin(3 * year);

        var latitude = Radians(latitudeDegrees);
        var hourAngle = Radians((minutes + equationOfTimeMinutes) / MinutesPerDegree + longitudeDegrees - 180);
        var zenithCosine = Math.Sin(latitude) * Math.Sin(declination) + Math.Cos(latitude) * Math.Cos(declination) * Math.Cos(hourAngle);
        var azimuth = Math.PI + Math.Atan2(
            Math.Sin(hourAngle), Math.Cos(hourAngle) * Math.Sin(latitude) - Math.Tan(declination) * Math.Cos(latitude));
        return new SunPosition(zenithCosine, azimuth);
    }

    internal static double Radians(double degrees) => degrees * Math.PI / 180;
}
