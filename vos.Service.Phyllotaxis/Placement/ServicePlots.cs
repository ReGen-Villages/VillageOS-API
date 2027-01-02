namespace vos.Service.Phyllotaxis.Placement;

public enum VillageZone
{
    InTheCore,
    BesideTheCore,
    OutsideTheCore,
}

// Neighbourhood is set on a service that each neighbourhood has for itself, counted from 1.
public sealed record ServiceWanted(string Service, double SquareMetres, VillageZone Zone, int? Neighbourhood, bool PeopleLiveThere = false)
{
    public bool IsOpenLand => Service is ParksAndPlaygrounds.Park or ParksAndPlaygrounds.Playground;
    public LandUse Use => IsOpenLand ? LandUse.Parks : LandUse.Services;
}

public sealed record ServicePlot(ServiceWanted Wanted, BlockSlot Block, StreetRectangle InTheGrid, GroundRectangle OnTheGround);

public sealed record ServicePlacement(IReadOnlyList<ServicePlot> Placed, IReadOnlyList<ServiceWanted> NotPlaced);

// A service keeps its full size. It stands in a quarter of a block, or in half a block or a whole one when a quarter cannot hold it.
public sealed class ServicePlots
{
    private const double RoundingMetres = 1e-6;
    private const double StepAlongAStreetMetres = 5;
    private const int StepsToASquarerPlot = 4;

    // A plot closes the arms of its block's crossing that it covers in the grid. The others stay open, so no plot may reach into them.
    private sealed record Arm(StreetRectangle Strip, IReadOnlyList<GroundRectangle> Pieces);

    private sealed record StreetsAtABlock(IReadOnlyList<GroundRectangle> Round, IReadOnlyList<Arm> Arms);

    private readonly VillageGround _ground;
    private readonly BlockGrid _blocks;
    private readonly double _streetInsideBlocksMetres;
    private readonly double _quarterMetres;
    private readonly double _depthToWidthRatio;
    private readonly IReadOnlyList<GroundRectangle> _roundTheBlocks;
    private readonly List<ServicePlot> _placed = [];
    private readonly Dictionary<BlockSlot, List<StreetRectangle>> _opened = [];
    private readonly Dictionary<BlockSlot, StreetsAtABlock> _streets = [];

    private ServicePlots(
        VillageGround ground, BlockGrid blocks, IReadOnlyList<GridStreet> roundTheBlocks, double streetInsideBlocksMetres, double depthToWidthRatio)
    {
        _ground = ground;
        _blocks = blocks;
        _streetInsideBlocksMetres = streetInsideBlocksMetres;
        _quarterMetres = (blocks.SideMetres - streetInsideBlocksMetres) / 2;
        _depthToWidthRatio = depthToWidthRatio;
        _roundTheBlocks = [.. roundTheBlocks.SelectMany(street => street.PiecesKeptFree(ground.Frame))];
    }

    public static ServicePlacement Place(
        VillageGround ground, BlockGrid blocks, IReadOnlyList<Block> taken, IReadOnlyList<BlockSlot> neighbourhoodCentres, IReadOnlyList<GridStreet> roundTheBlocks,
        IReadOnlyList<ServiceWanted> wanted, double streetInsideBlocksMetres, double depthToWidthRatio)
    {
        var plots = new ServicePlots(ground, blocks, roundTheBlocks, streetInsideBlocksMetres, depthToWidthRatio);
        var notPlaced = wanted.Where(service => !plots.Add(service, InOrderFor(service, taken, neighbourhoodCentres))).ToList();
        return new ServicePlacement(plots._placed, notPlaced);
    }

