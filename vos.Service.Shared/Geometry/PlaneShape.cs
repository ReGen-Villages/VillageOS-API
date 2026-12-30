namespace vos.Service.Shared.Geometry;

public readonly record struct PlanePoint(double X, double Y);

public sealed record PlanePolygon(IReadOnlyList<PlanePoint> Outer, IReadOnlyList<IReadOnlyList<PlanePoint>> Holes);

public sealed record PlaneLine(IReadOnlyList<PlanePoint> Points)
{
    public double DistanceMetres(PlanePoint point) => PlaneShape.Nearest([point], PlaneShape.Segments(this));
}

// Outlines that overlap are joined, so ground that several of them cover is inside the shape and counted once.
// An overlap's area is the shoelace sum of the pieces of each shape's edges lying inside the other; holes run clockwise, so they subtract.
public sealed class PlaneShape
{
    private const double RelativeTolerance = 1e-9;

    private readonly Outline[] _outlines;
    private readonly List<(PlanePoint From, PlanePoint To)> _edges = [];
    private readonly List<(PlanePoint From, PlanePoint To)> _edgesCoveredOnBothSides = [];
    private readonly double _extent;

    public PlaneShape(IReadOnlyList<PlanePolygon> polygons)
    {
        _outlines = [.. polygons.Select(polygon => new Outline(polygon))];
        _extent = _outlines.SelectMany(outline => outline.Edges).Select(edge => Math.Max(Math.Abs(edge.From.X), Math.Abs(edge.From.Y))).DefaultIfEmpty(0).Max();
        for (var index = 0; index < _outlines.Length; index++)
            AddEdgesNoOtherOutlineCovers(index);
        AreaSquareMetres = _edges.Sum(ShoelaceOf);
    }

    public double AreaSquareMetres { get; }

    // A shared edge counts once, and only where both insides lie on the same side of it.
    public double OverlapSquareMetres(PlaneShape other)
    {
        var tolerance = ToleranceWith(other);
        return OutlineInside(this, other, countsSharedEdges: true, tolerance) + OutlineInside(other, this, countsSharedEdges: false, tolerance);
    }

    public double OutlineDistanceMetres(PlaneShape other) =>
        Math.Min(Nearest(Corners, other._edges), Nearest(other.Corners, _edges));

    public double LengthInsideMetres(PlaneLine line)
    {
        var tolerance = ToleranceWith(line);
        return Segments(line).Sum(segment => Pieces(segment.From, segment.To, _edges, tolerance)
            .Where(piece => !IsOnOne(_edges, Middle(piece.From, piece.To), tolerance, out _) && CoversOffItsEdges(Middle(piece.From, piece.To), tolerance))
            .Sum(piece => Distance(piece.From, piece.To)));
    }

    public bool IsCrossedBy(PlaneLine line)
    {
        var tolerance = ToleranceWith(line);
        return Segments(line).Any(segment => _edges.Any(edge =>
            Side(segment.From, segment.To, edge.From, tolerance) * Side(segment.From, segment.To, edge.To, tolerance) < 0
            && Side(edge.From, edge.To, segment.From, tolerance) * Side(edge.From, edge.To, segment.To, tolerance) < 0));
    }

    public double DistanceMetres(PlaneLine line) =>
        Math.Min(Nearest(line.Points, _edges), Nearest(Corners, Segments(line)));

    public bool Encloses(PlanePoint point)
    {
        foreach (var outline in _outlines)
            if (outline.Encloses(point)) return true;
        return false;
    }

    private IEnumerable<PlanePoint> Corners => _edges.Select(edge => edge.From);

    private void AddEdgesNoOtherOutlineCovers(int index)
    {
        var tolerance = RelativeTolerance * Math.Max(1, _extent);
        var others = Enumerable.Range(0, _outlines.Length)
            .Where(other => other != index && _outlines[other].Bounds.Meets(_outlines[index].Bounds, tolerance)).ToList();

        foreach (var edge in _outlines[index].Edges)
        {
            var bounds = Bounds.Of([edge.From, edge.To]);
            var near = others.Where(other => _outlines[other].Bounds.Meets(bounds, tolerance)).ToList();
            var pieces = Pieces(edge.From, edge.To, [.. near.SelectMany(other => _outlines[other].Edges)], tolerance)
                .ToLookup(piece => PlaceAmongOthers(piece, index, near, tolerance));

            if (pieces.Count == 1 && pieces.Contains(EdgePlace.OnTheJoinedOutline)) _edges.Add(edge);
            else _edges.AddRange(pieces[EdgePlace.OnTheJoinedOutline]);
            _edgesCoveredOnBothSides.AddRange(pieces[EdgePlace.BetweenTwoOutlines]);
        }
    }

