namespace vos.Service.Phyllotaxis.Placement;

public sealed record ReservoirAssumptions(
    double CatchmentWeight,
    double LownessWeight,
    double FullScoreSlopePercent,
    double NoScoreSlopePercent,
    double OnBorderFactor,
    double LeastReliefMetres,
    int CandidatesRead,
    double CandidateSpacingMetres,
    int CandidateSpacingCells,
    double GapMetres,
    double ClearOfVillageMetres,
    int PlacesShown,
    double PullInStepShare,
    double PullInLeastShare,
    double ScanLeastStepMetres);

public sealed record CoreAssumptions(
    double WalkingSlopePercent,
    double RampSlopePercent,
    double SteepGroundShare,
    double FlatnessSlopePercent,
    double OnFlowPathPenalty,
    double BelowReservoirMetres,
    double BelowReservoirLeastFactor,
    double FromMiddlePenalty,
    double OnReservoirFactor,
    double InaccessibleFactor,
    double FitExponent);

public sealed record ClearanceAssumptions(double ClearOfVillageMetres, double ClearOfWorkplacesMetres, double ClearOfReservoirMetres);

public sealed record TurbineAssumptions(
    double SteepestSlopePercent,
    double SpacingRotorDiameters,
    double SmallestSpacingMetres,
    double ClearOfParcelEdgeMetres);

public sealed record SunAssumptions(int FirstHour, int LastHour, double LowestElevationSine, int ShadeSearchCells);

public sealed record SolarFieldAssumptions(
    double PatchSteepestSlopePercent,
    double ClearOfTurbineMetres,
    double FieldRadiusMetres,
    int FieldsMost,
    IReadOnlyList<double> VillageClearanceFactors,
    double FieldGapMetres,
    int WindowMostCells);

public sealed record WastePlantAssumptions(double BearingFromDownwindDegrees, double ClearOfGreenhousesMetres);

public sealed record ContourStreetAssumptions(double MostShiftMetres, double SampleStepMetres, int SmoothingPasses, double EaseOutMetres);

// Shares of a block. Blocks mostly inside the border and mostly on clear ground are taken first, and none beyond the least and the most.
public sealed record BlockAssumptions(double MostlyInsideShare, double LeastInsideShare, double MostlyClearKeptClearShare, double MostKeptClearShare);

// DenserNearerTheMiddle weighs a kind's density against the share of its homes still to place: 0 mixes the kinds alike in every block.
public sealed record HomeAssumptions(double DenserNearerTheMiddle, double ShortestStreetBehindHomesMetres);

public sealed record ParkAssumptions(double ParkShareInsideTheVillage, int PlaygroundsForEachNeighbourhood);
