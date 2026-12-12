using FluentAssertions;
using vos.Service.Stomata.Services;
using Xunit;

namespace vos.Service.Stomata.Tests;

// Worked by hand against StatedComfort at sea level. The hottest comfortable wet-bulb is that of 28 °C at 12 g/kg, about 20.4 °C.
public class DesignStrategiesTests
{
    private readonly DesignStrategies _strategies = StatedComfort.Strategies();

    [Theory]
    [InlineData(25.0, 40.0, DesignStrategy.ComfortableAsItIs)]           // in the summer still-air zone and a moving-air one; 7.9 g/kg
    [InlineData(29.5, 30.0, DesignStrategy.WithAirMovement)]             // above the still-air zones, inside 27–31 °C; 7.7 g/kg
    [InlineData(25.0, 90.0, DesignStrategy.DehumidificationNeeded)]      // the right temperature at 17.9 g/kg
    [InlineData(29.5, 80.0, DesignStrategy.DehumidificationNeeded)]      // comfortable with air movement but at 21.0 g/kg
    [InlineData(15.0, 50.0, DesignStrategy.HeatingNeeded)]               // below the winter zone's 20 °C
    [InlineData(35.0, 20.0, DesignStrategy.DirectEvaporativeCooling)]    // 7.0 g/kg, wet-bulb about 18.8 °C
    [InlineData(42.0, 15.7, DesignStrategy.TwoStageEvaporativeCooling)]  // 8.0 g/kg, wet-bulb 21.5 °C; after the indirect stage 29.7 °C and 17.9 °C
    [InlineData(35.0, 60.0, DesignStrategy.CoolingSystemNeeded)]         // 21.4 g/kg, wet-bulb about 28 °C
    public void An_hour_goes_into_the_first_group_it_fits(double airCelsius, double relativeHumidityPercent, string group)
    {
        GroupOf(_strategies, airCelsius, relativeHumidityPercent).Should().Be(group);
    }

    [Fact]
    public void Each_vote_is_worked_at_the_sites_air_pressure()
    {
        var comfort = new RecordingComfort();
        var highSite = new DesignStrategies(comfort, StatedComfort.Assumptions with { PressureKilopascals = 79.5 });

        highSite.IsInAZone(25.0, 40.0, StatedComfort.Assumptions.AirMovementMetresPerSecond);

        comfort.Asked.Should().NotBeEmpty().And.OnlyContain(asked => asked.PressureKilopascals == 79.5);
    }

    private sealed class RecordingComfort : IThermalComfort
    {
        public List<(double RelativeHumidityPercent, double ClothingClo, double AirSpeedMetresPerSecond, double PressureKilopascals)> Asked { get; } = [];

        public double PredictedMeanVote(
            double airCelsius, double relativeHumidityPercent, double clothingClo, double airSpeedMetresPerSecond, double metabolicRateMet,
            double pressureKilopascals)
        {
            Asked.Add((relativeHumidityPercent, clothingClo, airSpeedMetresPerSecond, pressureKilopascals));
            return 0;
        }
    }

    [Theory]
    [InlineData(0.5, 24.0, 28.0)]
    [InlineData(1.0, 20.0, 24.0)]
    public void A_clothing_levels_zone_runs_from_a_vote_of_minus_a_half_to_plus_a_half(double clothingClo, double coolEdge, double warmEdge)
    {
        var (cool, warm) = _strategies.ClothingZoneAt(clothingClo, 50.0);

        cool.Should().BeApproximately(coolEdge, 0.001);
        warm.Should().BeApproximately(warmEdge, 0.001);
    }

    [Fact]
    public void A_clothing_levels_zone_is_worked_in_still_air_at_the_relative_humidity_asked_for()
    {
        var comfort = new RecordingComfort();

        new DesignStrategies(comfort, StatedComfort.Assumptions).ClothingZoneAt(0.5, 35.0);

        comfort.Asked.Should().NotBeEmpty().And.OnlyContain(asked =>
            asked.RelativeHumidityPercent == 35.0 && asked.ClothingClo == 0.5
            && asked.AirSpeedMetresPerSecond == StatedComfort.Assumptions.StillAirMetresPerSecond);
    }

    [Theory]
    [InlineData(0.5, 23.8801, 26.9015)]
    [InlineData(1.0, 20.3338, 24.4595)]
    public void At_the_default_assumptions_and_half_humidity_each_limit_is_where_the_standards_vote_is_a_half_either_way(
        double clothingClo, double lower, double upper)
    {
        var (cool, warm) = Standard(StatedComfort.Assumptions).ClothingZoneAt(clothingClo, 50.0);

        cool.Should().BeApproximately(lower, 0.005);
        warm.Should().BeApproximately(upper, 0.005);
        FangersVote(cool, clothingClo).Should().BeApproximately(-0.5, 0.1);
        FangersVote(warm, clothingClo).Should().BeApproximately(0.5, 0.1);
    }

