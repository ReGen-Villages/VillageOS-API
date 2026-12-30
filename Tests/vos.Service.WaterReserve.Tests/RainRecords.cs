using vos.Service.Shared;
using vos.Service.WaterReserve.Services;

namespace vos.Service.WaterReserve.Tests;

internal static class RainRecords
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(4);

    public static IReadOnlyList<Reading> Readings(int firstYear, params double[] onEachFirstOfJanuary) =>
    [
        .. onEachFirstOfJanuary.SelectMany((rain, at) => DaysOf(firstYear + at)
            .Select(day => new Reading(MidnightAtTheSite(day), day.DayOfYear == 1 ? rain : 0))),
    ];

    public static RainRecord Record(int firstYear, params double[] onEachFirstOfJanuary) =>
        RainRecord.Over(Readings(firstYear, onEachFirstOfJanuary), Offset, yearsRequested: 35)!;

    public static IEnumerable<DateOnly> DaysOf(int year) =>
        Enumerable.Range(0, DateTime.IsLeapYear(year) ? 366 : 365).Select(new DateOnly(year, 1, 1).AddDays);

    public static DateTime MidnightAtTheSite(DateOnly day) => DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue) - Offset, DateTimeKind.Utc);
}
