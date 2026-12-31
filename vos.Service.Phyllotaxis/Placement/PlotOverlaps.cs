namespace vos.Service.Phyllotaxis.Placement;

// Measures shared ground without the test the placement uses, so that a fault in that test shows here.
public static class PlotOverlaps
{
    private const double RoundingSquareMetres = 1;

    public static int Count(IReadOnlyList<GroundRectangle> plots)
    {
        var overlaps = 0;
        for (var first = 0; first < plots.Count; first++)
            for (var second = first + 1; second < plots.Count; second++)
                if (SharedSquareMetres(plots[first], plots[second]) > RoundingSquareMetres)
                    overlaps++;
        return overlaps;
    }

    public static double SharedSquareMetres(GroundRectangle one, GroundRectangle other)
    {
        if (one.Middle.DistanceTo(other.Middle) >= HalfDiagonal(one) + HalfDiagonal(other)) return 0;

        var shared = one.Corners;
        var corners = other.Corners;
        for (var corner = 0; corner < corners.Count; corner++)
            shared = CutBy(shared, corners[corner], corners[(corner + 1) % corners.Count], other.Middle);
        return Math.Abs(TwiceTheArea(shared)) / 2;
    }

    private static double HalfDiagonal(GroundRectangle plot) => Math.Sqrt(plot.WidthMetres * plot.WidthMetres + plot.DepthMetres * plot.DepthMetres) / 2;

    private static IReadOnlyList<Point> CutBy(IReadOnlyList<Point> ring, Point from, Point to, Point keptSide)
    {
        var sign = Math.Sign(SideOf(from, to, keptSide));
        List<Point> kept = [];
        for (var corner = 0; corner < ring.Count; corner++)
        {
            var (start, end) = (ring[corner], ring[(corner + 1) % ring.Count]);
            var (startSide, endSide) = (sign * SideOf(from, to, start), sign * SideOf(from, to, end));
            if (startSide >= 0) kept.Add(start);
            if (startSide >= 0 != endSide >= 0)
            {
                var share = startSide / (startSide - endSide);
                kept.Add(new(start.East + (end.East - start.East) * share, start.North + (end.North - start.North) * share));
            }
        }

        return kept;
    }

    private static double SideOf(Point from, Point to, Point point) =>
        (to.East - from.East) * (point.North - from.North) - (to.North - from.North) * (point.East - from.East);

    private static double TwiceTheArea(IReadOnlyList<Point> ring) =>
        ring.Select((point, corner) => (From: point, To: ring[(corner + 1) % ring.Count])).Sum(side => side.From.East * side.To.North - side.To.East * side.From.North);
}