    private static double FangersVote(double airCelsius, double clothingClo) => StandardComfort.FangerPredictedMeanVote(
        airCelsius, airCelsius, 50.0, StatedComfort.Assumptions.StillAirMetresPerSecond, StatedComfort.Assumptions.MetabolicRateMet, clothingClo);

    [Theory]
    [InlineData("clothing")]
    [InlineData("activity")]
    [InlineData("still air")]
    [InlineData("humidity")]
    public void A_changed_clothing_level_activity_still_air_speed_or_humidity_moves_the_limits(string changed)
    {
        var assumed = StatedComfort.Assumptions;
        var (cool, warm) = Standard(assumed).ClothingZoneAt(assumed.SummerClothingClo, 50.0);

        var (movedCool, movedWarm) = changed switch
        {
            "clothing" => Standard(assumed).ClothingZoneAt(0.6, 50.0),
            "activity" => Standard(assumed with { MetabolicRateMet = 1.3 }).ClothingZoneAt(assumed.SummerClothingClo, 50.0),
            "still air" => Standard(assumed with { StillAirMetresPerSecond = 0.15 }).ClothingZoneAt(assumed.SummerClothingClo, 50.0),
            _ => Standard(assumed).ClothingZoneAt(assumed.SummerClothingClo, 30.0),
        };

        Math.Abs(movedCool - cool).Should().BeGreaterThan(0.05);
        Math.Abs(movedWarm - warm).Should().BeGreaterThan(0.05);
    }

    private static DesignStrategies Standard(ComfortAssumptions assumptions) => new(new StandardComfort(), assumptions);

    [Theory]
    [InlineData(25.0, 40.0, true, false)]   // 7.9 g/kg, above the winter zone's 24 °C
    [InlineData(22.0, 40.0, false, true)]   // below the summer zone's 24 °C
    [InlineData(24.0, 40.0, true, true)]    // the edge the two zones share
    [InlineData(25.0, 90.0, false, false)]  // the summer zone's temperature at 17.9 g/kg
    [InlineData(30.0, 30.0, false, false)]  // above both zones
    public void An_hour_is_comfortable_in_a_clothing_level_inside_its_still_air_zone_and_the_humidity_limit(
        double airCelsius, double relativeHumidityPercent, bool inSummerClothing, bool inWinterClothing)
    {
        var assumed = StatedComfort.Assumptions;
        var humidityRatio = Psychrometrics.HumidityRatioAtPressureGramsPerKilogram(airCelsius, relativeHumidityPercent, assumed.PressureKilopascals);

        _strategies.IsComfortableIn(assumed.SummerClothingClo, airCelsius, relativeHumidityPercent, humidityRatio).Should().Be(inSummerClothing);
        _strategies.IsComfortableIn(assumed.WinterClothingClo, airCelsius, relativeHumidityPercent, humidityRatio).Should().Be(inWinterClothing);
    }

    [Theory]
    [InlineData(20.0)]
    [InlineData(60.0)]
    [InlineData(100.0)]
    public void The_temperature_at_the_humidity_limit_is_where_air_at_that_relative_humidity_holds_exactly_the_limit(double relativeHumidityPercent)
    {
        var celsius = _strategies.TemperatureAtTheHumidityLimit(relativeHumidityPercent);

        Psychrometrics.HumidityRatioAtPressureGramsPerKilogram(celsius, relativeHumidityPercent, StatedComfort.Assumptions.PressureKilopascals)
            .Should().BeApproximately(StatedComfort.Assumptions.HumidityRatioLimitGramsPerKilogram, 0.0001);
    }

    // At 1.6 met the summer zones are five degrees cooler: 19–23 °C in still air and 22–26 °C at 1 m/s.
    [Fact]
    public void A_higher_metabolic_rate_moves_an_hour_from_comfortable_as_it_is_to_needing_air_movement()
    {
        var active = new DesignStrategies(new StatedComfort(), StatedComfort.Assumptions with { MetabolicRateMet = 1.6 });

        GroupOf(active, 25.0, 40.0).Should().Be(DesignStrategy.WithAirMovement);
    }

