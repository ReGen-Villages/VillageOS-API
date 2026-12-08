namespace vos.Service.Forage.Helpers;

public static class LatestCompleteYears
{
    private static readonly TimeSpan FurthestOffset = TimeSpan.FromHours(14);

    // Twelve hours behind UTC is where a year ends last, so a year judged there has ended at every site.
    private static readonly TimeSpan WhereAYearEndsLast = TimeSpan.FromHours(-12);

    public static (DateOnly Start, DateOnly End) Of(int years, DateTimeOffset now, int? utcOffsetSeconds)
    {
        var offset = utcOffsetSeconds is { } seconds && Math.Abs(seconds) <= FurthestOffset.TotalSeconds
            ? TimeSpan.FromSeconds(seconds)
            : WhereAYearEndsLast;
        var lastYear = now.UtcDateTime.Add(offset).Year - 1;
        return (new DateOnly(lastYear - years + 1, 1, 1), new DateOnly(lastYear, 12, 31));
    }
}
