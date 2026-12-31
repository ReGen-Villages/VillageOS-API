namespace vos.Service.Phyllotaxis.Placement;

public sealed record PlaceBesideABlock(Point Middle, GroundRectangle NearestBlock, double MetresFromTheBlock);

public sealed record VillageDrawnSoFar(
    Point Middle, IReadOnlyList<GroundRectangle> Blocks, IReadOnlyList<GroundRectangle> Homes, IReadOnlyList<Street> Streets)
{
    private const int DecimalsOfADistance = 2;

    // Points in a row along a block are equally far from it but for rounding, so distances are compared by the centimetre.
    public IEnumerable<PlaceBesideABlock> OutsideTheBlocksNearestFirst(IEnumerable<Point> points) =>
        points.Select(BesideItsNearestBlock).Where(place => place.MetresFromTheBlock > 0)
            .OrderBy(place => Math.Round(place.MetresFromTheBlock, DecimalsOfADistance)).ThenBy(place => place.Middle.DistanceTo(Middle));

    private PlaceBesideABlock BesideItsNearestBlock(Point point)
    {
        var (nearest, metres) = (Blocks[0], Blocks[0].DistanceTo(point));
        foreach (var block in Blocks.Skip(1))
            if (block.IsNearerThan(metres, point))
                (nearest, metres) = (block, block.DistanceTo(point));
        return new(point, nearest, metres);
    }
}

public enum WhyNoPlot
{
    NoRoom,
    NoWay,
    WindNotKnown,
}

// Because is set when there is no plot.
internal sealed record PlotFound(GroundRectangle? OnTheGround, Street? Lane, WhyNoPlot? Because);

internal static class RoundTheVillage
{
    private const double StepMetres = 15;
    private static readonly double[] LengthToDepthRatios = [2, 1];

    public static IReadOnlyList<PlaceBesideABlock> PlacesNearestFirst(Border border, VillageDrawnSoFar village) =>
    [
        .. village.OutsideTheBlocksNearestFirst(
            from east in StepsBetween(border.Corners.Min(corner => corner.East), border.Corners.Max(corner => corner.East))
            from north in StepsBetween(border.Corners.Min(corner => corner.North), border.Corners.Max(corner => corner.North))
            let point = new Point(east, north)
            where border.Holds(point)
            select point),
    ];

    // Takes the ground of the plot and of its lane.
    public static PlotFound TakeFirst(
        FreeGround ground, VillageDrawnSoFar village, IEnumerable<PlaceBesideABlock> places, double squareMetres, double laneMetres, bool mayFlood = false,
        Func<GroundRectangle, bool>? isAllowed = null)
    {
        var because = WhyNoPlot.NoRoom;
        foreach (var plot in places.SelectMany(place => PlotsAt(place, squareMetres)))
        {
            if (!ground.IsFree(plot, mayFlood) || isAllowed?.Invoke(plot) == false) continue;
            because = WhyNoPlot.NoWay;
            if (AccessLanes.To(plot, ground, village.Streets, laneMetres, mayFlood) is not { } access) continue;

            ground.Take(plot);
            foreach (var piece in access.Lane?.Pieces ?? []) ground.Take(piece);
            return new PlotFound(plot, access.Lane, null);
        }

        return new PlotFound(null, null, because);
    }

    private static List<double> StepsBetween(double least, double most) =>
        [.. Enumerable.Range(0, (int)((most - least) / StepMetres) + 1).Select(step => least + step * StepMetres)];

    // With the long side towards the nearest block.
    private static IEnumerable<GroundRectangle> PlotsAt(PlaceBesideABlock place, double squareMetres)
    {
        var bearing = place.NearestBlock.BearingOfTheSideFacing(place.Middle);
        return LengthToDepthRatios.Select(ratio => Math.Sqrt(squareMetres * ratio))
            .Select(length => new GroundRectangle(place.Middle, length, squareMetres / length, bearing));
    }
}
