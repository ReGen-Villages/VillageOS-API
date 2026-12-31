using System.Text.Json;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Shared.Geometry;

public sealed record StoredGrid(
    double OriginLatitude, double OriginLongitude, double CellSizeMetres, double LatitudeStepDegrees, double LongitudeStepDegrees,
    int Rows, int Columns, IReadOnlyList<double> Values)
{
    private const double SamePosition = 1e-12;
    private const double SameLength = 1e-9;

    public static StoredGrid? Read(SnapshotThing thing, string property)
    {
        if (thing.StatedValue(property) is not { Value: { ValueKind: JsonValueKind.Object } held }) return null;
        try
        {
            return new StoredGrid(
                held.GetProperty("originLatitude").GetDouble(), held.GetProperty("originLongitude").GetDouble(),
                held.GetProperty("cellSizeMetres").GetDouble(), held.GetProperty("latitudeStepDegrees").GetDouble(),
                held.GetProperty("longitudeStepDegrees").GetDouble(), held.GetProperty("rows").GetInt32(), held.GetProperty("columns").GetInt32(),
                [.. held.GetProperty("values").EnumerateArray().Select(value => value.ValueKind == JsonValueKind.Number ? value.GetDouble() : double.NaN)]);
        }
        catch (Exception unreadable) when (unreadable is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    public static StoredGrid? HeightsOf(SnapshotThing site) =>
        Read(site, "terrainHeightGrid") is { CellSizeMetres: > 0, Rows: > 0, Columns: > 0 } heights && heights.LaidOutAs(heights) ? heights : null;

    public StoredGrid? OnTheSameCells(SnapshotThing thing, string property) => Read(thing, property) is { } grid && grid.LaidOutAs(this) ? grid : null;

    public bool LaidOutAs(StoredGrid other) =>
        Rows == other.Rows && Columns == other.Columns && Values.Count == other.Rows * other.Columns
        && Math.Abs(OriginLatitude - other.OriginLatitude) < SamePosition && Math.Abs(OriginLongitude - other.OriginLongitude) < SamePosition
        && Math.Abs(LatitudeStepDegrees - other.LatitudeStepDegrees) < SamePosition
        && Math.Abs(LongitudeStepDegrees - other.LongitudeStepDegrees) < SamePosition
        && Math.Abs(CellSizeMetres - other.CellSizeMetres) < SameLength;

    // The model keeps a grid's values at single precision, so they are written as the value it will hold.
    public object Written() => new
    {
        originLatitude = OriginLatitude, originLongitude = OriginLongitude, cellSizeMetres = CellSizeMetres,
        latitudeStepDegrees = LatitudeStepDegrees, longitudeStepDegrees = LongitudeStepDegrees, rows = Rows, columns = Columns,
        values = Values.Select(value => double.IsNaN(value) ? (double?)null : (double)(float)value).ToArray(),
    };
}
