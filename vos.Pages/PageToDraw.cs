using System.Text.Json;

namespace vos.Pages;

public sealed record PageToDraw(IReadOnlyList<string> Readings, DrawnFrom From);

// Ranges holds, by path, each answer to a read of a Thing's ranges, narrowed to the states the page asked for.
public sealed record DrawnFrom(JsonElement Things, JsonElement Relationships, IReadOnlyDictionary<string, string> Ranges);
