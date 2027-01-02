using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

public static class PhyllotaxisRoles
{
    public static readonly Role ReservoirPlace = Named("reservoirPlace");
    public static readonly Role WindTurbinePlace = Named("windTurbinePlace");
    public static readonly Role VillageCore = Named("villageCore");

    public static readonly Role VillageBlock = Named("villageBlock");
    public static readonly Role VillageStreet = Named("villageStreet");
    public static readonly Role HomePlot = Named("homePlot");
    public static readonly Role ServicePlot = Named("servicePlot");
    public static readonly Role MobilityHubPlot = Named("mobilityHubPlot");
    public static readonly Role TechnicalPlot = Named("technicalPlot");
    public static readonly Role WasteSortingYardPlot = Named("wasteSortingYardPlot");
    public static readonly Role UtilitiesPlot = Named("utilitiesPlot");
    public static readonly Role StormWaterBasinPlot = Named("stormWaterBasinPlot");
    public static readonly Role FoodBuildingPlot = Named("foodBuildingPlot");
    public static readonly Role GreenhousePlot = Named("greenhousePlot");

    public static readonly Role HomeElement = Named("homeElement");
    public static readonly Role ServiceElement = Named("serviceElement");
    public static readonly Role Park = Named("park");
    public static readonly Role Playground = Named("playground");
    public static readonly Role School = Named("school");
    public static readonly Role LivedInService = Named("livedInService");
    public static readonly Role TechnicalElement = Named("technicalElement");
    public static readonly Role OdorousFacility = Named("odorousFacility");
    public static readonly Role HighGroundFacility = Named("highGroundFacility");
    public static readonly Role FoodBuildingElement = Named("foodBuildingElement");
    public static readonly Role CooledGreenhouseFarmingType = Named("cooledGreenhouseFarmingType");

    public static readonly Role InTheCore = Named("inTheCore");
    public static readonly Role BesideTheCore = Named("besideTheCore");
    public static readonly Role OutsideTheCore = Named("outsideTheCore");

    public static readonly Role PerNeighbourhood = Named("perNeighbourhood");
    public static readonly Role PerNeighbourhoodWithoutTheMainPlaceOfWorship = Named("perNeighbourhoodWithoutTheMainPlaceOfWorship");

    public static readonly Role GridOfBlocks = Named("gridOfBlocks");
    public static readonly Role AlongTheSiteBorder = Named("alongTheSiteBorder");
    public static readonly Role OrganicStreets = Named("organicStreets");

    public static readonly Role ReservoirsFirst = Named("reservoirsFirst");
    public static readonly Role VillageFirst = Named("villageFirst");

    public static readonly Role ParksFirst = Named("parksFirst");
    public static readonly Role PlantsFirst = Named("plantsFirst");

    public static readonly Role BelongsIn = Named("belongsIn");
    public static readonly Role HasLandBasis = Named("hasLandBasis");
    public static readonly Role HasStreetLayout = Named("hasStreetLayout");
    public static readonly Role HasPlacingOrder = Named("hasPlacingOrder");
    public static readonly Role HasPlacingOrderBesideTheVillage = Named("hasPlacingOrderBesideTheVillage");
    public static readonly Role PlotFor = Named("plotFor");
    public static readonly Role StandsIn = Named("standsIn");
    public static readonly Role BesideEntrance = Named("besideEntrance");

    public static readonly Role StandsOn = Named("standsOn");
    public static readonly Role FoundNoPlaceBecause = Named("foundNoPlaceBecause");
    public static readonly Role FoundNoPlotFor = Named("foundNoPlotFor");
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

    public static readonly Role HomesDoNotFit = Named("homesDoNotFit");
    public static readonly Role ServicesDoNotFit = Named("servicesDoNotFit");
    public static readonly Role EntrancesNotKnown = Named("entrancesNotKnown");
    public static readonly Role EntrancesTooClose = Named("entrancesTooClose");
    public static readonly Role EntranceWithoutAWay = Named("entranceWithoutAWay");
    public static readonly Role BlockWithoutAWay = Named("blockWithoutAWay");
    public static readonly Role GroundTooFlatForContourStreets = Named("groundTooFlatForContourStreets");

