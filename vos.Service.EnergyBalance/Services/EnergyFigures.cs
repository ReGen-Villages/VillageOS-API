using vos.Service.Shared;
using vos.Service.Shared.Roles;
using static vos.Service.EnergyBalance.Services.EnergyBalanceNames;

namespace vos.Service.EnergyBalance.Services;

// Every figure the step writes. A figure whose inputs are not all known is null, which takes an earlier run's value away.
public sealed record EnergyFigures(
    IReadOnlyDictionary<string, object?> OnTheStudy, IReadOnlyDictionary<Role, IReadOnlyDictionary<string, object?>> OnTheElements)
{
    private const double HoursPerDay = 24;
    private const double KilowattHoursPerMegawattHour = 1000;

    public static ClimateAssumptions AssumptionsOf(StudyInputs study) => new(
        study.Number(RooftopTilt),
        study.Number(CropsTilt),
        new SkyAssumptions(study.Number(DirectNormalCap), study.Number(LowestSunCosine), study.Number(GroundReflectance)),
        new TurbineCurve(study.Number(CutIn), study.Number(RatedSpeed), study.Number(CutOut)),
        new AirAssumptions(
            study.Number(ReferenceAirDensity), study.Number(SeaLevelPressure), study.Number(PressureScaleHeight), study.Number(DryAirGasConstant)));

    public static EnergyFigures Of(IReadOnlyList<ClimateHour>? climate, DemandShape shape, StudyInputs study)
    {
        var sized = climate is not null && study.WaitingFor(Sizing).Count == 0 ? SizedFor(climate, shape, study) : null;
        var network = NetworkOf(shape, study);
        var balance = sized?.Balance;

        return new EnergyFigures(
            new Dictionary<string, object?>
            {
                [SolarGenerated] = sized?.Rooftop.GeneratedKilowattHoursPerYear + sized?.Crops.GeneratedKilowattHoursPerYear,
                [WindGenerated] = sized?.WindGeneratedKilowattHoursPerYear,
                [Generated] = balance?.GeneratedKilowattHoursPerYear,
                [MetDirectly] = balance?.MetDirectlyKilowattHoursPerYear,
                [Surplus] = balance?.SurplusKilowattHoursPerYear,
                [Shortfall] = balance?.ShortfallKilowattHoursPerYear,
                [DemandMetShare] = balance?.DemandMetShare,
                [SurplusShare] = balance?.SurplusShare,
                [SurplusPeak] = balance?.SurplusPeakKilowatts,
                [ShortfallPeak] = balance?.ShortfallPeakKilowatts,
                [YearsRead] = balance?.YearsRead,
                [StorageLossShare] = sized?.StorageLossShare,
                [OverbuildRatio] = sized?.OverbuildRatio,
                [UnservedTargetReached] = sized?.UnservedTargetReached,
                [Transformers] = network?.Transformers,
                [HomesPerTransformer] = network?.HomesPerTransformer,
                [FeederLength] = network?.FeederMetres,
                [RingLength] = network?.RingKilometres,
                [VoltageDrop] = network?.VoltageDropPercent,
                [TransformerLoading] = network?.TransformerLoadingPercent,
                [SubstationsArea] = network?.SubstationsSquareMetres,
            },
            new Dictionary<Role, IReadOnlyDictionary<string, object?>>
            {
                [EnergyBalanceRoles.RooftopSolar] = PanelsOf(sized?.Rooftop, climate?.Average(hour => hour.RooftopWattsPerSquareMetre)),
                [EnergyBalanceRoles.Agrivoltaics] = PanelsOf(sized?.Crops, climate?.Average(hour => hour.CropsWattsPerSquareMetre)),
                [EnergyBalanceRoles.WindTurbines] = TurbinesOf(sized, study),
                [EnergyBalanceRoles.EnergyStorage] = StorageOf(sized, study),
            });
    }

    private static SizedGeneration SizedFor(IReadOnlyList<ClimateHour> climate, DemandShape shape, StudyInputs study)
    {
        var inputs = SizingInputsOf(study);
        if (Drawn.All(drawn => study.WaitingFor([drawn]).Count > 0)) return GenerationSizing.Of(climate, shape, inputs);

        return GenerationSizing.AsDrawn(
            climate, shape, inputs, KnownOrNought(MeasuredArray), KnownOrNought(OtherGeneration) * KilowattHoursPerMegawattHour);

        double KnownOrNought(string name) => study.WaitingFor([name]).Count == 0 ? study.Number(name) : 0;
    }

    private static SizingInputs SizingInputsOf(StudyInputs study)
    {
        double Share(string percent) => study.Number(percent) / 100;

        return new SizingInputs
        {
            DemandKilowattHoursPerYear = study.Number(Demand),
            WindShare = Share(WindShare),
            RooftopPartOfSolar = study.Number(RooftopPart),
            CropsPartOfSolar = study.Number(CropsPart),
            RoofForPanelsSquareMetres = study.Number(RoofForPanels),
            PanelKilowatts = study.Number(PanelRatedPower) / 1000,
            PanelSquareMetres = study.Number(PanelArea),
            RooftopCoverShare = Share(RooftopCover),
            CropsCoverShare = study.Number(CropsCover),
            SolarPerformanceShare = study.Number(PerformanceRatio) * (1 - study.Number(SoilingLoss)),
            TurbineKilowatts = study.Number(TurbineRatedPower),
            TurbineSpacingMetres = Math.Max(study.Number(SmallestTurbineSpacing), study.Number(TurbineSpacing) * study.Number(TurbineRotor)),
            ParcelHectares = study.Number(Parcel),
            WindFarmLossShare = Share(WindFarmLoss),
            BatteryAutonomyDays = study.Number(BatteryAutonomy),
            BatteryDepthOfDischargeShare = Share(BatteryDepthOfDischarge),
            BatteryRoundTripEfficiencyShare = Share(BatteryRoundTrip),
            BatteryCycledShare = Share(BatteryCycled),
            BatteryPowerTimesAverageDemand = study.Number(BatteryPower),
            BatteryStartingChargeShare = Share(BatteryStartingCharge),
            UnservedDemandShare = Share(Unserved),
            SmallestOverbuild = study.Number(SmallestOverbuild),
            LargestOverbuild = study.Number(LargestOverbuild),
        };
    }

    private static Dictionary<string, object?> PanelsOf(SizedPanels? panels, double? meanWattsPerSquareMetre) => new()
    {
        [PeakPower] = panels?.PeakKilowatts,
        [Panels] = panels?.Panels,
        [PanelGround] = panels?.GroundSquareMetres,
        [PlaneOfArray] = meanWattsPerSquareMetre * HoursPerDay / 1000,
        [ElementGenerated] = panels?.GeneratedKilowattHoursPerYear,
    };

    private static Dictionary<string, object?> TurbinesOf(SizedGeneration? sized, StudyInputs study)
    {
        var turbines = sized is null ? (double?)null : sized.WindKilowatts / study.Number(TurbineRatedPower);
        return new Dictionary<string, object?>
        {
            [Turbines] = turbines,
            [InstalledPower] = sized?.WindKilowatts,
            [FoundationsAndRoads] = turbines is { } built ? built * study.Number(TurbineFootprint) : null,
            [CappedBySpacing] = sized?.WindCappedBySpacing,
            [CapacityFactor] = sized is { WindKilowatts: > 0 }
                ? sized.WindGeneratedKilowattHoursPerYear / (sized.WindKilowatts * HourlyBalance.HoursPerYear) : null,
            [ElementGenerated] = sized?.WindGeneratedKilowattHoursPerYear,
        };
    }

    private static Dictionary<string, object?> StorageOf(SizedGeneration? sized, StudyInputs study)
    {
        var megawattHours = sized?.BatteryNominalKilowattHours / KilowattHoursPerMegawattHour;
        return new Dictionary<string, object?>
        {
            [NominalStorage] = sized?.BatteryNominalKilowattHours,
            [UsableStorage] = sized?.BatteryUsableKilowattHours,
            [StoragePower] = sized?.BatteryPowerKilowatts,
            [StorageFloor] = megawattHours is { } floor ? floor * study.Number(BatteryFloor) : null,
            [Containers] = megawattHours is { } held ? held / study.Number(BatteryContainer) : null,
            [Delivered] = sized?.Balance.DeliveredByBatteryKilowattHoursPerYear,
            [Cycles] = sized?.Balance.BatteryCyclesPerYear,
        };
    }

    private static ElectricityNetwork? NetworkOf(DemandShape shape, StudyInputs study)
    {
        if (study.WaitingFor(Network).Count > 0 || study.Number(Homes) <= 0 || study.Number(HomesFloorArea) <= 0) return null;

        var homeMeanKilowatts =
            study.Number(HomesFloorArea) * study.Number(HomeElectricity) / HourlyBalance.HoursPerYear / study.Number(Homes);
        return ElectricityNetwork.For(
            study.Number(Homes),
            homeMeanKilowatts * shape.PeakTimesTheMean,
            study.Number(StreetLength) / 1000,
            study.Number(UrbanLand),
            new NetworkAssumptions
            {
                HomePowerFactor = study.Number(HomePowerFactor),
                CableResistanceOhmsPerKilometre = study.Number(CableResistance),
                CableReactanceOhmsPerKilometre = study.Number(CableReactance),
                TransformerKilovoltAmperes = study.Number(TransformerSize),
                TransformerLoadLossPercent = study.Number(TransformerLoadLoss),
                TransformerShortCircuitVoltagePercent = study.Number(TransformerShortCircuitVoltage),
                RingVoltageDropPercent = study.Number(RingVoltageDrop),
                VoltageDropAllowedPercent = study.Number(VoltageDropAllowed),
                SubstationSquareMetres = study.Number(SubstationArea),
            });
    }
}
