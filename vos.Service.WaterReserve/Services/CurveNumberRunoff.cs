namespace vos.Service.WaterReserve.Services;

// The curve-number method of the United States Natural Resources Conservation Service, TR-55 chapter 2.
public static class CurveNumberRunoff
{
    private const double ShareTakenUpBeforeAnyRunsOff = 0.2;

    public static double Millimetres(double rainMillimetres, double curveNumber)
    {
        var retention = 25400 / curveNumber - 254;
        var beyondFirstLoss = rainMillimetres - ShareTakenUpBeforeAnyRunsOff * retention;
        return beyondFirstLoss > 0 ? beyondFirstLoss * beyondFirstLoss / (beyondFirstLoss + retention) : 0;
    }
}

public static class StreetRunoff
{
    public static double Millimetres(double rainMillimetres, double depressionStorageMillimetres) =>
        Math.Max(0, rainMillimetres - depressionStorageMillimetres);
}

public static class RunoffShares
{
    public static double? OnLand(RainRecord rain, double curveNumber) =>
        ShareOf(rain, millimetres => CurveNumberRunoff.Millimetres(millimetres, curveNumber));

    public static double? OnStreets(RainRecord rain, double depressionStorageMillimetres) =>
        ShareOf(rain, millimetres => StreetRunoff.Millimetres(millimetres, depressionStorageMillimetres));

    private static double? ShareOf(RainRecord rain, Func<double, double> runoff) =>
        rain.TotalMillimetres > 0 ? rain.Days.Sum(day => runoff(day.Millimetres)) / rain.TotalMillimetres : null;
}
