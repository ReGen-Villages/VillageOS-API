namespace vos.Service.Phyllotaxis.Placement;

public sealed record Street(IReadOnlyList<Point> Line, double WidthMetres, double LandSquareMetres)
{
    public double LengthMetres => LengthOf(Line);

    public IEnumerable<GroundRectangle> Pieces =>
        Line.Zip(Line.Skip(1), (from, to) => new GroundRectangle(
            new((from.East + to.East) / 2, (from.North + to.North) / 2), from.DistanceTo(to), WidthMetres,
            double.RadiansToDegrees(Math.Atan2(to.East - from.East, to.North - from.North))));

    public static Street Along(IReadOnlyList<Point> line, double widthMetres) => new(line, widthMetres, LengthOf(line) * widthMetres);

    // One on each side of the street, with its width along it, or none past the street's end.
    public IEnumerable<GroundRectangle> PlotsBesideIt(double middleAlongMetres, double widthMetres, double depthMetres)
    {
        var left = middleAlongMetres;
        foreach (var piece in Pieces)
        {
            if (left > piece.WidthMetres)
            {
                left -= piece.WidthMetres;
                continue;
            }

            var frame = StreetFrame.Straight(piece.Middle, piece.BearingDegrees);
            foreach (var side in new[] { 1, -1 })
                yield return new(
                    frame.ToGround(new(left - piece.WidthMetres / 2, side * (WidthMetres + depthMetres) / 2)), widthMetres, depthMetres, piece.BearingDegrees);
            yield break;
        }
    }

    private static double LengthOf(IReadOnlyList<Point> line) => line.Zip(line.Skip(1)).Sum(piece => piece.First.DistanceTo(piece.Second));
}

// Where two streets cross, the ground is counted for the first of them only.
public sealed record GridStreet(StreetRectangle Strip, bool RunsAlong, double LandSquareMetres)
{
    private const double MostCutIntoAStreetMetres = 1;

    public double WidthMetres => RunsAlong ? Strip.LengthAcross : Strip.LengthAlong;
    public double LengthMetres => RunsAlong ? Strip.LengthAlong : Strip.LengthAcross;

    public StreetPoint Start => RunsAlong ? new(Strip.Along, Strip.Middle.Across) : new(Strip.Middle.Along, Strip.Across);
    public StreetPoint End => RunsAlong ? new(Strip.EndAlong, Strip.Middle.Across) : new(Strip.Middle.Along, Strip.EndAcross);

    public Street OnTheGround(StreetFrame frame) => new(frame.LineToGround(Start, End), WidthMetres, LandSquareMetres);

    // A straight front cuts a little into the curve of its street, so a street counts as slightly narrower than it is.
    public IEnumerable<GroundRectangle> PiecesKeptFree(StreetFrame frame) =>
        OnTheGround(frame).Pieces.Select(piece => piece with { DepthMetres = piece.DepthMetres - MostCutIntoAStreetMetres });
}

public static class VillageStreets
{
    private const double RoundingMetres = 1e-6;
    private const double MetresBetweenSamples = 2;

    private sealed record Piece(StreetRectangle Strip, bool RunsAlong);

    public static IReadOnlyList<GridStreet> RoundTheBlocks(
        VillageGround ground, BlockGrid blocks, IReadOnlyList<Block> taken, double streetInsideBlocksMetres)
    {
        var slots = taken.Select(block => block.Slot).ToHashSet();
        return WithMore(ground, [], slots.SelectMany(slot => Round(slot, slots, blocks, streetInsideBlocksMetres)));
    }

    public static IReadOnlyList<GridStreet> WithCrossings(
        VillageGround ground, BlockGrid blocks, IReadOnlyList<Block> taken, IReadOnlyList<GridStreet> roundTheBlocks, IReadOnlyList<ServicePlot> services,
        double streetInsideBlocksMetres) =>
        WithMore(ground, roundTheBlocks, taken.Select(block => block.Slot)
            .Where(slot => slot == BlockSlot.Middle || services.Any(service => service.Block == slot))
            .SelectMany(slot => CrossingIn(blocks.RectangleOf(slot), streetInsideBlocksMetres)
                .Where(piece => !services.Any(service => service.InTheGrid.Overlaps(piece.Strip)))));

