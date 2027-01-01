using vos.Service.Shared.Subscriptions;

namespace vos.Service.Shared.Geometry;

// The site's stored heights, and the ground a storm covers.
public sealed class SiteSurface
{
    private readonly StoredGrid _heights;
    private readonly StormWater _storm;

    private SiteSurface(StoredGrid heights, StormWater storm) => (_heights, _storm, Frame) = (heights, storm, LocalFrame.Of(heights));

    public LocalFrame Frame { get; }

    public bool KnowsTheStorm => _storm.KnowsWhereWaterFlows && _storm.KnowsWhereWaterStands;

    // Null where the site holds no heights.
    public static SiteSurface? Of(SnapshotThing? site, IReadOnlySet<double> runoffCodesOfWater, double waterDeeperThanMetres) =>
        site is not null && StoredGrid.HeightsOf(site) is { } heights
            ? new(heights, new StormWater(site, heights, runoffCodesOfWater, waterDeeperThanMetres))
            : null;

    public bool IsUnderWater(PlanePoint point) =>
        CellAt(Rounding.HalfUp(point.X / _heights.CellSizeMetres), Rounding.HalfUp(point.Y / _heights.CellSizeMetres)) is { } cell && _storm.Covers(cell);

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
