namespace vos.Service.Forage.Helpers;

public static class LatestCompleteYears
{
    // Judged in UTC, never by a site's own offset, because a new site's sources are planned before its offset is known.
    public static (DateOnly Start, DateOnly End) Of(int years, int daysUntilYearCounts, DateTimeOffset now)
    {
        var lastYear = now.UtcDateTime.AddDays(-daysUntilYearCounts).Year - 1;
        return (new DateOnly(lastYear - years + 1, 1, 1), new DateOnly(lastYear, 12, 31));
    }
}
