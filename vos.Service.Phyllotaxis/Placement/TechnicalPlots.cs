namespace vos.Service.Phyllotaxis.Placement;

public enum TechnicalPlace
{
    BesideTheVillage,
    Downwind,
    LowestGround,
    HighestGround,
}

public enum WhyNoPlot
{
    NoRoom,
    NoWay,
    WindNotKnown,
}

public sealed record TechnicalAssumptions(
    double FarthestFromTheVillageMetres, double LowestOrHighestWithinMetres, double FromHomesMetres, double LaneMetres);

public sealed record TechnicalWanted(string Facility, double SquareMetres, TechnicalPlace Place);

public sealed record TechnicalPlot(TechnicalWanted Wanted, GroundRectangle OnTheGround, Street? Lane);

public sealed record TechnicalPlotMissing(TechnicalWanted Wanted, WhyNoPlot Because);

public sealed record TechnicalPlacement(IReadOnlyList<TechnicalPlot> Placed, IReadOnlyList<TechnicalPlotMissing> NotPlaced);

// Reach is the distance from the middle to the farthest corner of the village.
public sealed record VillageDrawnSoFar(Point Middle, double ReachMetres, IReadOnlyList<GroundRectangle> Homes, IReadOnlyList<Street> Streets);

public static class TechnicalPlots
{
    private const double StepOutwardsMetres = 15;
    private const int StepRoundDegrees = 10;
    private static readonly double[] LengthToDepthRatios = [2, 1];

    // The largest choose first, because they fit in the fewest places. Downwind is a point in that direction which the plants that smell stand nearest to.
    public static TechnicalPlacement Place(
        FreeGround ground, TerrainGrid grid, VillageDrawnSoFar village, IReadOnlyList<TechnicalWanted> wanted, Point? downwind, TechnicalAssumptions assumptions)
    {
        List<TechnicalPlot> placed = [];
        List<TechnicalPlotMissing> notPlaced = [];
        foreach (var facility in wanted.OrderByDescending(facility => facility.SquareMetres))
        {
            if (facility.Place == TechnicalPlace.Downwind && downwind is null)
            {
                notPlaced.Add(new(facility, WhyNoPlot.WindNotKnown));
                continue;
            }

            var mayFlood = facility.Place == TechnicalPlace.LowestGround;
            var free = Middles(facility.Place, grid, village, downwind, assumptions)
                .SelectMany(middle => PlotsAt(middle, village.Middle, facility.SquareMetres))
                .Where(plot => ground.IsFree(plot, mayFlood))
                .Where(plot => facility.Place != TechnicalPlace.Downwind || village.Homes.All(home => home.DistanceTo(plot) >= assumptions.FromHomesMetres));

            var because = WhyNoPlot.NoRoom;
            TechnicalPlot? found = null;
            foreach (var plot in free)
            {
                because = WhyNoPlot.NoWay;
                if (AccessLanes.To(plot, ground, village.Streets, assumptions.LaneMetres, mayFlood) is not { } access) continue;
                found = new(facility, plot, access.Lane);
                break;
            }

            if (found is null)
            {
                notPlaced.Add(new(facility, because));
                continue;
            }

            placed.Add(found);
            ground.Take(found.OnTheGround);
            foreach (var piece in found.Lane?.Pieces ?? []) ground.Take(piece);
        }

        return new TechnicalPlacement(placed, notPlaced);
    }

    private static IEnumerable<Point> Middles(TechnicalPlace place, TerrainGrid grid, VillageDrawnSoFar village, Point? downwind, TechnicalAssumptions assumptions)
    {
        var farthest = place is TechnicalPlace.LowestGround or TechnicalPlace.HighestGround ? assumptions.LowestOrHighestWithinMetres : assumptions.FarthestFromTheVillageMetres;
        var around = (from step in Enumerable.Range(0, (int)(farthest / StepOutwardsMetres) + 1)
                      from turn in Enumerable.Range(0, 360 / StepRoundDegrees)
                      select StreetFrame.Straight(village.Middle, turn * StepRoundDegrees).ToGround(new(village.ReachMetres + step * StepOutwardsMetres, 0))).ToList();
        return place switch
        {
            TechnicalPlace.BesideTheVillage => around,
            TechnicalPlace.LowestGround => around.OrderBy(grid.HeightAt),
            TechnicalPlace.HighestGround => around.OrderByDescending(grid.HeightAt),
            TechnicalPlace.Downwind => around.Where(point => IsOnTheSideOf(downwind!.Value, point, village.Middle)).OrderBy(downwind!.Value.DistanceTo),
            _ => throw new ArgumentOutOfRangeException(nameof(place), place, null),
        };
    }

    private static bool IsOnTheSideOf(Point side, Point point, Point middle) =>
        (point.East - middle.East) * (side.East - middle.East) + (point.North - middle.North) * (side.North - middle.North) > 0;

    // With the long side towards the village.
    private static IEnumerable<GroundRectangle> PlotsAt(Point at, Point villageMiddle, double squareMetres)
    {
        var acrossTheWayOut = double.RadiansToDegrees(Math.Atan2(at.East - villageMiddle.East, at.North - villageMiddle.North)) + 90;
        return LengthToDepthRatios.Select(ratio => Math.Sqrt(squareMetres * ratio))
            .Select(length => new GroundRectangle(at, length, squareMetres / length, acrossTheWayOut));
    }
}
