using vos.Service.Shared.Geometry;

namespace vos.Service.Ecotone.Checks;

public sealed record WildfireRing(PlanePolygon Shape, double SquareMetres, double SquareMetresOutsideTheSite)
{
    private const double WidestStepRoundACornerRadians = Math.PI / 18;

    // The ground within the width of the ring round the village, whose edge is the tightest line without a dent round all its plots.
    public static WildfireRing? Of(IReadOnlyList<PlanePoint> cornersOfThePlots, double widthMetres, PlanePolygon site)
    {
        var village = EdgeRound(cornersOfThePlots);
        if (village.Count < 3 || widthMetres <= 0) return null;

        var polygon = new PlanePolygon(MovedOut(village, widthMetres), [village]);
        var shape = new PlaneShape([polygon]);
        return new(polygon, shape.AreaSquareMetres, Math.Max(0, shape.AreaSquareMetres - shape.OverlapSquareMetres(new PlaneShape([site]))));
    }

    private static List<PlanePoint> EdgeRound(IReadOnlyList<PlanePoint> points)
    {
        var ordered = points.Distinct().OrderBy(point => point.X).ThenBy(point => point.Y).ToList();
        if (ordered.Count < 3) return [];
        return [.. Half(ordered), .. Half(Enumerable.Reverse(ordered))];
    }

    private static List<PlanePoint> Half(IEnumerable<PlanePoint> ordered)
    {
        List<PlanePoint> half = [];
        foreach (var point in ordered)
        {
            while (half.Count >= 2 && Turn(half[^2], half[^1], point) <= 0) half.RemoveAt(half.Count - 1);
            half.Add(point);
        }

        half.RemoveAt(half.Count - 1);
        return half;
    }

    private static double Turn(PlanePoint a, PlanePoint b, PlanePoint c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

    private static List<PlanePoint> MovedOut(List<PlanePoint> edge, double metres)
    {
        List<PlanePoint> moved = [];
        for (var corner = 0; corner < edge.Count; corner++)
        {
            var from = OutwardAngle(edge[(corner + edge.Count - 1) % edge.Count], edge[corner]);
            var turn = OutwardAngle(edge[corner], edge[(corner + 1) % edge.Count]) - from;
            if (turn < 0) turn += 2 * Math.PI;
            var steps = (int)Math.Ceiling(turn / WidestStepRoundACornerRadians);
            for (var step = 0; step <= steps; step++)
            {
                var (y, x) = Math.SinCos(from + turn * step / steps);
                moved.Add(new(edge[corner].X + metres * x, edge[corner].Y + metres * y));
            }
        }

        return moved;
    }

    private static double OutwardAngle(PlanePoint start, PlanePoint end) => Math.Atan2(start.X - end.X, end.Y - start.Y);
}
