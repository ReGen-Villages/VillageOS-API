using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using vos.Service.Phloem.Execution;

namespace vos.Service.Phloem.Services;

// Somebody who may read a run's record need not be allowed to read what a part proposes, so no text the engine stores holds one.
public static partial class SignedParts
{
    private const string Kind = "vos-part";
    private const string ProposedThings = "proposedThings";

    // How every header of a signed text begins once it is encoded, because it is a JSON object: {" becomes eyJ.
    private const string HeaderBegins = "eyJ";

    // In JSON text the letter before a header may end an escape: a quotation mark is written \u0022.
    [GeneratedRegex($@"(?:(?<![A-Za-z0-9_-])|(?<=\\u[0-9A-Fa-f]{{4}})){HeaderBegins}[A-Za-z0-9_-]*\.[A-Za-z0-9_-]*\.[A-Za-z0-9_-]*")]
    private static partial Regex SignedText();

    [return: NotNullIfNotNull(nameof(text))]
    public static string? LeftOutOf(string? text) =>
        text is null ? null : SignedText().Replace(text, found => IsOne(found.Value) ? "(a signed part)" : found.Value);

    public static JsonElement LeftOutOf(JsonElement value) =>
        HoldsOne(value) ? PayloadMapping.ToElement(Without(value)) : value;

    // True for a value read back from the model in which a part was left out.
    public static bool LacksOne(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => value.EnumerateArray().Any(LacksOne),
        JsonValueKind.Object => value.EnumerateObject().Any(member => member.NameEquals(ProposedThings) || LacksOne(member.Value)),
        _ => false,
    };

    private static bool HoldsOne(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => IsOne(value.GetString()!),
        JsonValueKind.Array => value.EnumerateArray().Any(HoldsOne),
        JsonValueKind.Object => value.EnumerateObject().Any(member => HoldsOne(member.Value)),
        _ => false,
    };

    private static JsonNode? Without(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String when IsOne(value.GetString()!) => HowMuch(value.GetString()!),
        JsonValueKind.Array => new JsonArray([.. value.EnumerateArray().Select(Without)]),
        JsonValueKind.Object => new JsonObject(value.EnumerateObject().Select(member => KeyValuePair.Create(member.Name, Without(member.Value)))),
        _ => JsonSerializer.SerializeToNode(value),
    };

    private static bool IsOne(string text) =>
        text.StartsWith(HeaderBegins, StringComparison.Ordinal)
        && text.Split('.') is [var header, _, _]
        && Decoded(header) is { ValueKind: JsonValueKind.Object } members
        && members.TryGetProperty("typ", out var kind) && kind.ValueKind == JsonValueKind.String && kind.ValueEquals(Kind);

    private static JsonObject HowMuch(string part)
    {
        var fragment = Member(Decoded(part.Split('.')[1]), "fragment");
        return new JsonObject
        {
            [ProposedThings] = CountOf(Member(fragment, "Things")),
            ["proposedRelationships"] = CountOf(Member(fragment, "Relationships")),
        };
    }

    private static int CountOf(JsonElement? list) => list is { ValueKind: JsonValueKind.Array } items ? items.GetArrayLength() : 0;

    private static JsonElement? Member(JsonElement? holder, string name)
    {
        if (holder is not { ValueKind: JsonValueKind.Object } members) return null;
        foreach (var member in members.EnumerateObject())
            if (string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase)) return member.Value;
        return null;
    }

    private static JsonElement? Decoded(string segment)
    {
        try
        {
            return JsonSerializer.Deserialize<JsonElement>(Base64Url.DecodeFromChars(segment));
        }
        catch (Exception unreadable) when (unreadable is FormatException or JsonException)
        {
            return null;
        }
    }
}
