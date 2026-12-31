namespace vos.Service.Phyllotaxis.Placement;

public static class StreetRoute
{
    private const double MetresBetweenSamples = 5;

    // Straight where the ground allows it, else the cheapest way over the cells of the terrain, where a metre on ground kept clear costs as much as several others.
    public static IReadOnlyList<Point>? Between(VillageGround ground, Point from, Point to, double keptClearCostFactor)
    {
        if (IsClear(ground, from, to)) return [from, to];
        return CheapestCells(ground, ground.Grid.NearestCell(from), ground.Grid.NearestCell(to), keptClearCostFactor) is { } cells
            ? Straightened(ground, [.. cells.Select(ground.Grid.CentreOf).Prepend(from).Append(to).Distinct()])
            : null;
    }

    private static bool IsClear(VillageGround ground, Point from, Point to)
    {
        var pieces = Math.Max(2, (int)Math.Ceiling(from.DistanceTo(to) / MetresBetweenSamples));
        return Enumerable.Range(1, pieces - 1).Select(piece => (double)piece / pieces)
            .All(share => ground.Allows(new Point(from.East + (to.East - from.East) * share, from.North + (to.North - from.North) * share)));
    }

    private static IReadOnlyList<Cell>? CheapestCells(VillageGround ground, Cell from, Cell to, double keptClearCostFactor)
    {
        var grid = ground.Grid;
        var cost = new Dictionary<Cell, double> { [from] = 0 };
        var cameFrom = new Dictionary<Cell, Cell>();
        var waiting = new PriorityQueue<Cell, double>([(from, 0)]);
        while (waiting.TryDequeue(out var cell, out var costSoFar))
        {
            if (cell == to) return Walked(cameFrom, from, to);
            if (costSoFar > cost[cell]) continue;
            foreach (var next in Round(cell))
            {
                var touched = new Cell[] { next, new(next.Column, cell.Row), new(cell.Column, next.Row) }.Where(other => other != cell).ToList();
                if (!touched.All(grid.IsInside)) continue;
                var metres = grid.CentreOf(cell).DistanceTo(grid.CentreOf(next));
                var costThere = costSoFar + metres * (touched.Any(other => ground.IsKeptClear(grid.CentreOf(other))) ? keptClearCostFactor : 1);
                if (cost.TryGetValue(next, out var known) && known <= costThere) continue;
                cost[next] = costThere;
                cameFrom[next] = cell;
                waiting.Enqueue(next, costThere);
            }
        }

        return null;
    }

    private static IEnumerable<Cell> Round(Cell cell) =>
        from column in new[] { -1, 0, 1 }
        from row in new[] { -1, 0, 1 }
        where column != 0 || row != 0
        select new Cell(cell.Column + column, cell.Row + row);

    private static IReadOnlyList<Cell> Walked(Dictionary<Cell, Cell> cameFrom, Cell from, Cell to)
    {
        List<Cell> cells = [to];
        while (cells[^1] != from) cells.Add(cameFrom[cells[^1]]);
        cells.Reverse();
        return cells;
    }

    private static IReadOnlyList<Point> Straightened(VillageGround ground, IReadOnlyList<Point> line)
    {
        List<Point> kept = [line[0]];
        for (var here = 0; here < line.Count - 1;)
        {
            var next = line.Count - 1;
            while (next > here + 1 && !IsClear(ground, line[here], line[next])) next--;
            kept.Add(line[next]);
            here = next;
        }

        return kept;
    }
}
