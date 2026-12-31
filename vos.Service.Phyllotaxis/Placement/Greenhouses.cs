namespace vos.Service.Phyllotaxis.Placement;

public sealed record GreenhouseAssumptions(double BayWidthMetres, double BayLengthMetres, double LandUnderBaysShare)
{
    // The same width of open ground on every side of a bay, so that the bays cover their share of the land.
    public double GapMetres
    {
        get
        {
            var sides = BayWidthMetres + BayLengthMetres;
            var openGround = BayWidthMetres * BayLengthMetres * (1 / LandUnderBaysShare - 1);
            return (Math.Sqrt(sides * sides + 4 * openGround) - sides) / 2;
        }
    }
}

public sealed record GreenhousesWanted(string Kind, int Bays);

public sealed record GreenhouseBay(string Kind, GroundRectangle OnTheGround);

public sealed record GreenhousePlacement(IReadOnlyList<GreenhouseBay> Placed, IReadOnlyList<GreenhousesWanted> NotPlaced);

public static class Greenhouses
{
    public static GreenhousePlacement Place(
        FreeGround ground, TerrainGrid grid, VillageDrawnSoFar village, double bearingDegrees, IReadOnlyList<GreenhousesWanted> wanted, GreenhouseAssumptions assumptions)
    {
        var plots = PlotsNearestFirst(grid, village, bearingDegrees, assumptions).Where(plot => ground.IsFree(plot)).Take(wanted.Sum(kind => kind.Bays)).ToList();
        foreach (var plot in plots) ground.Take(plot);

        List<GreenhouseBay> placed = [];
        List<GreenhousesWanted> notPlaced = [];
        foreach (var kind in wanted)
        {
            var bays = plots.Skip(placed.Count).Take(kind.Bays).ToList();
            placed.AddRange(bays.Select(plot => new GreenhouseBay(kind.Kind, plot)));
            if (bays.Count < kind.Bays) notPlaced.Add(kind with { Bays = kind.Bays - bays.Count });
        }

        return new GreenhousePlacement(placed, notPlaced);
    }

    private static IEnumerable<GroundRectangle> PlotsNearestFirst(TerrainGrid grid, VillageDrawnSoFar village, double bearingDegrees, GreenhouseAssumptions assumptions)
    {
        var frame = StreetFrame.Straight(village.Middle, bearingDegrees);
        var (stepAlong, stepAcross) = (assumptions.BayWidthMetres + assumptions.GapMetres, assumptions.BayLengthMetres + assumptions.GapMetres);
        var (mostAlong, mostAcross) = ((int)(grid.LongestDistanceMetres / stepAlong), (int)(grid.LongestDistanceMetres / stepAcross));
        return (from along in Enumerable.Range(-mostAlong, 2 * mostAlong + 1)
                from across in Enumerable.Range(-mostAcross, 2 * mostAcross + 1)
                let middle = frame.ToGround(new(along * stepAlong, across * stepAcross))
                let distance = middle.DistanceTo(village.Middle)
                where distance >= village.ReachMetres
                orderby distance
                select middle)
            .Select(middle => new GroundRectangle(middle, assumptions.BayWidthMetres, assumptions.BayLengthMetres, bearingDegrees));
    }
}
