using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace vos.PlatformClient;

public static class ChangeReads
{
    public const int MostThings = 1000;

    public static readonly string TooManyThings = string.Create(
        CultureInfo.InvariantCulture, $"The platform lists changes for at most {MostThings:N0} Things in one request.");

    public static async Task<JsonElement> ListAsync(
        MyceliumClient mycelium, DateTime since, IEnumerable<Guid> things, IEnumerable<string> properties,
        IEnumerable<Guid> predicates, int? limit = null)
    {
        var question = new JsonObject
        {
            ["Things"] = Identifiers(things),
            ["Properties"] = new JsonArray([.. properties.Select(name => (JsonNode)name)]),
            ["Predicates"] = Identifiers(predicates),
            ["Since"] = Timestamps.InUniversalTime(since).ToString("O"),
        };
        if (limit is not null) question["Limit"] = limit;
        return await mycelium.ListChangesAsync(question);
    }

    public static async Task<IReadOnlyDictionary<Guid, string>> PredicatesNamedAsync(MyceliumClient mycelium, IEnumerable<string> names)
    {
        var predicates = new Dictionary<Guid, string>();
        foreach (var name in names)
        {
            var carrying = (await mycelium.GetThingByNameAsync(name)).Identifiers;
            if (carrying.Count == 0) throw new ArgumentException($"No predicate is named '{name}'.");
            foreach (var predicate in carrying) predicates[predicate] = name;
        }
        return predicates;
    }

    public static Task<IReadOnlyList<string>> PropertiesDeclaredByAsync(MyceliumClient mycelium, string kind) =>
        PropertiesDeclaredAsync(mycelium, "names", new JsonArray(kind));

    public static Task<IReadOnlyList<string>> PropertiesDeclaredForAsync(MyceliumClient mycelium, IEnumerable<Guid> things) =>
        PropertiesDeclaredAsync(mycelium, "ids", Identifiers(things));

    private static async Task<IReadOnlyList<string>> PropertiesDeclaredAsync(MyceliumClient mycelium, string selectedBy, JsonArray selected) =>
        (await mycelium.ReadSelectionAsync(new JsonObject
        {
            [selectedBy] = selected, ["includeIsAncestors"] = true, ["includeRelationships"] = false,
        })).GetProperty("snapshot").GetProperty("things").EnumerateArray()
            .Where(thing => thing.TryGetProperty("Properties", out var held) && held.ValueKind == JsonValueKind.Object)
            .SelectMany(thing => thing.GetProperty("Properties").EnumerateObject().Select(property => property.Name))
            .Distinct().ToList();

    private static JsonArray Identifiers(IEnumerable<Guid> things) => [.. things.Select(id => (JsonNode)id.ToString())];
}
