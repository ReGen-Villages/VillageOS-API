namespace vos.Service.EnergyBalance.Services;

public sealed record SkyAssumptions(double DirectNormalCapWattsPerSquareMetre, double LowestSunCosine, double GroundReflectance);

public static class PanelRadiation
{
    // Global and direct are on level ground. The sky's diffuse radiation is taken as equal from every direction.
    public static double WattsPerSquareMetre(
        double global, double direct, SunPosition sun, double tiltDegrees, double latitudeDegrees, SkyAssumptions sky)
    {
        if (global <= 0) return 0;

        var tilt = SunPosition.Radians(tiltDegrees);
        var facing = latitudeDegrees >= 0 ? Math.PI : 0;
        var zenithSine = Math.Sqrt(Math.Max(0, 1 - sun.ZenithCosine * sun.ZenithCosine));
        var incidenceCosine = sun.ZenithCosine * Math.Cos(tilt) + zenithSine * Math.Sin(tilt) * Math.Cos(sun.AzimuthRadians - facing);

        // Near the horizon the division by the cosine makes a small error in the reading very large.
        var directNormal = sun.ZenithCosine > sky.LowestSunCosine
            ? Math.Min(sky.DirectNormalCapWattsPerSquareMetre, direct / sun.ZenithCosine)
            : 0;
        var diffuse = Math.Max(0, global - direct);
        return directNormal * Math.Max(0, incidenceCosine)
            + diffuse * (1 + Math.Cos(tilt)) / 2
            + global * sky.GroundReflectance * (1 - Math.Cos(tilt)) / 2;
    }
}