    public static IEnumerable<GridStreet> ArmsOfTheCrossingIn(StreetRectangle block, double widthMetres) =>
        CrossingIn(block, widthMetres).Select(piece => new GridStreet(piece.Strip, piece.RunsAlong, piece.Strip.SquareMetres));

    private static IReadOnlyList<GridStreet> WithMore(VillageGround ground, IReadOnlyList<GridStreet> before, IEnumerable<Piece> pieces)
    {
        List<GridStreet> streets = [.. before];
        foreach (var piece in RunOn(pieces).SelectMany(piece => PartsInside(ground, piece)))
            streets.Add(new GridStreet(
                piece.Strip, piece.RunsAlong, piece.Strip.SquareMetres - streets.Sum(earlier => earlier.Strip.OverlapSquareMetres(piece.Strip))));
        return streets;
    }

    public static Street? FromAnEntrance(
        VillageGround ground, Point entrance, IReadOnlyList<GridStreet> streets, double widthMetres, double keptClearCostFactor)
    {
        var nearest = streets.SelectMany(street => Pairs(street.OnTheGround(ground.Frame).Line))
            .Select(piece => NearestOn(piece.From, piece.To, entrance))
            .Select(point => (Point?)point)
            .MinBy(point => point!.Value.DistanceTo(entrance));
        return nearest is { } joined ? Routed(ground, entrance, joined, widthMetres, keptClearCostFactor) : null;
    }

    public static Street? ToABlockApart(
        VillageGround ground, BlockGrid blocks, BlockSlot apart, BlockSlot from, double widthMetres, double keptClearCostFactor) =>
        Routed(
            ground, ground.Frame.ToGround(SideFacing(blocks, from, apart)), ground.Frame.ToGround(SideFacing(blocks, apart, from)),
            widthMetres, keptClearCostFactor);

    private static Street? Routed(VillageGround ground, Point from, Point to, double widthMetres, double keptClearCostFactor) =>
        StreetRoute.Between(ground, from, to, keptClearCostFactor) is { } line ? Street.Along(line, widthMetres) : null;

    private static StreetPoint SideFacing(BlockGrid blocks, BlockSlot slot, BlockSlot other)
    {
        var (along, across, middle) = (other.Along - slot.Along, other.Across - slot.Across, blocks.RectangleOf(slot).Middle);
        return Math.Abs(along) > Math.Abs(across)
            ? middle with { Along = middle.Along + Math.Sign(along) * blocks.SideMetres / 2 }
            : middle with { Across = middle.Across + Math.Sign(across) * blocks.SideMetres / 2 };
    }

    // A side without a neighbour gets a street of its own, which goes on round the corner.
    private static IEnumerable<Piece> Round(BlockSlot slot, HashSet<BlockSlot> slots, BlockGrid blocks, double edgeMetres)
    {
        var block = blocks.RectangleOf(slot);
        double Width(int along, int across) =>
            slots.Contains(new(slot.Along + along, slot.Across + across)) ? blocks.StreetBetweenBlocksMetres : edgeMetres;
        double Reach(int along, int across) =>
            slots.Contains(new(slot.Along + along, slot.Across + across)) ? blocks.StreetBetweenBlocksMetres / 2 : edgeMetres;

        var (startAcross, endAcross) = (block.Across - Reach(0, -1), block.EndAcross + Reach(0, 1));
        var (startAlong, endAlong) = (block.Along - Reach(-1, 0), block.EndAlong + Reach(1, 0));
        yield return new(new(block.Along - Width(-1, 0), startAcross, Width(-1, 0), endAcross - startAcross), false);
        yield return new(new(block.EndAlong, startAcross, Width(1, 0), endAcross - startAcross), false);
        yield return new(new(startAlong, block.Across - Width(0, -1), endAlong - startAlong, Width(0, -1)), true);
        yield return new(new(startAlong, block.EndAcross, endAlong - startAlong, Width(0, 1)), true);
    }

