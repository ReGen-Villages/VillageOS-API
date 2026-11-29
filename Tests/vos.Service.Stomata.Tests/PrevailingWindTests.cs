using FluentAssertions;
using vos.Service.Stomata.Services;
using Xunit;

namespace vos.Service.Stomata.Tests;

public class PrevailingWindTests
{
    private static readonly DateTime January = new(2024, 1, 10, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime March = new(2024, 3, 10, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime May = new(2024, 5, 10, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime July = new(2024, 7, 10, 0, 0, 0, DateTimeKind.Utc);

    private static ClimateHour Wind(DateTime at, double? speed, double? direction) => new(at, null, null, speed, direction, null, null);

    private static IEnumerable<ClimateHour> Hours(DateTime from, int count, double? speed, double? direction) =>
        Enumerable.Range(0, count).Select(hour => Wind(from.AddHours(hour), speed, direction));

    private static IReadOnlyDictionary<int, double> ByMonth(IEnumerable<ClimateHour> hours, double leastSteadiness = 0.1, double utcOffsetSeconds = 0) =>
        PrevailingWind.ByMonth([.. hours.OrderBy(hour => hour.At)], TimeSpan.FromSeconds(utcOffsetSeconds), leastSteadiness);

    [Fact]
    public void Hours_all_from_one_bearing_give_that_bearing()
    {
        var named = ByMonth(Hours(January, 24, 10.0, 90.0)).Should().ContainSingle().Which;

        named.Key.Should().Be(1);
        named.Value.Should().BeApproximately(90.0, 1e-9);
    }

    [Fact]
    public void A_strong_wind_outweighs_a_weak_one_by_its_speed()
    {
        var bearing = ByMonth([Wind(July, 10.0, 90.0), Wind(July.AddHours(1), 2.0, 0.0)])[7];

        bearing.Should().BeApproximately(Math.Atan2(10, 2) * 180 / Math.PI, 1e-9);
        bearing.Should().BeApproximately(78.69, 0.005);
    }

    [Fact]
    public void Equal_winds_from_opposite_sides_give_no_prevailing_wind()
    {
        ByMonth([.. Hours(March, 5, 4.0, 0.0), .. Hours(March.AddDays(1), 5, 4.0, 180.0)]).Should().BeEmpty();
    }

    [Fact]
    public void Equal_winds_either_side_of_north_give_north_not_south()
    {
        var bearing = ByMonth([.. Hours(May, 5, 4.0, 350.0), .. Hours(May.AddDays(1), 5, 4.0, 10.0)])[5];

        Math.Min(bearing, 360 - bearing).Should().BeLessThan(1e-9);
    }

    [Theory]
    [InlineData(0.2, true)]
    [InlineData(0.25, false)]
    public void A_month_is_named_only_when_its_steadiness_reaches_the_least_steadiness(double leastSteadiness, bool named)
    {
        var hours = Hours(January, 3, 5.0, 0.0).Concat(Hours(January.AddDays(1), 2, 5.0, 180.0));

        ByMonth(hours, leastSteadiness).ContainsKey(1).Should().Be(named, "three hours from north and two from south have a steadiness of 1 / 5");
    }

    [Fact]
    public void Only_months_holding_hours_are_named()
    {
        ByMonth([.. Hours(January, 3, 10.0, 90.0), .. Hours(July, 3, 10.0, 270.0)]).Keys.Should().Equal(1, 7);
    }

    [Fact]
    public void An_hour_counts_in_the_month_of_the_sites_own_time()
    {
        var lastHourOfTheYear = new DateTime(2023, 12, 31, 23, 30, 0, DateTimeKind.Utc);

        ByMonth([Wind(lastHourOfTheYear, 5.0, 90.0)], utcOffsetSeconds: 3600).Keys.Should().Equal(1);
        ByMonth([Wind(lastHourOfTheYear, 5.0, 90.0)]).Keys.Should().Equal(12);
    }

    [Fact]
    public void An_hour_missing_its_speed_or_its_direction_or_with_a_negative_speed_changes_nothing()
    {
        var steady = Hours(January, 24, 10.0, 90.0).ToList();

        ByMonth([.. steady, Wind(January.AddDays(2), null, 270.0), Wind(January.AddDays(3), 50.0, null), Wind(January.AddDays(4), -50.0, 270.0)])
            .Should().Equal(ByMonth(steady));
    }

    [Fact]
    public void Calm_hours_weigh_nothing()
    {
        ByMonth([.. Hours(January, 24, 10.0, 90.0), .. Hours(January.AddDays(2), 100, 0.0, 270.0)])[1].Should().BeApproximately(90.0, 1e-9);
    }
}
