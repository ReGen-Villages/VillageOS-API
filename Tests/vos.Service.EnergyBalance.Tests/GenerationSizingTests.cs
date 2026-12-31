using FluentAssertions;
using vos.Service.EnergyBalance.Services;
using Xunit;

namespace vos.Service.EnergyBalance.Tests;

// The sun gives 1,000 W on every square metre of panel and the wind half of a turbine's power in every hour, so 1 kW of panels makes 8,760 kWh a year
// and 1 kW of turbine 4,380. The village uses 1 kW all the time, which is 8,760 kWh a year.
public class GenerationSizingTests
{
    private static readonly ClimateHour[] SteadyYear =
        [.. Enumerable.Range(0, 8760).Select(hour => new ClimateHour(2025, hour % 24, 1000, 1000, 0.5))];

    private static readonly DemandShape Flat = new([.. Enumerable.Repeat(1.0 / 24, 24)]);

    private static readonly SizingInputs Village = new()
    {
        DemandKilowattHoursPerYear = 8760,
        WindShare = 0.5,
        RooftopPartOfSolar = 1,
        CropsPartOfSolar = 0,
        RoofForPanelsSquareMetres = 1000,
        PanelKilowatts = 0.4,
        PanelSquareMetres = 2,
        RooftopCoverShare = 0.45,
        CropsCoverShare = 0.35,
        SolarPerformanceShare = 1,
        TurbineKilowatts = 1000,
        TurbineSpacingMetres = 100,
        ParcelHectares = 100,
        WindFarmLossShare = 0,
        BatteryAutonomyDays = 1,
        BatteryDepthOfDischargeShare = 0.9,
        BatteryRoundTripEfficiencyShare = 0.8,
        BatteryCycledShare = 0.5,
        BatteryPowerTimesAverageDemand = 1.6,
        BatteryStartingChargeShare = 0.5,
        UnservedDemandShare = 0.01,
        SmallestOverbuild = 1,
        LargestOverbuild = 3,
    };

    // Half of the energy goes through a battery that gives 0.8 of it back: 1 + 0.5 * (1 / 0.8 - 1) = 1.125, so 9,855 kWh are made, half by each.
    [Fact]
    public void Solar_and_wind_make_the_demand_and_what_the_battery_loses()
    {
        var sized = GenerationSizing.Of(SteadyYear, Flat, Village);

        sized.StorageLossShare.Should().BeApproximately(0.125, 1e-9);
        sized.OverbuildRatio.Should().Be(1);
        sized.UnservedTargetReached.Should().BeTrue();
        sized.WindKilowatts.Should().BeApproximately(4927.5 / 4380, 1e-9);
        sized.Rooftop.PeakKilowatts.Should().BeApproximately(4927.5 / 8760, 1e-9);
        sized.Rooftop.Panels.Should().BeApproximately(1.40625, 1e-9);
        sized.Rooftop.GroundSquareMetres.Should().BeApproximately(6.25, 1e-9);
        sized.Crops.PeakKilowatts.Should().Be(0);
        sized.Balance.GeneratedKilowattHoursPerYear.Should().BeApproximately(9855, 1e-6);
    }

    [Fact]
    public void The_battery_holds_the_days_of_demand_asked_for_and_the_part_that_must_stay_in_it()
    {
        var sized = GenerationSizing.Of(SteadyYear, Flat, Village);

        sized.BatteryUsableKilowattHours.Should().BeApproximately(24, 1e-9);
        sized.BatteryNominalKilowattHours.Should().BeApproximately(24 / 0.9, 1e-9);
        sized.BatteryPowerKilowatts.Should().BeApproximately(1.6, 1e-9);
    }

    // One turbine of 1 kW fits and makes 4,380 kWh. The panels make the other 5,475.
    [Fact]
    public void Wind_the_turbines_that_fit_cannot_give_is_built_as_solar()
    {
        var sized = GenerationSizing.Of(SteadyYear, Flat, Village with { TurbineKilowatts = 1, ParcelHectares = 1.9 });

        sized.WindCappedBySpacing.Should().BeTrue();
        sized.WindKilowatts.Should().BeApproximately(1, 1e-9);
        sized.Rooftop.PeakKilowatts.Should().BeApproximately(0.625, 1e-9);
    }