    private EdgePlace PlaceAmongOthers((PlanePoint From, PlanePoint To) piece, int index, List<int> others, double tolerance)
    {
        var middle = Middle(piece.From, piece.To);
        var place = EdgePlace.OnTheJoinedOutline;
        foreach (var other in others)
            if (IsOnOne(_outlines[other].Edges, middle, tolerance, out var along))
            {
                if (Dot(piece.From, piece.To, along.From, along.To) <= 0) place = EdgePlace.BetweenTwoOutlines;
                else if (other < index && place == EdgePlace.OnTheJoinedOutline) place = EdgePlace.AlreadyAddedForAnEarlierOutline;
            }
            else if (_outlines[other].Encloses(middle)) return EdgePlace.InsideAnotherOutline;
        return place;
    }

    internal static IEnumerable<(PlanePoint From, PlanePoint To)> Segments(PlaneLine line) =>
        line.Points.Zip(line.Points.Skip(1));

    private double ToleranceWith(PlaneShape other) => RelativeTolerance * Math.Max(1, Math.Max(_extent, other._extent));

    private double ToleranceWith(PlaneLine line) =>
        RelativeTolerance * Math.Max(1, Math.Max(_extent, line.Points.Select(point => Math.Max(Math.Abs(point.X), Math.Abs(point.Y))).DefaultIfEmpty(0).Max()));

    private static double OutlineInside(PlaneShape shape, PlaneShape other, bool countsSharedEdges, double tolerance) =>
        shape._edges.Sum(edge => Pieces(edge.From, edge.To, other._edges, tolerance)
            .Where(piece => IsOnOne(other._edges, Middle(piece.From, piece.To), tolerance, out var along)
                ? countsSharedEdges && Dot(piece.From, piece.To, along.From, along.To) > 0
                : other.CoversOffItsEdges(Middle(piece.From, piece.To), tolerance))
            .Sum(ShoelaceOf));

    private static IEnumerable<(PlanePoint From, PlanePoint To)> Pieces(
        PlanePoint from, PlanePoint to, List<(PlanePoint From, PlanePoint To)> cutters, double tolerance)
    {
        List<double> cuts = [0, 1];
        foreach (var cutter in cutters)
        {
            if (DistanceToSegment(cutter.From, from, to) <= tolerance)
                cuts.Add(Math.Clamp(Along(cutter.From, from, to), 0, 1));
            if (Crossing(from, to, cutter.From, cutter.To) is { } crossing)
                cuts.Add(crossing);
        }
        cuts.Sort();
        for (var index = 1; index < cuts.Count; index++)
            if (cuts[index] > cuts[index - 1])
                yield return (Lerp(from, to, cuts[index - 1]), Lerp(from, to, cuts[index]));
    }

    // On an edge that two outlines share, rounding can place a point outside both of them.
    private bool CoversOffItsEdges(PlanePoint point, double tolerance) =>
        Encloses(point) || IsOnOne(_edgesCoveredOnBothSides, point, tolerance, out _);

    private static bool IsOnOne(
        List<(PlanePoint From, PlanePoint To)> edges, PlanePoint point, double tolerance, out (PlanePoint From, PlanePoint To) along)
    {
        foreach (var edge in edges)
            if (DistanceToSegment(point, edge.From, edge.To) <= tolerance)
            {
                along = edge;
                return true;
            }
        along = default;
        return false;
    }

    private static double? Crossing(PlanePoint from, PlanePoint to, PlanePoint start, PlanePoint end)
    {
        var denominator = (to.X - from.X) * (end.Y - start.Y) - (to.Y - from.Y) * (end.X - start.X);
        if (denominator == 0) return null;
        var alongThis = ((start.X - from.X) * (end.Y - start.Y) - (start.Y - from.Y) * (end.X - start.X)) / denominator;
        var alongOther = ((start.X - from.X) * (to.Y - from.Y) - (start.Y - from.Y) * (to.X - from.X)) / denominator;
        return alongThis is > 0 and < 1 && alongOther is >= 0 and <= 1 ? alongThis : null;
    }

