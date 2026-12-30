namespace vos.Service.Phyllotaxis.Placement;

public static class StreetDirection
{
    private const double HalfTurnDegrees = 180;
    private const double SameAreaSquareMetres = 1e-6;
    private const double LevelRise = 1e-6;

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

    // Square to the way the plane that lies closest to the ground within the radius rises, or none when that plane is level.
    public static double? AlongTheContours(TerrainGrid grid, Point middle, double radiusMetres)
    {
        var points = Enumerable.Range(0, grid.CellCount).Where(cell => double.IsFinite(grid.HeightMetres[cell]))
            .Select(cell => (Place: grid.CentreOf(grid.CellAt(cell)), Height: grid.HeightMetres[cell]))
            .Where(point => point.Place.DistanceTo(middle) <= radiusMetres).ToList();
        if (points.Count == 0) return null;

        var (meanEast, meanNorth, meanHeight) =
            (points.Average(point => point.Place.East), points.Average(point => point.Place.North), points.Average(point => point.Height));
        double Sum(Func<double, double, double, double> of) =>
            points.Sum(point => of(point.Place.East - meanEast, point.Place.North - meanNorth, point.Height - meanHeight));

        var (eastEast, northNorth, eastNorth) = (Sum((east, _, _) => east * east), Sum((_, north, _) => north * north), Sum((east, north, _) => east * north));
        var (eastHeight, northHeight) = (Sum((east, _, height) => east * height), Sum((_, north, height) => north * height));
        var determinant = eastEast * northNorth - eastNorth * eastNorth;
        var (riseEast, riseNorth) = (
            (eastHeight * northNorth - northHeight * eastNorth) / determinant, (northHeight * eastEast - eastHeight * eastNorth) / determinant);
        return Math.Sqrt(riseEast * riseEast + riseNorth * riseNorth) > LevelRise
            ? AsABearingOfAStreet(double.RadiansToDegrees(Math.Atan2(riseNorth, -riseEast)))
            : null;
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
