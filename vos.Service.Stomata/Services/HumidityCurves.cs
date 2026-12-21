using System.Globalization;

namespace vos.Service.Stomata.Services;

// Each curve is a GeoJSON LineString in the psychrometric chart's own units, air temperature across and humidity ratio up. It
// stops where the site's hours do: uncut, the saturation curve would press those hours into the bottom of the chart.
public sealed class HumidityCurves(
    double pressureKilopascals, IReadOnlyCollection<(double Celsius, double HumidityRatioGramsPerKilogram)> observed)
{
    public const string EmptyLine = """{"type":"LineString","coordinates":[]}""";

    public static readonly IReadOnlyList<int> Percentages = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100];

    public string At(int relativeHumidityPercent)
    {
        if (observed.Count == 0) return EmptyLine;

        var coldest = (int)Math.Floor(observed.Min(hour => hour.Celsius));
        var hottest = (int)Math.Ceiling(observed.Max(hour => hour.Celsius));
        var dampest = Math.Ceiling(observed.Max(hour => hour.HumidityRatioGramsPerKilogram));

        var points = new List<(double Celsius, double HumidityRatio)>();
        for (var celsius = coldest; celsius <= hottest; celsius++)
        {
            var humidityRatio = Psychrometrics.HumidityRatioAtPressureGramsPerKilogram(celsius, relativeHumidityPercent, pressureKilopascals);
            if (humidityRatio >= dampest)
            {
                if (points.Count > 0) points.Add((CelsiusReaching(dampest, points[^1], (celsius, humidityRatio)), dampest));
                break;
            }
            points.Add((celsius, humidityRatio));
        }
        return points.Count > 1 ? Line(points) : EmptyLine;
    }

    private static double CelsiusReaching(
        double humidityRatio, (double Celsius, double HumidityRatio) below, (double Celsius, double HumidityRatio) above) =>
        below.Celsius + (humidityRatio - below.HumidityRatio) / (above.HumidityRatio - below.HumidityRatio) * (above.Celsius - below.Celsius);

    private static string Line(IEnumerable<(double Celsius, double HumidityRatio)> points) =>
        $$"""{"type":"LineString","coordinates":[{{string.Join(',', points.Select(point => $"[{Rounded(point.Celsius)},{Rounded(point.HumidityRatio)}]"))}}]}""";

    private static string Rounded(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);
}
