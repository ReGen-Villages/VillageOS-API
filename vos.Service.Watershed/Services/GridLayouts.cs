using vos.Service.Watershed.Terrain;

namespace vos.Service.Watershed.Services;

public static class GridLayouts
{
    public static StoredGrid GridOf(this HeightGridLayout layout, IReadOnlyList<double> values) => new(
        layout.OriginLatitude, layout.OriginLongitude, layout.CellSizeMetres, layout.LatitudeStepDegrees, layout.LongitudeStepDegrees,
        layout.Rows, layout.Columns, values);

    public static StoredGrid GridOf(this ProfileLine line, int rows, IReadOnlyList<double> values) => new(
        line.Points[0].Latitude, line.Points[0].Longitude, line.SpacingMetres, line.LatitudeStepDegrees, line.LongitudeStepDegrees,
        rows, line.Points.Count / rows, values);

    public static bool LaidOutAs(this StoredGrid grid, HeightGridLayout layout) => grid.LaidOutAs(layout.GridOf([]));

    public static bool LaidOutAs(this StoredGrid grid, ProfileLine line, int rows) => grid.LaidOutAs(line.GridOf(rows, []));
}
