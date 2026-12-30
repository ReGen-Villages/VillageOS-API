namespace vos.Service.Phyllotaxis.Placement;

public sealed record HomesWanted(string Kind, int Homes, double PlotSquareMetres, int HomesOnAPlot);

public sealed record HomePlot(HomesWanted Wanted, BlockSlot Block, StreetRectangle InTheGrid, GroundRectangle OnTheGround, int Homes);

public sealed record HomesMissing(HomesWanted Wanted, int Homes);

public sealed record HomePlacement(IReadOnlyList<HomePlot> Placed, IReadOnlyList<GridStreet> StreetsBehind, IReadOnlyList<HomesMissing> Missing);

// Plots are laid along the sides of the streets that are drawn, so every home has a street at its front.
public sealed class HomePlots
{
    private const double RoundingMetres = 1e-6;
    private const double StepPastAnObstacleMetres = 1;
    private const double MostCutIntoAStreetMetres = 1;

    // One side of a street along one block. Positions run along the street, and depth runs away from it.
    private readonly record struct Front(double From, double To, double StreetEdge, bool RunsAlong, bool TowardsHigher)
    {
        public StreetRectangle PlotAt(double position, double width, double depth)
        {
            var nearest = TowardsHigher ? StreetEdge : StreetEdge - depth;
            return RunsAlong ? new(position, nearest, width, depth) : new(nearest, position, depth, width);
        }

        public GroundRectangle OnTheGround(StreetFrame frame, StreetRectangle plot)
        {
            var atTheStreet = RunsAlong ? plot.Middle with { Across = StreetEdge } : plot.Middle with { Along = StreetEdge };
            var bearing = RunsAlong ? frame.BearingAt(atTheStreet) : frame.BearingBeforeTheBendDegrees;
            var half = TowardsHigher ? 0.5 : -0.5;
            var middle = StreetFrame.Straight(frame.ToGround(atTheStreet), bearing)
                .ToGround(RunsAlong ? new(0, half * plot.LengthAcross) : new(half * plot.LengthAlong, 0));
            return new(middle, plot.LengthAlong, plot.LengthAcross, bearing);
        }
    }

    private readonly VillageGround _ground;
    private readonly BlockGrid _blocks;
    private readonly IReadOnlyList<ServicePlot> _services;
    private readonly IReadOnlyList<GridStreet> _streets;
    private readonly IReadOnlyList<HomesWanted> _densestFirst;
    private readonly double _deepestPlotMetres;
    private readonly double _leastStreetMetres;
    private readonly double _depthToWidthRatio;
    private readonly HomeAssumptions _assumptions;
    private readonly int[] _left;
    private readonly List<HomePlot> _placed = [];
    private readonly List<GridStreet> _streetsBehind = [];
    private readonly List<HomePlot> _homesHere = [];
    private readonly List<GroundRectangle> _streetPieces;
    private List<GroundRectangle> _nearby = [];

    private HomePlots(
        VillageGround ground, BlockGrid blocks, IReadOnlyList<ServicePlot> services, IReadOnlyList<GridStreet> streets, IReadOnlyList<HomesWanted> densestFirst,
        double streetInsideBlocksMetres, double leastStreetMetres, double depthToWidthRatio, HomeAssumptions assumptions)
    {
        _ground = ground;
        _blocks = blocks;
        _services = services;
        _streets = streets;
        _densestFirst = densestFirst;
        _deepestPlotMetres = (blocks.SideMetres - streetInsideBlocksMetres) / 2;
        _leastStreetMetres = leastStreetMetres;
        _depthToWidthRatio = depthToWidthRatio;
        _assumptions = assumptions;
        _left = [.. densestFirst.Select(wanted => wanted.Homes)];
        _streetPieces = [.. streets.SelectMany(PiecesOf)];
    }

    public static HomePlacement Place(
        VillageGround ground, BlockGrid blocks, IReadOnlyList<Block> taken, IReadOnlyList<ServicePlot> services, IReadOnlyList<GridStreet> streets,
        IReadOnlyList<HomesWanted> densestFirst, double streetInsideBlocksMetres, double leastStreetMetres, double depthToWidthRatio, HomeAssumptions assumptions)
    {
        var plots = new HomePlots(ground, blocks, services, streets, densestFirst, streetInsideBlocksMetres, leastStreetMetres, depthToWidthRatio, assumptions);
        var farthest = Math.Max(1, taken.Max(block => block.Slot.StepsSquared));
        foreach (var slot in taken.Select(block => block.Slot).OrderBy(slot => slot.StepsSquared))
            plots.Fill(slot, Math.Sqrt((double)slot.StepsSquared / farthest));

        return new HomePlacement(
            plots._placed, plots._streetsBehind,
            [.. densestFirst.Select((wanted, kind) => new HomesMissing(wanted, plots._left[kind])).Where(missing => missing.Homes > 0)]);
    }

