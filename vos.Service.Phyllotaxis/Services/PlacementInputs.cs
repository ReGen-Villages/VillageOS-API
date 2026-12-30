using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared;

namespace vos.Service.Phyllotaxis.Services;

public sealed record VillageSize(
    double BuiltRadiusMetres, double CoreRadiusMetres, double BuiltWithGreenhousesRadiusMetres, double ReservoirRadiusMetres);

public sealed record PlacementInputs(
    VillageSize? Village,
    double? WindFromDegrees,
    double WaterDeeperThanMetres,
    double WatercourseSetbackMetres,
    double WastePlantFromHomesMetres,
    int WindTurbinePlacesShown,
    double WindTurbineSpacingMetres,
    ReservoirAssumptions Reservoir,
    CoreAssumptions Core,
    ClearanceAssumptions WindTurbineClearance,
    TurbineAssumptions WindTurbine,
    WastePlantAssumptions WastePlant)
{
    public static PlacementInputs Read(StudyInputs study, int reservoirsHeld)
    {
        double? Known(string name) => study.WaitingFor([name]).Count == 0 ? study.Number(name) : null;

        var windTurbine = new TurbineAssumptions(
            SteepestSlopePercent: study.Number("windTurbineSteepestSlopePercent"),
            SpacingRotorDiameters: study.Number("windTurbineSpacingRotorDiameters"),
            SmallestSpacingMetres: study.Number("energyPlaceSmallestSpacingMetres"));

        return new PlacementInputs(
            VillageSizeOf(Known),
            Known("prevailingWindFromDegrees"),
            study.Number("floodHazardDepthMetres"),
            study.Number("watercourseSetbackMetres"),
            study.Number("wasteFacilityShortestDistanceFromHomesMetres"),
            (int)study.Number("windTurbinePlacesShown"),
            TurbinePlaces.SpacingMetres(study.Number("windTurbineRotorDiameterMetres"), windTurbine),
            new ReservoirAssumptions(
                CatchmentWeight: study.Number("reservoirPlaceDrainageWeight"),
                LownessWeight: study.Number("reservoirPlaceLowGroundWeight"),
                FullScoreSlopePercent: study.Number("reservoirPlaceGentleSlopePercent"),
                NoScoreSlopePercent: study.Number("reservoirPlaceSteepestSlopePercent"),
                OnBorderFactor: study.Number("reservoirPlaceAtBorderFactor"),
                LeastReliefMetres: study.Number("reservoirPlaceLeastReliefMetres"),
                CandidatesRead: (int)study.Number("reservoirPlacesCompared"),
                CandidateSpacingMetres: study.Number("reservoirPlaceComparedSpacingMetres"),
                CandidateSpacingCells: (int)study.Number("reservoirPlaceComparedSpacingGridPoints"),
                GapMetres: study.Number("reservoirSmallestGapMetres"),
                ClearOfVillageMetres: study.Number("reservoirToBuiltLandMetres"),
                // Otherwise a study with more reservoirs than places shown would be told the site has too few.
                PlacesShown: Math.Max((int)study.Number("reservoirPlacesShown"), reservoirsHeld),
                PullInStepShare: study.Number("reservoirPlacePullInStepShare"),
                PullInLeastShare: study.Number("reservoirPlacePullInLeastShare"),
                ScanLeastStepMetres: study.Number("reservoirPlaceScanStepMetres")),
            new CoreAssumptions(
                WalkingSlopePercent: study.Number("steepestVillageGroundSlopePercent"),
                RampSlopePercent: study.Number("steepestRampSlopePercent"),
                SteepGroundShare: study.Number("mostVillageGroundSteeperThanARampSharePercent") / 100,
                FlatnessSlopePercent: study.Number("villageCoreFlatnessSlopePercent"),
                OnFlowPathPenalty: study.Number("villageCoreFlowPathPenalty"),
                BelowReservoirMetres: study.Number("villageCoreBelowReservoirMetres"),
                BelowReservoirLeastFactor: study.Number("villageCoreBelowReservoirLeastFactor"),
                FromMiddlePenalty: study.Number("villageCoreFromMiddlePenalty"),
                OnReservoirFactor: study.Number("villageCoreOnReservoirFactor"),
                InaccessibleFactor: study.Number("villageCoreUnreachableGroundFactor"),
                FitExponent: study.Number("villageCoreFitExponent")),
            new ClearanceAssumptions(
                ClearOfVillageMetres: study.Number("windTurbineToBuiltLandMetres"),
                ClearOfReservoirMetres: study.Number("windTurbineToReservoirMetres")),
            windTurbine,
            new WastePlantAssumptions(
                BearingFromDownwindDegrees: study.Number("wastePlantBearingFromDownwindDegrees"),
                ClearOfGreenhousesMetres: study.Number("wastePlantToGreenhousesMetres")));
    }

    private static VillageSize? VillageSizeOf(Func<string, double?> known) =>
        known("builtLandRadiusMetres") is { } built
        && known("villageCoreRadiusMetres") is { } core
        && known("builtLandWithGreenhousesRadiusMetres") is { } withGreenhouses
        && known("reservoirsSurfaceSquareMetres") is { } surface
        && known("reservoirs") is { } reservoirs and > 0.0
            ? new VillageSize(built, core, withGreenhouses, CircleRadius.OfArea(surface / reservoirs))
            : null;
}
