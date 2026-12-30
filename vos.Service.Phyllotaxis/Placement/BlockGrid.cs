namespace vos.Service.Phyllotaxis.Placement;

// Counted in blocks from the middle one, along the streets and across them.
public readonly record struct BlockSlot(int Along, int Across)
{
    public static readonly BlockSlot Middle = new(0, 0);

    public int StepsSquared => Along * Along + Across * Across;

    public IEnumerable<BlockSlot> Beside => [new(Along + 1, Across), new(Along - 1, Across), new(Along, Across + 1), new(Along, Across - 1)];

    public int StepsSquaredTo(BlockSlot other) => new BlockSlot(Along - other.Along, Across - other.Across).StepsSquared;
}

// JoinedAcrossFrom is set on a block that touches no other when it is taken: a street over the ground between joins it to that block.
public sealed record Block(BlockSlot Slot, double InsideShare, BlockSlot? JoinedAcrossFrom);

public sealed class BlockGrid
{
    private const double WholeEnoughForACentre = 0.5;
    private static readonly double[] SampledSharesOfTheSide = [-0.4, -0.2, 0, 0.2, 0.4];
    private static readonly double[] SampledSharesOfTheMiddle = [-0.3, 0, 0.3];

    private readonly StreetFrame _frame;
    private readonly IReadOnlyList<StreetPoint> _border;
    private readonly TerrainGrid _grid;
    private readonly double _sideMetres;
    private readonly double _pitchMetres;
    private readonly double _longestWalkMetres;
    private readonly BlockAssumptions _assumptions;
    private readonly IReadOnlyList<BlockSlot> _slotsNearestFirst;
    private readonly Dictionary<BlockSlot, (double Inside, double KeptClear)> _shares = [];

    public BlockGrid(
        StreetFrame frame, Border border, TerrainGrid grid, double sideMetres, double streetBetweenBlocksMetres, double longestWalkMetres,
        BlockAssumptions assumptions)
    {
        _frame = frame;
        _border = frame.RingFromGround(border.Corners);
        _grid = grid;
        _sideMetres = sideMetres;
        _pitchMetres = sideMetres + streetBetweenBlocksMetres;
        _longestWalkMetres = longestWalkMetres;
        _assumptions = assumptions;

        var most = (int)(longestWalkMetres / _pitchMetres);
        _slotsNearestFirst =
        [
            .. NearestFirst(
                from along in Enumerable.Range(-most, 2 * most + 1)
                from across in Enumerable.Range(-most, 2 * most + 1)
                let slot = new BlockSlot(along, across)
                where slot != BlockSlot.Middle && IsWithinTheWalk(slot)
                select slot),
        ];
    }

    // Without end but for the site and the walk: whoever asks takes as many as the village needs, and a longer village begins with the same blocks.
    public IEnumerable<Block> Outward()
    {
        var taken = new HashSet<BlockSlot> { BlockSlot.Middle };
        yield return new Block(BlockSlot.Middle, InsideShareOf(BlockSlot.Middle), null);

        while (true)
        {
            foreach (var mostKeptClear in new[] { _assumptions.MostlyClearKeptClearShare, _assumptions.MostKeptClearShare })
                foreach (var leastInside in new[] { _assumptions.MostlyInsideShare, _assumptions.LeastInsideShare })
                    while (NearestBeside(taken, mostKeptClear, leastInside) is { } slot)
                    {
                        taken.Add(slot);
                        yield return new Block(slot, InsideShareOf(slot), null);
                    }

            if (NearestApart(taken) is not { } apart) yield break;
            var joinedFrom = taken.OrderBy(apart.Slot.StepsSquaredTo).ThenBy(slot => slot.StepsSquared).ThenBy(Turn).First();
            taken.Add(apart.Slot);
            yield return new Block(apart.Slot, InsideShareOf(apart.Slot), joinedFrom);
        }
    }

    // One number for each block, from 1. The middle block is the centre of the first; every other centre is the whole block farthest from the centres before it.
    public IReadOnlyList<int> NeighbourhoodNumbers(IReadOnlyList<Block> blocks, int neighbourhoods)
    {
        var centres = new List<BlockSlot> { BlockSlot.Middle };
        var candidates = NearestFirst(blocks.Where(block => block.InsideShare >= WholeEnoughForACentre).Select(block => block.Slot))
            .Where(slot => slot != BlockSlot.Middle).ToList();
        while (centres.Count < neighbourhoods && candidates.Count > 0)
        {
            var clear = candidates.Where(slot => KeptClearShareOf(slot, SampledSharesOfTheMiddle) == 0).ToList();
            var centre = (clear.Count > 0 ? clear : candidates).MaxBy(slot => centres.Min(slot.StepsSquaredTo));
            candidates.Remove(centre);
            centres.Add(centre);
        }

        return [.. blocks.Select(block => 1 + Enumerable.Range(0, centres.Count).MinBy(index => block.Slot.StepsSquaredTo(centres[index])))];
    }

