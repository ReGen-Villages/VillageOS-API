namespace vos.Service.EnergyBalance.Services;

public readonly record struct HourInTheBalance(int Year, int HourOfDay, double GenerationKilowatts);

public sealed record Battery(double UsableKilowattHours, double RoundTripEfficiencyShare, double PowerKilowatts, double StartingChargeShare)
{
    public static readonly Battery None = new(0, 1, 0, 0);
}

public sealed class DemandShape
{
    private const int HoursPerDay = 24;

    private readonly double[] _timesTheMean;

    public DemandShape(IReadOnlyList<double> shareOfDayByHour)
    {
        if (shareOfDayByHour.Count != HoursPerDay)
            throw new ArgumentException($"A day's demand needs {HoursPerDay} hours, and {shareOfDayByHour.Count} were given.", nameof(shareOfDayByHour));
        var total = shareOfDayByHour.Sum();
        if (total <= 0) throw new ArgumentException("A day's demand needs at least one hour that uses electricity.", nameof(shareOfDayByHour));
        _timesTheMean = [.. shareOfDayByHour.Select(share => share / total * HoursPerDay)];
    }

    public double PeakTimesTheMean => _timesTheMean.Max();

    public double TimesTheMean(int hourOfDay) => _timesTheMean[hourOfDay];
}

// Yearly figures are the mean of the years read, each scaled to a whole year. The peaks are before the battery takes or gives.
public sealed record HourlyBalance(
    double GeneratedKilowattHoursPerYear,
    double DemandKilowattHoursPerYear,
    double MetDirectlyKilowattHoursPerYear,
    double DeliveredByBatteryKilowattHoursPerYear,
    double SurplusKilowattHoursPerYear,
    double ShortfallKilowattHoursPerYear,
    double BatteryCyclesPerYear,
    double SurplusPeakKilowatts,
    double ShortfallPeakKilowatts,
    int YearsRead)
{
    public const double HoursPerYear = 8760;

    public double DemandMetShare => DemandKilowattHoursPerYear > 0 ? 1 - ShortfallKilowattHoursPerYear / DemandKilowattHoursPerYear : 1;
    public double SurplusShare => GeneratedKilowattHoursPerYear > 0 ? SurplusKilowattHoursPerYear / GeneratedKilowattHoursPerYear : 0;

    // The hours come in the order of time, so the battery carries its charge from one to the next.
    public static HourlyBalance Of(IEnumerable<HourInTheBalance> hours, DemandShape shape, double demandKilowattHoursPerYear, Battery battery)
    {
        var oneWayEfficiency = Math.Sqrt(battery.RoundTripEfficiencyShare);
        var charge = battery.UsableKilowattHours * battery.StartingChargeShare;
        var meanDemand = demandKilowattHoursPerYear / HoursPerYear;
        double surplusPeak = 0, shortfallPeak = 0;
        var years = new List<YearTotals>();

        foreach (var hour in hours)
        {
            if (years.Count == 0 || years[^1].Year != hour.Year) years.Add(new YearTotals(hour.Year));
            var totals = years[^1];

            var demand = meanDemand * shape.TimesTheMean(hour.HourOfDay);
            var leftOver = hour.GenerationKilowatts - demand;
            totals.Hours++;
            totals.Generated += hour.GenerationKilowatts;
            totals.Demand += demand;
            totals.MetDirectly += Math.Min(demand, hour.GenerationKilowatts);

            if (leftOver >= 0)
            {
                surplusPeak = Math.Max(surplusPeak, leftOver);
                var taken = Math.Min(Math.Min(leftOver, battery.PowerKilowatts), (battery.UsableKilowattHours - charge) / oneWayEfficiency);
                charge += taken * oneWayEfficiency;
                totals.Stored += taken * oneWayEfficiency;
                totals.Surplus += leftOver - taken;
            }
            else
            {
                var missing = -leftOver;
                shortfallPeak = Math.Max(shortfallPeak, missing);
                var given = Math.Min(Math.Min(missing, battery.PowerKilowatts), charge * oneWayEfficiency);
                charge -= given / oneWayEfficiency;
                totals.Delivered += given;
                totals.Shortfall += missing - given;
            }
        }

        if (years.Count == 0) throw new ArgumentException("A balance needs at least one hour.", nameof(hours));

        return new HourlyBalance(
            MeanPerYear(year => year.Generated),
            MeanPerYear(year => year.Demand),
            MeanPerYear(year => year.MetDirectly),
            MeanPerYear(year => year.Delivered),
            MeanPerYear(year => year.Surplus),
            MeanPerYear(year => year.Shortfall),
            battery.UsableKilowattHours > 0 ? MeanPerYear(year => year.Stored) / battery.UsableKilowattHours : 0,
            surplusPeak,
            shortfallPeak,
            years.Count);

        double MeanPerYear(Func<YearTotals, double> total) => years.Average(year => total(year) * HoursPerYear / year.Hours);
    }

    private sealed class YearTotals(int year)
    {
        public int Year { get; } = year;
        public int Hours;
        public double Generated, Demand, MetDirectly, Stored, Delivered, Surplus, Shortfall;
    }
}
