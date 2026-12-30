namespace vos.Service.EnergyBalance.Services;

public sealed record SizingInputs
{
    public required double DemandKilowattHoursPerYear { get; init; }
    public required double WindShare { get; init; }
    public required double RooftopPartOfSolar { get; init; }
    public required double CropsPartOfSolar { get; init; }
    public required double RoofForPanelsSquareMetres { get; init; }
    public required double PanelKilowatts { get; init; }
    public required double PanelSquareMetres { get; init; }
    public required double RooftopCoverShare { get; init; }
    public required double CropsCoverShare { get; init; }
    public required double SolarPerformanceShare { get; init; }
    public required double TurbineKilowatts { get; init; }
    public required double TurbineSpacingMetres { get; init; }
    public required double ParcelHectares { get; init; }
    public required double WindFarmLossShare { get; init; }
    public required double BatteryAutonomyDays { get; init; }
    public required double BatteryDepthOfDischargeShare { get; init; }
    public required double BatteryRoundTripEfficiencyShare { get; init; }
    public required double BatteryCycledShare { get; init; }
    public required double BatteryPowerTimesAverageDemand { get; init; }
    public required double BatteryStartingChargeShare { get; init; }
    public required double UnservedDemandShare { get; init; }
    public required double SmallestOverbuild { get; init; }
    public required double LargestOverbuild { get; init; }
}

public sealed record SizedPanels(double PeakKilowatts, double Panels, double GroundSquareMetres, double GeneratedKilowattHoursPerYear);

// The overbuild and its target are null where the panels are drawn already and nothing was sized.
public sealed record SizedGeneration(
    double? OverbuildRatio,
    bool? UnservedTargetReached,
    double StorageLossShare,
    SizedPanels Rooftop,
    SizedPanels Crops,
    double WindKilowatts,
    double WindGeneratedKilowattHoursPerYear,
    bool WindCappedBySpacing,
    double BatteryUsableKilowattHours,
    double BatteryNominalKilowattHours,
    double BatteryPowerKilowatts,
    HourlyBalance Balance);

public sealed class GenerationSizing
{
    private const int HalvingsOfTheOverbuild = 12;
    private const double WattsPerKilowatt = 1000;
    private const double SquareMetresPerHectare = 10_000;
    private const double DaysPerYear = HourlyBalance.HoursPerYear / 24;

    private readonly IReadOnlyList<ClimateHour> _climate;
    private readonly DemandShape _shape;
    private readonly SizingInputs _inputs;
    private readonly Battery _battery;
    private readonly double _storageLossShare;
    private readonly double _rooftopHoursPerYear;
    private readonly double _cropsHoursPerYear;
    private readonly double _windHoursPerYear;

    private readonly record struct Built(double RooftopKilowatts, double CropsKilowatts, double WindKilowatts, bool WindCapped, double OtherKilowatts = 0);

    private GenerationSizing(IReadOnlyList<ClimateHour> climate, DemandShape shape, SizingInputs inputs)
    {
        (_climate, _shape, _inputs) = (climate, shape, inputs);

        var usable = inputs.DemandKilowattHoursPerYear / DaysPerYear * inputs.BatteryAutonomyDays;
        _battery = usable > 0
            ? new Battery(
                usable, inputs.BatteryRoundTripEfficiencyShare,
                inputs.DemandKilowattHoursPerYear / HourlyBalance.HoursPerYear * inputs.BatteryPowerTimesAverageDemand,
                inputs.BatteryStartingChargeShare)
            : Battery.None;
        _storageLossShare = usable > 0 ? inputs.BatteryCycledShare * (1 / inputs.BatteryRoundTripEfficiencyShare - 1) : 0;

        _rooftopHoursPerYear = HoursPerYearAtFullPower(hour => RooftopShareOfPeak(hour));
        _cropsHoursPerYear = HoursPerYearAtFullPower(hour => CropsShareOfPeak(hour));
        _windHoursPerYear = HoursPerYearAtFullPower(hour => WindShareOfPeak(hour));
    }

    public static SizedGeneration Of(IReadOnlyList<ClimateHour> climate, DemandShape shape, SizingInputs inputs) =>
        new GenerationSizing(climate, shape, inputs).Sized();

    // What a building model holds: its panels at the tilt of a roof, and the other sources spread evenly over the year.
    public static SizedGeneration AsDrawn(
        IReadOnlyList<ClimateHour> climate, DemandShape shape, SizingInputs inputs, double arraySquareMetres, double otherGenerationKilowattHoursPerYear)
    {
        var sizing = new GenerationSizing(climate, shape, inputs);
        var built = new Built(
            arraySquareMetres / inputs.PanelSquareMetres * inputs.PanelKilowatts, 0, 0, WindCapped: false,
            otherGenerationKilowattHoursPerYear / HourlyBalance.HoursPerYear);
        return sizing.Result(built, sizing.BalanceOf(built), overbuild: null, targetReached: null);
    }

