namespace vos.Service.Phyllotaxis.Placement;

// The width runs along the bearing, which is that of the street at this place.
public sealed record GroundRectangle(Point Middle, double WidthMetres, double DepthMetres, double BearingDegrees)
{
    private const double TouchingMetres = 0.01;

    public IReadOnlyList<Point> Corners => [At(-0.5, -0.5), At(0.5, -0.5), At(0.5, 0.5), At(-0.5, 0.5)];

    public Point At(double shareOfWidth, double shareOfDepth) =>
        StreetFrame.Straight(Middle, BearingDegrees).ToGround(new(shareOfWidth * WidthMetres, shareOfDepth * DepthMetres));

    // Two rectangles are apart when they are apart along a side of either. Most that are compared lie farther apart than their corners reach.
    public bool Overlaps(GroundRectangle other) =>
        Middle.DistanceTo(other.Middle) < HalfDiagonalMetres + other.HalfDiagonalMetres
        && !IsApartAlongASideOf(this, other) && !IsApartAlongASideOf(other, this);

    // Two rectangles that are apart are nearest to each other at a corner of one of them.
    public double DistanceTo(GroundRectangle other) =>
        Overlaps(other) ? 0 : Math.Min(other.Corners.Min(DistanceTo), Corners.Min(other.DistanceTo));

    public double DistanceTo(Point point)
    {
        var from = StreetFrame.Straight(Middle, BearingDegrees).FromGround(point);
        return new Point(0, 0).DistanceTo(new(Math.Max(0, Math.Abs(from.Along) - WidthMetres / 2), Math.Max(0, Math.Abs(from.Across) - DepthMetres / 2)));
    }

    // The distance to the middle settles most points, and costs far less than the one to the edge.
    public bool IsNearerThan(double metres, Point point)
    {
        var toTheMiddle = Middle.DistanceTo(point);
        return toTheMiddle < metres || toTheMiddle < metres + HalfDiagonalMetres && DistanceTo(point) < metres;
    }

    public bool IsNearerThan(double metres, GroundRectangle other) =>
        Middle.DistanceTo(other.Middle) < metres + HalfDiagonalMetres + other.HalfDiagonalMetres && DistanceTo(other) < metres;

    public double BearingOfTheSideFacing(Point point)
    {
        var from = StreetFrame.Straight(Middle, BearingDegrees).FromGround(point);
        return Math.Abs(from.Along) - WidthMetres / 2 > Math.Abs(from.Across) - DepthMetres / 2 ? BearingDegrees + 90 : BearingDegrees;
    }

    public bool Holds(Point point) => Middle.DistanceTo(point) <= HalfDiagonalMetres && DistanceTo(point) == 0;

    public bool CanReachWithin(double metres, Point point) => Middle.DistanceTo(point) < WidthMetres / 2 + metres;

    private double HalfDiagonalMetres => Math.Sqrt(WidthMetres * WidthMetres + DepthMetres * DepthMetres) / 2;

    private static bool IsApartAlongASideOf(GroundRectangle rectangle, GroundRectangle other)
    {
        var frame = StreetFrame.Straight(rectangle.Middle, rectangle.BearingDegrees);
        var corners = other.Corners.Select(frame.FromGround).ToList();
        return IsBeyond(corners.Select(corner => corner.Along), rectangle.WidthMetres / 2)
            || IsBeyond(corners.Select(corner => corner.Across), rectangle.DepthMetres / 2);
    }

    private static bool IsBeyond(IEnumerable<double> positions, double halfSide)
    {
        var all = positions.ToList();
        return all.Min() >= halfSide - TouchingMetres || all.Max() <= TouchingMetres - halfSide;
    }
}
