namespace vos.Service.Phyllotaxis.Placement;

public static class ParksAndPlaygrounds
{
    public const string Park = "Park";
    public const string Playground = "Playground";

    // Each playground has a park of its own next in the list, so the two choose their places one after the other.
    public static IReadOnlyList<ServiceWanted> InsideTheVillage(
        double parksSquareMetres, double playgroundsSquareMetres, int neighbourhoods, ParkAssumptions assumptions)
    {
        var plots = neighbourhoods * assumptions.PlaygroundsForEachNeighbourhood;
        return
        [
            .. from neighbourhood in Enumerable.Range(1, neighbourhoods)
               from number in Enumerable.Range(1, assumptions.PlaygroundsForEachNeighbourhood)
               from plot in new[]
               {
                   new ServiceWanted(Playground, playgroundsSquareMetres / plots, VillageZone.InTheCore, neighbourhood),
                   new ServiceWanted(Park, parksSquareMetres * assumptions.ParkShareInsideTheVillage / plots, VillageZone.InTheCore, neighbourhood),
               }
               select plot,
        ];
    }

    public static ServiceWanted BesideTheVillage(double parksSquareMetres, ParkAssumptions assumptions) =>
        new(Park, parksSquareMetres * (1 - assumptions.ParkShareInsideTheVillage), VillageZone.OutsideTheCore, null);
}
