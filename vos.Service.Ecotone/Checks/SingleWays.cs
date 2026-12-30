namespace vos.Service.Ecotone.Checks;

// What a village loses when one piece of street is blocked, seen from outside: all entrances count as joined to each other there.
public sealed class SingleWays
{
    private readonly StreetNetwork _network;
    private readonly IReadOnlyList<int> _homesAt;
    private readonly List<int> _order = [];
    private readonly int[] _parent;
    private readonly int[] _depth;
    private readonly int[] _pieceAbove;
    private readonly int[] _topOfTheLoop;
    private readonly int _outside;

    private SingleWays(StreetNetwork network, IReadOnlyCollection<int> entrances, IReadOnlyList<int> homesAt, double longestShortDeadEndMetres)
    {
        _network = network;
        _homesAt = homesAt;
        _outside = network.Nodes.Count;
        _parent = Enumerable.Repeat(-1, _outside + 1).ToArray();
        _depth = new int[_outside + 1];
        _pieceAbove = Enumerable.Repeat(-1, _outside + 1).ToArray();
        _topOfTheLoop = Enumerable.Range(0, _outside + 1).ToArray();
        Walk(entrances);
        CloseLoops();
        Measure(longestShortDeadEndMetres);
    }

    // Without the homes in a short dead end, which are counted apart.
    public int HomesBehindOnePiece { get; private set; }

    public int HomesInAShortDeadEnd { get; private set; }

    // From the last place with two ways out to the farthest home on it.
    public double LongestDeadEndMetres { get; private set; }

    public static SingleWays Of(
        StreetNetwork network, IReadOnlyCollection<int> entrances, IReadOnlyList<int> homesAt, double longestShortDeadEndMetres) =>
        new(network, entrances, homesAt, longestShortDeadEndMetres);

    private void Walk(IReadOnlyCollection<int> entrances)
    {
        foreach (var entrance in entrances) Reach(entrance, _outside, -1);
        for (var next = 0; next < _order.Count; next++)
            foreach (var piece in _network.PiecesAt(_order[next]))
                Reach(_network.Pieces[piece].OtherEnd(_order[next]), _order[next], piece);
    }

    private void Reach(int node, int from, int piece)
    {
        if (_parent[node] >= 0) return;
        _parent[node] = from;
        _depth[node] = _depth[from] + 1;
        _pieceAbove[node] = piece;
        _order.Add(node);
    }

    private void CloseLoops()
    {
        for (var piece = 0; piece < _network.Pieces.Count; piece++)
        {
            var (from, to, _) = _network.Pieces[piece];
            if (_parent[from] >= 0 && _pieceAbove[from] != piece && _pieceAbove[to] != piece) CloseLoop(from, to);
        }
    }

    private void CloseLoop(int one, int other)
    {
        (one, other) = (TopOf(one), TopOf(other));
        while (one != other)
        {
            if (_depth[one] < _depth[other]) (one, other) = (other, one);
            _topOfTheLoop[one] = _parent[one];
            one = TopOf(one);
        }
    }

    private int TopOf(int node)
    {
        while (_topOfTheLoop[node] != node)
        {
            _topOfTheLoop[node] = _topOfTheLoop[_topOfTheLoop[node]];
            node = _topOfTheLoop[node];
        }

        return node;
    }

    private bool HasOneWayIn(int node) => _parent[node] != _outside && _topOfTheLoop[node] == node;

    private void Measure(double longestShortDeadEndMetres)
    {
        var homesFrom = new int[_outside + 1];
        var metresToTheLastHome = new double[_outside + 1];
        var holdsALoop = new bool[_outside + 1];
        foreach (var node in Enumerable.Reverse(_order))
        {
            homesFrom[node] += _homesAt[node];
            var parent = _parent[node];
            homesFrom[parent] += homesFrom[node];
            holdsALoop[parent] |= holdsALoop[node] || (parent != _outside && !HasOneWayIn(node));
            if (!HasOneWayIn(node) || holdsALoop[node] || homesFrom[node] == 0) continue;

            var metres = _network.Pieces[_pieceAbove[node]].LengthMetres + metresToTheLastHome[node];
            metresToTheLastHome[parent] = Math.Max(metresToTheLastHome[parent], metres);
            LongestDeadEndMetres = Math.Max(LongestDeadEndMetres, metres);
        }

        // A piece with every home behind it is the road in, which the dependence on an entrance already counts.
        var isBehindOnePiece = new bool[_outside + 1];
        var deadEndMetres = new double[_outside + 1];
        foreach (var node in _order)
        {
            isBehindOnePiece[node] = isBehindOnePiece[_parent[node]] || (HasOneWayIn(node) && homesFrom[node] < homesFrom[_outside]);
            if (HasOneWayIn(node) && !holdsALoop[node])
                deadEndMetres[node] = deadEndMetres[_parent[node]] > 0
                    ? deadEndMetres[_parent[node]]
                    : _network.Pieces[_pieceAbove[node]].LengthMetres + metresToTheLastHome[node];
            if (!isBehindOnePiece[node]) continue;

            if (deadEndMetres[node] > 0 && deadEndMetres[node] <= longestShortDeadEndMetres) HomesInAShortDeadEnd += _homesAt[node];
            else HomesBehindOnePiece += _homesAt[node];
        }
    }
}
