namespace vos.Service.Phyllotaxis.Placement;

public static class StreetDirection
{
    private const double HalfTurnDegrees = 180;
    private const double SameAreaSquareMetres = 1e-6;

    public static double OfTheGrid(Point middle, Point? firstEntrance, double? windFromDegrees, Border border) =>
        firstEntrance is { } entrance ? AsABearingOfAStreet(double.RadiansToDegrees(Math.Atan2(entrance.East - middle.East, entrance.North - middle.North)))
        : windFromDegrees is { } windFrom ? AsABearingOfAStreet(windFrom)
        : AlongTheBorder(border);

    // The long side of the smallest rectangle round the site, to a whole degree.
    public static double AlongTheBorder(Border border)
    {
        var smallest = Enumerable.Range(0, 90).Select(bearing => RectangleRound(border, bearing))
            .Aggregate((best, next) => next.Along * next.Across < best.Along * best.Across - SameAreaSquareMetres ? next : best);
        return smallest.Along >= smallest.Across ? smallest.Bearing : smallest.Bearing + 90;
    }

    private static (int Bearing, double Along, double Across) RectangleRound(Border border, int bearing)
    {
        var frame = StreetFrame.Straight(border.Corners[0], bearing);
        var corners = border.Corners.Select(frame.FromGround).ToList();
        return (
            bearing,
            corners.Max(corner => corner.Along) - corners.Min(corner => corner.Along),
            corners.Max(corner => corner.Across) - corners.Min(corner => corner.Across));
    }

    private static double AsABearingOfAStreet(double bearing) => (bearing % HalfTurnDegrees + HalfTurnDegrees) % HalfTurnDegrees;
}
