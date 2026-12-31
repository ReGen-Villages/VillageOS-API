using FluentAssertions;
using vos.Service.EnergyBalance.Services;
using Xunit;

namespace vos.Service.EnergyBalance.Tests;

public class HourlyBalanceTests
{
    private const double OneKilowattAllYear = 8760;

    private static readonly DemandShape Flat = new([.. Enumerable.Repeat(1.0 / 24, 24)]);

    private static HourInTheBalance[] Day(int year, Func<int, double> generationKilowatts) =>
        [.. Enumerable.Range(0, 24).Select(hour => new HourInTheBalance(year, hour, generationKilowatts(hour)))];

    // 1 kW is used in every hour; 3 kW are made from 6 to 18. The battery holds 10 kWh and starts half full.
    // Before 6: 5 of 6 kWh come from the battery, 1 is missing. By day: 10 of the 24 kWh left over fill the battery, 14 are surplus.
    // After 18: the battery gives 6 kWh. One day stands for the year, so each figure counts 365 times.
    [Fact]
    public void A_stated_day_balances_as_the_hand_calculation_says()
    {
        var battery = new Battery(UsableKilowattHours: 10, RoundTripEfficiencyShare: 1, PowerKilowatts: 100, StartingChargeShare: 0.5);

        var balance = HourlyBalance.Of(Day(2025, hour => hour is >= 6 and < 18 ? 3 : 0), Flat, OneKilowattAllYear, battery);

        balance.GeneratedKilowattHoursPerYear.Should().BeApproximately(36 * 365, 1e-6);
        balance.MetDirectlyKilowattHoursPerYear.Should().BeApproximately(12 * 365, 1e-6);
        balance.DeliveredByBatteryKilowattHoursPerYear.Should().BeApproximately(11 * 365, 1e-6);
        balance.SurplusKilowattHoursPerYear.Should().BeApproximately(14 * 365, 1e-6);
        balance.ShortfallKilowattHoursPerYear.Should().BeApproximately(1 * 365, 1e-6);
        balance.BatteryCyclesPerYear.Should().BeApproximately(365, 1e-6);
        balance.DemandMetShare.Should().BeApproximately(23.0 / 24, 1e-9);
        balance.SurplusShare.Should().BeApproximately(14.0 / 36, 1e-9);
        balance.SurplusPeakKilowatts.Should().BeApproximately(2, 1e-9);
        balance.ShortfallPeakKilowatts.Should().BeApproximately(1, 1e-9);
    }

    // A round trip of 0.81 keeps 0.9 on the way in and 0.9 on the way out. The battery takes 1.5 kW of the 4 left over and holds 1.35 kWh.
    // The next hour takes 1 / 0.9 out of it; the last finds 0.2389 kWh, which give 0.215.
    [Fact]
    public void The_batterys_power_and_losses_limit_what_it_takes_and_gives()
    {
        var battery = new Battery(UsableKilowattHours: 10, RoundTripEfficiencyShare: 0.81, PowerKilowatts: 1.5, StartingChargeShare: 0);
        HourInTheBalance[] hours = [new(2025, 0, 5), new(2025, 1, 0), new(2025, 2, 0)];

        var balance = HourlyBalance.Of(hours, Flat, OneKilowattAllYear, battery);

        const double HoursOfTheYearForEachRead = 8760 / 3.0;
        balance.SurplusKilowattHoursPerYear.Should().BeApproximately(2.5 * HoursOfTheYearForEachRead, 1e-6);
        balance.DeliveredByBatteryKilowattHoursPerYear.Should().BeApproximately(1.215 * HoursOfTheYearForEachRead, 1e-6);
        balance.ShortfallKilowattHoursPerYear.Should().BeApproximately(0.785 * HoursOfTheYearForEachRead, 1e-6);
    }

    [Fact]
    public void Without_a_battery_every_hour_stands_alone_and_there_are_no_cycles()
    {
        var balance = HourlyBalance.Of(Day(2025, hour => hour < 12 ? 2 : 0), Flat, OneKilowattAllYear, Battery.None);

        balance.DemandMetShare.Should().BeApproximately(0.5, 1e-9);
        balance.BatteryCyclesPerYear.Should().Be(0);
    }

    [Fact]
    public void The_demand_follows_the_shape_of_the_day()
    {
        var evening = new DemandShape([.. Enumerable.Range(0, 24).Select(hour => hour == 20 ? 1.0 : 0)]);

        var balance = HourlyBalance.Of(Day(2025, hour => hour == 20 ? 24 : 0), evening, OneKilowattAllYear, Battery.None);

        balance.DemandMetShare.Should().BeApproximately(1, 1e-9);
        balance.SurplusKilowattHoursPerYear.Should().BeApproximately(0, 1e-9);
    }

    [Fact]
    public void A_day_in_which_no_hour_uses_electricity_is_refused() =>
        FluentActions.Invoking(() => new DemandShape(new double[24])).Should().Throw<ArgumentException>().WithMessage("*at least one hour*");

    [Fact]
    public void Each_year_counts_the_same_however_many_hours_it_holds()
    {
        HourInTheBalance[] hours = [.. Day(2024, _ => 2), .. Day(2024, _ => 2), .. Day(2025, _ => 0)];

        HourlyBalance.Of(hours, Flat, OneKilowattAllYear, Battery.None).GeneratedKilowattHoursPerYear.Should().BeApproximately(OneKilowattAllYear, 1e-6);
    }
}
