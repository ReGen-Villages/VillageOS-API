using FluentAssertions;
using vos.Service.EnergyBalance.Services;
using vos.Service.Shared;
using Xunit;

namespace vos.Service.EnergyBalance.Tests;

public class HourlyClimateTests
{
    private static readonly TimeSpan FourHoursAhead = TimeSpan.FromHours(4);
    private static readonly SiteOnEarth Site = new(LatitudeDegrees: 25, LongitudeDegrees: 55, ElevationMetres: 0, OffsetFromUniversalTime: FourHoursAhead);
    private static readonly ClimateAssumptions Assumptions = new(
        RooftopTiltDegrees: 0, CropsTiltDegrees: 0, new SkyAssumptions(1400, 0.1, 0.3), new TurbineCurve(3, 11.4, 25), new AirAssumptions(1.225, 101325, 8434, 287.05));

    // A reading is the mean of the hour that ends at its time, so the first of a local year is stamped 01:00.
    private static IReadOnlyList<Reading> Hourly(int firstYear, int years, double value)
    {
        var first = new DateTime(firstYear, 1, 1, 1, 0, 0, DateTimeKind.Utc) - FourHoursAhead;
        var hours = (int)(new DateTime(firstYear + years, 1, 1) - new DateTime(firstYear, 1, 1)).TotalHours;
        return [.. Enumerable.Range(0, hours).Select(hour => new Reading(first.AddHours(hour), value))];
    }

    private static SiteReadings Steady(int firstYear, int years) => new(
        Global: Hourly(firstYear, years, 0), Direct: Hourly(firstYear, years, 0), Wind: Hourly(firstYear, years, 12), Temperature: Hourly(firstYear, years, 15));

    [Fact]
    public void The_latest_complete_years_are_read_in_the_sites_own_time()
    {
        var climate = HourlyClimate.Of(Steady(2022, 4), Site, Assumptions, yearsRequested: 3)!;

        climate.Select(hour => hour.Year).Distinct().Should().Equal(2023, 2024, 2025);
        climate[0].HourOfDay.Should().Be(0);
        climate.Should().HaveCount(8760 + 8784 + 8760);
    }

    [Fact]
    public void An_hour_that_lacks_a_reading_is_left_out_and_never_filled_in()
    {
        var steady = Steady(2025, 1);
        var climate = HourlyClimate.Of(steady with { Temperature = [.. steady.Temperature.Skip(5)] }, Site, Assumptions, yearsRequested: 3)!;

        climate.Should().HaveCount(8755);
        climate[0].HourOfDay.Should().Be(5);
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void A_year_is_complete_with_8700_whole_hours(int missing, bool read)
    {
        var steady = Steady(2025, 1);

        var climate = HourlyClimate.Of(steady with { Wind = [.. steady.Wind.Skip(missing)] }, Site, Assumptions, yearsRequested: 3);

        (climate is not null).Should().Be(read);
    }

    // The sun is highest in Dubai's longitude about 12:23 on 21 June, so the hour from 12:00 to 13:00 holds the middle of the day and 1,000 W on level ground stay 1,000 W.
    [Fact]
    public void The_sun_is_taken_at_the_middle_of_the_hour_the_reading_covers()
    {
        var steady = Steady(2025, 1);
        var noon = new DateTime(2025, 6, 21, 9, 0, 0, DateTimeKind.Utc);
        var tilted = Assumptions with { RooftopTiltDegrees = 25 };
        var sunny = steady with
        {
            Global = [.. steady.Global.Select(reading => reading.At == noon ? reading with { Value = 1000 } : reading)],
            Direct = [.. steady.Direct.Select(reading => reading.At == noon ? reading with { Value = 800 } : reading)],
        };

        var hour = HourlyClimate.Of(sunny, Site, tilted, yearsRequested: 1)!.Single(hour => hour.CropsWattsPerSquareMetre > 0);

        hour.HourOfDay.Should().Be(12);
        hour.CropsWattsPerSquareMetre.Should().BeApproximately(1000, 1e-6);
        var sun = SunPosition.At(noon.AddMinutes(-30), Site.LatitudeDegrees, Site.LongitudeDegrees);
        hour.RooftopWattsPerSquareMetre.Should().BeApproximately(PanelRadiation.WattsPerSquareMetre(1000, 800, sun, 25, Site.LatitudeDegrees, Assumptions.Sky), 1e-9);
    }
}
