namespace vos.Service.EnergyBalance.Services;

public sealed record TurbineCurve(double CutInMetresPerSecond, double RatedMetresPerSecond, double CutOutMetresPerSecond);

public sealed record AirAssumptions(
    double ReferenceDensityKilogramsPerCubicMetre,
    double SeaLevelPressurePascals,
    double PressureScaleHeightMetres,
    double DryAirGasConstantJoulesPerKilogramKelvin);

public static class WindPower
{
    private const double KelvinAtZeroCelsius = 273.15;

    // The power in the wind grows with the air's density and the cube of the speed, so thin air works as a slower wind.
    public static double ShareOfRatedPower(
        double windMetresPerSecond, double temperatureCelsius, double elevationMetres, TurbineCurve curve, AirAssumptions air)
    {
        var pressure = air.SeaLevelPressurePascals * Math.Exp(-elevationMetres / air.PressureScaleHeightMetres);
        var density = pressure / (air.DryAirGasConstantJoulesPerKilogramKelvin * (temperatureCelsius + KelvinAtZeroCelsius));
        var wind = windMetresPerSecond * Math.Cbrt(density / air.ReferenceDensityKilogramsPerCubicMetre);

        if (wind < curve.CutInMetresPerSecond || wind >= curve.CutOutMetresPerSecond) return 0;
        if (wind >= curve.RatedMetresPerSecond) return 1;
        return (Cubed(wind) - Cubed(curve.CutInMetresPerSecond)) / (Cubed(curve.RatedMetresPerSecond) - Cubed(curve.CutInMetresPerSecond));
    }

    private static double Cubed(double value) => value * value * value;
}