    private static double Side(PlanePoint from, PlanePoint to, PlanePoint point, double tolerance)
    {
        var side = ((to.X - from.X) * (point.Y - from.Y) - (to.Y - from.Y) * (point.X - from.X)) / Distance(from, to);
        return Math.Abs(side) <= tolerance ? 0 : side;
    }

    internal static double Nearest(IEnumerable<PlanePoint> points, IEnumerable<(PlanePoint From, PlanePoint To)> segments)
    {
        var listed = segments.ToList();
        return points.SelectMany(point => listed.Select(segment => DistanceToSegment(point, segment.From, segment.To))).DefaultIfEmpty(double.PositiveInfinity).Min();
    }

    private static double DistanceToSegment(PlanePoint point, PlanePoint from, PlanePoint to) =>
        Distance(point, Lerp(from, to, Math.Clamp(Along(point, from, to), 0, 1)));

    private static double Along(PlanePoint point, PlanePoint from, PlanePoint to)
    {
        var lengthSquared = (to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y);
        return lengthSquared == 0 ? 0 : ((point.X - from.X) * (to.X - from.X) + (point.Y - from.Y) * (to.Y - from.Y)) / lengthSquared;
    }

    private static double Dot(PlanePoint from, PlanePoint to, PlanePoint otherFrom, PlanePoint otherTo) =>
        (to.X - from.X) * (otherTo.X - otherFrom.X) + (to.Y - from.Y) * (otherTo.Y - otherFrom.Y);

    private static PlanePoint Lerp(PlanePoint from, PlanePoint to, double share) =>
        new(from.X + (to.X - from.X) * share, from.Y + (to.Y - from.Y) * share);

    private static PlanePoint Middle(PlanePoint from, PlanePoint to) => Lerp(from, to, 0.5);

    private static double Distance(PlanePoint from, PlanePoint to) => Math.Sqrt((to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y));

    private static double ShoelaceOf((PlanePoint From, PlanePoint To) edge) => (edge.From.X * edge.To.Y - edge.To.X * edge.From.Y) / 2;

    private enum EdgePlace { OnTheJoinedOutline, AlreadyAddedForAnEarlierOutline, BetweenTwoOutlines, InsideAnotherOutline }

    private readonly record struct Bounds(double West, double South, double East, double North)
    {
        public static Bounds Of(IEnumerable<PlanePoint> points) => points.Aggregate(
            new Bounds(double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity),
            (bounds, point) => new Bounds(
                Math.Min(bounds.West, point.X), Math.Min(bounds.South, point.Y), Math.Max(bounds.East, point.X), Math.Max(bounds.North, point.Y)));

        public bool Meets(Bounds other, double tolerance) =>
            West <= other.East + tolerance && other.West <= East + tolerance && South <= other.North + tolerance && other.South <= North + tolerance;

        public bool Hold(PlanePoint point) => West <= point.X && point.X <= East && South <= point.Y && point.Y <= North;
    }

    private sealed class Outline
    {
        public Outline(PlanePolygon polygon)
        {
            Edges = [.. EdgesOf(polygon.Outer, anticlockwise: true), .. polygon.Holes.SelectMany(hole => EdgesOf(hole, anticlockwise: false))];
            Bounds = Bounds.Of(Edges.Select(edge => edge.From));
        }

        public List<(PlanePoint From, PlanePoint To)> Edges { get; }

        public Bounds Bounds { get; }

        public bool Encloses(PlanePoint point)
        {
            if (!Bounds.Hold(point)) return false;
            var inside = false;
            foreach (var (from, to) in Edges)
                if ((from.Y > point.Y) != (to.Y > point.Y) && point.X < (to.X - from.X) * (point.Y - from.Y) / (to.Y - from.Y) + from.X)
                    inside = !inside;
            return inside;
        }

        private static IEnumerable<(PlanePoint From, PlanePoint To)> EdgesOf(IReadOnlyList<PlanePoint> ring, bool anticlockwise)
        {
            var edges = AlongTheRing(ring).ToList();
            return edges.Sum(ShoelaceOf) > 0 == anticlockwise ? edges : AlongTheRing([.. ring.Reverse()]);
        }

        private static IEnumerable<(PlanePoint From, PlanePoint To)> AlongTheRing(IReadOnlyList<PlanePoint> ring) =>
            ring.Select((corner, index) => (corner, ring[(index + 1) % ring.Count]));
    }
}