    private static IEnumerable<BlockSlot> InOrderFor(ServiceWanted service, IReadOnlyList<Block> taken, IReadOnlyList<BlockSlot> neighbourhoodCentres)
    {
        var centre = service.Neighbourhood is { } number && number >= 1 && number <= neighbourhoodCentres.Count ? neighbourhoodCentres[number - 1] : BlockSlot.Middle;
        var nearestFirst = taken.Select(block => block.Slot).OrderBy(centre.StepsSquaredTo).ThenBy(slot => slot.StepsSquared);
        return service.Zone switch
        {
            VillageZone.InTheCore => nearestFirst,
            VillageZone.BesideTheCore => nearestFirst.OrderBy(slot => slot == BlockSlot.Middle),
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

        foreach (var part in PartsLargeEnough(slot, service.SquareMetres).Where(part => !opened.Any(part.Overlaps)))
            if (AddIn(slot, part, service))
            {
                opened.Add(part);
                return true;
            }

        return false;
    }

    private bool AddIn(BlockSlot slot, StreetRectangle part, ServiceWanted service)
    {
        var standing = _placed.Where(plot => plot.Block == slot).Select(plot => plot.InTheGrid).ToList();
        var streets = StreetsAt(slot);
        var openArms = streets.Arms.Where(arm => !standing.Any(arm.Strip.Overlaps)).ToList();
        foreach (var (front, inTheGrid) in PlotsIn(part, standing, service.SquareMetres))
        {
            var onTheGround = front.BehindTheCurve(_ground.Frame, inTheGrid);
            if (streets.Round.Any(onTheGround.Overlaps)
                || openArms.Any(arm => !arm.Strip.Overlaps(inTheGrid) && arm.Pieces.Any(onTheGround.Overlaps))
                || _placed.Any(plot => plot.OnTheGround.Overlaps(onTheGround))
                || !_ground.Allows(onTheGround, service.Use)) continue;
            _placed.Add(new ServicePlot(service, slot, inTheGrid, onTheGround));
            return true;
        }

        return false;
    }

    private StreetsAtABlock StreetsAt(BlockSlot slot)
    {
        if (_streets.TryGetValue(slot, out var held)) return held;

        var block = _blocks.RectangleOf(slot);
        var middle = _ground.Frame.ToGround(block.Middle);
        return _streets[slot] = new(
            [.. _roundTheBlocks.Where(piece => piece.CanReachWithin(1.5 * _blocks.SideMetres, middle))],
            [.. VillageStreets.ArmsOfTheCrossingIn(block, _streetInsideBlocksMetres).Select(arm => new Arm(arm.Strip, [.. arm.PiecesKeptFree(_ground.Frame)]))]);
    }

    // On bent streets the corners of a part are not square, so a plot that would just fit a small part may need a larger one.
    private IEnumerable<StreetRectangle> PartsLargeEnough(BlockSlot slot, double squareMetres)
    {
        var block = _blocks.RectangleOf(slot);
        var (side, quarter) = (_blocks.SideMetres, _quarterMetres);
        double[] starts = [0, side - quarter];
        IEnumerable<StreetRectangle>[] smallestFirst =
        [
            from along in starts from across in starts select new StreetRectangle(block.Along + along, block.Across + across, quarter, quarter),
            [
                .. starts.Select(across => new StreetRectangle(block.Along, block.Across + across, side, quarter)),
                .. starts.Select(along => new StreetRectangle(block.Along + along, block.Across, quarter, side)),
            ],
            [block],
        ];
        return smallestFirst.SelectMany(parts =>
            parts.Where(part => squareMetres <= part.SquareMetres + RoundingMetres).OrderBy(part => part.Middle.DistanceTo(new(0, 0))));
    }

    // Always at an edge of the part, because each of its edges lies at a street that stays open.
    private IEnumerable<(StreetFront Front, StreetRectangle InTheGrid)> PlotsIn(StreetRectangle part, IReadOnlyList<StreetRectangle> standing, double squareMetres) =>
        from depth in DepthsOf(squareMetres, part)
        let width = squareMetres / depth
        from front in StreetFront.InwardsFromTheEdgesOf(part)
        from position in PositionsAlong(front, width, standing)
        let plot = front.PlotAt(position, width, depth)
        where part.Holds(plot) && !standing.Any(plot.Overlaps)
        select (front, plot);

    // The depth wanted comes first, or the deepest the part has room for, then shallower ones until the ratio of depth to width is reversed.
    private IEnumerable<double> DepthsOf(double squareMetres, StreetRectangle part)
    {
        var deepest = Math.Min(Math.Sqrt(squareMetres * _depthToWidthRatio), Math.Min(part.LengthAlong, part.LengthAcross));
        var shallowest = Math.Sqrt(squareMetres / _depthToWidthRatio);
        return shallowest >= deepest
            ? [deepest]
            : Enumerable.Range(0, StepsToASquarerPlot + 1).Select(step => deepest * Math.Pow(shallowest / deepest, (double)step / StepsToASquarerPlot));
    }

    private static IEnumerable<double> PositionsAlong(StreetFront front, double width, IReadOnlyList<StreetRectangle> standing)
    {
        var last = front.To - width;
        var steps = Math.Max(0, (int)Math.Floor((last - front.From) / StepAlongAStreetMetres));
        return standing.Select(plot => front.RunsAlong ? plot.EndAlong : plot.EndAcross)
            .Prepend(front.From)
            .Concat(Enumerable.Range(1, steps).Select(step => front.From + step * StepAlongAStreetMetres))
            .Append(last)
            .Where(position => position >= front.From - RoundingMetres && position <= last + RoundingMetres);
    }
}
