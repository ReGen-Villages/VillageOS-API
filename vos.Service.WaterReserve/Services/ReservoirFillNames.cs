namespace vos.Service.WaterReserve.Services;

public static class ReservoirFillNames
{
    public const string DailyRain = "dailyPrecipitationMillimetres";
    public const string UtcOffset = "utcOffsetSeconds";

    public const string Volume = "reservoirsVolumeCubicMetres";
    public const string Evaporation = "reservoirsOpenStorageEvaporationCubicMetresPerYear";
    public const string Land = "landDrainingToReservoirsHectares";
    public const string LandCurveNumber = "landCurveNumber";
    public const string ShapedCatchment = "shapedCatchmentHectares";
    public const string ShapedCatchmentCurveNumber = "shapedCatchmentCurveNumber";
    public const string StreetsAndParking = "streetsAndParkingDrainingToReservoirsHectares";
    public const string StreetDepressionStorage = "villageStreetDepressionStorageMillimetres";
    public const string CollectionEfficiency = "collectionEfficiencyShare";
    public const string Roofs = "builtFootprintHectares";
    public const string RoofRainCollected = "roofRainCollectedPercent";
    public const string RoofRainToReservoirs = "roofRainToReservoirsPercent";
    public const string ImportedWater = "importedWaterCubicMetresPerYear";
    public const string SupplyFillYears = "supplyFillYears";
    public const string MostYearsSimulated = "mostYearsSimulated";
    public const string RainRecordYearsRequested = "rainRecordYearsRequested";

    public static readonly IReadOnlyList<string> Catchment =
    [
        Land, LandCurveNumber, ShapedCatchment, ShapedCatchmentCurveNumber, StreetsAndParking, StreetDepressionStorage, CollectionEfficiency,
        Roofs, RoofRainCollected, RoofRainToReservoirs,
    ];

    public static readonly IReadOnlyList<string> Demand = [Volume, Evaporation, MostYearsSimulated];

    public static readonly IReadOnlyList<string> Import = [ImportedWater, SupplyFillYears];

    public const string Stamp = "reservoirFillWorkedOutAt";

    public const string FromRainMedian = "fillFromRainMedianYears";
    public const string FromRainTwentiethPercentile = "fillFromRainTwentiethPercentileYears";
    public const string FromRainEightiethPercentile = "fillFromRainEightiethPercentileYears";
    public const string StartsThatNeverFill = "startYearsThatNeverFillFromRain";
    public const string WithImportMedian = "fillWithImportMedianYears";
    public const string WithImportTwentiethPercentile = "fillWithImportTwentiethPercentileYears";
    public const string WithImportEightiethPercentile = "fillWithImportEightiethPercentileYears";
    public const string YieldMean = "rainYieldMeanCubicMetresPerYear";
    public const string OverflowMean = "overflowMeanCubicMetresPerYear";
    public const string LandShare = "landRunoffShare";
    public const string ShapedCatchmentShare = "shapedCatchmentRunoffShare";
    public const string HardSurfaceShare = "hardSurfaceRunoffShare";
    public const string YearsRead = "rainRecordYearsRead";
    public const string FirstYear = "rainRecordFirstYear";
    public const string LastYear = "rainRecordLastYear";
    public const string MedianYear = "rainMedianMillimetresPerYear";
    public const string TwentiethPercentileYear = "rainTwentiethPercentileMillimetresPerYear";
    public const string EightiethPercentileYear = "rainEightiethPercentileMillimetresPerYear";
    public const string MinimumYear = "rainMinimumMillimetresPerYear";
    public const string MaximumYear = "rainMaximumMillimetresPerYear";
    public const string WettestTenDaysShare = "wettestTenDaysRainShare";

    public static readonly IReadOnlyList<string> WholeNumbers = [StartsThatNeverFill, YearsRead, FirstYear, LastYear];
}