    private void Fill(BlockSlot slot, double distanceShare)
    {
        if (_left.All(homes => homes == 0)) return;
        _homesHere.Clear();
        var block = _blocks.RectangleOf(slot);
        _nearby = NearbyOnTheGround(slot, _ground.Frame.ToGround(block.Middle));
        var streetsInside = _streets.Select(street => street.Strip).Where(block.Overlaps).ToList();
        var standing = streetsInside.Concat(_services.Where(service => service.Block == slot).Select(service => service.InTheGrid)).ToList();
        var fronts = _streets.Where(street => street.WidthMetres >= _leastStreetMetres).SelectMany(street => FrontsOf(street, block)).ToList();

        if (streetsInside.Count == 0 && standing.Count == 0 && EntranceSide(fronts, block) is { } side)
        {
            var entrance = side.PlotAt(MiddleOf(side, block) - _leastStreetMetres / 2, _leastStreetMetres, (_blocks.SideMetres - _leastStreetMetres) / 2);
            FillAlong(fronts, slot, block, [entrance], distanceShare);
            if (HeadBehind(side, block) is { } head && _ground.Allows(_ground.OnTheGround(entrance)) && _ground.Allows(_ground.OnTheGround(head)))
                FillBehind(slot, block, StreetOver(entrance, !side.RunsAlong), StreetOver(head, side.RunsAlong), distanceShare);
        }

        FillAlong(fronts, slot, block, [.. standing, .. _streetsBehind.Select(street => street.Strip).Where(block.Overlaps)], distanceShare);
        _placed.AddRange(_homesHere);
    }

    // On bent streets a plot can reach out of its own block.
    private List<GroundRectangle> NearbyOnTheGround(BlockSlot slot, Point middle) =>
    [
        .. _services.Where(service => IsNear(service.Block, slot)).Select(service => service.OnTheGround),
        .. _placed.Where(home => IsNear(home.Block, slot)).Select(home => home.OnTheGround),
        .. _streetPieces.Where(piece => piece.Middle.DistanceTo(middle) < piece.WidthMetres / 2 + 1.5 * _blocks.SideMetres),
    ];

    private static bool IsNear(BlockSlot one, BlockSlot other) => Math.Abs(one.Along - other.Along) <= 1 && Math.Abs(one.Across - other.Across) <= 1;

    // A straight front cuts a little into the curve of its street, so a street counts as slightly narrower than it is.
    private IEnumerable<GroundRectangle> PiecesOf(GridStreet street) =>
        street.OnTheGround(_ground.Frame).Pieces.Select(piece => piece with { DepthMetres = piece.DepthMetres - MostCutIntoAStreetMetres });

    private Front? EntranceSide(IReadOnlyList<Front> fronts, StreetRectangle block) =>
        fronts.Where(front => MiddleOf(front, block) - _leastStreetMetres / 2 >= front.From && MiddleOf(front, block) + _leastStreetMetres / 2 <= front.To)
            .Select(front => (Front?)front).FirstOrDefault();

    private static double MiddleOf(Front front, StreetRectangle block) => front.RunsAlong ? block.Middle.Along : block.Middle.Across;

    // The street runs through the middle of the block, as far as the homes round the edge leave it free.
    private StreetRectangle? HeadBehind(Front side, StreetRectangle block)
    {
        var half = _leastStreetMetres / 2;
        StreetRectangle Strip(double from, double to) => side.RunsAlong
            ? new(from, block.Middle.Across - half, to - from, _leastStreetMetres)
            : new(block.Middle.Along - half, from, _leastStreetMetres, to - from);

        var middle = MiddleOf(side, block);
        var (start, end) = (middle - _blocks.SideMetres / 2, middle + _blocks.SideMetres / 2);
        var whole = Strip(start, end);
        foreach (var home in _homesHere.Select(home => home.InTheGrid).Where(whole.Overlaps))
        {
            var (from, to) = side.RunsAlong ? (home.Along, home.EndAlong) : (home.Across, home.EndAcross);
            if (to <= middle) start = Math.Max(start, to);
            else if (from >= middle) end = Math.Min(end, from);
            else return null;
        }

        return start <= middle - half && end >= middle + half && end - start >= _assumptions.ShortestStreetBehindHomesMetres ? Strip(start, end) : null;
    }

