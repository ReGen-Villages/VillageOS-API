namespace vos.Service.Phyllotaxis.Placement;

public enum VillageZone
{
    InTheCore,
    BesideTheCore,
    OutsideTheCore,
}

// Neighbourhood is set on a service that each neighbourhood has for itself, counted from 1.
public sealed record ServiceWanted(string Service, double SquareMetres, VillageZone Zone, int? Neighbourhood);

public sealed record ServicePlot(ServiceWanted Wanted, BlockSlot Block, StreetRectangle InTheGrid, GroundRectangle OnTheGround);

public sealed record ServicePlacement(IReadOnlyList<ServicePlot> Placed, IReadOnlyList<ServiceWanted> NotPlaced);

// A service keeps its full size. It stands in a quarter of a block, or in half a block or a whole one when a quarter is too small.
public sealed class ServicePlots
{
    private const double RoundingMetres = 1e-6;

    private readonly VillageGround _ground;
    private readonly BlockGrid _blocks;
    private readonly double _quarterMetres;
    private readonly double _depthToWidthRatio;
    private readonly List<ServicePlot> _placed = [];
    private readonly Dictionary<BlockSlot, List<StreetRectangle>> _opened = [];

    private ServicePlots(VillageGround ground, BlockGrid blocks, double streetInsideBlocksMetres, double depthToWidthRatio)
    {
        _ground = ground;
        _blocks = blocks;
        _quarterMetres = (blocks.SideMetres - streetInsideBlocksMetres) / 2;
        _depthToWidthRatio = depthToWidthRatio;
    }

    public static ServicePlacement Place(
        VillageGround ground, BlockGrid blocks, IReadOnlyList<Block> taken, IReadOnlyList<BlockSlot> neighbourhoodCentres,
        IReadOnlyList<ServiceWanted> wanted, double streetInsideBlocksMetres, double depthToWidthRatio)
    {
        var plots = new ServicePlots(ground, blocks, streetInsideBlocksMetres, depthToWidthRatio);
        var notPlaced = wanted.Where(service => !plots.Add(service, InOrderFor(service, taken, neighbourhoodCentres))).ToList();
        return new ServicePlacement(plots._placed, notPlaced);
    }

    private static IEnumerable<BlockSlot> InOrderFor(ServiceWanted service, IReadOnlyList<Block> taken, IReadOnlyList<BlockSlot> neighbourhoodCentres)
    {
        var centre = service.Neighbourhood is { } number && number <= neighbourhoodCentres.Count ? neighbourhoodCentres[number - 1] : BlockSlot.Middle;
        var nearestFirst = taken.Select(block => block.Slot).OrderBy(centre.StepsSquaredTo).ThenBy(slot => slot.StepsSquared);
        return service.Zone switch
        {
            VillageZone.InTheCore => nearestFirst,
            VillageZone.BesideTheCore => nearestFirst.OrderBy(slot => slot == BlockSlot.Middle),
            VillageZone.OutsideTheCore => nearestFirst.Reverse(),
            _ => throw new ArgumentOutOfRangeException(nameof(service), service.Zone, null),
        };
    }

    private bool Add(ServiceWanted service, IEnumerable<BlockSlot> slots) => slots.Any(slot => AddIn(slot, service));

    private bool AddIn(BlockSlot slot, ServiceWanted service)
    {
        var opened = _opened.TryGetValue(slot, out var held) ? held : _opened[slot] = [];
        foreach (var part in opened)
            if (AddIn(slot, part, service))
                return true;

        foreach (var part in PartsJustLargeEnough(slot, service.SquareMetres).Where(part => !opened.Any(other => Meet(part, other))))
            if (AddIn(slot, part, service))
            {
                opened.Add(part);
                return true;
            }

        return false;
    }

    private bool AddIn(BlockSlot slot, StreetRectangle part, ServiceWanted service)
    {
        foreach (var inTheGrid in PlotsIn(slot, part, service.SquareMetres))
        {
            var onTheGround = _ground.OnTheGround(inTheGrid);
            if (_placed.Any(plot => plot.OnTheGround.Overlaps(onTheGround)) || !_ground.Allows(onTheGround)) continue;
            _placed.Add(new ServicePlot(service, slot, inTheGrid, onTheGround));
            return true;
        }

        return false;
    }

    private IEnumerable<StreetRectangle> PartsJustLargeEnough(BlockSlot slot, double squareMetres)
    {
        var block = _blocks.RectangleOf(slot);
        var (side, quarter) = (_blocks.SideMetres, _quarterMetres);
        double[] starts = [0, side - quarter];
        IEnumerable<StreetRectangle> parts =
            squareMetres <= quarter * quarter + RoundingMetres
                ? from along in starts from across in starts select new StreetRectangle(block.Along + along, block.Across + across, quarter, quarter)
            : squareMetres <= quarter * side + RoundingMetres
                ? starts.Select(across => new StreetRectangle(block.Along, block.Across + across, side, quarter))
                    .Concat(starts.Select(along => new StreetRectangle(block.Along + along, block.Across, quarter, side)))
            : squareMetres <= side * side + RoundingMetres ? [block]
            : [];
        return parts.OrderBy(part => part.Middle.DistanceTo(new(0, 0)));
    }

    // Beside what stands in the part already, and always at one of its edges, because each of them lies at a street.
    private IEnumerable<StreetRectangle> PlotsIn(BlockSlot slot, StreetRectangle part, double squareMetres)
    {
        var standing = _placed.Where(plot => plot.Block == slot).Select(plot => plot.InTheGrid).Where(plot => Meet(plot, part)).ToList();
        IEnumerable<StreetPoint> corners = standing
            .SelectMany(plot => new StreetPoint[] { new(plot.EndAlong, plot.Across), new(plot.Along, plot.EndAcross) })
            .Prepend(new(part.Along, part.Across));
        return from corner in corners
               from shape in ShapesOf(squareMetres, part)
               let plot = new StreetRectangle(corner.Along, corner.Across, shape.Along, shape.Across)
               where plot.EndAlong <= part.EndAlong + RoundingMetres && plot.EndAcross <= part.EndAcross + RoundingMetres
                   && IsAtAnEdge(plot, part) && !standing.Any(other => Meet(plot, other))
               select plot;
    }

    private IEnumerable<StreetPoint> ShapesOf(double squareMetres, StreetRectangle part)
    {
        var depth = Math.Sqrt(squareMetres * _depthToWidthRatio);
        var width = squareMetres / depth;
        if (depth <= _quarterMetres) return [new(width, depth), new(depth, width)];
        return part.LengthAlong >= part.LengthAcross
            ? [new(squareMetres / part.LengthAcross, part.LengthAcross)]
            : [new(part.LengthAlong, squareMetres / part.LengthAlong)];
    }

    private static bool IsAtAnEdge(StreetRectangle plot, StreetRectangle part) =>
        plot.Along - part.Along < RoundingMetres || part.EndAlong - plot.EndAlong < RoundingMetres
        || plot.Across - part.Across < RoundingMetres || part.EndAcross - plot.EndAcross < RoundingMetres;

    private static bool Meet(StreetRectangle one, StreetRectangle other) =>
        one.Along < other.EndAlong - RoundingMetres && other.Along < one.EndAlong - RoundingMetres
        && one.Across < other.EndAcross - RoundingMetres && other.Across < one.EndAcross - RoundingMetres;
}
