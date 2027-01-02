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

// Neighbourhoods are numbered from 1, in the order of their centres.
public sealed record Neighbourhoods(IReadOnlyList<BlockSlot> Centres, IReadOnlyList<int> NumberOfEachBlock);

public sealed class BlockGrid
{
    private const double WholeEnoughForACentre = 0.5;
    private static readonly double[] SampledSharesOfTheSide = [-0.4, -0.2, 0, 0.2, 0.4];
    private static readonly double[] SampledSharesOfTheMiddle = [-0.3, 0, 0.3];

    private readonly VillageGround _ground;
    private readonly IReadOnlyList<StreetPoint> _border;
    private readonly double _pitchMetres;
    private readonly double _longestWalkMetres;
    private readonly BlockAssumptions _assumptions;
    private readonly IReadOnlyList<BlockSlot> _slotsNearestFirst;
    private readonly Dictionary<BlockSlot, GroundOfABlock> _groundOfBlocks = [];

    private readonly record struct GroundOfABlock(double InsideShare, double KeptClearShare, bool ReachesAReservoir);

    public BlockGrid(VillageGround ground, double sideMetres, double streetBetweenBlocksMetres, double longestWalkMetres, BlockAssumptions assumptions)
    {
        _ground = ground;
        _border = ground.Frame.RingFromGround(ground.Border.Corners);
        SideMetres = sideMetres;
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

    public double SideMetres { get; }

    public double StreetBetweenBlocksMetres => _pitchMetres - SideMetres;

    public StreetRectangle RectangleOf(BlockSlot slot) =>
        new(slot.Along * _pitchMetres - SideMetres / 2, slot.Across * _pitchMetres - SideMetres / 2, SideMetres, SideMetres);

    // A larger village begins with the same blocks, so the caller takes as many as it needs.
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

    public Neighbourhoods NeighbourhoodsOf(IReadOnlyList<Block> blocks, int neighbourhoods)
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

        return new(centres, [.. blocks.Select(block => 1 + Enumerable.Range(0, centres.Count).MinBy(index => block.Slot.StepsSquaredTo(centres[index])))]);
    }

    public IEnumerable<BlockSlot> FreeBeside(IReadOnlySet<BlockSlot> village) =>
        NearestFirst(village.SelectMany(slot => slot.Beside).Distinct().Where(slot => !village.Contains(slot) && IsWithinTheWalk(slot)));

    // The part inside the border, on the ground.
    public IReadOnlyList<Point> OutlineOf(BlockSlot slot) => _ground.Frame.RingToGround(PartInside(slot));

    private BlockSlot? NearestBeside(HashSet<BlockSlot> taken, double mostKeptClear, double leastInside)
    {
        var free = taken.SelectMany(slot => slot.Beside)
            .Where(slot => !taken.Contains(slot) && IsWithinTheWalk(slot) && MayBeTaken(slot, mostKeptClear, leastInside));
        return NearestFirst(free).Select(slot => (BlockSlot?)slot).FirstOrDefault();
    }

    private (BlockSlot Slot, int StepsSquared)? NearestApart(HashSet<BlockSlot> taken) =>
        _slotsNearestFirst
            .Where(slot => !taken.Contains(slot) && MayBeTaken(slot, _assumptions.MostKeptClearShare, _assumptions.MostlyInsideShare))
            .Select(slot => ((BlockSlot Slot, int StepsSquared)?)(slot, taken.Min(slot.StepsSquaredTo)))
            .MinBy(candidate => candidate!.Value.StepsSquared);

    private static IEnumerable<BlockSlot> NearestFirst(IEnumerable<BlockSlot> slots) => slots.OrderBy(slot => slot.StepsSquared).ThenBy(Turn);

    private static double Turn(BlockSlot slot) => Math.Atan2(slot.Across, slot.Along);

    private bool IsWithinTheWalk(BlockSlot slot) => Math.Sqrt(slot.StepsSquared) * _pitchMetres + SideMetres / 2 <= _longestWalkMetres;

    private bool MayBeTaken(BlockSlot slot, double mostKeptClear, double leastInside) =>
        GroundOf(slot) is var ground && !ground.ReachesAReservoir && ground.KeptClearShare < mostKeptClear && ground.InsideShare >= leastInside;

    private double InsideShareOf(BlockSlot slot) => GroundOf(slot).InsideShare;

    private GroundOfABlock GroundOf(BlockSlot slot)
    {
        if (!_groundOfBlocks.TryGetValue(slot, out var ground))
            _groundOfBlocks[slot] = ground = new(
                AreaOf(PartInside(slot)) / (SideMetres * SideMetres), KeptClearShareOf(slot, SampledSharesOfTheSide),
                _ground.ReachesAReservoir(WithTheStreetRoundIt(slot)));
        return ground;
    }

    private GroundRectangle WithTheStreetRoundIt(BlockSlot slot) =>
        _ground.OnTheGround(RectangleOf(slot)) with { WidthMetres = _pitchMetres + StreetBetweenBlocksMetres, DepthMetres = _pitchMetres + StreetBetweenBlocksMetres };

    private double KeptClearShareOf(BlockSlot slot, double[] sampledShares) =>
        (from along in sampledShares
         from across in sampledShares
         select new StreetPoint(slot.Along * _pitchMetres + along * SideMetres, slot.Across * _pitchMetres + across * SideMetres))
        .Average(point => IsNotForHomes(_ground.Frame.ToGround(point)) ? 1.0 : 0);

    private bool IsNotForHomes(Point point) => _ground.Grid.IsKeptClear(point) || _ground.AZoneForbids(point, LandUse.Homes);

    private IReadOnlyList<StreetPoint> PartInside(BlockSlot slot)
    {
        var block = RectangleOf(slot);
        var part = _border;
        part = CutTo(part, point => point.Along - block.Along, point => point with { Along = block.Along });
        part = CutTo(part, point => block.EndAlong - point.Along, point => point with { Along = block.EndAlong });
        part = CutTo(part, point => point.Across - block.Across, point => point with { Across = block.Across });
        return CutTo(part, point => block.EndAcross - point.Across, point => point with { Across = block.EndAcross });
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
