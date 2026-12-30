using FluentAssertions;
using vos.Service.Shared;
using vos.Service.Stomata.Services;
using Xunit;

namespace vos.Service.Stomata.Tests;

public class SnowWaterTests
{
    private static readonly DateTime FirstHour = new(2025, 1, 10, 6, 0, 0, DateTimeKind.Utc);

    private static IReadOnlyList<Reading> Hourly(params double[] values) => [.. values.Select((value, at) => new Reading(FirstHour.AddHours(at), value))];

    [Fact]
    public void An_hours_snow_is_its_precipitation_less_its_rain()
    {
        var snow = SnowWater.InEachHour(Hourly(2.0, 1.2, 0.0), Hourly(0.5, 0.0, 0.0)).ToList();

        snow.Select(reading => reading.At).Should().Equal(FirstHour, FirstHour.AddHours(1), FirstHour.AddHours(2));
        snow.Select(reading => reading.Value).Should().Equal([1.5, 1.2, 0.0], (read, expected) => Math.Abs(read - expected) < 1e-9);
    }

    [Fact]
    public void An_hour_whose_rounded_rain_is_more_than_its_precipitation_has_no_snow()
    {
        SnowWater.InEachHour(Hourly(0.2), Hourly(0.3)).Should().ContainSingle().Which.Value.Should().Be(0);
    }

    [Fact]
    public void Snow_is_written_with_no_more_digits_than_the_source_can_mean()
    {
        SnowWater.InEachHour(Hourly(0.3), Hourly(0.1)).Should().ContainSingle().Which.Value.Should().Be(0.2);
    }

    [Fact]
    public void An_hour_missing_either_reading_has_none()
    {
        SnowWater.InEachHour(Hourly(1.0, 2.0), Hourly(0.4)).Should().ContainSingle().Which.At.Should().Be(FirstHour);
        SnowWater.InEachHour(Hourly(1.0), []).Should().BeEmpty();
        SnowWater.InEachHour([], Hourly(1.0)).Should().BeEmpty();
    }

    [Fact]
    public void Where_an_hour_was_received_twice_the_last_one_is_used()
    {
        IReadOnlyList<Reading> receivedTwice = [new(FirstHour, 5.0), new(FirstHour, 2.0)];

        SnowWater.InEachHour(receivedTwice, Hourly(0.5)).Should().ContainSingle().Which.Value.Should().Be(1.5);
    }
}
