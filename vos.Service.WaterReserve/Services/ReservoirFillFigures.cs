using vos.Service.Shared;
using static vos.Service.WaterReserve.Services.ReservoirFillNames;

namespace vos.Service.WaterReserve.Services;

// Every figure the fill writes on a study. A figure whose inputs are not all known is null, which takes an earlier run's value away.
public static class ReservoirFillFigures
{
    public static IReadOnlyDictionary<string, double?> Of(RainRecord? rain, StudyInputs study)
    {
        double? Known(string name) => study.WaitingFor([name]).Count == 0 ? study.Number(name) : null;

        var fill = rain is not null && study.WaitingFor(Catchment).Count == 0 ? new ReservoirFill(rain, CatchmentOf(study)) : null;
        var demand = study.WaitingFor(Demand).Count == 0
            ? new ReservoirDemand(study.Number(Volume), study.Number(Evaporation), (int)study.Number(MostYearsSimulated))
            : null;
        var import = study.WaitingFor(Import).Count == 0 ? new WaterImport(study.Number(ImportedWater), study.Number(SupplyFillYears)) : null;
        var fromRain = demand is null ? null : fill?.YearsToFill(demand, WaterImport.None);
        var withImport = demand is null || import is null ? null : fill?.YearsToFill(demand, import);

        return new Dictionary<string, double?>
        {
            [FromRainMedian] = fromRain?.Median,
            [FromRainTwentiethPercentile] = fromRain?.TwentiethPercentile,
            [FromRainEightiethPercentile] = fromRain?.EightiethPercentile,
            [StartsThatNeverFill] = fromRain?.StartsThatNeverFill,
            [WithImportMedian] = withImport?.Median,
            [WithImportTwentiethPercentile] = withImport?.TwentiethPercentile,
            [WithImportEightiethPercentile] = withImport?.EightiethPercentile,
            [YieldMean] = fill?.YieldMeanCubicMetresPerYear,
            [OverflowMean] = demand is null ? null : fill?.OverflowMeanCubicMetresPerYear(demand),
            [LandShare] = rain is not null && Known(LandCurveNumber) is { } land ? RunoffShares.OnLand(rain, land) : null,
            [ShapedCatchmentShare] = rain is not null && Known(ShapedCatchmentCurveNumber) is { } shaped ? RunoffShares.OnLand(rain, shaped) : null,
            [HardSurfaceShare] = rain is not null && Known(StreetDepressionStorage) is { } loss ? RunoffShares.OnStreets(rain, loss) : null,
            [YearsRead] = rain?.YearsRead,
            [FirstYear] = rain?.FirstYear,
            [LastYear] = rain?.LastYear,
            [MedianYear] = rain?.MedianMillimetresPerYear,
            [TwentiethPercentileYear] = rain?.TwentiethPercentileMillimetresPerYear,
            [EightiethPercentileYear] = rain?.EightiethPercentileMillimetresPerYear,
            [MinimumYear] = rain?.MinimumMillimetresPerYear,
            [MaximumYear] = rain?.MaximumMillimetresPerYear,
            [ReservoirFillNames.WettestTenDaysShare] = rain?.WettestTenDaysShare,
        };
    }

    private static ReservoirCatchment CatchmentOf(StudyInputs study) => new(
        LandHectares: study.Number(Land),
        LandCurveNumber: study.Number(ReservoirFillNames.LandCurveNumber),
        ShapedHectares: study.Number(ShapedCatchment),
        ShapedCurveNumber: study.Number(ShapedCatchmentCurveNumber),
        StreetsAndParkingHectares: study.Number(StreetsAndParking),
        StreetDepressionStorageMillimetres: study.Number(StreetDepressionStorage),
        CollectionEfficiencyShare: study.Number(CollectionEfficiency),
        RoofHectares: study.Number(Roofs),
        RoofRainToReservoirsShare: study.Number(RoofRainCollected) / 100 * study.Number(RoofRainToReservoirs) / 100);
}
