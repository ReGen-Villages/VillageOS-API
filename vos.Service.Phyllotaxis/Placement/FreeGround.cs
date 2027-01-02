namespace vos.Service.Phyllotaxis.Placement;

// What stands already is looked up by map square, so a plot is not compared with every home.
public sealed class FreeGround
{
    private const double SideOfAMapSquareMetres = 50;

    private VillageGround _ground;
    private readonly Dictionary<(int East, int North), List<GroundRectangle>> _standing = [];

    public FreeGround(VillageGround ground, IEnumerable<GroundRectangle> standing)
    {
        _ground = ground;
        foreach (var rectangle in standing) Take(rectangle);
    }

    public void Take(GroundRectangle rectangle)
    {
        foreach (var square in SquaresUnder(rectangle))
            if (_standing.TryGetValue(square, out var held)) held.Add(rectangle);
            else _standing[square] = [rectangle];
    }

    public void KeepClearOf(IEnumerable<KeepClear> reservoirs) => _ground = _ground with { Reservoirs = [.. _ground.Reservoirs, .. reservoirs] };

    public bool IsFree(GroundRectangle plot, LandUse use, bool mayFlood = false) => IsFree(plot, mayFlood) && _ground.ZonesAllow(plot, use);

    public bool IsFree(GroundRectangle plot, bool mayFlood = false) => !AnyStandingUnder(plot, plot.Overlaps) && _ground.Allows(plot, mayFlood);

    public bool HasRoomRound(Point centre, double radiusMetres) =>
        !AnyStandingUnder(new GroundRectangle(centre, 2 * radiusMetres, 2 * radiusMetres, 0), standing => standing.DistanceTo(centre) < radiusMetres);

    private bool AnyStandingUnder(GroundRectangle area, Func<GroundRectangle, bool> isInTheWay) =>
        SquaresUnder(area).Any(square => _standing.TryGetValue(square, out var held) && held.Any(isInTheWay));

    private static IEnumerable<(int East, int North)> SquaresUnder(GroundRectangle rectangle)
    {
        var corners = rectangle.Corners;
        var (west, east) = (SquareOf(corners.Min(corner => corner.East)), SquareOf(corners.Max(corner => corner.East)));
        var (south, north) = (SquareOf(corners.Min(corner => corner.North)), SquareOf(corners.Max(corner => corner.North)));
        for (var column = west; column <= east; column++)
            for (var row = south; row <= north; row++)
                yield return (column, row);
    }

    private static int SquareOf(double metres) => (int)Math.Floor(metres / SideOfAMapSquareMetres);
}
