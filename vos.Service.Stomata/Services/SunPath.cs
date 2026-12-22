namespace vos.Service.Stomata.Services;

public sealed record DaysSun(
    double NoonHeightDegrees, double? SunriseBearingDegrees, double? SunsetBearingDegrees, double? SunriseHour, double? SunsetHour);

public static class SunPath
{
    public static DaysSun On(DateOnly day, double latitude, double longitude, TimeSpan? utcOffset) => new(0, null, null, null, null);
}