    // 3.6 m2 of roof hold 0.81 panels, 0.324 kW. Without a battery nothing is lost in one,
    // so the wind alone grows: 0.5 kW * ratio + 0.324 kW reach 0.99 kW at a ratio of 1.332.
    [Fact]
    public void More_is_built_until_the_unserved_share_is_reached()
    {
        var sized = GenerationSizing.Of(SteadyYear, Flat, Village with { RoofForPanelsSquareMetres = 3.6, BatteryAutonomyDays = 0 });

        sized.Rooftop.PeakKilowatts.Should().BeApproximately(0.324, 1e-9);
        sized.Crops.PeakKilowatts.Should().Be(0, "what the roofs cannot carry goes over the crops only when a person asks for it");
        sized.StorageLossShare.Should().Be(0);
        sized.OverbuildRatio.Should().BeInRange(1.3319, 1.3326);
        sized.UnservedTargetReached.Should().BeTrue();
        (1 - sized.Balance.DemandMetShare).Should().BeLessThanOrEqualTo(0.01);
    }

    [Fact]
    public void A_target_out_of_reach_builds_the_most_allowed_and_says_so()
    {
        var sized = GenerationSizing.Of(SteadyYear, Flat, Village with { RoofForPanelsSquareMetres = 3.6, WindShare = 0 });

        sized.OverbuildRatio.Should().Be(3);
        sized.UnservedTargetReached.Should().BeFalse();
        sized.Rooftop.PeakKilowatts.Should().BeApproximately(0.324, 1e-9);
    }

    [Fact]
    public void Panels_stand_over_the_crops_in_the_share_a_person_asked_for()
    {
        var sized = GenerationSizing.Of(SteadyYear, Flat, Village with { WindShare = 0, RooftopPartOfSolar = 0.4, CropsPartOfSolar = 0.6 });

        sized.Rooftop.PeakKilowatts.Should().BeApproximately(0.4 * 9855 / 8760, 1e-9);
        sized.Crops.PeakKilowatts.Should().BeApproximately(0.6 * 9855 / 8760, 1e-9);
    }

    // 0.675 kW over the crops are 1.6875 panels of 2 m2, which cover 0.35 of their ground.
    [Fact]
    public void Rows_over_the_crops_stand_further_apart_than_panels_on_a_roof()
    {
        var sized = GenerationSizing.Of(SteadyYear, Flat, Village with { WindShare = 0, RooftopPartOfSolar = 0.4, CropsPartOfSolar = 0.6 });

        sized.Rooftop.GroundSquareMetres.Should().BeApproximately(1.125 * 2 / 0.45, 1e-9);
        sized.Crops.GroundSquareMetres.Should().BeApproximately(1.6875 * 2 / 0.35, 1e-9);
    }

    [Fact]
    public void Where_one_of_the_two_places_is_left_out_the_other_takes_all_the_panels()
    {
        var sized = GenerationSizing.Of(SteadyYear, Flat, Village with { WindShare = 0, RooftopPartOfSolar = 0.4, CropsPartOfSolar = 0 });

        sized.Rooftop.PeakKilowatts.Should().BeApproximately(9855.0 / 8760, 1e-9);
        sized.Crops.PeakKilowatts.Should().Be(0);
    }

    [Fact]
    public void A_village_that_wants_neither_panels_nor_turbines_has_none()
    {
        var sized = GenerationSizing.Of(SteadyYear, Flat, Village with { WindShare = 0, RooftopPartOfSolar = 0, CropsPartOfSolar = 0 });

        sized.Balance.GeneratedKilowattHoursPerYear.Should().Be(0);
        sized.UnservedTargetReached.Should().BeFalse();
    }

    [Fact]
    public void A_site_without_wind_or_sun_builds_none_of_it()
    {
        ClimateHour[] stillAndDark = [.. SteadyYear.Select(hour => hour with { RooftopWattsPerSquareMetre = 0, CropsWattsPerSquareMetre = 0, WindShareOfRatedPower = 0 })];

        var sized = GenerationSizing.Of(stillAndDark, Flat, Village);

        sized.WindKilowatts.Should().Be(0);
        sized.Rooftop.PeakKilowatts.Should().Be(0);
        sized.UnservedTargetReached.Should().BeFalse();
    }

    // Panels a building model holds: 5 m2 of 0.2 kW each make 1 kW. 1,752 kWh a year from other sources are 0.2 kW in every hour.
    [Fact]
    public void Panels_that_are_drawn_already_are_counted_as_they_stand()
    {
        var sized = GenerationSizing.AsDrawn(SteadyYear, Flat, Village, arraySquareMetres: 5, otherGenerationKilowattHoursPerYear: 1752);

        sized.OverbuildRatio.Should().BeNull();
        sized.UnservedTargetReached.Should().BeNull();
        sized.WindKilowatts.Should().Be(0);
        sized.Rooftop.PeakKilowatts.Should().BeApproximately(1, 1e-9);
        sized.Balance.GeneratedKilowattHoursPerYear.Should().BeApproximately(8760 + 1752, 1e-6);
    }
}
