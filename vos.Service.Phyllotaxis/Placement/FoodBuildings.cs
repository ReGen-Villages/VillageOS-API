namespace vos.Service.Phyllotaxis.Placement;

public sealed record FoodBuildingWanted(string Building, double SquareMetres);

public sealed record FoodBuilding(FoodBuildingWanted Wanted, GroundRectangle OnTheGround, Street? Lane);

public sealed record FoodBuildingMissing(FoodBuildingWanted Wanted, WhyNoPlot Because);

public sealed record FoodBuildingPlacement(IReadOnlyList<FoodBuilding> Placed, IReadOnlyList<FoodBuildingMissing> NotPlaced);

public static class FoodBuildings
{
    // The largest stands nearest to the village, and the others nearest to it.
    public static FoodBuildingPlacement Place(
        FreeGround ground, TerrainGrid grid, VillageDrawnSoFar village, IReadOnlyList<FoodBuildingWanted> wanted, double laneMetres)
    {
        List<FoodBuilding> placed = [];
        List<FoodBuildingMissing> notPlaced = [];
        foreach (var building in wanted.OrderByDescending(building => building.SquareMetres))
        {
            var anchor = placed.Count > 0 ? placed[0].OnTheGround.Middle : village.Middle;
            var middles = RoundTheVillage.Middles(village, grid.LongestDistanceMetres).OrderBy(anchor.DistanceTo);
            var found = RoundTheVillage.TakeFirst(ground, village, middles, building.SquareMetres, laneMetres);
            if (found.OnTheGround is { } plot) placed.Add(new(building, plot, found.Lane));
            else notPlaced.Add(new(building, found.Because!.Value));
        }

        return new FoodBuildingPlacement(placed, notPlaced);
    }
}
