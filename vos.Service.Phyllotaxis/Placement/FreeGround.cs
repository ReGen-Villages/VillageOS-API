namespace vos.Service.Phyllotaxis.Placement;

// What stands already is looked up by map square, so a plot is not compared with every home.
public sealed class FreeGround
{
    private const double SideOfAMapSquareMetres = 50;

    private readonly VillageGround _ground;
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

    public bool IsFree(GroundRectangle plot, bool mayFlood = false) =>
        !SquaresUnder(plot).Any(square => _standing.TryGetValue(square, out var held) && held.Any(plot.Overlaps)) && _ground.Allows(plot, mayFlood);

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
