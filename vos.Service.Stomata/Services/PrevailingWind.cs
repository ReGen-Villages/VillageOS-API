namespace vos.Service.Stomata.Services;

public static class PrevailingWind
{
    public static IReadOnlyDictionary<int, double> ByMonth(IReadOnlyList<ClimateHour> hours, TimeSpan utcOffset, double leastSteadiness) =>
        throw new NotImplementedException();
}
