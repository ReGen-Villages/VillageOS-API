namespace vos.Service.Phyllotaxis.Placement;

// Without a lane the plot stands at a street already.
public sealed record Access(Street? Lane);

public static class AccessLanes
{
    private const double AtTheStreetMetres = 2;

    // One side of a plot always faces within 45 degrees of any direction, so a steeper start is never the only one.
    private static readonly double LeastFacing = Math.Cos(Math.PI / 4) - 1e-9;

    private sealed record Start(Point At, double OutwardEast, double OutwardNorth, Point Corner, Point OtherCorner);

    private sealed record Way(Point From, Point To, double LengthMetres);

    public static Access? To(GroundRectangle plot, FreeGround ground, IReadOnlyList<Street> streets, double widthMetres, bool mayFlood = false)
    {
        var pieces = streets.SelectMany(street => street.Line.Zip(street.Line.Skip(1), (from, to) => (From: from, To: to, HalfWidth: street.WidthMetres / 2))).ToList();
        var ways = StartsOf(plot, widthMetres)
            .SelectMany(start => pieces.Select(piece => Between(start, piece.From, piece.To, piece.HalfWidth, widthMetres / 2)))
            .OfType<Way>().OrderBy(way => way.LengthMetres).ToList();
        if (ways.Count > 0 && ways[0].LengthMetres <= AtTheStreetMetres) return new Access(null);

        return ways.Select(way => Street.Along([way.From, way.To], widthMetres))
            .Where(lane => lane.Pieces.All(piece => ground.IsFree(piece, mayFlood)))
            .Select(lane => new Access(lane)).FirstOrDefault();
    }

    private static IEnumerable<Start> StartsOf(GroundRectangle plot, double widthMetres)
    {
        foreach (var side in new[] { -0.5, 0.5 })
        {
            foreach (var along in SharesOf(plot.WidthMetres, widthMetres))
                yield return Facing(plot.At(along, 0), plot.At(along, side), plot.At(-0.5, side), plot.At(0.5, side));
            foreach (var along in SharesOf(plot.DepthMetres, widthMetres))
                yield return Facing(plot.At(0, along), plot.At(side, along), plot.At(side, -0.5), plot.At(side, 0.5));
        }
    }

    private static Start Facing(Point inside, Point at, Point corner, Point otherCorner)
    {
        var distance = inside.DistanceTo(at);
        return new(at, (at.East - inside.East) / distance, (at.North - inside.North) / distance, corner, otherCorner);
    }

    // The middle of a side comes first, then as near to its corners as the lane fits.
    private static double[] SharesOf(double sideMetres, double widthMetres)
    {
        var most = 0.5 - widthMetres / 2 / sideMetres;
        return most > 0 ? [0, -most, most] : [0];
    }

    // Square to the street, so the end of the lane lies along its edge. A turned plot reaches into the lane's width, at most to its own corner, and the lane starts there.
    private static Way? Between(Start start, Point from, Point to, double halfTheStreetMetres, double halfTheLaneMetres)
    {
        var (east, north) = (to.East - from.East, to.North - from.North);
        var lengthSquared = east * east + north * north;
        if (lengthSquared == 0) return null;

        var share = ((start.At.East - from.East) * east + (start.At.North - from.North) * north) / lengthSquared;
        if (share is < 0 or > 1) return null;

        var (toEast, toNorth) = (from.East + east * share - start.At.East, from.North + north * share - start.At.North);
        var distance = Math.Sqrt(toEast * toEast + toNorth * toNorth);
        if (distance <= halfTheStreetMetres) return new Way(start.At, start.At, 0);
        var facing = (toEast * start.OutwardEast + toNorth * start.OutwardNorth) / distance;
        if (facing < LeastFacing) return null;

        double TowardsTheStreet(Point corner) => ((corner.East - start.At.East) * toEast + (corner.North - start.At.North) * toNorth) / distance;
        var clearOfThePlot = Math.Min(
            halfTheLaneMetres * Math.Sqrt(Math.Max(0, 1 - facing * facing)) / facing,
            Math.Max(TowardsTheStreet(start.Corner), TowardsTheStreet(start.OtherCorner)));
        var atTheStreet = distance - halfTheStreetMetres;

        Point At(double metres) => new(start.At.East + toEast * metres / distance, start.At.North + toNorth * metres / distance);
        return new Way(At(clearOfThePlot), At(atTheStreet), atTheStreet - clearOfThePlot);
    }
}
