using vos.Service.Shared;

namespace vos.Service.WaterReserve.Services;

public readonly record struct RainDay(DateOnly Day, double Millimetres);

// The latest complete years of a site's daily rain.
public sealed class RainRecord
{
    private const int LeastDaysOfACompleteYear = 365;
    private const int WettestDaysCounted = 10;

    private readonly IReadOnlyList<double> _millimetresByYear;

    private RainRecord(IReadOnlyList<IGrouping<int, RainDay>> years)
    {
        Days = [.. years.SelectMany(year => year)];
        FirstYear = years[0].Key;
        LastYear = years[^1].Key;
        StartsOfYears = [.. Enumerable.Range(0, Days.Count).Where(at => at == 0 || Days[at].Day.Year != Days[at - 1].Day.Year)];
        _millimetresByYear = [.. years.Select(year => year.Sum(day => day.Millimetres)).Order()];
    }

    public static RainRecord? Over(IReadOnlyList<Reading> readings, TimeSpan offsetFromUniversalTime, int yearsRequested)
    {
        var complete = readings
            .GroupBy(reading => DateOnly.FromDateTime(reading.At + offsetFromUniversalTime))
            .Select(day => new RainDay(day.Key, day.Last().Value))
            .OrderBy(day => day.Day)
            .GroupBy(day => day.Day.Year)
            .Where(year => year.Count() >= LeastDaysOfACompleteYear)
            .TakeLast(yearsRequested)
            .ToList();
        return complete.Count == 0 ? null : new RainRecord(complete);
    }

    public IReadOnlyList<RainDay> Days { get; }
    public IReadOnlyList<int> StartsOfYears { get; }
    public int FirstYear { get; }
    public int LastYear { get; }
    public int YearsRead => _millimetresByYear.Count;

    public double MedianMillimetresPerYear => _millimetresByYear[Rank.Of(0.5, YearsRead)];
    public double TwentiethPercentileMillimetresPerYear => _millimetresByYear[Rank.Of(0.2, YearsRead)];
    public double EightiethPercentileMillimetresPerYear => _millimetresByYear[Rank.Of(0.8, YearsRead)];
    public double MinimumMillimetresPerYear => _millimetresByYear[0];
    public double MaximumMillimetresPerYear => _millimetresByYear[^1];
    public double TotalMillimetres => _millimetresByYear.Sum();

    public double? WettestTenDaysShare => TotalMillimetres > 0
        ? Days.Select(day => day.Millimetres).OrderDescending().Take(WettestDaysCounted).Sum() / TotalMillimetres
        : null;
}
