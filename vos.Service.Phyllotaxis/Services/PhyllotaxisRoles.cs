using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

public static class PhyllotaxisRoles
{
    public static readonly Role ReservoirPlace = Named("reservoirPlace");
    public static readonly Role WindTurbinePlace = Named("windTurbinePlace");
    public static readonly Role WastePlantPlace = Named("wastePlantPlace");
    public static readonly Role VillageCore = Named("villageCore");

    public static readonly Role VillageBlock = Named("villageBlock");
    public static readonly Role VillageStreet = Named("villageStreet");
    public static readonly Role HomePlot = Named("homePlot");
    public static readonly Role ServicePlot = Named("servicePlot");

    public static readonly Role StandsOn = Named("standsOn");
    public static readonly Role FoundNoPlaceBecause = Named("foundNoPlaceBecause");
    public static readonly Role KeepsOffGroundOf = Named("keepsOffGroundOf");
    public static readonly Role DidNotLookAt = Named("didNotLookAt");
    public static readonly Role LeavesUnknownUntilShared = Named("leavesUnknownUntilShared");

    public static readonly Role GroundNotKnown = Named("groundNotKnown");
    public static readonly Role VillageSizeNotKnown = Named("villageSizeNotKnown");
    public static readonly Role BuiltLandDoesNotFit = Named("builtLandDoesNotFit");
    public static readonly Role NoDryGroundForTheCore = Named("noDryGroundForTheCore");
    public static readonly Role NoGentleGroundForTheCore = Named("noGentleGroundForTheCore");
    public static readonly Role TooFewReservoirPlaces = Named("tooFewReservoirPlaces");
    public static readonly Role NoWindTurbinePlace = Named("noWindTurbinePlace");
    public static readonly Role WindDirectionNotKnown = Named("windDirectionNotKnown");
    public static readonly Role WastePlantDoesNotFit = Named("wastePlantDoesNotFit");
    public static readonly Role WastePlantOnGroundKeptClear = Named("wastePlantOnGroundKeptClear");

    public static readonly Role UnstableGround = Named("unstableGround");
    public static readonly Role SharedShapeNotRead = Named("sharedShapeNotRead");
    public static readonly Role FlowingStormWater = Named("flowingStormWater");
    public static readonly Role StandingStormWater = Named("standingStormWater");

    public static readonly IReadOnlyList<Role> Places = [ReservoirPlace, WindTurbinePlace, WastePlantPlace, VillageCore];

    public static readonly IReadOnlyList<Role> Relationships = [StandsOn, FoundNoPlaceBecause, KeepsOffGroundOf, DidNotLookAt, LeavesUnknownUntilShared];

    public static readonly IReadOnlyList<Role> Reasons =
    [
        GroundNotKnown, VillageSizeNotKnown, BuiltLandDoesNotFit, NoDryGroundForTheCore, NoGentleGroundForTheCore,
        TooFewReservoirPlaces, NoWindTurbinePlace, WindDirectionNotKnown, WastePlantDoesNotFit, WastePlantOnGroundKeptClear,
    ];

    public static readonly IReadOnlyList<Role> GroundNotLookedAt = [UnstableGround, SharedShapeNotRead, FlowingStormWater, StandingStormWater];

    private static Role Named(string word) => new(word, RoleIdentity.Of(word));
}