    private SizedGeneration Sized()
    {
        var (built, balance) = At(_inputs.SmallestOverbuild);
        if (Reaches(balance)) return Result(built, balance, _inputs.SmallestOverbuild, targetReached: true);

        var (tooLittle, enough) = (_inputs.SmallestOverbuild, _inputs.LargestOverbuild);
        (built, balance) = At(enough);
        if (!Reaches(balance)) return Result(built, balance, enough, targetReached: false);

        for (var halving = 0; halving < HalvingsOfTheOverbuild; halving++)
        {
            var middle = (tooLittle + enough) / 2;
            var tried = At(middle);
            if (Reaches(tried.Balance)) (enough, built, balance) = (middle, tried.Built, tried.Balance);
            else tooLittle = middle;
        }

        return Result(built, balance, enough, targetReached: true);
    }

    private bool Reaches(HourlyBalance balance) => 1 - balance.DemandMetShare <= _inputs.UnservedDemandShare;

    private (Built Built, HourlyBalance Balance) At(double overbuild)
    {
        var built = BuiltFor(_inputs.DemandKilowattHoursPerYear * (1 + _storageLossShare) * overbuild);
        return (built, BalanceOf(built));
    }

    private Built BuiltFor(double generatedKilowattHoursPerYear)
    {
        var turbinesThatFit = Math.Max(1, Math.Floor(
            _inputs.ParcelHectares * SquareMetresPerHectare / (_inputs.TurbineSpacingMetres * _inputs.TurbineSpacingMetres)));
        var windWanted = generatedKilowattHoursPerYear * _inputs.WindShare;
        var windPossible = turbinesThatFit * _inputs.TurbineKilowatts * _windHoursPerYear;
        var wind = Math.Min(windWanted, windPossible);

        var solar = generatedKilowattHoursPerYear - wind;
        var solarHoursPerYear = _inputs.RooftopPartOfSolar * _rooftopHoursPerYear + _inputs.CropsPartOfSolar * _cropsHoursPerYear;
        var solarKilowatts = solarHoursPerYear > 0 ? solar / solarHoursPerYear : 0;
        var roofsCarryKilowatts =
            _inputs.RoofForPanelsSquareMetres * _inputs.RooftopCoverShare / _inputs.PanelSquareMetres * _inputs.PanelKilowatts;

        return new Built(
            Math.Min(solarKilowatts * _inputs.RooftopPartOfSolar, roofsCarryKilowatts),
            solarKilowatts * _inputs.CropsPartOfSolar,
            _windHoursPerYear > 0 ? wind / _windHoursPerYear : 0,
            WindCapped: windPossible < windWanted);
    }

    private HourlyBalance BalanceOf(Built built) =>
        HourlyBalance.Of(
            _climate.Select(hour => new HourInTheBalance(
                hour.Year, hour.HourOfDay,
                built.RooftopKilowatts * RooftopShareOfPeak(hour) + built.CropsKilowatts * CropsShareOfPeak(hour)
                    + built.WindKilowatts * WindShareOfPeak(hour) + built.OtherKilowatts)),
            _shape, _inputs.DemandKilowattHoursPerYear, _battery);

    private SizedGeneration Result(Built built, HourlyBalance balance, double? overbuild, bool? targetReached) => new(
        overbuild,
        targetReached,
        _storageLossShare,
        Panels(built.RooftopKilowatts, _rooftopHoursPerYear, _inputs.RooftopCoverShare),
        Panels(built.CropsKilowatts, _cropsHoursPerYear, _inputs.CropsCoverShare),
        built.WindKilowatts,
        built.WindKilowatts * _windHoursPerYear,
        built.WindCapped,
        _battery.UsableKilowattHours,
        _battery.UsableKilowattHours / _inputs.BatteryDepthOfDischargeShare,
        _battery.PowerKilowatts,
        balance);

    private SizedPanels Panels(double kilowatts, double hoursPerYear, double coverShare)
    {
        if (kilowatts <= 0) return new SizedPanels(0, 0, 0, 0);

        var panels = kilowatts / _inputs.PanelKilowatts;
        return new SizedPanels(kilowatts, panels, panels * _inputs.PanelSquareMetres / coverShare, kilowatts * hoursPerYear);
    }

    private double HoursPerYearAtFullPower(Func<ClimateHour, double> shareOfPeak) =>
        _climate.GroupBy(hour => hour.Year).Average(year => year.Average(shareOfPeak)) * HourlyBalance.HoursPerYear;

    // A panel's rated power is given at 1,000 watts of radiation on each square metre.
    private double RooftopShareOfPeak(ClimateHour hour) => hour.RooftopWattsPerSquareMetre / WattsPerKilowatt * _inputs.SolarPerformanceShare;

    private double CropsShareOfPeak(ClimateHour hour) => hour.CropsWattsPerSquareMetre / WattsPerKilowatt * _inputs.SolarPerformanceShare;

    private double WindShareOfPeak(ClimateHour hour) => hour.WindShareOfRatedPower * (1 - _inputs.WindFarmLossShare);
}