    private static IEnumerable<Piece> CrossingIn(StreetRectangle block, double width)
    {
        var (middle, half) = (block.Middle, block.LengthAlong / 2);
        yield return new(new(block.Along, middle.Across - width / 2, half, width), true);
        yield return new(new(middle.Along, middle.Across - width / 2, half, width), true);
        yield return new(new(middle.Along - width / 2, block.Across, width, half), false);
        yield return new(new(middle.Along - width / 2, middle.Across, width, half), false);
    }

    private static IEnumerable<Piece> RunOn(IEnumerable<Piece> pieces)
    {
        foreach (var line in pieces.GroupBy(piece => piece.RunsAlong
                     ? (true, Rounded(piece.Strip.Across), Rounded(piece.Strip.LengthAcross))
                     : (false, Rounded(piece.Strip.Along), Rounded(piece.Strip.LengthAlong))))
        {
            Piece? run = null;
            foreach (var piece in line.OrderBy(StartOf))
            {
                if (run is not null && StartOf(piece) <= EndOf(run) + RoundingMetres)
                {
                    run = Between(run, StartOf(run), Math.Max(EndOf(run), EndOf(piece)));
                    continue;
                }

                if (run is not null) yield return run;
                run = piece;
            }

            if (run is not null) yield return run;
        }
    }

    private static IEnumerable<Piece> PartsInside(VillageGround ground, Piece piece)
    {
        var (start, end) = (StartOf(piece), EndOf(piece));
        var samples = Math.Max(1, (int)Math.Ceiling((end - start) / MetresBetweenSamples));
        double? from = null;
        var to = start;
        for (var sample = 0; sample <= samples; sample++)
        {
            var position = start + (end - start) * sample / samples;
            if (IsInsideAt(ground, piece, position))
            {
                from ??= position;
                to = position;
                if (sample < samples) continue;
            }

            if (from is { } begin && to > begin) yield return Between(piece, begin, to);
            from = null;
        }
    }

    private static bool IsInsideAt(VillageGround ground, Piece piece, double position)
    {
        var strip = piece.Strip;
        StreetPoint[] acrossTheStreet = piece.RunsAlong
            ? [new(position, strip.Across), new(position, strip.Middle.Across), new(position, strip.EndAcross)]
            : [new(strip.Along, position), new(strip.Middle.Along, position), new(strip.EndAlong, position)];
        return acrossTheStreet.All(point => ground.Border.Holds(ground.Frame.ToGround(point)));
    }

    private static double StartOf(Piece piece) => piece.RunsAlong ? piece.Strip.Along : piece.Strip.Across;

    private static double EndOf(Piece piece) => piece.RunsAlong ? piece.Strip.EndAlong : piece.Strip.EndAcross;

    private static Piece Between(Piece piece, double start, double end) => piece with
    {
        Strip = piece.RunsAlong
            ? piece.Strip with { Along = start, LengthAlong = end - start }
            : piece.Strip with { Across = start, LengthAcross = end - start },
    };

    private static double Rounded(double metres) => Math.Round(metres, 3);

    private static IEnumerable<(Point From, Point To)> Pairs(IReadOnlyList<Point> line) => line.Zip(line.Skip(1));

    private static Point NearestOn(Point from, Point to, Point point)
    {
        var (east, north) = (to.East - from.East, to.North - from.North);
        var lengthSquared = east * east + north * north;
        var share = lengthSquared == 0 ? 0 : Math.Clamp(((point.East - from.East) * east + (point.North - from.North) * north) / lengthSquared, 0, 1);
        return new(from.East + east * share, from.North + north * share);
    }
}
