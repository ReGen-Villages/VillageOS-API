using System.Globalization;
using System.Text;

namespace vos.Service.Stomata.Services;

// Each outline is a GeoJSON Polygon in its chart's own units, air temperature across and humidity up (relative humidity for
// the two clothing zones, humidity ratio for the rest), written with a fixed corner order and rounding so that the same
// inputs give the same text.
public sealed class ZoneOutlines(
    DesignStrategies strategies, IReadOnlyCollection<(double Celsius, double HumidityRatioGramsPerKilogram)> observed)
{
    public const string EmptyPolygon = """{"type":"Polygon","coordinates":[]}""";

    private const double HumidityStep = 0.5;
    private const double RelativeHumidityStep = 5;
    private const double TemperatureStep = 0.25;

    public string ComfortInStillAir() => Comfort(strategies.Assumptions.StillAirMetresPerSecond);

    public string ComfortWithAirMovement() => Comfort(strategies.Assumptions.AirMovementMetresPerSecond);

    public string ComfortInSummerClothing() => ComfortIn(strategies.Assumptions.SummerClothingClo);

    public string ComfortInWinterClothing() => ComfortIn(strategies.Assumptions.WinterClothingClo);

    public string DirectEvaporativeCooling() => Evaporative(strategies.DirectEvaporationWorks);

    public string TwoStageEvaporativeCooling() => Evaporative(strategies.TwoStageEvaporationWorks);

    private string Comfort(double airSpeedMetresPerSecond)
    {
        var rows = HumidityRows(0, strategies.Assumptions.HumidityRatioLimitGramsPerKilogram)
            .Select(humidityRatio =>
            {
                var (cool, warm) = strategies.ZoneAt(humidityRatio, airSpeedMetresPerSecond);
                return (humidityRatio, cool, warm);
            })
            .ToList();
        return Polygon(rows);
    }

    // Rows of relative humidity, each cut off where its air holds the humidity ratio limit; the two searched rows are where
    // the warm edge meets that limit and where the cool edge does, which is the top of the zone.
    private string ComfortIn(double clothingClo)
    {
        var humidities = Enumerable.Range(0, (int)(100 / RelativeHumidityStep) + 1).Select(row => row * RelativeHumidityStep).ToList();
        if (HumidityWhereTheLimitMeets(clothingClo, zone => zone.WarmCelsius) is { } warmEdgeMeets) humidities.Add(warmEdgeMeets);
        if (HumidityWhereTheLimitMeets(clothingClo, zone => zone.CoolCelsius) is { } zoneEnds) humidities.Add(zoneEnds);

        var rows = humidities.Order()
            .Select(humidity => (Humidity: humidity, Zone: strategies.ClothingZoneAt(clothingClo, humidity),
                AtTheLimit: strategies.TemperatureAtTheHumidityLimit(humidity)))
            .Where(row => row.Zone.CoolCelsius <= row.AtTheLimit)
            .Select(row => (row.Humidity, row.Zone.CoolCelsius, Math.Min(row.Zone.WarmCelsius, row.AtTheLimit)))
            .ToList();
        return rows.Count > 1 ? Polygon(rows) : EmptyPolygon;
    }

    // Null where the edge is under the limit at every humidity, or at none.
    private double? HumidityWhereTheLimitMeets(double clothingClo, Func<(double CoolCelsius, double WarmCelsius), double> edge)
    {
        bool IsUnderTheLimit(double humidity) =>
            edge(strategies.ClothingZoneAt(clothingClo, humidity)) < strategies.TemperatureAtTheHumidityLimit(humidity);

        if (IsUnderTheLimit(100) || !IsUnderTheLimit(0)) return null;

        double drier = 0, damper = 100;
        for (var step = 0; step < 50; step++)
        {
            var middle = (drier + damper) / 2;
            if (IsUnderTheLimit(middle)) drier = middle;
            else damper = middle;
        }
        return drier;
    }

    // An empty outline means this cooling brings no air within the range the site recorded into the summer zone.
    private string Evaporative(Func<double, double, bool> works)
    {
        if (observed.Count == 0) return EmptyPolygon;

        var hottestCelsius = observed.Max(hour => hour.Celsius);
        var rows = new List<(double HumidityRatio, double Cool, double Warm)>();
        foreach (var humidityRatio in HumidityRows(HumidityStep, observed.Max(hour => hour.HumidityRatioGramsPerKilogram)))
        {
            var reached = Temperatures(hottestCelsius)
                .Where(celsius => Psychrometrics.RelativeHumidityPercent(celsius, humidityRatio, strategies.Assumptions.PressureKilopascals) < 100
                                  && strategies.IsWarmerThanTheSummerZone(celsius, humidityRatio)
                                  && works(celsius, humidityRatio))
                .ToList();
            if (reached.Count > 0) rows.Add((humidityRatio, reached[0], reached[^1]));
        }
        return rows.Count > 1 ? Polygon(rows) : EmptyPolygon;
    }

    private static IEnumerable<double> Temperatures(double hottestCelsius)
    {
        for (var step = 0; step * TemperatureStep <= hottestCelsius; step++) yield return step * TemperatureStep;
    }

    private static IEnumerable<double> HumidityRows(double from, double to)
    {
        var step = 0;
        for (; step * HumidityStep <= to; step++)
            if (step * HumidityStep >= from) yield return step * HumidityStep;
        if (to >= from && (step - 1) * HumidityStep < to) yield return to;
    }

    // Counter-clockwise from the cool, dry corner: along the driest row, up the warm edge, then down the cool edge.
    private static string Polygon(IReadOnlyList<(double Humidity, double Cool, double Warm)> rows)
    {
        var corners = new List<(double Celsius, double Humidity)> { (rows[0].Cool, rows[0].Humidity) };
        corners.AddRange(rows.Select(row => (row.Warm, row.Humidity)));
        corners.AddRange(rows.Reverse().Select(row => (row.Cool, row.Humidity)));

        var text = new StringBuilder("""{"type":"Polygon","coordinates":[[""");
        text.AppendJoin(',', corners.Select(corner => $"[{Rounded(corner.Celsius)},{Rounded(corner.Humidity)}]"));
        return text.Append("]]}").ToString();
    }

    private static string Rounded(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);
}
