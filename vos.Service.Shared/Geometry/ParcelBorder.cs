using System.Text.Json;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Shared.Geometry;

public static class ParcelBorder
{
    public const string Property = "boundary";

    public static IReadOnlyList<Position>? Read(SnapshotThing parcel)
    {
        if (parcel.StatedValue(Property) is not { } stated) return null;
        try
        {
            var polygon = stated.Value.ValueKind == JsonValueKind.String ? JsonDocument.Parse(stated.Value.GetString()!).RootElement : stated.Value;
            if (!polygon.TryGetProperty("type", out var type) || type.GetString() != "Polygon"
                || !polygon.TryGetProperty("coordinates", out var rings) || rings.ValueKind != JsonValueKind.Array || rings.GetArrayLength() == 0)
                return null;
            var corners = rings[0].EnumerateArray().Select(position => new Position(position[1].GetDouble(), position[0].GetDouble())).ToList();
            if (corners.Count > 1 && corners[0] == corners[^1]) corners.RemoveAt(corners.Count - 1);
            return corners.Count >= 3 ? corners : null;
        }
        catch (Exception unreadable) when (unreadable is JsonException or InvalidOperationException or IndexOutOfRangeException)
        {
            return null;
        }
    }
}
