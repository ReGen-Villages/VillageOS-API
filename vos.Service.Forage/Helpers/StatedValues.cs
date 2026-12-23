using System.Text.Json;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Forage.Helpers;

// The values one Thing states about itself, as parameters a source's address may name.
//
// Every value goes to every call the Thing addresses, and a source's address takes only the
// placeholders it names — the fetcher ignores a value no placeholder uses. So one set of values
// serves a source wanting coordinates, one wanting a division code, and one wanting neither, with
// no per-source arrangement here.
public static class StatedValues
{
    // What the Thing states, never what the `is` chain resolves. A site's coordinates are its own; a
    // value inherited from an archetype is a default for a kind of site, and calling a provider with a
    // default location would return a confident reading about somewhere else. A submitted site states
    // its coordinates as overrides, because the archetype declares those names, so reading own
    // properties alone addressed every submitted site with nothing at all.
    public static IReadOnlyDictionary<string, string> Of(SnapshotDocument snapshot, Guid thingId) =>
        snapshot.Things.FirstOrDefault(candidate => candidate.Id == thingId) is { } thing
            ? Of(thing)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyDictionary<string, string> Of(SnapshotThing thing)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, property) in thing.ValuesStated())
        {
            // A double-underscored name is the platform's own property, not a value about the Thing.
            if (name.StartsWith("__", StringComparison.Ordinal)) continue;
            if (AsText(property.Value) is { } text && !string.IsNullOrWhiteSpace(text))
                values[name] = text;
        }

        return values;
    }

    // A placeholder is filled with text, so a number arrives as the digits the source's own JSON
    // held rather than reformatted through this process's culture.
    private static string? AsText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
        _ => null,
    };
}
