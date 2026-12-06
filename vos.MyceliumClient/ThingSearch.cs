using System.Text.Json;

namespace vos.PlatformClient;

public sealed record FoundThing(string Id, string Name, JsonElement? Properties = null);

// Matched counts every Thing that matched; Things holds as many of them as were asked for.
public sealed record FoundThings(IReadOnlyList<FoundThing> Things, int Matched)
{
    public bool MoreExist => Matched > Things.Count;
}

public static class ThingSearch
{
    // The platform matches the part of a name, so the client asks once and compares nothing itself. Null where
    // the platform answered something other than a list, or a capped list without saying how many matched.
    public static async Task<FoundThings?> ByPartOfANameAsync(
        MyceliumClient mycelium, string part, ThingListNarrowing? narrowing = null, int? atMost = null)
    {
        var listed = await mycelium.GetThingsWithCountAsync(
            (narrowing ?? new ThingListNarrowing()) with { NameContains = part, Limit = atMost });
        if (listed.Things.ValueKind != JsonValueKind.Array) return null;

        var things = listed.Things.EnumerateArray()
            .Select(thing => new FoundThing(
                Text(thing, "Id"), Text(thing, "Name"),
                thing.TryGetProperty("Properties", out var held) ? held : null))
            .ToList();
        if (atMost is null) return new FoundThings(things, things.Count);
        return listed.Matched is { } matched ? new FoundThings(things, matched) : null;
    }

    private static string Text(JsonElement thing, string field) => thing.GetProperty(field).GetString()!;
}
