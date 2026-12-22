using FluentAssertions;
using vos.Service.Stomata.Services;
using Xunit;

namespace vos.Service.Stomata.Tests;

// The expected values are the United States Naval Observatory's, from its one-day and celestial navigation tables for 2026.
public class SunPathTests
{
    private const double TwoMinutes = 2.0 / 60;
    private const double OneDegree = 1.0;

    private static double Hour(string clock) => TimeOnly.Parse(clock, System.Globalization.CultureInfo.InvariantCulture).ToTimeSpan().TotalHours;

    [Theory]
    [InlineData(-26, 28, 2, "2026-01-15", "05:30", "19:05", 85.081, 114.069, 245.994)]
    [InlineData(-26, 28, 2, "2026-03-15", "06:09", "18:24", 66.051, 92.808, 267.460)]
    [InlineData(-26, 28, 2, "2026-06-15", "06:53", "17:24", 40.683, 64.313, 295.700)]
    [InlineData(-26, 28, 2, "2026-09-15", "06:06", "18:01", 61.061, 86.981, 272.792)]
    [InlineData(-26, 28, 2, "2026-12-15", "05:10", "18:56", 87.275, 116.565, 243.428)]
    [InlineData(41.5, -70.5, -5, "2026-01-15", "07:06", "16:37", 27.469, 117.841, 242.223)]
    [InlineData(41.5, -70.5, -5, "2026-03-15", "05:54", "17:49", 46.557, 92.044, 268.328)]
    [InlineData(41.5, -70.5, -5, "2026-06-15", "04:08", "19:18", 71.828, 57.297, 302.871)]
    [InlineData(41.5, -70.5, -5, "2026-09-15", "05:22", "17:51", 51.333, 85.278, 274.356)]
    [InlineData(41.5, -70.5, -5, "2026-12-15", "07:01", "16:13", 25.212, 120.923, 238.993)]
    [InlineData(49, 0, 0, "2026-06-15", "03:55", "20:06", 64.320, 51.660, 308.353)]
    [InlineData(49, 0, 0, "2026-12-15", "07:47", "16:03", 17.721, 125.778, 234.167)]
    [InlineData(0, 0, 0, "2026-06-15", "05:57", "18:04", 66.680, 66.688, 293.332)]
    [InlineData(70, 20, 1, "2026-03-15", "06:03", "17:37", 17.957, 94.029, 266.557)]
    [InlineData(70, 20, 1, "2026-09-15", "04:52", "18:16", 22.930, 78.782, 280.562)]
    public void A_days_sun_is_the_almanacs(
        double latitude, double longitude, double offsetHours, string day, string rises, string sets,
        double noonHeight, double riseBearing, double setBearing)
    {
        var sun = SunPath.On(DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), latitude, longitude, TimeSpan.FromHours(offsetHours));

        sun.SunriseHour.Should().BeApproximately(Hour(rises), TwoMinutes);
        sun.SunsetHour.Should().BeApproximately(Hour(sets), TwoMinutes);
        (sun.SunsetHour - sun.SunriseHour).Should().BeApproximately(Hour(sets) - Hour(rises), TwoMinutes);
        sun.NoonHeightDegrees.Should().BeApproximately(noonHeight, OneDegree);
        sun.SunriseBearingDegrees.Should().BeApproximately(riseBearing, OneDegree);
        sun.SunsetBearingDegrees.Should().BeApproximately(setBearing, OneDegree);
    }

    [Fact]
    public void At_midsummer_the_sun_stands_no_further_north_than_its_greatest_declination()
    {
        var fromTheZenith = 90 - SunPath.On(new DateOnly(2026, 6, 21), 0, 0, null).NoonHeightDegrees;

        fromTheZenith.Should().BeInRange(23.4, 23.45);
    }

    [Theory]
    [InlineData("2026-06-15", 43.318)]
    [InlineData("2026-12-15", -3.26)]
    public void A_day_the_sun_never_crosses_the_horizon_has_a_noon_height_and_no_sunrise_or_sunset(string day, double noonHeight)
    {
        var sun = SunPath.On(DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), 70, 20, TimeSpan.FromHours(1));

        sun.NoonHeightDegrees.Should().BeApproximately(noonHeight, 0.1);
        sun.SunriseBearingDegrees.Should().BeNull();
        sun.SunsetBearingDegrees.Should().BeNull();
        sun.SunriseHour.Should().BeNull();
        sun.SunsetHour.Should().BeNull();
    }

    [Fact]
    public void Without_the_offset_the_heights_and_bearings_are_known_and_the_hours_are_not()
    {
        var sun = SunPath.On(new DateOnly(2026, 6, 15), 49, 0, null);

        sun.NoonHeightDegrees.Should().BeApproximately(64.320, OneDegree);
        sun.SunriseBearingDegrees.Should().BeApproximately(51.660, OneDegree);
        sun.SunriseHour.Should().BeNull();
        sun.SunsetHour.Should().BeNull();
    }
}