    // The part inside the border, on the ground.
    public IReadOnlyList<Point> OutlineOf(BlockSlot slot) => _frame.RingToGround(PartInside(slot));

    private BlockSlot? NearestBeside(HashSet<BlockSlot> taken, double mostKeptClear, double leastInside)
    {
        var free = taken.SelectMany(slot => slot.Beside)
            .Where(slot => !taken.Contains(slot) && IsWithinTheWalk(slot) && SharesOf(slot) is var shares && shares.KeptClear < mostKeptClear && shares.Inside >= leastInside);
        return NearestFirst(free).Select(slot => (BlockSlot?)slot).FirstOrDefault();
    }

    private (BlockSlot Slot, int StepsSquared)? NearestApart(HashSet<BlockSlot> taken) =>
        _slotsNearestFirst
            .Where(slot => !taken.Contains(slot) && SharesOf(slot) is var shares
                && shares.KeptClear < _assumptions.MostKeptClearShare && shares.Inside >= _assumptions.MostlyInsideShare)
            .Select(slot => ((BlockSlot Slot, int StepsSquared)?)(slot, taken.Min(slot.StepsSquaredTo)))
            .MinBy(candidate => candidate!.Value.StepsSquared);

    private static IEnumerable<BlockSlot> NearestFirst(IEnumerable<BlockSlot> slots) => slots.OrderBy(slot => slot.StepsSquared).ThenBy(Turn);

    private static double Turn(BlockSlot slot) => Math.Atan2(slot.Across, slot.Along);

    private bool IsWithinTheWalk(BlockSlot slot) => Math.Sqrt(slot.StepsSquared) * _pitchMetres + _sideMetres / 2 <= _longestWalkMetres;

    private double InsideShareOf(BlockSlot slot) => SharesOf(slot).Inside;

    private (double Inside, double KeptClear) SharesOf(BlockSlot slot)
    {
        if (!_shares.TryGetValue(slot, out var shares))
            _shares[slot] = shares = (AreaOf(PartInside(slot)) / (_sideMetres * _sideMetres), KeptClearShareOf(slot, SampledSharesOfTheSide));
        return shares;
    }

    private double KeptClearShareOf(BlockSlot slot, double[] sampledShares) =>
        (from along in sampledShares
         from across in sampledShares
         select new StreetPoint(slot.Along * _pitchMetres + along * _sideMetres, slot.Across * _pitchMetres + across * _sideMetres))
        .Average(point => _grid.IsKeptClear(_frame.ToGround(point)) ? 1.0 : 0);

    private IReadOnlyList<StreetPoint> PartInside(BlockSlot slot)
    {
        var (along, across, half) = (slot.Along * _pitchMetres, slot.Across * _pitchMetres, _sideMetres / 2);
        var part = _border;
        part = CutTo(part, point => point.Along - (along - half), point => point with { Along = along - half });
        part = CutTo(part, point => along + half - point.Along, point => point with { Along = along + half });
        part = CutTo(part, point => point.Across - (across - half), point => point with { Across = across - half });
        return CutTo(part, point => across + half - point.Across, point => point with { Across = across + half });
    }

    // One cut of the Sutherland-Hodgman polygon clipping.
    private static IReadOnlyList<StreetPoint> CutTo(
        IReadOnlyList<StreetPoint> ring, Func<StreetPoint, double> inwards, Func<StreetPoint, StreetPoint> ontoTheEdge)
    {
        List<StreetPoint> kept = [];
        for (var corner = 0; corner < ring.Count; corner++)
        {
            var (from, to) = (ring[(corner + ring.Count - 1) % ring.Count], ring[corner]);
            var (fromInwards, toInwards) = (inwards(from), inwards(to));
            if (fromInwards >= 0 != toInwards >= 0)
            {
                var share = fromInwards / (fromInwards - toInwards);
                kept.Add(ontoTheEdge(new(from.Along + (to.Along - from.Along) * share, from.Across + (to.Across - from.Across) * share)));
            }
            if (toInwards >= 0) kept.Add(to);
        }

        return kept;
    }

    private static double AreaOf(IReadOnlyList<StreetPoint> ring)
    {
        var doubled = 0.0;
        for (var corner = 0; corner < ring.Count; corner++)
        {
            var (from, to) = (ring[corner], ring[(corner + 1) % ring.Count]);
            doubled += from.Along * to.Across - to.Along * from.Across;
        }

        return Math.Abs(doubled) / 2;
    }
}
