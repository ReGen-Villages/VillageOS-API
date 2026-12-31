using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// The reference parcel's areas: a built area of 6.5735 ha, and 5.3573 ha of greenhouses beside it.
public class WastePlantTests
{
    private static readonly double BuiltRadius = CircleRadius.OfArea(65_735);
    private static readonly double GreenhouseRadius = CircleRadius.OfArea(65_735 + 53_573);

    private static Point Downwind(double windFromDegrees, double builtRadius, double greenhouseRadius) =>
        WastePlant.Downwind(new Point(0, 0), builtRadius, greenhouseRadius, 300, windFromDegrees, DemoAssumptions.WastePlant);

    [Fact]
    public void The_plant_stands_the_buffer_beyond_the_built_area_twelve_degrees_off_downwind()
    {
        var place = Downwind(225, BuiltRadius, GreenhouseRadius);

        place.East.Should().BeApproximately((BuiltRadius + 300) * Math.Sin(33 * Math.PI / 180), 1e-9);
        place.North.Should().BeApproximately((BuiltRadius + 300) * Math.Cos(33 * Math.PI / 180), 1e-9);
    }

    [Fact]
    public void Where_the_greenhouses_reach_further_than_the_buffer_the_plant_stands_clear_of_them()
    {
        var greenhouses = CircleRadius.OfArea(10_000 + 400_000);

        var place = Downwind(225, CircleRadius.OfArea(10_000), greenhouses);

        place.DistanceTo(new Point(0, 0)).Should().BeApproximately(greenhouses + 30, 1e-9);
    }

    [Fact]
    public void A_wind_from_the_south_puts_the_plant_just_west_of_north()
    {
        var place = Downwind(180, 50, GreenhouseRadius);

        place.East.Should().BeApproximately(350 * Math.Sin(-12 * Math.PI / 180), 1e-9);
        place.North.Should().BeApproximately(350 * Math.Cos(12 * Math.PI / 180), 1e-9);
    }
}