    private void FillBehind(BlockSlot slot, StreetRectangle block, GridStreet entrance, GridStreet head, double distanceShare)
    {
        List<GroundRectangle> pieces = [.. PiecesOf(entrance), .. PiecesOf(head)];
        if (pieces.Any(piece => _nearby.Any(piece.Overlaps) || _homesHere.Any(home => home.OnTheGround.Overlaps(piece)))) return;

        _nearby.AddRange(pieces);
        var homesBefore = _homesHere.Count;
        FillAlong([.. FrontsOf(head, block), .. FrontsOf(entrance, block)], slot, block, [entrance.Strip, head.Strip], distanceShare);
        if (_homesHere.Count > homesBefore)
        {
            _streetsBehind.AddRange([entrance, head]);
            _streetPieces.AddRange(pieces);
        }
        else _nearby.RemoveRange(_nearby.Count - pieces.Count, pieces.Count);
    }

    private static GridStreet StreetOver(StreetRectangle strip, bool runsAlong) => new(strip, runsAlong, strip.SquareMetres);

    private static IEnumerable<Front> FrontsOf(GridStreet street, StreetRectangle block)
    {
        var strip = street.Strip;
        var (from, to, lower, higher) = street.RunsAlong
            ? (Math.Max(strip.Along, block.Along), Math.Min(strip.EndAlong, block.EndAlong), strip.Across, strip.EndAcross)
            : (Math.Max(strip.Across, block.Across), Math.Min(strip.EndAcross, block.EndAcross), strip.Along, strip.EndAlong);
        if (to <= from) return [];
        return new Front[] { new(from, to, lower, street.RunsAlong, false), new(from, to, higher, street.RunsAlong, true) }
            .Where(front => block.Holds(front.PlotAt(from, to - from, StepPastAnObstacleMetres)));
    }

    private void FillAlong(IEnumerable<Front> fronts, BlockSlot slot, StreetRectangle block, IReadOnlyList<StreetRectangle> obstacles, double distanceShare)
    {
        foreach (var front in fronts)
            for (var position = front.From; position < front.To - RoundingMetres && _left.Any(homes => homes > 0);)
                position += AddAt(front, position, slot, block, obstacles, distanceShare) ?? StepPastAnObstacleMetres;
    }

    private double? AddAt(
        Front front, double position, BlockSlot slot, StreetRectangle block, IReadOnlyList<StreetRectangle> obstacles, double distanceShare)
    {
        foreach (var kind in KindsInOrder(distanceShare))
        {
            var wanted = _densestFirst[kind];
            var depth = Math.Min(Math.Sqrt(wanted.PlotSquareMetres * _depthToWidthRatio), _deepestPlotMetres);
            var width = wanted.PlotSquareMetres / depth;
            var inTheGrid = front.PlotAt(position, width, depth);
            if (position + width > front.To + RoundingMetres || !block.Holds(inTheGrid) || obstacles.Any(inTheGrid.Overlaps)) continue;

            if (_homesHere.Any(home => home.InTheGrid.Overlaps(inTheGrid))) continue;
            var onTheGround = front.OnTheGround(_ground.Frame, inTheGrid);
            if (_homesHere.Any(home => home.OnTheGround.Overlaps(onTheGround)) || _nearby.Any(onTheGround.Overlaps) || !_ground.Allows(onTheGround)) continue;

            var homes = Math.Min(wanted.HomesOnAPlot, _left[kind]);
            _left[kind] -= homes;
            _homesHere.Add(new HomePlot(wanted, slot, inTheGrid, onTheGround, homes));
            return width;
        }

        return null;
    }

    // The kind with the largest share of its homes still to place comes first, so that every block gets a mix.
    private IEnumerable<int> KindsInOrder(double distanceShare) =>
        Enumerable.Range(0, _densestFirst.Count).Where(kind => _left[kind] > 0)
            .OrderByDescending(kind => (double)_left[kind] / _densestFirst[kind].Homes
                - _assumptions.DenserNearerTheMiddle * Math.Abs((double)kind / Math.Max(1, _densestFirst.Count - 1) - distanceShare));
}
