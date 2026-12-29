using vos.Service.Shared;

namespace vos.Service.Stomata.Services;

public static class SnowWater
{
    // The source states tenths of a millimetre, so further digits are the subtraction's own.
    private const int DigitsKept = 3;

    public static IEnumerable<Reading> InEachHour(IReadOnlyList<Reading> precipitation, IReadOnlyList<Reading> rain)
    {
        var rainAt = HourlyClimate.LastReceivedAtEachInstant(rain);
        return HourlyClimate.LastReceivedAtEachInstant(precipitation)
            .Where(hour => rainAt.ContainsKey(hour.Key))
            .OrderBy(hour => hour.Key)
            .Select(hour => new Reading(hour.Key, Math.Max(0, Math.Round(hour.Value - rainAt[hour.Key], DigitsKept))));
    }
}
