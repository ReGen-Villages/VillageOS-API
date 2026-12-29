using FluentAssertions;
using vos.Service.Shared;
using vos.Service.WaterReserve.Services;
using Xunit;

namespace vos.Service.WaterReserve.Tests;

public class RainRecordTests
{
    [Fact]
    public void A_reading_belongs_to_the_day_its_midnight_starts_at_the_site()
    {
        var record = RainRecords.Record(2001, 10);

        record.Days[0].Should().Be(new RainDay(new DateOnly(2001, 1, 1), 10));
        record.Days[^1].Day.Should().Be(new DateOnly(2001, 12, 31));
    }

    [Fact]
    public void The_years_are_summed_and_a_statistic_is_the_nearest_year()
    {
        var record = RainRecords.Record(2001, 50, 10, 40, 20, 30);

        record.YearsRead.Should().Be(5);
        (record.FirstYear, record.LastYear).Should().Be((2001, 2005));
        record.MedianMillimetresPerYear.Should().Be(30);
        record.TwentiethPercentileMillimetresPerYear.Should().Be(20);
        record.EightiethPercentileMillimetresPerYear.Should().Be(40);
        record.MinimumMillimetresPerYear.Should().Be(10);
        record.MaximumMillimetresPerYear.Should().Be(50);
    }

    [Fact]
    public void A_year_short_of_365_days_is_left_out()
    {
        var readings = RainRecords.Readings(2001, 10, 20)
            .Where(reading => reading.At != RainRecords.MidnightAtTheSite(new DateOnly(2002, 7, 1))).ToList();

        RainRecord.Over(readings, RainRecords.Offset, 35)!.LastYear.Should().Be(2001);
    }

    [Fact]
    public void Only_the_latest_years_asked_for_are_read()
    {
        var record = RainRecord.Over(RainRecords.Readings(2001, 10, 20, 30), RainRecords.Offset, yearsRequested: 2)!;

        (record.FirstYear, record.LastYear, record.YearsRead).Should().Be((2002, 2003, 2));
    }

    [Fact]
    public void Of_two_readings_of_one_day_the_later_received_stands()
    {
        var readings = RainRecords.Readings(2001, 10).Append(new Reading(RainRecords.MidnightAtTheSite(new DateOnly(2001, 1, 1)), 25)).ToList();

        RainRecord.Over(readings, RainRecords.Offset, 35)!.MaximumMillimetresPerYear.Should().Be(25);
    }

    [Fact]
    public void The_wettest_ten_days_share_is_their_part_of_all_the_rain()
    {
        var twentyWetDays = RainRecords.DaysOf(2001)
            .Select(day => new Reading(RainRecords.MidnightAtTheSite(day), day.DayOfYear switch { <= 10 => 3, <= 20 => 1, _ => 0 })).ToList();

        RainRecord.Over(twentyWetDays, RainRecords.Offset, 35)!.WettestTenDaysShare.Should().BeApproximately(30.0 / 40, 1e-12);
    }

    [Fact]
    public void A_record_without_rain_has_no_wettest_days_share() =>
        RainRecords.Record(2001, 0).WettestTenDaysShare.Should().BeNull();

    [Fact]
    public void No_complete_year_is_no_record() =>
        RainRecord.Over([new Reading(RainRecords.MidnightAtTheSite(new DateOnly(2001, 1, 1)), 10)], RainRecords.Offset, 35).Should().BeNull();
}
