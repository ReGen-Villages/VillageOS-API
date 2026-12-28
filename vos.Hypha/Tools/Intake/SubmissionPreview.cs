using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using vos.Service.Shared.Geometry;

namespace vos.Hypha.Tools.Intake;

public static class SubmissionPreview
{
    private const string EachCornerNeeds =
        "Each corner of parcel.boundary needs a latitude and a longitude, as numbers. Nothing was sent.";

    private static readonly JsonSerializerOptions ReadableByAPerson =
        new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record Corner(double? Latitude, double? Longitude);

    public static string Of(Dictionary<string, JsonElement> form, IReadOnlyList<JsonElement> ticked, string? areaMethod)
    {
        var lands = ticked.Count == 0
            ? [MeasuredFrom(form, areaMethod)]
            : ticked.Where(site => !site.GetProperty("sent").GetBoolean()).Select(Described).ToList();
        if (lands.Count == 0) throw new McpException("Every site the person ticked was sent already.");

        return $"This sends {(lands.Count == 1 ? "one submission" : $"{lands.Count} submissions")} for review:\n"
            + string.Join("\n", lands) + "\nThe form says:\n" + WithoutItsCorners(form).ToJsonString(ReadableByAPerson);
    }

    private static string Described(JsonElement site)
    {
        var part = site.GetProperty("part") is { ValueKind: JsonValueKind.Number } number ? $", part {number.GetInt32()}" : "";
        var name = site.GetProperty("name").GetString() is { } given ? QuotedText.Of(given) : "a site the file does not name";
        return Line(name + part,
            site.GetProperty("hectares").GetDouble(), site.GetProperty("corners").GetInt32());
    }

    private static string MeasuredFrom(Dictionary<string, JsonElement> form, string? areaMethod)
    {
        var corners = CornersIn(form);
        if (corners.Count == 0)
            throw new McpException(
                "There is no boundary to send: the form gives none, and the person ticked no site on the page. Nothing was sent.");

        var method = AreaMethods.Implemented.FirstOrDefault(implemented => implemented.Role.Word == areaMethod);
        if (method.Role is null)
            throw new McpException("The model measures land in a way this program does not know, so the area cannot be shown. Nothing was sent.");

        return Line("The boundary the form gives",
            BorderArea.Hectares(corners, method.Method), corners.Count);
    }

    private static string Line(string land, double hectares, int corners) =>
        $"- {land}: {hectares.ToString("0.##", CultureInfo.InvariantCulture)} hectares, {corners} corners";

    private static List<(double Latitude, double Longitude)> CornersIn(Dictionary<string, JsonElement> form)
    {
        if (Parcel(form) is not { ValueKind: JsonValueKind.Object } parcel
            || parcel.EnumerateObject().LastOrDefault(field => IsTheBoundary(field.Name)).Value is not { ValueKind: JsonValueKind.Array } boundary)
            return [];

        List<Corner?> given;
        try
        {
            given = boundary.Deserialize<List<Corner?>>(JsonSerializerOptions.Web)!;
        }
        catch (JsonException)
        {
            throw new McpException(EachCornerNeeds);
        }

        var corners = given
            .Select(corner => corner is { Latitude: { } latitude, Longitude: { } longitude }
                ? (latitude, longitude)
                : throw new McpException(EachCornerNeeds))
            .ToList();
        if (corners.Count > 1 && corners[0] == corners[^1]) corners.RemoveAt(corners.Count - 1);
        return corners;
    }

    private static JsonObject WithoutItsCorners(Dictionary<string, JsonElement> form)
    {
        var shown = JsonSerializer.SerializeToNode(form)!.AsObject();
        foreach (var parcel in shown.Where(field => IsNamed(field.Key, "parcel")).Select(field => field.Value).OfType<JsonObject>().ToList())
            foreach (var boundary in parcel.Select(field => field.Key).Where(IsTheBoundary).ToList())
                parcel.Remove(boundary);
        return shown;
    }

    private static JsonElement? Parcel(Dictionary<string, JsonElement> form) =>
        form.Where(field => IsNamed(field.Key, "parcel")).Select(field => (JsonElement?)field.Value).LastOrDefault();

    private static bool IsTheBoundary(string field) => IsNamed(field, "boundary");

    // The intake service reads a field's name in either case and takes the last of two, so the area shown is of the one it reads.
    private static bool IsNamed(string field, string name) => string.Equals(field, name, StringComparison.OrdinalIgnoreCase);
}
