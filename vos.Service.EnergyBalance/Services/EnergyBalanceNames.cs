namespace vos.Service.EnergyBalance.Services;

public static class EnergyBalanceNames
{
    public const string GlobalRadiation = "shortwaveRadiationWattsPerSquareMetre";
    public const string DirectRadiation = "directRadiationWattsPerSquareMetre";
    public const string Wind = "windSpeedAtHeightMetresPerSecond";
    public const string Temperature = "temperatureCelsius";

    public const string Latitude = "latitude";
    public const string Longitude = "longitude";
    public const string Elevation = "climateDataElevationMetres";
    public const string UtcOffset = "utcOffsetSeconds";

    public static readonly IReadOnlyList<string> Place = [Latitude, Longitude, Elevation, UtcOffset];

    public const string YearsRequested = "hourlyBalanceYearsRequested";
    public const string RooftopTilt = "rooftopPanelTiltDegrees";
    public const string CropsTilt = "agrivoltaicPanelTiltDegrees";
    public const string DirectNormalCap = "directNormalRadiationCapWattsPerSquareMetre";
    public const string LowestSunCosine = "lowestSunCosine";
    public const string GroundReflectance = "groundReflectanceAroundPanels";
    public const string CutIn = "windTurbineCutInMetresPerSecond";
    public const string RatedSpeed = "windTurbineRatedSpeedMetresPerSecond";
    public const string CutOut = "windTurbineCutOutMetresPerSecond";
    public const string ReferenceAirDensity = "referenceAirDensityKilogramsPerCubicMetre";
    public const string SeaLevelPressure = "seaLevelPressurePascals";
    public const string PressureScaleHeight = "pressureScaleHeightMetres";
    public const string DryAirGasConstant = "dryAirGasConstantJoulesPerKilogramKelvin";

    public static readonly IReadOnlyList<string> Climate =
    [
        YearsRequested, RooftopTilt, CropsTilt, DirectNormalCap, LowestSunCosine, GroundReflectance, CutIn, RatedSpeed, CutOut,
        ReferenceAirDensity, SeaLevelPressure, PressureScaleHeight, DryAirGasConstant,
    ];

    public const string Demand = "electricityDemandKilowattHoursPerYear";
    public const string WindShare = "effectiveWindSharePercent";
    public const string RooftopPart = "rooftopSolarPart";
    public const string CropsPart = "cropSolarPart";
    public const string RoofForPanels = "homesRoofForPanelsSquareMetres";
    public const string PanelRatedPower = "panelRatedPowerWatts";
    public const string PanelArea = "panelAreaSquareMetres";
    public const string RooftopCover = "panelGroundCoverPercent";
    public const string CropsCover = "agrivoltaicGroundCoverShare";
    public const string PerformanceRatio = "performanceRatio";
    public const string SoilingLoss = "solarSoilingLoss";
    public const string TurbineRatedPower = "windTurbineRatedPowerKilowatts";
    public const string TurbineFootprint = "windTurbineFootprintHectares";
    public const string TurbineRotor = "windTurbineRotorDiameterMetres";
    public const string TurbineSpacing = "windTurbineSpacingRotorDiameters";
    public const string SmallestTurbineSpacing = "energyPlaceSmallestSpacingMetres";
    public const string Parcel = "parcelHectares";
    public const string WindFarmLoss = "windFarmLossPercent";
    public const string BatteryAutonomy = "effectiveBatteryAutonomyDays";
    public const string BatteryDepthOfDischarge = "batteryDepthOfDischargePercent";
    public const string BatteryRoundTrip = "batteryRoundTripEfficiencyPercent";
    public const string BatteryCycled = "batteryCycledSharePercent";
    public const string BatteryPower = "batteryPowerTimesAverageDemand";
    public const string BatteryStartingCharge = "batteryStartingChargePercent";
    public const string BatteryFloor = "batteryFloorSquareMetresPerMegawattHour";
    public const string BatteryContainer = "batteryContainerMegawattHours";
    public const string Unserved = "unservedDemandPercent";
    public const string SmallestOverbuild = "smallestGenerationOverbuild";
    public const string LargestOverbuild = "largestGenerationOverbuild";

    public static readonly IReadOnlyList<string> Sizing =
    [
        Demand, WindShare, RooftopPart, CropsPart, RoofForPanels, PanelRatedPower, PanelArea, RooftopCover, CropsCover, PerformanceRatio,
        SoilingLoss, TurbineRatedPower, TurbineFootprint, TurbineRotor, TurbineSpacing, SmallestTurbineSpacing, Parcel, WindFarmLoss,
        BatteryAutonomy, BatteryDepthOfDischarge, BatteryRoundTrip, BatteryCycled, BatteryPower, BatteryStartingCharge, BatteryFloor,
        BatteryContainer, Unserved, SmallestOverbuild, LargestOverbuild,
    ];

