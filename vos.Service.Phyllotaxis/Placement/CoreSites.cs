using vos.Service.Shared.Geometry;

namespace vos.Service.Phyllotaxis.Placement;

public sealed record ReservoirCell(Cell Cell, double RadiusMetres);

public sealed record CoreSite(
    Cell Cell,
    double Score,
    double HeightMetres,
    double MeanSlopePercent,
    double SteepShare,
    bool OnUnstableGround,
    bool InKeptClearGround,
    bool WhereAZoneForbidsHomes,
    bool Accessible,
    double FlowPath,
    double AboveReservoirMetres,
    double FromMiddleMetres)
{
    public bool IsClear => !OnUnstableGround && !InKeptClearGround && !WhereAZoneForbidsHomes;
}

public static class CoreSites
{
    public static CoreSite? Best(
        TerrainGrid grid,
        double builtRadiusMetres,
        double coreRadiusMetres,
        double siteRadiusMetres,
        ReservoirCell? reservoir,
        CoreAssumptions assumptions,
        Func<Point, bool>? aZoneForbidsHomesAt = null)
    {
        var forbidsHomes = Enumerable.Range(0, grid.CellCount)
            .Select(index => aZoneForbidsHomesAt is not null && grid.Inside[index] && aZoneForbidsHomesAt(grid.CentreOf(grid.CellAt(index)))).ToArray();
        var largestDrainage = grid.LargestDrainageInside();
        var builtCells = Math.Max(1, Rounding.HalfUp(builtRadiusMetres / grid.CellMetres));
        var coreCells = Math.Max(1, Rounding.HalfUp(coreRadiusMetres / grid.CellMetres));
        double? reservoirHeight = reservoir is { } held ? grid.HeightMetres[grid.IndexOf(held.Cell)] : null;

        CoreSite? best = null;
        for (var index = 0; index < grid.CellCount; index++)
        {
            if (!grid.Inside[index]) continue;
            var cell = grid.CellAt(index);
            var underIt = Under(grid, forbidsHomes, cell, builtCells, coreCells, largestDrainage, assumptions);
            if (underIt.InsideCount == 0) continue;

            var centre = grid.CentreOf(cell);
            var meanSlope = underIt.SlopeSum / underIt.InsideCount;
            var steepShare = (double)underIt.SteepCount / underIt.InsideCount;
            var fits = (double)underIt.InsideCount / underIt.CellCount;
            var fromMiddle = centre.DistanceTo(grid.Middle);
            var aboveReservoir = reservoirHeight is { } height ? grid.HeightMetres[index] - height : 0;
            var accessible = meanSlope <= assumptions.WalkingSlopePercent && steepShare <= assumptions.SteepGroundShare && underIt.AvoidedCount == 0;

            var flatness = 1 / (1 + meanSlope / assumptions.FlatnessSlopePercent);
            var offFlowPaths = 1 - assumptions.OnFlowPathPenalty * underIt.FlowPath;
            var aboveTheReservoir = aboveReservoir >= 0
                ? 1
                : Math.Max(assumptions.BelowReservoirLeastFactor, 1 + aboveReservoir / assumptions.BelowReservoirMetres);
            var nearTheMiddle = 1 - assumptions.FromMiddlePenalty * Math.Min(1, fromMiddle / Math.Max(1, siteRadiusMetres));
            var offTheReservoir = reservoir is { } onIt && centre.DistanceTo(grid.CentreOf(onIt.Cell)) < onIt.RadiusMetres + coreRadiusMetres
                ? assumptions.OnReservoirFactor
                : 1;
            var reachable = accessible ? 1 : assumptions.InaccessibleFactor / (1 + underIt.AvoidedCount);
            var score = flatness * offFlowPaths * aboveTheReservoir * nearTheMiddle * offTheReservoir * Math.Pow(fits, assumptions.FitExponent) * reachable;

            var isClear = underIt.AvoidedCount == 0;
            if (best is null || (isClear, score).CompareTo((best.IsClear, best.Score)) > 0)
                best = new CoreSite(
                    cell,
                    score,
                    grid.HeightMetres[index],
                    meanSlope,
                    steepShare,
                    OnUnstableGround: underIt.UnstableCount > 0,
                    InKeptClearGround: underIt.KeptClearCount > underIt.UnstableCount,
                    WhereAZoneForbidsHomes: underIt.ForbidsHomesCount > 0,
                    accessible,
                    underIt.FlowPath,
                    aboveReservoir,
                    fromMiddle);
        }

        return best;
    }

    private sealed record GroundUnder(int CellCount, int InsideCount, double SlopeSum, int SteepCount, int KeptClearCount, int UnstableCount, int ForbidsHomesCount, double FlowPath)
    {
        public int AvoidedCount => KeptClearCount + ForbidsHomesCount;
    }

    private static GroundUnder Under(
        TerrainGrid grid, IReadOnlyList<bool> forbidsHomes, Cell centre, int builtCells, int coreCells, double largestDrainage, CoreAssumptions assumptions)
    {
        int cells = 0, inside = 0, steep = 0, keptClear = 0, unstable = 0, withoutHomes = 0;
        double slopeSum = 0, flowPath = 0;

        for (var row = -builtCells; row <= builtCells; row++)
            for (var column = -builtCells; column <= builtCells; column++)
            {
                if (column * column + row * row > builtCells * builtCells) continue;
                cells++;
                var cell = new Cell(centre.Column + column, centre.Row + row);
                if (!grid.IsInside(cell)) continue;

                var index = grid.IndexOf(cell);
                inside++;
                slopeSum += grid.SlopePercent[index];
                if (grid.SlopePercent[index] > assumptions.RampSlopePercent) steep++;
                if (grid.Ground[index] != Ground.Buildable)
                {
                    keptClear++;
                    if (grid.Ground[index] == Ground.Unstable) unstable++;
                }
                else if (forbidsHomes[index]) withoutHomes++;

                if (column * column + row * row <= coreCells * coreCells)
                    flowPath = Math.Max(flowPath, TerrainGrid.DrainageShare(grid.DrainageCells[index], largestDrainage));
            }

        return new GroundUnder(cells, inside, slopeSum, steep, keptClear, unstable, withoutHomes, flowPath);
    }
}
