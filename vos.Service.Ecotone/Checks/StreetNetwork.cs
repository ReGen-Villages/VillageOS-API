using vos.Service.Shared.Geometry;

namespace vos.Service.Ecotone.Checks;

public readonly record struct StreetPiece(int From, int To, double LengthMetres)
{
    public int OtherEnd(int node) => node == From ? To : From;
}

public readonly record struct PlaceInTheNetwork(int Node, double MetresFromTheStreet);

public sealed record Ways(IReadOnlyList<double> Costs, IReadOnlyList<int?> LastPieces)
{
    public bool Reach(int node) => double.IsFinite(Costs[node]);
}

public sealed class StreetNetwork
{
    private const double LongestPieceMetres = 25;
    private const double SamePointWithinMetres = 0.5;
    private const double LeastJoiningReachMetres = 1.5;
    private const double JoiningReachBeyondTheEdgeMetres = 1;

    private readonly List<PlanePoint> _nodes = [];
    private readonly List<StreetPiece> _pieces = [];
    private readonly List<List<int>> _piecesAt = [];
    private readonly Dictionary<(long, long), List<int>> _nodesInSquare = [];

    private StreetNetwork()
    {
    }

    public IReadOnlyList<PlanePoint> Nodes => _nodes;

    public IReadOnlyList<StreetPiece> Pieces => _pieces;

    public IReadOnlyList<PlaceInTheNetwork?> Places { get; private set; } = [];

    public IReadOnlyList<int> PiecesAt(int node) => _piecesAt[node];

    // Every place becomes a node at the nearest point of the nearest street, so a way to it is measured to its own front.
    public static StreetNetwork Of(IReadOnlyList<Street> streets, IReadOnlyList<(PlanePoint Point, double FarthestFromAStreetMetres)> places)
    {
        var lines = streets.Select(street => new StreetLine(street)).Where(line => line.LengthMetres > 0).ToList();
        var cuts = lines.Select(line => new List<double>(line.MetresAlongAtCorners)).ToList();
        List<(PlanePoint From, PlanePoint To)> links = [];
        for (var one = 0; one < lines.Count; one++)
            for (var other = one + 1; other < lines.Count; other++)
                Join(lines[one], cuts[one], lines[other], cuts[other], links);

        var placed = places.Select(place => PlaceOn(lines, cuts, place.Point, place.FarthestFromAStreetMetres)).ToList();

        var network = new StreetNetwork();
        for (var line = 0; line < lines.Count; line++) network.AddLine(lines[line], cuts[line]);
        foreach (var (from, to) in links) network.AddPiece(from, to, StreetLine.Distance(from, to));
        network.Places = [.. placed.Select(place => place is { } on ? new PlaceInTheNetwork(network.NodeAt(on.Point), on.MetresAway) : (PlaceInTheNetwork?)null)];
        return network;
    }

    public PlanePoint MiddleOf(StreetPiece piece) =>
        new((_nodes[piece.From].X + _nodes[piece.To].X) / 2, (_nodes[piece.From].Y + _nodes[piece.To].Y) / 2);

    // A piece whose cost is infinite is closed.
    public Ways CheapestWaysFrom(IEnumerable<int> starts, Func<int, double> costOfPiece)
    {
        var costs = Enumerable.Repeat(double.PositiveInfinity, _nodes.Count).ToArray();
        var lastPieces = new int?[_nodes.Count];
        var waiting = new PriorityQueue<int, double>();
        foreach (var start in starts)
        {
            costs[start] = 0;
            waiting.Enqueue(start, 0);
        }

        while (waiting.TryDequeue(out var node, out var cost))
        {
            if (cost > costs[node]) continue;
            foreach (var piece in _piecesAt[node])
            {
                var next = _pieces[piece].OtherEnd(node);
                var costThere = cost + costOfPiece(piece);
                if (costThere >= costs[next]) continue;
                costs[next] = costThere;
                lastPieces[next] = piece;
                waiting.Enqueue(next, costThere);
            }
        }

        return new(costs, lastPieces);
    }

