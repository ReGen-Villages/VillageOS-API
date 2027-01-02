namespace vos.Service.Phyllotaxis.Placement;

public sealed record FoodBuildingWanted(string Building, double SquareMetres);

public sealed record FoodBuilding(FoodBuildingWanted Wanted, GroundRectangle OnTheGround, Street? Lane);

public sealed record FoodBuildingMissing(FoodBuildingWanted Wanted, WhyNoPlot Because);

public sealed record FoodBuildingPlacement(IReadOnlyList<FoodBuilding> Placed, IReadOnlyList<FoodBuildingMissing> NotPlaced);

public static class FoodBuildings
{
    // The largest stands nearest to the village, and the others nearest to it.
    public static FoodBuildingPlacement Place(
        FreeGround free, VillageGround ground, VillageDrawnSoFar village, IReadOnlyList<FoodBuildingWanted> wanted, double laneMetres)
    {
        var places = RoundTheVillage.PlacesNearestFirst(ground.Border, village);
        List<FoodBuilding> placed = [];
        List<FoodBuildingMissing> notPlaced = [];
        foreach (var building in wanted.OrderByDescending(building => building.SquareMetres))
        {
            IEnumerable<PlaceBesideABlock> nearestFirst = placed.Count > 0 ? places.OrderBy(place => place.Middle.DistanceTo(placed[0].OnTheGround.Middle)) : places;
            var found = RoundTheVillage.TakeFirst(free, village, nearestFirst, LandUse.FoodProduction, building.SquareMetres, laneMetres);
            if (found.OnTheGround is { } plot) placed.Add(new(building, plot, found.Lane));
            else notPlaced.Add(new(building, found.Because!.Value));
        }

        return new FoodBuildingPlacement(placed, notPlaced);
    }
}
