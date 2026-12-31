namespace vos.Service.Phyllotaxis.Placement;

public enum TechnicalPlace
{
    BesideTheVillage,
    Downwind,
    LowestGround,
    HighestGround,
}

public sealed record TechnicalAssumptions(
    double FarthestFromTheVillageMetres, double LowestOrHighestWithinMetres, double FromHomesMetres, double LaneMetres);

public sealed record TechnicalWanted(string Facility, double SquareMetres, TechnicalPlace Place, bool IsOpenLand = false);

public sealed record TechnicalPlot(TechnicalWanted Wanted, GroundRectangle OnTheGround, Street? Lane);

public sealed record TechnicalPlotMissing(TechnicalWanted Wanted, WhyNoPlot Because);

public sealed record TechnicalPlacement(IReadOnlyList<TechnicalPlot> Placed, IReadOnlyList<TechnicalPlotMissing> NotPlaced);

public static class TechnicalPlots
{
    // The largest choose first, because they fit in the fewest places. The plants that smell stand nearest to the point downwind.
    public static TechnicalPlacement Place(
        FreeGround ground, TerrainGrid grid, VillageDrawnSoFar village, IReadOnlyList<TechnicalWanted> wanted, Point? downwind, TechnicalAssumptions assumptions)
    {
        List<TechnicalPlot> placed = [];
        List<TechnicalPlotMissing> notPlaced = [];
        foreach (var facility in wanted.OrderByDescending(facility => facility.SquareMetres))
        {
            var found = PlotFor(facility);
            if (found.OnTheGround is { } plot) placed.Add(new(facility, plot, found.Lane));
            else notPlaced.Add(new(facility, found.Because!.Value));
        }

        return new TechnicalPlacement(placed, notPlaced);

        PlotFound PlotFor(TechnicalWanted facility)
        {
            PlotFound FirstOf(IEnumerable<Point> middles, bool mayFlood = false, Func<GroundRectangle, bool>? isAllowed = null) =>
                RoundTheVillage.TakeFirst(ground, village, middles, facility.SquareMetres, assumptions.LaneMetres, mayFlood, isAllowed);
            IEnumerable<Point> Within(double metres) => RoundTheVillage.Middles(village, metres);

            return facility.Place switch
            {
                TechnicalPlace.BesideTheVillage => FirstOf(Within(assumptions.FarthestFromTheVillageMetres)),
                TechnicalPlace.LowestGround => FirstOf(Within(assumptions.LowestOrHighestWithinMetres).OrderBy(grid.HeightAt), mayFlood: true),
                TechnicalPlace.HighestGround => FirstOf(Within(assumptions.LowestOrHighestWithinMetres).OrderByDescending(grid.HeightAt)),
                TechnicalPlace.Downwind when downwind is { } side => FirstOf(
                    Within(assumptions.FarthestFromTheVillageMetres).Where(point => IsOnTheSideOf(side, point, village.Middle)).OrderBy(side.DistanceTo),
                    isAllowed: plot => village.Homes.All(home => home.DistanceTo(plot) >= assumptions.FromHomesMetres)),
                TechnicalPlace.Downwind => new PlotFound(null, null, WhyNoPlot.WindNotKnown),
                _ => throw new ArgumentOutOfRangeException(nameof(wanted), facility.Place, null),
            };
        }
    }

    private static bool IsOnTheSideOf(Point side, Point point, Point middle) =>
        (point.East - middle.East) * (side.East - middle.East) + (point.North - middle.North) * (side.North - middle.North) > 0;
}
