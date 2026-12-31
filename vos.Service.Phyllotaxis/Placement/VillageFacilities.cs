namespace vos.Service.Phyllotaxis.Placement;

public sealed record FacilityAssumptions(HubAssumptions Hubs, TechnicalAssumptions Technical, GreenhouseAssumptions Greenhouses);

// HubsAtEntrances are positions in the list of entrances. Downwind is the point the plants that smell stand nearest to, or none while the wind is unknown.
public sealed record FacilitiesWanted(
    IReadOnlyList<int> HubsAtEntrances,
    double HubSquareMetresEach,
    IReadOnlyList<TechnicalWanted> Technical,
    IReadOnlyList<FoodBuildingWanted> FoodBuildings,
    IReadOnlyList<GreenhousesWanted> Greenhouses,
    Point? Downwind,
    FacilityAssumptions Assumptions);

public sealed record DrawnFacilities(
    HubPlacement Hubs, TechnicalPlacement Technical, FoodBuildingPlacement FoodBuildings, GreenhousePlacement Greenhouses)
{
    public IEnumerable<GroundRectangle> OnUrbanLand => Hubs.Placed.Select(hub => hub.OnTheGround).Concat(Technical.Placed.Select(plot => plot.OnTheGround));

    public IEnumerable<GroundRectangle> OnFoodLand =>
        FoodBuildings.Placed.Select(building => building.OnTheGround).Concat(Greenhouses.Placed.Select(bay => bay.OnTheGround));

    public IEnumerable<GroundRectangle> PlotsWherePeopleWorkOrGather => Hubs.Placed.Select(hub => hub.OnTheGround)
        .Concat(Technical.Placed.Where(plot => !plot.Wanted.IsOpenLand).Select(plot => plot.OnTheGround))
        .Concat(OnFoodLand);

    public IEnumerable<Street> Lanes =>
        Technical.Placed.Select(plot => plot.Lane).Concat(FoodBuildings.Placed.Select(building => building.Lane)).OfType<Street>();
}

// Hubs and plants choose before the parks beside the village, because a park fits in more places. What stands on food land chooses last.
internal sealed class VillageFacilities(FreeGround free, TerrainGrid grid, VillageDrawnSoFar village, double streetsBearingDegrees, FacilitiesWanted wanted)
{
    public (HubPlacement Hubs, TechnicalPlacement Technical) PlaceHubsAndPlants(IReadOnlyList<EntranceStreet> entrances) => (
        MobilityHubs.Place(free, [.. wanted.HubsAtEntrances.Select(position => entrances[position])], wanted.HubSquareMetresEach, wanted.Assumptions.Hubs),
        TechnicalPlots.Place(free, grid, village, wanted.Technical, wanted.Downwind, wanted.Assumptions.Technical));

    public (FoodBuildingPlacement FoodBuildings, GreenhousePlacement Greenhouses) PlaceOnFoodLand(IEnumerable<GroundRectangle> besideTheVillage)
    {
        foreach (var plot in besideTheVillage) free.Take(plot);
        return (
            FoodBuildings.Place(free, grid, village, wanted.FoodBuildings, wanted.Assumptions.Technical.LaneMetres),
            Greenhouses.Place(free, grid, village, streetsBearingDegrees, wanted.Greenhouses, wanted.Assumptions.Greenhouses));
    }
}
