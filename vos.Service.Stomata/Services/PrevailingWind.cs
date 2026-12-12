namespace vos.Service.Stomata.Services;

public static class PrevailingWind
{
    // Kept to the rule of the yearly figure's BearingMean, which the platform works out on its own, so the two never disagree.
    public static IReadOnlyDictionary<int, double> ByMonth(IReadOnlyList<ClimateHour> hours, TimeSpan utcOffset, double leastSteadiness)
    {
        var east = new double[13];
        var north = new double[13];
        var weight = new double[13];
        foreach (var hour in hours)
        {
            if (hour is not { WindDirectionDegrees: { } degrees, WindSpeedMetresPerSecond: { } speed } || speed < 0) continue;
            var month = (hour.At + utcOffset).Month;
            var radians = degrees * Math.PI / 180;
            east[month] += speed * Math.Sin(radians);
            north[month] += speed * Math.Cos(radians);
            weight[month] += speed;
        }

        var bearings = new SortedDictionary<int, double>();
        for (var month = 1; month <= 12; month++)
        {
            if (weight[month] <= 0 || Math.Sqrt(east[month] * east[month] + north[month] * north[month]) / weight[month] < leastSteadiness)
                continue;
            var bearing = Math.Atan2(east[month], north[month]) * 180 / Math.PI;
            bearings[month] = bearing < 0 ? bearing + 360 : bearing;
        }
        return bearings;
    }
}
