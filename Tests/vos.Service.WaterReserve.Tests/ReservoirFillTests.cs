using FluentAssertions;
using vos.Service.WaterReserve.Services;
using Xunit;

namespace vos.Service.WaterReserve.Tests;

public class ReservoirFillTests
{
    private const double DaysPerYear = 365.25;

    // 100 mm on curve number 85: retention 25400/85 - 254 = 44.8235 mm, a fifth of it taken up first, so
    // (100 - 8.9647)^2 / (100 + 35.8588) = 61.0003 mm runs off; on 77 the same steps give 44.7767 mm.
    private const double RunoffOnShapedLand = 61.0003;
    private const double RunoffOnOtherLand = 44.7767;

    private static readonly ReservoirCatchment OneHectareOfEach = new(
        LandHectares: 1, LandCurveNumber: 77, ShapedHectares: 1, ShapedCurveNumber: 85, StreetsAndParkingHectares: 1,
        StreetDepressionStorageMillimetres: 1.5, CollectionEfficiencyShare: 0.85, RoofHectares: 1, RoofRainToReservoirsShare: 0);

    private static readonly double YieldOfAHundredMillimetres = 10 * 0.85 * (RunoffOnOtherLand + RunoffOnShapedLand + 98.5);

    private static ReservoirDemand Holding(double cubicMetres, double evaporationPerYear = 0, int mostYears = 120) =>
        new(cubicMetres, evaporationPerYear, mostYears);

    [Fact]
    public void The_yield_is_the_hand_calculation_and_leaves_the_roofs_out_when_none_of_their_rain_is_sent()
    {
        var fill = new ReservoirFill(RainRecords.Record(2001, 100), OneHectareOfEach);

        fill.YieldMeanCubicMetresPerYear.Should().BeApproximately(YieldOfAHundredMillimetres, 0.01);
    }

    [Fact]
    public void The_roof_rain_sent_adds_its_part_of_each_days_rain_and_loses_nothing_more_on_the_way()
    {
        var sharesSent = 0.80 * 0.25;
        var fill = new ReservoirFill(RainRecords.Record(2001, 100, 50), OneHectareOfEach with { RoofRainToReservoirsShare = sharesSent });
        var without = new ReservoirFill(RainRecords.Record(2001, 100, 50), OneHectareOfEach);

        var roofRain = 10 * (100 + 50) / 2.0 * sharesSent;
        (fill.YieldMeanCubicMetresPerYear - without.YieldMeanCubicMetresPerYear).Should().BeApproximately(roofRain, 1e-9);
    }

    [Fact]
    public void An_empty_reservoir_fills_on_the_day_the_rain_since_the_start_reaches_its_volume()
    {
        var fill = new ReservoirFill(RainRecords.Record(2001, 100), OneHectareOfEach);

        var years = fill.YearsToFill(Holding(2.5 * YieldOfAHundredMillimetres), WaterImport.None);

        years.Median.Should().BeApproximately((365 + 365 + 1) / DaysPerYear, 1e-9);
    }

    [Fact]
    public void Every_year_of_the_record_is_a_start_and_the_record_begins_again_after_its_end()
    {
        var fill = new ReservoirFill(RainRecords.Record(2001, 100, 0, 0), OneHectareOfEach);

        var years = fill.YearsToFill(Holding(0.5 * YieldOfAHundredMillimetres), WaterImport.None);

        years.TwentiethPercentile.Should().BeApproximately(1 / DaysPerYear, 1e-9);
        years.Median.Should().BeApproximately((365 + 1) / DaysPerYear, 1e-9);
        years.EightiethPercentile.Should().BeApproximately((365 + 365 + 1) / DaysPerYear, 1e-9);
        years.StartsThatNeverFill.Should().Be(0);
    }

    [Fact]
    public void Evaporation_takes_its_part_each_day_and_never_below_empty()
    {
        var fill = new ReservoirFill(RainRecords.Record(2001, 100), OneHectareOfEach);
        var lossPerDay = YieldOfAHundredMillimetres / 100;

        var years = fill.YearsToFill(Holding(1.5 * YieldOfAHundredMillimetres, evaporationPerYear: lossPerDay * 365), WaterImport.None);

        years.StartsThatNeverFill.Should().Be(1);
        years.Median.Should().BeNull();
    }

    [Fact]
    public void Starts_that_never_fill_rank_last_so_a_figure_among_them_is_unknown()
    {
        var fill = new ReservoirFill(RainRecords.Record(2001, 100, 0, 0), OneHectareOfEach);

        var years = fill.YearsToFill(Holding(0.5 * YieldOfAHundredMillimetres, mostYears: 1), WaterImport.None);

        years.TwentiethPercentile.Should().BeApproximately(1 / DaysPerYear, 1e-9);
        years.Median.Should().BeNull();
        years.EightiethPercentile.Should().BeNull();
        years.StartsThatNeverFill.Should().Be(2);
    }

    [Fact]
    public void Imported_water_fills_a_reservoir_no_rain_reaches()
    {
        var fill = new ReservoirFill(RainRecords.Record(2001, 0), OneHectareOfEach);

        var years = fill.YearsToFill(Holding(1000), new WaterImport(CubicMetresPerYear: 3650, Years: 3));

        years.Median.Should().BeApproximately(100 / DaysPerYear, 1e-9);
    }

    [Fact]
    public void The_import_stops_after_its_years()
    {
        var fill = new ReservoirFill(RainRecords.Record(2001, 0), OneHectareOfEach);

        var years = fill.YearsToFill(Holding(1000), new WaterImport(CubicMetresPerYear: 365, Years: 2));

        years.StartsThatNeverFill.Should().Be(1);
    }

    [Fact]
    public void The_overflow_is_the_mean_yield_less_the_evaporation_and_never_below_nought()
    {
        var fill = new ReservoirFill(RainRecords.Record(2001, 100), OneHectareOfEach);

        fill.OverflowMeanCubicMetresPerYear(Holding(1, evaporationPerYear: 500)).Should().BeApproximately(YieldOfAHundredMillimetres - 500, 0.01);
        fill.OverflowMeanCubicMetresPerYear(Holding(1, evaporationPerYear: 1e6)).Should().Be(0);
    }

    [Fact]
    public void A_surfaces_runoff_share_is_its_part_of_all_the_rain()
    {
        var record = RainRecords.Record(2001, 100, 0);

        RunoffShares.OnLand(record, 85).Should().BeApproximately(RunoffOnShapedLand / 100, 1e-6);
        RunoffShares.OnStreets(record, 1.5).Should().BeApproximately(0.985, 1e-12);
        RunoffShares.OnLand(RainRecords.Record(2001, 0), 85).Should().BeNull();
    }
}
