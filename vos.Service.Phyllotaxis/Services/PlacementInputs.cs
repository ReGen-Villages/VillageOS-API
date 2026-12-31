using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared;

namespace vos.Service.Phyllotaxis.Services;

public sealed record VillageSize(
    double BuiltRadiusMetres, double CoreRadiusMetres, double BuiltWithGreenhousesRadiusMetres, double ReservoirRadiusMetres);

public sealed record VillageAssumptions(
    LayoutAssumptions Layout, StreetLayoutAssumptions Streets, ParkAssumptions Parks, double LeastShareOfTheDiagonalBetweenEntrances);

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
    WastePlantAssumptions WastePlant,
    VillageAssumptions Drawing,
    FacilityAssumptions Facilities)
{
    public static PlacementInputs Read(StudyInputs study, int reservoirsHeld)
    {
        var windTurbine = new TurbineAssumptions(
            SteepestSlopePercent: study.Number("windTurbineSteepestSlopePercent"),
            SpacingRotorDiameters: study.Number("windTurbineSpacingRotorDiameters"),
            SmallestSpacingMetres: study.Number("energyPlaceSmallestSpacingMetres"),
            ClearOfParcelEdgeMetres: study.Number("windTurbineToParcelEdgeMetres"));

        return new PlacementInputs(
            VillageSizeOf(study.NumberIfKnown),
            study.NumberIfKnown("prevailingWindFromDegrees"),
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
                ClearOfWorkplacesMetres: study.Number("windTurbineToWorkplacesMetres"),
                ClearOfReservoirMetres: study.Number("windTurbineToReservoirMetres")),
            windTurbine,
            new WastePlantAssumptions(
                BearingFromDownwindDegrees: study.Number("wastePlantBearingFromDownwindDegrees"),
                ClearOfGreenhousesMetres: study.Number("wastePlantToGreenhousesMetres")),
            VillageAssumptionsOf(study),
            new FacilityAssumptions(
                new HubAssumptions(
                    FarthestFromItsEntranceMetres: study.Number("mobilityHubFarthestFromItsEntranceMetres"),
                    LongestSideMetres: study.Number("mobilityHubLongestSideMetres")),
                new TechnicalAssumptions(
                    FarthestFromTheVillageMetres: study.Number("technicalPlotFarthestFromTheVillageMetres"),
                    LowestOrHighestWithinMetres: study.Number("stormWaterBasinFarthestFromTheVillageMetres"),
                    FromHomesMetres: study.Number("wasteFacilityShortestDistanceFromHomesMetres"),
                    LaneMetres: study.Number("accessLaneWidthMetres")),
                new GreenhouseAssumptions(
                    BayWidthMetres: study.Number("greenhouseBayWidthMetres"),
                    BayLengthMetres: study.Number("greenhouseBayLengthMetres"),
                    LandUnderBaysShare: study.Number("greenhouseLandUnderBaysShare"))));
    }

    private static VillageAssumptions VillageAssumptionsOf(StudyInputs study)
    {
        var longestWalkMetres = study.Number("longestWalkToAMosqueOrSoukMetres");
        return new VillageAssumptions(
            new LayoutAssumptions(
                SmallestBlockSideMetres: study.Number("smallestBlockSideMetres"),
                LongestBlockSideMetres: study.Number("longestBlockSideMetres"),
                BlockSideStepMetres: study.Number("blockSideSearchStepMetres"),
                LongestWalkMetres: longestWalkMetres,
                StreetInsideBlocksMetres: study.Number("streetInsideBlocksWidthMetres"),
                StreetBetweenNeighbourhoodsMetres: study.Number("streetBetweenNeighbourhoodsWidthMetres"),
                LeastStreetAtAHomeMetres: study.Number("minimumStreetWidthEveryHomeFrontsMetres"),
                DepthToWidthRatio: study.Number("plotDepthToWidthRatio"),
                KeptClearCostFactor: study.Number("streetOverGroundKeptClearCostFactor"),
                new BlockAssumptions(
                    MostlyInsideShare: study.Number("blockMostlyInsideBorderShare"),
                    LeastInsideShare: study.Number("blockLeastInsideBorderShare"),
                    MostlyClearKeptClearShare: study.Number("blockMostlyClearGroundKeptClearShare"),
                    MostKeptClearShare: study.Number("blockMostGroundKeptClearShare")),
                new HomeAssumptions(
                    DenserNearerTheMiddle: study.Number("denserHomesNearerTheMiddleWeight"),
                    ShortestStreetBehindHomesMetres: study.Number("shortestStreetBehindHomesMetres"))),
            // No block lies farther from the middle than the longest walk, so the streets are bent as far as that.
            new StreetLayoutAssumptions(
                study.Number("streetsFollowContoursFromSlopePercent"),
                ReachMetres: longestWalkMetres,
                new ContourStreetAssumptions(
                    MostShiftMetres: study.Number("contourStreetMostShiftMetres"),
                    SampleStepMetres: study.Number("contourStreetSampleStepMetres"),
                    SmoothingPasses: (int)study.Number("contourStreetSmoothingPasses"),
                    EaseOutMetres: study.Number("contourStreetEaseOutMetres"))),
            new ParkAssumptions(
                ParkShareInsideTheVillage: study.Number("parkLandInsideTheVillageShare"),
                PlaygroundsForEachNeighbourhood: (int)study.Number("playgroundsForEachNeighbourhood")),
            study.Number("leastShareOfTheDiagonalBetweenEntrances"));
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
