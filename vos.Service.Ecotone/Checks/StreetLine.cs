using vos.Service.Shared.Geometry;

namespace vos.Service.Ecotone.Checks;

public sealed record Street(IReadOnlyList<PlanePoint> Line, double WidthMetres);

public readonly record struct PlaceOnALine(double MetresAlong, PlanePoint Point, double MetresAway);

public sealed class StreetLine
{
    private const double TouchingShareOfASegment = 1e-6;

    private readonly IReadOnlyList<PlanePoint> _corners;
    private readonly double[] _metresAlongAtCorner;

    public StreetLine(Street street)
    {
        _corners = street.Line;
        WidthMetres = street.WidthMetres;
        _metresAlongAtCorner = new double[_corners.Count];
        for (var corner = 1; corner < _corners.Count; corner++)
            _metresAlongAtCorner[corner] = _metresAlongAtCorner[corner - 1] + Distance(_corners[corner - 1], _corners[corner]);
    }

    public double WidthMetres { get; }

    public double LengthMetres => _metresAlongAtCorner[^1];

    public IReadOnlyList<double> MetresAlongAtCorners => _metresAlongAtCorner;

    public static double Distance(PlanePoint one, PlanePoint other)
    {
        var (x, y) = (one.X - other.X, one.Y - other.Y);
        return Math.Sqrt(x * x + y * y);
    }

    public PlanePoint PointAt(double metresAlong)
    {
        var end = 1;
        while (end < _corners.Count - 1 && _metresAlongAtCorner[end] < metresAlong) end++;
        var length = _metresAlongAtCorner[end] - _metresAlongAtCorner[end - 1];
        return Between(_corners[end - 1], _corners[end], length == 0 ? 0 : (metresAlong - _metresAlongAtCorner[end - 1]) / length);
    }

    public PlaceOnALine NearestTo(PlanePoint point) => Enumerable.Range(0, _corners.Count - 1).Select(segment => NearestOn(segment, point)).MinBy(place => place.MetresAway);

    public IEnumerable<(double MetresAlong, double MetresAlongOther)> CrossingsWith(StreetLine other)
    {
        for (var here = 0; here < _corners.Count - 1; here++)
            for (var there = 0; there < other._corners.Count - 1; there++)
                if (Crossing(_corners[here], _corners[here + 1], other._corners[there], other._corners[there + 1]) is { } shares)
                    yield return (AlongAt(here, shares.One), other.AlongAt(there, shares.Other));
    }

    private double AlongAt(int segment, double share) =>
        _metresAlongAtCorner[segment] + share * (_metresAlongAtCorner[segment + 1] - _metresAlongAtCorner[segment]);

    private PlaceOnALine NearestOn(int segment, PlanePoint point)
    {
        var (start, end) = (_corners[segment], _corners[segment + 1]);
        var (x, y) = (end.X - start.X, end.Y - start.Y);
        var lengthSquared = x * x + y * y;
        var share = lengthSquared == 0 ? 0 : Math.Clamp(((point.X - start.X) * x + (point.Y - start.Y) * y) / lengthSquared, 0, 1);
        var nearest = Between(start, end, share);
        return new(AlongAt(segment, share), nearest, Distance(nearest, point));
    }

    private static PlanePoint Between(PlanePoint start, PlanePoint end, double share) =>
        new(start.X + share * (end.X - start.X), start.Y + share * (end.Y - start.Y));

    private static (double One, double Other)? Crossing(PlanePoint a, PlanePoint b, PlanePoint c, PlanePoint d)
    {
        var (oneX, oneY, otherX, otherY) = (b.X - a.X, b.Y - a.Y, d.X - c.X, d.Y - c.Y);
        var cross = oneX * otherY - oneY * otherX;
        if (Math.Abs(cross) <= 1e-9 * Distance(a, b) * Distance(c, d)) return null;

        var one = ((c.X - a.X) * otherY - (c.Y - a.Y) * otherX) / cross;
        var other = ((c.X - a.X) * oneY - (c.Y - a.Y) * oneX) / cross;
        return IsOnTheSegment(one) && IsOnTheSegment(other) ? (Math.Clamp(one, 0, 1), Math.Clamp(other, 0, 1)) : null;
    }

    private static bool IsOnTheSegment(double share) => share is >= -TouchingShareOfASegment and <= 1 + TouchingShareOfASegment;
}
