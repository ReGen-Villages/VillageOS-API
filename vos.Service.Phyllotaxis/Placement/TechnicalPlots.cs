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

public sealed record TechnicalPlacement(IReadOnlyList<TechnicalPlot> Placed, IReadOnlyList<TechnicalPlotMissing> NotPlaced)
{
    public IEnumerable<GroundRectangle> PlotsAndLanes => Placed.SelectMany(plot => (plot.Lane?.Pieces ?? []).Prepend(plot.OnTheGround));
}

public static class TechnicalPlots
{
    // The largest choose first, because they fit in the fewest places. The plants that smell stand nearest to the point downwind.
    public static TechnicalPlacement Place(
        FreeGround free, VillageGround ground, VillageDrawnSoFar village, IReadOnlyList<TechnicalWanted> wanted, Point? downwind, TechnicalAssumptions assumptions)
    {
        var places = RoundTheVillage.PlacesNearestFirst(ground.Border, village);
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
            PlotFound FirstOf(IEnumerable<PlaceBesideABlock> among, bool mayFlood = false, Func<GroundRectangle, bool>? isAllowed = null) =>
                RoundTheVillage.TakeFirst(free, village, among, LandUse.TechnicalFacilities, facility.SquareMetres, assumptions.LaneMetres, mayFlood, isAllowed);
            IEnumerable<PlaceBesideABlock> Within(double metres) => places.Where(place => place.MetresFromTheBlock <= metres);
            double HeightAt(PlaceBesideABlock place) => ground.Grid.HeightAt(place.Middle);

            return facility.Place switch
            {
                TechnicalPlace.BesideTheVillage => FirstOf(Within(assumptions.FarthestFromTheVillageMetres)),
                TechnicalPlace.LowestGround => FirstOf(Within(assumptions.LowestOrHighestWithinMetres).OrderBy(HeightAt), mayFlood: true),
                TechnicalPlace.HighestGround => FirstOf(Within(assumptions.LowestOrHighestWithinMetres).OrderByDescending(HeightAt)),
                TechnicalPlace.Downwind when downwind is { } side => FirstOf(
                    Within(assumptions.FarthestFromTheVillageMetres)
                        .Where(place => IsOnTheSideOf(side, place.Middle, village.Middle)).OrderBy(place => side.DistanceTo(place.Middle)),
                    isAllowed: plot => !village.Homes.Any(home => home.IsNearerThan(assumptions.FromHomesMetres, plot))),
                TechnicalPlace.Downwind => new PlotFound(null, null, WhyNoPlot.WindNotKnown),
                _ => throw new ArgumentOutOfRangeException(nameof(wanted), facility.Place, null),
            };
        }
    }

    private static bool IsOnTheSideOf(Point side, Point point, Point middle) =>
        (point.East - middle.East) * (side.East - middle.East) + (point.North - middle.North) * (side.North - middle.North) > 0;
}