    [Theory]
    [InlineData(25.0, 40.0, HourTests.InsideStillAirZone, true)]
    [InlineData(29.5, 30.0, HourTests.InsideStillAirZone, false)]
    [InlineData(29.5, 30.0, HourTests.InsideMovingAirZone, true)]
    [InlineData(15.0, 50.0, HourTests.InsideMovingAirZone, false)]
    [InlineData(25.0, 40.0, HourTests.InsideAComfortZone, true)]
    [InlineData(29.5, 30.0, HourTests.InsideAComfortZone, true)]
    [InlineData(15.0, 50.0, HourTests.InsideAComfortZone, false)]
    [InlineData(25.0, 40.0, HourTests.HumidityRatioWithinLimit, true)]
    [InlineData(25.0, 90.0, HourTests.HumidityRatioWithinLimit, false)]
    [InlineData(15.0, 50.0, HourTests.ColderThanWinterZone, true)]
    [InlineData(25.0, 40.0, HourTests.ColderThanWinterZone, false)]
    [InlineData(35.0, 20.0, HourTests.WarmerThanSummerZone, true)]
    [InlineData(25.0, 40.0, HourTests.WarmerThanSummerZone, false)]
    [InlineData(35.0, 20.0, HourTests.ReachedByDirectEvaporation, true)]
    [InlineData(42.0, 15.7, HourTests.ReachedByDirectEvaporation, false)]
    [InlineData(42.0, 15.7, HourTests.ReachedByTwoStageEvaporation, true)]
    [InlineData(35.0, 60.0, HourTests.ReachedByTwoStageEvaporation, false)]
    public void Each_test_an_hour_is_put_to_holds_as_worked_by_hand(double airCelsius, double relativeHumidityPercent, string test, bool holds)
    {
        new HourTests(_strategies, airCelsius, relativeHumidityPercent).Holds(test).Should().Be(holds);
    }

    // A 25 °C hour at 90 % is inside the still-air zone but too humid for comfortable-as-it-is.
    [Fact]
    public void A_test_a_group_leaves_out_is_not_asked()
    {
        var stillAirOnly = TemplateGroups.Groups(
            new DesignStrategyGroup(Guid.NewGuid(), "still air", TemplateGroups.Tests((HourTests.InsideStillAirZone, true))));

        (stillAirOnly.Of(new HourTests(_strategies, 25.0, 90.0))?.Name).Should().Be("still air");
    }

    [Fact]
    public void An_hour_no_group_takes_goes_into_none()
    {
        var comfortableOnly = TemplateGroups.Groups(new DesignStrategyGroup(
            Guid.NewGuid(), "comfortable", TemplateGroups.Tests((HourTests.InsideStillAirZone, true), (HourTests.HumidityRatioWithinLimit, true))));

        comfortableOnly.Of(new HourTests(_strategies, 15.0, 50.0)).Should().BeNull();
    }

    [Fact]
    public void A_group_asking_a_test_to_fail_refuses_an_hour_that_passes_it()
    {
        var tooHumidOnly = TemplateGroups.Groups(
            new DesignStrategyGroup(Guid.NewGuid(), "too humid", TemplateGroups.Tests((HourTests.HumidityRatioWithinLimit, false))));

        tooHumidOnly.Of(new HourTests(_strategies, 25.0, 40.0)).Should().BeNull();
    }

    private static string? GroupOf(DesignStrategies strategies, double airCelsius, double relativeHumidityPercent) =>
        TemplateGroups.Groups().Of(new HourTests(strategies, airCelsius, relativeHumidityPercent))?.Name;

    [Fact]
    public void The_hottest_comfortable_wet_bulb_is_that_of_the_summer_zones_hot_humid_corner()
    {
        _strategies.HottestComfortableWetBulbCelsius.Should().BeApproximately(
            Psychrometrics.WetBulbCelsius(28.0, 12.0, StatedComfort.Assumptions.PressureKilopascals), 0.01);
    }

    [Theory]
    [InlineData(0.0, 20.0, 28.0)]
    [InlineData(12.0, 20.0, 28.0)]
    public void The_still_air_zone_at_a_humidity_ratio_runs_from_the_winter_zones_cool_edge_to_the_summer_zones_warm_edge(
        double humidityRatio, double coolEdge, double warmEdge)
    {
        var (cool, warm) = _strategies.ZoneAt(humidityRatio, StatedComfort.Assumptions.StillAirMetresPerSecond);

        cool.Should().BeApproximately(coolEdge, 0.001);
        warm.Should().BeApproximately(warmEdge, 0.001);
    }

    [Fact]
    public void The_moving_air_zone_is_three_degrees_warmer_in_the_stated_model()
    {
        var (cool, warm) = _strategies.ZoneAt(6.0, StatedComfort.Assumptions.AirMovementMetresPerSecond);

        cool.Should().BeApproximately(23.0, 0.001);
        warm.Should().BeApproximately(31.0, 0.001);
    }
}
