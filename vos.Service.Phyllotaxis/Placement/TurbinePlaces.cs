namespace vos.Service.Phyllotaxis.Placement;

public sealed record KeepClear(Point Centre, double RadiusMetres);

public sealed record DrawnGround(
    IReadOnlyList<GroundRectangle> HomePlots, double FromHomesMetres,
    IReadOnlyList<GroundRectangle> Workplaces, double FromWorkplacesMetres,
    IReadOnlyList<GroundRectangle> PlotsAndStreets)
{
    public bool LeavesRoomAt(Point point) =>
        !HomePlots.Any(plot => plot.IsNearerThan(FromHomesMetres, point))
        && !Workplaces.Any(plot => plot.IsNearerThan(FromWorkplacesMetres, point))
        && !PlotsAndStreets.Any(piece => piece.Holds(point));
}

public sealed record TurbinePlace(Cell Cell, Point Centre, double HeightMetres);

public static class TurbinePlaces
{
    public static double SpacingMetres(double rotorDiameterMetres, TurbineAssumptions assumptions) =>
        Math.Max(assumptions.SmallestSpacingMetres, assumptions.SpacingRotorDiameters * rotorDiameterMetres);

    public static IReadOnlyList<KeepClear> AroundVillageAndReservoirs(
        TerrainGrid grid,
        Cell? village,
        double builtRadiusMetres,
        IReadOnlyList<ReservoirPlace> reservoirs,
        ClearanceAssumptions assumptions)
    {
        KeepClear[] aroundVillage = village is { } core
            ? [new KeepClear(grid.CentreOf(core), builtRadiusMetres + assumptions.ClearOfVillageMetres)]
            : [];
        return aroundVillage
            .Concat(reservoirs.Select(reservoir => new KeepClear(grid.CentreOf(reservoir.Cell), reservoir.RadiusMetres + assumptions.ClearOfReservoirMetres)))
            .ToList();
    }

    public static IReadOnlyList<TurbinePlace> Pick(
        TerrainGrid grid,
        Border border,
        double spacingMetres,
        IReadOnlyList<KeepClear> keepClear,
        DrawnGround drawn,
        TurbineAssumptions assumptions,
        Func<Point, bool>? isAllowedAt = null)
    {
        var picked = new List<TurbinePlace>();
        var highestFirst = Enumerable.Range(0, grid.CellCount)
            .Where(index => grid.Inside[index] && grid.Ground[index] == Ground.Buildable && grid.SlopePercent[index] < assumptions.SteepestSlopePercent)
            .OrderByDescending(index => grid.HeightMetres[index]);

        foreach (var index in highestFirst)
        {
            var cell = grid.CellAt(index);
            var centre = grid.CentreOf(cell);
            if (keepClear.Any(circle => circle.Centre.DistanceTo(centre) < circle.RadiusMetres)) continue;
            if (picked.All(other => other.Centre.DistanceTo(centre) >= spacingMetres)
                && border.HoldsCircle(centre, assumptions.ClearOfParcelEdgeMetres)
                && isAllowedAt?.Invoke(centre) != false
                && drawn.LeavesRoomAt(centre))
                picked.Add(new TurbinePlace(cell, centre, grid.HeightMetres[index]));
        }

        return picked;
    }
}