    // The layout may end a street at the edge of the one it meets, so an end within that street's half width is joined to its middle line.
    private static void Join(StreetLine one, List<double> cutsOfOne, StreetLine other, List<double> cutsOfOther, List<(PlanePoint, PlanePoint)> links)
    {
        var meetings = one.CrossingsWith(other).ToList();
        foreach (var end in new[] { 0, one.LengthMetres })
            if (EndMeets(one, end, other, meetings.Select(meeting => meeting.MetresAlong)) is { } place)
            {
                meetings.Add((end, place.MetresAlong));
                links.Add((one.PointAt(end), place.Point));
            }
        foreach (var end in new[] { 0, other.LengthMetres })
            if (EndMeets(other, end, one, meetings.Select(meeting => meeting.MetresAlongOther)) is { } place)
            {
                meetings.Add((place.MetresAlong, end));
                links.Add((other.PointAt(end), place.Point));
            }

        cutsOfOne.AddRange(meetings.Select(meeting => meeting.MetresAlong));
        cutsOfOther.AddRange(meetings.Select(meeting => meeting.MetresAlongOther));
    }

    private static PlaceOnALine? EndMeets(StreetLine line, double end, StreetLine other, IEnumerable<double> alreadyMetAt)
    {
        var reach = Math.Max(LeastJoiningReachMetres, other.WidthMetres / 2 + JoiningReachBeyondTheEdgeMetres);
        if (alreadyMetAt.Any(metres => Math.Abs(metres - end) <= reach)) return null;
        var nearest = other.NearestTo(line.PointAt(end));
        return nearest.MetresAway <= reach ? nearest : null;
    }

    private static PlaceOnALine? PlaceOn(List<StreetLine> lines, List<List<double>> cuts, PlanePoint point, double farthestMetres)
    {
        if (lines.Count == 0) return null;
        var (place, nearestLine) = lines.Select((line, index) => (Place: line.NearestTo(point), Index: index)).MinBy(found => found.Place.MetresAway);
        if (place.MetresAway > farthestMetres) return null;
        cuts[nearestLine].Add(place.MetresAlong);
        return place;
    }

    private void AddLine(StreetLine line, List<double> cuts)
    {
        cuts.Sort();
        for (var cut = 1; cut < cuts.Count; cut++)
        {
            var (start, length) = (cuts[cut - 1], cuts[cut] - cuts[cut - 1]);
            var count = Math.Max(1, (int)Math.Ceiling(length / LongestPieceMetres));
            for (var piece = 0; piece < count; piece++)
                AddPiece(line.PointAt(start + length * piece / count), line.PointAt(start + length * (piece + 1) / count), length / count);
        }
    }

    private void AddPiece(PlanePoint start, PlanePoint end, double lengthMetres)
    {
        var (from, to) = (NodeAt(start), NodeAt(end));
        if (from == to) return;
        _piecesAt[from].Add(_pieces.Count);
        _piecesAt[to].Add(_pieces.Count);
        _pieces.Add(new(from, to, lengthMetres));
    }

    private int NodeAt(PlanePoint point)
    {
        var (column, row) = ((long)Math.Floor(point.X / SamePointWithinMetres), (long)Math.Floor(point.Y / SamePointWithinMetres));
        for (var nextColumn = column - 1; nextColumn <= column + 1; nextColumn++)
            for (var nextRow = row - 1; nextRow <= row + 1; nextRow++)
                if (_nodesInSquare.TryGetValue((nextColumn, nextRow), out var near))
                    foreach (var node in near)
                        if (StreetLine.Distance(_nodes[node], point) <= SamePointWithinMetres)
                            return node;

        if (!_nodesInSquare.TryGetValue((column, row), out var inSquare)) _nodesInSquare[(column, row)] = inSquare = [];
        inSquare.Add(_nodes.Count);
        _nodes.Add(point);
        _piecesAt.Add([]);
        return _nodes.Count - 1;
    }
}
