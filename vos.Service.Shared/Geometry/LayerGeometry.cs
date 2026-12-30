using System.Text.Json;

namespace vos.Service.Shared.Geometry;

public sealed record LocalFrame(Position Origin, double MetresPerDegreeOfLatitude, double MetresPerDegreeOfLongitude)
{
    public static LocalFrame Around(IReadOnlyList<Position> border)
    {
        var middle = new Position(border.Average(corner => corner.Latitude), border.Average(corner => corner.Longitude));
        return new(middle, EarthDistances.MetresPerDegreeOfLatitude, EarthDistances.MetresPerDegreeOfLongitudeAt(middle.Latitude));
    }

    // At the grid's own scale, because its steps were laid out at the middle latitude and not at its origin.
    public static LocalFrame Of(StoredGrid grid) => new(
        new Position(grid.OriginLatitude, grid.OriginLongitude),
        grid.CellSizeMetres / grid.LatitudeStepDegrees, grid.CellSizeMetres / grid.LongitudeStepDegrees);

    public PlanePoint At(Position position) => new(
        (position.Longitude - Origin.Longitude) * MetresPerDegreeOfLongitude,
        (position.Latitude - Origin.Latitude) * MetresPerDegreeOfLatitude);

    public Position PositionOf(PlanePoint point) => new(
        Origin.Latitude + point.Y / MetresPerDegreeOfLatitude,
        Origin.Longitude + point.X / MetresPerDegreeOfLongitude);
}

public sealed record LayerGeometry(PlaneShape? Shape, IReadOnlyList<PlaneLine> Lines)
{
    public static LayerGeometry? Read(JsonElement stated, LocalFrame frame)
    {
        List<PlanePolygon> polygons = [];
        List<PlaneLine> lines = [];
        try
        {
            var geometry = stated.ValueKind == JsonValueKind.String ? JsonDocument.Parse(stated.GetString()!).RootElement : stated;
            if (!Add(geometry)) return null;
            return new LayerGeometry(polygons.Count > 0 ? new PlaneShape(polygons) : null, lines);

            PlanePoint[] Points(JsonElement positions) =>
                [.. positions.EnumerateArray().Select(position => frame.At(new Position(position[1].GetDouble(), position[0].GetDouble())))];
            PlanePoint[] Ring(JsonElement positions)
            {
                var corners = Points(positions);
                return corners.Length > 1 && corners[0] == corners[^1] ? corners[..^1] : corners;
            }
            bool AddPolygon(JsonElement rings)
            {
                var corners = rings.EnumerateArray().Select(Ring).ToList();
                if (corners.Count == 0 || corners.Any(ring => ring.Length < 3)) return false;
                polygons.Add(new PlanePolygon(corners[0], [.. corners.Skip(1)]));
                return true;
            }
            bool AddLine(JsonElement positions)
            {
                var points = Points(positions);
                if (points.Length < 2) return false;
                lines.Add(new PlaneLine(points));
                return true;
            }
            bool AddEach(JsonElement parts, Func<JsonElement, bool> add) => parts.GetArrayLength() > 0 && parts.EnumerateArray().All(add);
            bool Add(JsonElement part) => part.GetProperty("type").GetString() switch
            {
                "Polygon" => AddPolygon(part.GetProperty("coordinates")),
                "MultiPolygon" => AddEach(part.GetProperty("coordinates"), AddPolygon),
                "LineString" => AddLine(part.GetProperty("coordinates")),
                "MultiLineString" => AddEach(part.GetProperty("coordinates"), AddLine),
                "GeometryCollection" => AddEach(part.GetProperty("geometries"), Add),
                _ => false,
            };
        }
        catch (Exception unreadable) when (unreadable is JsonException or InvalidOperationException or IndexOutOfRangeException or FormatException or KeyNotFoundException)
        {
            return null;
        }
    }
}
