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
    FacilityAssumptions Assumptions)
{
    // None where the reservoirs have their places before the village is drawn.
    public ReservoirsWanted? ReservoirsAfterTheVillage { get; init; }

    public bool PlantsBeforeParks { get; init; }
}

// Held is how many the study has. The other places are only shown to choose from.
public sealed record ReservoirsWanted(Point VillageMiddle, double BuiltRadiusMetres, double RadiusMetres, int Held, ReservoirAssumptions Assumptions);

public sealed record DrawnFacilities(
    HubPlacement Hubs, TechnicalPlacement Technical, IReadOnlyList<ReservoirPlace>? ReservoirsAfterTheVillage,
    FoodBuildingPlacement FoodBuildings, GreenhousePlacement Greenhouses)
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

// A hub has to stand near its entrance, so hubs choose first. A park has to touch the village and a plant does not, so parks choose before plants
// unless the study wants it otherwise. What stands on food land chooses last.
internal sealed class VillageFacilities(FreeGround free, VillageGround ground, VillageDrawnSoFar village, FacilitiesWanted wanted)
{
    public (DrawnFacilities Drawn, ServicePlacement Parks) Place(
        IReadOnlyList<EntranceStreet> entrances, Func<IEnumerable<GroundRectangle>, ServicePlacement> placeParksClearOf)
    {
        var hubs = MobilityHubs.Place(
            free, [.. wanted.HubsAtEntrances.Select(position => entrances[position])], wanted.HubSquareMetresEach, wanted.Assumptions.Hubs);
        var plants = wanted.PlantsBeforeParks ? PlacePlants() : null;
        var parks = placeParksClearOf([.. hubs.Placed.Select(hub => hub.OnTheGround), .. plants?.PlotsAndLanes ?? []]);
        foreach (var park in parks.Placed) free.Take(park.OnTheGround);
        plants ??= PlacePlants();

        var reservoirs = wanted.ReservoirsAfterTheVillage is { } reservoirsWanted ? PlaceReservoirs(reservoirsWanted) : null;
        var foodBuildings = FoodBuildings.Place(free, ground, village, wanted.FoodBuildings, wanted.Assumptions.Technical.LaneMetres);
        var greenhouses = Greenhouses.Place(
            free, ground.Grid, village, ground.Frame.BearingBeforeTheBendDegrees, wanted.Greenhouses, wanted.Assumptions.Greenhouses);
        return (new DrawnFacilities(hubs, plants, reservoirs, foodBuildings, greenhouses), parks);
    }

    private TechnicalPlacement PlacePlants() =>
        TechnicalPlots.Place(free, ground, village, wanted.Technical, wanted.Downwind, wanted.Assumptions.Technical);

    private IReadOnlyList<ReservoirPlace> PlaceReservoirs(ReservoirsWanted reservoirs)
    {
        var clearance = reservoirs.RadiusMetres + reservoirs.Assumptions.ClearOfVillageMetres;
        bool OnFreeGround(Point centre) => free.HasRoomRound(centre, clearance)
            && ground.ZonesAllow(new GroundRectangle(centre, 2 * reservoirs.RadiusMetres, 2 * reservoirs.RadiusMetres, 0), LandUse.Reservoirs);
        bool OutsideTheBuiltCircle(Point centre) => reservoirs.VillageMiddle.DistanceTo(centre) > reservoirs.BuiltRadiusMetres + clearance;

        var bestCells = ReservoirPlaces.BestCells(ground.Grid, ReservoirPlaces.Scores(ground.Grid, reservoirs.Assumptions), reservoirs.Assumptions);
        var places = ReservoirPlaces.ChooseByRulesInTurn(
            ground.Grid, bestCells, ground.Border, ground.Grid.Middle, [centre => OutsideTheBuiltCircle(centre) && OnFreeGround(centre), OnFreeGround],
            reservoirs.RadiusMetres, reservoirs.Assumptions);
        free.KeepClearOf(places.Take(reservoirs.Held).Select(place => new KeepClear(place.Centre, clearance)));
        return places;
    }
}
