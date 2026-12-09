using FluentAssertions;
using vos.Service.Forage.Helpers;
using Xunit;

namespace vos.Service.Forage.Tests.Helpers;

public class LatestCompleteYearsTests
{
    private static readonly int IndiaSeconds = (int)TimeSpan.FromHours(5.5).TotalSeconds;
    private static readonly int KiribatiSeconds = (int)TimeSpan.FromHours(14).TotalSeconds;

    private static DateTimeOffset AtUtc(int year, int month, int day, int hour) => new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Of_TenYearsOnTheTenthOfNovember2026_IsTwoThousandSixteenToTwoThousandTwentyFive()
    {
        LatestCompleteYears.Of(10, AtUtc(2026, 11, 10, 9), IndiaSeconds)
            .Should().Be((new DateOnly(2016, 1, 1), new DateOnly(2025, 12, 31)));
    }

    [Fact]
    public void Of_ASiteWhoseNewYearHasBegun_CountsTheYearJustEnded()
    {
        LatestCompleteYears.Of(10, AtUtc(2025, 12, 31, 20), IndiaSeconds)
            .Should().Be((new DateOnly(2016, 1, 1), new DateOnly(2025, 12, 31)), "it is already 1 January 2026 at the site");
    }

    [Fact]
    public void Of_ASiteStillInTheOldYear_LeavesThatYearOut()
    {
        LatestCompleteYears.Of(10, AtUtc(2026, 1, 1, 2), -(int)TimeSpan.FromHours(5).TotalSeconds)
            .Should().Be((new DateOnly(2015, 1, 1), new DateOnly(2024, 12, 31)), "it is still 31 December 2025 at the site");
    }

    [Fact]
    public void Of_ASiteStatingNoOffset_JudgesTheYearWhereAYearEndsLast()
    {
        LatestCompleteYears.Of(10, AtUtc(2026, 1, 1, 11), null)
            .Should().Be((new DateOnly(2015, 1, 1), new DateOnly(2024, 12, 31)), "it is still 31 December 2025 twelve hours behind UTC");
        LatestCompleteYears.Of(10, AtUtc(2026, 1, 1, 12), null)
            .Should().Be((new DateOnly(2016, 1, 1), new DateOnly(2025, 12, 31)), "2025 has ended everywhere");
    }

    [Fact]
    public void Of_AnOffsetNoPlaceKeeps_IsReadAsNoOffset()
    {
        LatestCompleteYears.Of(10, AtUtc(2026, 1, 1, 11), KiribatiSeconds + 3600)
            .Should().Be(LatestCompleteYears.Of(10, AtUtc(2026, 1, 1, 11), null));
    }

    [Fact]
    public void Of_TheFurthestOffsetAhead_IsStillASitesOwn()
    {
        LatestCompleteYears.Of(10, AtUtc(2025, 12, 31, 11), KiribatiSeconds)
            .Should().Be((new DateOnly(2016, 1, 1), new DateOnly(2025, 12, 31)), "it is 1 January 2026 at fourteen hours ahead");
    }
}
