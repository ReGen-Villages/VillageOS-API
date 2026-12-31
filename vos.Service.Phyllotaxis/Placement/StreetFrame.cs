namespace vos.Service.Phyllotaxis.Placement;

// Metres along the streets' bearing and to the right of it, from the village's middle, before the streets are bent.
public readonly record struct StreetPoint(double Along, double Across)
{
    public double DistanceTo(StreetPoint other) => new Point(Along, Across).DistanceTo(new Point(other.Along, other.Across));
}

public sealed class StreetFrame
{
    private const double LongestPieceOfABentEdgeMetres = 30;
    private const double SettledWithinMetres = 0.001;
    private const int MostStepsToSettle = 200;

    private readonly Point _middle;
    private readonly double _eastPerMetreAlong;
    private readonly double _northPerMetreAlong;
    private readonly ContourBend? _bend;

    private StreetFrame(Point middle, double bearingDegrees, ContourBend? bend)
    {
        _middle = middle;
        BearingBeforeTheBendDegrees = bearingDegrees;
        (_eastPerMetreAlong, _northPerMetreAlong) = Math.SinCos(double.DegreesToRadians(bearingDegrees));
        _bend = bend;
    }

    // The bend moves points across the grid only, so the streets that run across it stay straight and square to this bearing.
    public double BearingBeforeTheBendDegrees { get; }

    public static StreetFrame Straight(Point middle, double bearingDegrees) => new(middle, bearingDegrees, null);

    public static StreetFrame AlongContours(
        TerrainGrid grid, Point middle, double bearingDegrees, double reachMetres, ContourStreetAssumptions assumptions)
    {
        var straight = Straight(middle, bearingDegrees);
        return new(middle, bearingDegrees, ContourBend.Of(point => grid.HeightAt(straight.ToGround(point)), reachMetres, assumptions));
    }

    public Point ToGround(StreetPoint point)
    {
        var across = point.Across + ShiftAt(point);
        return new(
            _middle.East + point.Along * _eastPerMetreAlong + across * _northPerMetreAlong,
            _middle.North + point.Along * _northPerMetreAlong - across * _eastPerMetreAlong);
    }

    public double BearingAt(StreetPoint point)
    {
        var (before, after) = (ToGround(point with { Along = point.Along - 1 }), ToGround(point with { Along = point.Along + 1 }));
        return double.RadiansToDegrees(Math.Atan2(after.East - before.East, after.North - before.North));
    }

    public StreetPoint FromGround(Point ground)
    {
        var (east, north) = (ground.East - _middle.East, ground.North - _middle.North);
        var along = east * _eastPerMetreAlong + north * _northPerMetreAlong;
        var acrossOnTheGround = east * _northPerMetreAlong - north * _eastPerMetreAlong;

        var across = acrossOnTheGround;
        for (var step = 0; step < MostStepsToSettle; step++)
        {
            var next = acrossOnTheGround - ShiftAt(new(along, across));
            var moved = Math.Abs(next - across);
            across = next;
            if (moved < SettledWithinMetres) break;
        }

        return new(along, across);
    }

    public IReadOnlyList<Point> LineToGround(StreetPoint from, StreetPoint to)
    {
        var pieces = PiecesOf(from.DistanceTo(to));
        return [.. Enumerable.Range(0, pieces + 1).Select(piece => (double)piece / pieces)
            .Select(share => ToGround(new StreetPoint(Between(from.Along, to.Along, share), Between(from.Across, to.Across, share))))];
    }

    public IReadOnlyList<Point> RingToGround(IReadOnlyList<StreetPoint> ring) =>
        [.. InPieces(ring, (from, to) => from.DistanceTo(to), (from, to, share) => new(Between(from.Along, to.Along, share), Between(from.Across, to.Across, share)))
            .Select(ToGround)];

    public IReadOnlyList<StreetPoint> RingFromGround(IReadOnlyList<Point> ring) =>
        [.. InPieces(ring, (from, to) => from.DistanceTo(to), (from, to, share) => new(Between(from.East, to.East, share), Between(from.North, to.North, share)))
            .Select(FromGround)];

    private double ShiftAt(StreetPoint point) => _bend?.ShiftAt(point) ?? 0;

    private static double Between(double from, double to, double share) => from + (to - from) * share;

    // A straight edge on the ground is a bent one in the street frame, and the other way round, so it is carried over in short pieces.
    private IEnumerable<T> InPieces<T>(IReadOnlyList<T> ring, Func<T, T, double> distance, Func<T, T, double, T> between)
    {
        for (var corner = 0; corner < ring.Count; corner++)
        {
            var (from, to) = (ring[corner], ring[(corner + 1) % ring.Count]);
            var pieces = PiecesOf(distance(from, to));
            for (var piece = 0; piece < pieces; piece++) yield return between(from, to, (double)piece / pieces);
        }
    }

    private int PiecesOf(double lengthMetres) =>
        _bend is null ? 1 : Math.Max(1, (int)Math.Ceiling(lengthMetres / LongestPieceOfABentEdgeMetres));
}