    public const string MeasuredArray = "measuredArrayAreaM2";
    public const string OtherGeneration = "otherGenerationMwhPerYear";

    public static readonly IReadOnlyList<string> Drawn = [MeasuredArray, OtherGeneration];

    public const string Homes = "homesNeeded";
    public const string HomesFloorArea = "homesGrossFloorAreaSquareMetres";
    public const string HomeElectricity = "homeElectricityKilowattHoursPerSquareMetrePerYear";
    public const string StreetLength = "streetLengthMetres";
    public const string UrbanLand = "urbanLandHectares";
    public const string HomePowerFactor = "homePowerFactor";
    public const string CableResistance = "lowVoltageCableResistanceOhmsPerKilometre";
    public const string CableReactance = "lowVoltageCableReactanceOhmsPerKilometre";
    public const string TransformerSize = "distributionTransformerKilovoltAmperes";
    public const string TransformerLoadLoss = "distributionTransformerLoadLossPercent";
    public const string TransformerShortCircuitVoltage = "distributionTransformerShortCircuitVoltagePercent";
    public const string RingVoltageDrop = "mediumVoltageRingVoltageDropPercent";
    public const string VoltageDropAllowed = "lowVoltageFeederVoltageDropPercent";
    public const string SubstationArea = "secondarySubstationSquareMetres";

    public static readonly IReadOnlyList<string> Network =
    [
        Homes, HomesFloorArea, HomeElectricity, StreetLength, UrbanLand, HomePowerFactor, CableResistance, CableReactance, TransformerSize,
        TransformerLoadLoss, TransformerShortCircuitVoltage, RingVoltageDrop, VoltageDropAllowed, SubstationArea,
    ];

    public const string HourOfDay = "hourOfDay";
    public const string DemandShareOfDay = "demandShareOfDay";

    public const string Stamp = "energyBalanceWorkedOutAt";

    public const string SolarGenerated = "solarGeneratedMeanKilowattHoursPerYear";
    public const string WindGenerated = "windGeneratedMeanKilowattHoursPerYear";
    public const string Generated = "electricityGeneratedMeanKilowattHoursPerYear";
    public const string MetDirectly = "demandMetDirectlyMeanKilowattHoursPerYear";
    public const string Surplus = "surplusMeanKilowattHoursPerYear";
    public const string Shortfall = "shortfallMeanKilowattHoursPerYear";
    public const string DemandMetShare = "demandMetShare";
    public const string SurplusShare = "surplusShare";
    public const string SurplusPeak = "surplusPeakKilowatts";
    public const string ShortfallPeak = "shortfallPeakKilowatts";
    public const string YearsRead = "hourlyBalanceYearsRead";
    public const string StorageLossShare = "storageLossShare";
    public const string OverbuildRatio = "generationOverbuildRatio";
    public const string UnservedTargetReached = "unservedTargetReached";

    public const string Transformers = "distributionTransformers";
    public const string HomesPerTransformer = "homesPerDistributionTransformer";
    public const string FeederLength = "lowVoltageFeederMetres";
    public const string RingLength = "mediumVoltageRingKilometres";
    public const string VoltageDrop = "networkVoltageDropPercent";
    public const string TransformerLoading = "distributionTransformerLoadingPercent";
    public const string SubstationsArea = "secondarySubstationsSquareMetres";

    public const string PeakPower = "peakKilowatts";
    public const string Panels = "panels";
    public const string PanelGround = "panelGroundSquareMetres";
    public const string PlaneOfArray = "planeOfArrayMeanKilowattHoursPerSquareMetrePerDay";
    public const string ElementGenerated = "generatedMeanKilowattHoursPerYear";
    public const string Turbines = "turbines";
    public const string InstalledPower = "installedKilowatts";
    public const string FoundationsAndRoads = "foundationsAndRoadsHectares";
    public const string CappedBySpacing = "cappedBySpacing";
    public const string CapacityFactor = "capacityFactorShare";
    public const string NominalStorage = "nominalKilowattHours";
    public const string UsableStorage = "usableKilowattHours";
    public const string StoragePower = "powerKilowatts";
    public const string StorageFloor = "floorSquareMetres";
    public const string Containers = "containers";
    public const string Delivered = "deliveredMeanKilowattHoursPerYear";
    public const string Cycles = "cyclesMeanPerYear";

    public static readonly IReadOnlyList<string> WholeNumbers = [YearsRead, Transformers];

    public static readonly IReadOnlyList<string> YesOrNo = [UnservedTargetReached, CappedBySpacing];
}