    public static readonly Role MobilityHubDoesNotFit = Named("mobilityHubDoesNotFit");
    public static readonly Role NoEntranceWithAMobilityHub = Named("noEntranceWithAMobilityHub");
    public static readonly Role TechnicalPlotDoesNotFit = Named("technicalPlotDoesNotFit");
    public static readonly Role TechnicalPlotWithoutAWay = Named("technicalPlotWithoutAWay");
    public static readonly Role FoodBuildingDoesNotFit = Named("foodBuildingDoesNotFit");
    public static readonly Role GreenhousesDoNotFit = Named("greenhousesDoNotFit");

    public static readonly Role ZoneLeavesNoRoom = Named("zoneLeavesNoRoom");

    public static readonly Role LeastDistanceToTheBorder = Named("leastDistanceToTheBorder");
    public static readonly Role LeastDistanceToAStreet = Named("leastDistanceToAStreet");

    public static readonly Role UnstableGround = Named("unstableGround");
    public static readonly Role SharedShapeNotRead = Named("sharedShapeNotRead");
    public static readonly Role FlowingStormWater = Named("flowingStormWater");
    public static readonly Role StandingStormWater = Named("standingStormWater");

    public static readonly IReadOnlyList<Role> Places = [ReservoirPlace, WindTurbinePlace, VillageCore];

    public static readonly IReadOnlyList<Role> Drawn =
    [
        VillageBlock, VillageStreet, HomePlot, ServicePlot, MobilityHubPlot, TechnicalPlot, WasteSortingYardPlot, UtilitiesPlot, StormWaterBasinPlot,
        FoodBuildingPlot, GreenhousePlot,
    ];

    public static readonly IReadOnlyList<Role> Elements =
    [
        HomeElement, ServiceElement, Park, Playground, School, LivedInService, TechnicalElement, OdorousFacility, HighGroundFacility,
        FoodBuildingElement, CooledGreenhouseFarmingType,
    ];

    public static readonly IReadOnlyList<Role> Zones = [InTheCore, BesideTheCore, OutsideTheCore];

    public static readonly IReadOnlyDictionary<Role, LandUse> UsesOfTheLand = new Dictionary<Role, LandUse>
    {
        [Named("homesUse")] = LandUse.Homes,
        [Named("servicesUse")] = LandUse.Services,
        [Named("parksUse")] = LandUse.Parks,
        [Named("technicalFacilitiesUse")] = LandUse.TechnicalFacilities,
        [Named("foodProductionUse")] = LandUse.FoodProduction,
        [Named("waterReservoirsUse")] = LandUse.Reservoirs,
        [Named("windTurbinesUse")] = LandUse.WindTurbines,
    };

    public static readonly IReadOnlyList<Role> BasesInEachNeighbourhood = [PerNeighbourhood, PerNeighbourhoodWithoutTheMainPlaceOfWorship];

    public static readonly IReadOnlyList<Role> StreetLayouts = [GridOfBlocks, AlongTheSiteBorder, OrganicStreets];

    public static readonly IReadOnlyList<Role> PlacingOrders = [ReservoirsFirst, VillageFirst];

    public static readonly IReadOnlyList<Role> PlacingOrdersBesideTheVillage = [ParksFirst, PlantsFirst];

    public static readonly IReadOnlyList<Role> Relationships =
    [
        StandsOn, FoundNoPlaceBecause, KeepsOffGroundOf, DidNotLookAt, LeavesUnknownUntilShared, BelongsIn, HasLandBasis, HasStreetLayout, PlotFor, StandsIn,
        BesideEntrance, FoundNoPlotFor, HasPlacingOrder, HasPlacingOrderBesideTheVillage,
    ];

    public static readonly IReadOnlyList<Role> Reasons =
    [
        GroundNotKnown, VillageSizeNotKnown, BuiltLandDoesNotFit, NoDryGroundForTheCore, NoGentleGroundForTheCore,
        TooFewReservoirPlaces, NoWindTurbinePlace, WindDirectionNotKnown,
        HomesDoNotFit, ServicesDoNotFit, EntrancesNotKnown, EntrancesTooClose, EntranceWithoutAWay, BlockWithoutAWay, GroundTooFlatForContourStreets,
        MobilityHubDoesNotFit, NoEntranceWithAMobilityHub, TechnicalPlotDoesNotFit, TechnicalPlotWithoutAWay, FoodBuildingDoesNotFit, GreenhousesDoNotFit,
    ];

    public static readonly IReadOnlyList<Role> GroundNotLookedAt = [UnstableGround, SharedShapeNotRead, FlowingStormWater, StandingStormWater];

    private static Role Named(string word) => new(word, RoleIdentity.Of(word));
}
