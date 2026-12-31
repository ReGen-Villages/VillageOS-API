using FluentAssertions;
using vos.Service.EnergyBalance.Services;
using Xunit;

namespace vos.Service.EnergyBalance.Tests;

public class SunAndWindTests
{
    private static readonly SkyAssumptions Sky = new(DirectNormalCapWattsPerSquareMetre: 1400, LowestSunCosine: 0.1, GroundReflectance: 0.3);
    private static readonly TurbineCurve Curve = new(CutInMetresPerSecond: 3, RatedMetresPerSecond: 11.4, CutOutMetresPerSecond: 25);
    private static readonly AirAssumptions Air = new(
        ReferenceDensityKilogramsPerCubicMetre: 1.225, SeaLevelPressurePascals: 101325, PressureScaleHeightMetres: 8434,
        DryAirGasConstantJoulesPerKilogramKelvin: 287.05);

    // The worked example of NREL's Solar Position Algorithm (Reda and Andreas, NREL/TP-560-34302): zenith 50.11 and azimuth 194.34 degrees.
    [Fact]
    public void The_sun_stands_where_the_published_example_puts_it()
    {
        var sun = SunPosition.At(new DateTime(2003, 10, 17, 19, 30, 30, DateTimeKind.Utc), latitudeDegrees: 39.742476, longitudeDegrees: -105.1786);

        Degrees(Math.Acos(sun.ZenithCosine)).Should().BeApproximately(50.11, 0.3);
        Degrees(sun.AzimuthRadians).Should().BeApproximately(194.34, 0.3);
    }

    [Fact]
    public void A_flat_panel_gets_the_radiation_of_level_ground()
    {
        var sun = new SunPosition(ZenithCosine: 0.5, AzimuthRadians: Math.PI);

        PanelRadiation.WattsPerSquareMetre(global: 600, direct: 400, sun, tiltDegrees: 0, latitudeDegrees: 25, Sky).Should().BeApproximately(600, 1e-9);
    }

    // The sun stands 60 degrees from the zenith and the panel leans 60 degrees towards it, so the 800 W of direct sun (400 / 0.5) arrive square on.
    // The panel sees 3/4 of the sky's 200 W and 1/4 of the 180 W the ground gives back.
    [Theory]
    [InlineData(25, Math.PI)]
    [InlineData(-25, 0)]
    public void A_tilted_panel_faces_the_equator(double latitude, double azimuth)
    {
        var sun = new SunPosition(ZenithCosine: 0.5, AzimuthRadians: azimuth);

        PanelRadiation.WattsPerSquareMetre(global: 600, direct: 400, sun, tiltDegrees: 60, latitude, Sky)
            .Should().BeApproximately(800 + 200 * 0.75 + 600 * 0.3 * 0.25, 1e-9);
    }

    [Fact]
    public void Direct_sun_near_the_horizon_is_left_out_and_strong_direct_sun_is_capped()
    {
        PanelRadiation.WattsPerSquareMetre(global: 60, direct: 20, new SunPosition(0.1, Math.PI), tiltDegrees: 0, latitudeDegrees: 25, Sky)
            .Should().BeApproximately(40, 1e-9);
        PanelRadiation.WattsPerSquareMetre(global: 500, direct: 400, new SunPosition(0.2, Math.PI), tiltDegrees: 0, latitudeDegrees: 25, Sky)
            .Should().BeApproximately(1400 * 0.2 + 100, 1e-9);
    }

    // At 8 m/s in air of the reference density: (512 - 27) / (1481.544 - 27).
    [Theory]
    [InlineData(2.9, 0)]
    [InlineData(8, 0.333438)]
    [InlineData(11.4, 1)]
    [InlineData(24.9, 1)]
    [InlineData(25, 0)]
    public void A_turbine_gives_its_share_of_the_rated_power_between_cut_in_and_cut_out(double windMetresPerSecond, double share) =>
        WindPower.ShareOfRatedPower(windMetresPerSecond, TemperatureAtReferenceDensity, elevationMetres: 0, Curve, Air).Should().BeApproximately(share, 1e-5);

    // Air at 1,000 m and 35 degrees weighs 1.0175 kg a cubic metre, so 8 m/s works as 7.5197 m/s.
    [Fact]
    public void Thin_warm_air_gives_less_power() =>
        WindPower.ShareOfRatedPower(8, temperatureCelsius: 35, elevationMetres: 1000, Curve, Air).Should().BeApproximately(0.27378, 1e-4);

    private const double TemperatureAtReferenceDensity = 101325 / (287.05 * 1.225) - 273.15;

    private static double Degrees(double radians) => radians * 180 / Math.PI;
}
