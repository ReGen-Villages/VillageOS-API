using vos.Service.Shared.Subscriptions;

namespace vos.Service.Shared.Geometry;

// The site's stored heights, and the ground the storm of 1 in 100 years covers when all of the site is built over.
public sealed class SiteSurface
{
    private readonly StoredGrid _heights;
    private readonly StoredGrid? _runoffClasses;
    private readonly StoredGrid? _waterDepths;
    private readonly IReadOnlySet<double> _runoffCodesOfWater;
    private readonly double _waterDeeperThanMetres;

    private SiteSurface(SnapshotThing site, StoredGrid heights, IReadOnlySet<double> runoffCodesOfWater, double waterDeeperThanMetres)
    {
        _heights = heights;
        _runoffClasses = OnTheSameCells("runoffClassOneInHundredBuiltOverGrid");
        _waterDepths = OnTheSameCells("standingWaterOneInHundredBuiltOverGrid");
        (_runoffCodesOfWater, _waterDeeperThanMetres) = (runoffCodesOfWater, waterDeeperThanMetres);
        Frame = LocalFrame.Of(heights);

        StoredGrid? OnTheSameCells(string property) => StoredGrid.Read(site, property) is { } grid && grid.LaidOutAs(heights) ? grid : null;
    }

    public LocalFrame Frame { get; }

    public bool KnowsTheStorm => _runoffClasses is not null && _waterDepths is not null;

    // Null where the site holds no heights.
    public static SiteSurface? Of(SnapshotThing? site, IReadOnlySet<double> runoffCodesOfWater, double waterDeeperThanMetres) =>
        site is not null && StoredGrid.Read(site, "terrainHeightGrid") is { CellSizeMetres: > 0, Rows: > 0, Columns: > 0 } heights && heights.LaidOutAs(heights)
            ? new(site, heights, runoffCodesOfWater, waterDeeperThanMetres)
            : null;

    public bool IsUnderWater(PlanePoint point) =>
        CellAt((int)Math.Round(point.X / _heights.CellSizeMetres), (int)Math.Round(point.Y / _heights.CellSizeMetres)) is { } cell
        && (_runoffClasses is not null && _runoffCodesOfWater.Contains(_runoffClasses.Values[cell])
            || _waterDepths is not null && _waterDepths.Values[cell] > _waterDeeperThanMetres);

    // Between the four grid points round it, and null where one of them that counts holds no height.
    public double? HeightAt(PlanePoint point)
    {
        var (column, row) = (point.X / _heights.CellSizeMetres, point.Y / _heights.CellSizeMetres);
        var (west, south) = (Math.Floor(column), Math.Floor(row));
        var (eastShare, northShare) = (column - west, row - south);
        var height = 0d;
        foreach (var (east, north, share) in new[]
                 {
                     (0, 0, (1 - eastShare) * (1 - northShare)), (1, 0, eastShare * (1 - northShare)),
                     (0, 1, (1 - eastShare) * northShare), (1, 1, eastShare * northShare),
                 })
        {
            if (share == 0) continue;
            if (CellAt((int)west + east, (int)south + north) is not { } cell || !double.IsFinite(_heights.Values[cell])) return null;
            height += share * _heights.Values[cell];
        }

        return height;
    }

    private int? CellAt(int column, int row) =>
        column >= 0 && column < _heights.Columns && row >= 0 && row < _heights.Rows ? row * _heights.Columns + column : null;
}
