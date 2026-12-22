using System.Text.Json;
using FluentAssertions;
using vos.Service.Stomata.Services;
using Xunit;

namespace vos.Service.Stomata.Tests;

public class HumidityCurvesTests
{
    private const double SeaLevel = 101.325;

    private static readonly (double, double)[] FromFrostToHeat = [(-4.3, 2.0), (37.2, 19.4), (12.0, 6.0)];

    private static double[][] Points(int relativeHumidityPercent, double pressureKilopascals = SeaLevel, (double, double)[]? observed = null)
    {
        var line = JsonDocument.Parse(new HumidityCurves(pressureKilopascals, observed ?? FromFrostToHeat).At(relativeHumidityPercent)).RootElement;
        line.GetProperty("type").GetString().Should().Be("LineString");
        return line.GetProperty("coordinates").Deserialize<double[][]>()!;
    }

    private static double MoistureAt(double celsius, int relativeHumidityPercent, double pressureKilopascals = SeaLevel) =>
        Points(relativeHumidityPercent, pressureKilopascals).Single(point => point[0] == celsius)[1];

    // The printed sea-level chart holds 14.7 g/kg in saturated air at 20 °C.
    [Fact]
    public void Air_at_twenty_degrees_holds_what_the_printed_chart_states()
    {
        MoistureAt(20, 100).Should().BeApproximately(14.7, 0.05);
        MoistureAt(20, 50).Should().BeApproximately(7.26, 0.01);
    }

    [Fact]
    public void Thinner_air_holds_more_moisture_at_the_same_humidity()
    {
        MoistureAt(20, 50, Psychrometrics.PressureAtElevationKilopascals(2000)).Should().BeApproximately(9.29, 0.01);
    }

    [Fact]
    public void A_dry_curve_has_one_point_a_degree_over_the_sites_temperatures_rounded_outward()
    {
        Points(10).Select(point => point[0]).Should().Equal(Enumerable.Range(-5, 44).Select(celsius => (double)celsius));
    }

    [Fact]
    public void A_damp_curve_ends_at_the_whole_gram_above_the_sites_dampest_hour()
    {
        var points = Points(100);

        points[^1][1].Should().Be(20);
        points[^1][0].Should().BeInRange(24, 25);
        Psychrometrics.HumidityRatioAtPressureGramsPerKilogram(points[^1][0], 100, SeaLevel).Should().BeApproximately(20, 0.05);
        points.SkipLast(1).Should().OnlyContain(point => point[1] < 20 && point[0] == Math.Round(point[0]));
    }

    [Fact]
    public void A_curve_that_lies_wholly_above_the_sites_dampest_hour_is_empty()
    {
        (double, double)[] desert = [(20.0, 2.0), (45.0, 3.0)];

        new HumidityCurves(SeaLevel, desert).At(100).Should().Be(HumidityCurves.EmptyLine);
        Points(10, observed: desert).Should().NotBeEmpty();
    }

    [Fact]
    public void A_site_with_no_hours_leaves_every_curve_empty()
    {
        HumidityCurves.Percentages.Select(new HumidityCurves(SeaLevel, []).At).Should().OnlyContain(curve => curve == HumidityCurves.EmptyLine);
    }

    [Fact]
    public void There_is_a_curve_at_every_ten_percent()
    {
        HumidityCurves.Percentages.Should().Equal(10, 20, 30, 40, 50, 60, 70, 80, 90, 100);
    }

    [Fact]
    public void Every_point_is_rounded_to_a_hundredth()
    {
        HumidityCurves.Percentages.SelectMany(percentage => Points(percentage))
            .Should().NotBeEmpty().And.OnlyContain(point => point.All(value => Math.Round(value, 2) == value));
    }
}
