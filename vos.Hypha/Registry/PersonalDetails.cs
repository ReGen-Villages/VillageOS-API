using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using vos.Hypha.Tools;
using vos.PlatformClient;

namespace vos.Hypha.Registry;

public sealed record PersonalDetails(string? KindName, IReadOnlySet<Guid> Things)
{
    // The version 5 identifier of the word personalDetail, so every model declares the same role Thing.
    public static readonly Guid Role = new("2e154d0e-6477-5e2b-9d61-faf40f7d39d1");

    public const string Withheld = "a personal detail, withheld";

    public const string Refusal = "This Thing is a personal detail, which is withheld from chat applications.";

    public const string RelationshipRefusal = "This relationship touches a personal detail, which is withheld from chat applications.";

    internal static readonly PersonalDetails None = new(null, new HashSet<Guid>());

    public static async Task<PersonalDetails> OfAsync(MyceliumClient mycelium)
    {
        if (await mycelium.GetThingBoundByAsync(Role) is not { } bound) return None;

        var kind = bound.GetProperty("Id").GetGuid();
        var selection = (await mycelium.ReadSelectionAsync(new JsonObject
        {
            ["ids"] = new JsonArray(kind.ToString()),
            ["names"] = new JsonArray("is"),
            ["includeIsAncestors"] = false,
            ["relationships"] = new JsonArray(new JsonObject { ["predicate"] = "is", ["direction"] = RelationshipDirection.Incoming }),
        })).GetProperty("snapshot");
        var isPredicates = selection.GetProperty("things").EnumerateArray()
            .Where(thing => thing.GetProperty("Name").GetString() == "is")
            .Select(thing => thing.GetProperty("Id").GetGuid())
            .ToHashSet();
        var members = selection.GetProperty("relationships").EnumerateArray()
            .Where(each => isPredicates.Contains(each.GetProperty("PredicateId").GetGuid()) && each.GetProperty("TargetId").GetGuid() == kind)
            .Select(each => each.GetProperty("SubjectId").GetGuid());
        return new PersonalDetails(bound.GetProperty("Name").GetString(), members.Append(kind).ToHashSet());
    }

    public bool MarksAny => Things.Count > 0;

    public bool Holds(Guid thing) => Things.Contains(thing);

    public bool Holds(string thing) => Guid.TryParse(thing, out var id) && Things.Contains(id);

    public bool Touches(JsonElement relationship) => EndHeld(relationship, "SubjectId") || EndHeld(relationship, "TargetId");

    private bool EndHeld(JsonElement relationship, string end) =>
        relationship.TryGetProperty(end, out var id) && id.ValueKind == JsonValueKind.String && id.TryGetGuid(out var thing) && Holds(thing);

    // A Thing asked for by name is refused as a name no Thing holds, so the answer never confirms whose details the model keeps.
    public void RefuseIfHeld(Guid thing, string asked, Func<string, string> noThingNamed)
    {
        if (Holds(thing)) throw new McpException(Guid.TryParse(asked, out _) ? Refusal : noThingNamed(asked));
    }

    public async Task<Guid> ThingNotWithheldAsync(MyceliumClient mycelium, string asked)
    {
        var found = await new NameResolver(mycelium).FindThingAsync(await ThingToAskAsync(mycelium, asked));
        if (!found.IsSuccess) throw new McpException(found.ErrorMessage!);

        RefuseIfHeld(found.Id, asked, NameResolver.NoThingFoundWithName);
        return found.Id;
    }

    // A name only withheld Things hold is asked by one of their identifiers, so the caller's RefuseIfHeld answers it as a name no Thing holds.
    public async Task<string> ThingToAskAsync(MyceliumClient mycelium, string nameOrIdentifier)
    {
        if (!MarksAny || Guid.TryParse(nameOrIdentifier, out _) || nameOrIdentifier.Contains(',')) return nameOrIdentifier;

        var matching = (await mycelium.GetThingByNameAsync(nameOrIdentifier)).Matching;
        if (!matching.Any(thing => Holds(thing))) return nameOrIdentifier;

        return matching.Where(thing => !Holds(thing)).ToList() switch
        {
            [] => matching[0].ToString(),
            [var only] => only.ToString(),
            var shown => throw new McpException(
                $"More than one Thing is named '{nameOrIdentifier}'. Give the identifier of the one meant:\n" + string.Join('\n', shown)),
        };
    }

    public void RefuseIfTheKind(string? kind)
    {
        if (kind is not null && kind == KindName) throw new McpException(KindRefusal);
    }

    private string KindRefusal => $"The Things of kind {QuotedText.Of(KindName!)} are personal details, which are withheld from chat applications.";

    public string? RefusalToAsk(string path, string? bodyJson)
    {
        if (!MarksAny) return null;

        var texts = TextsIn(bodyJson).ToList();
        if (path.Split('/', '?', '&', '=').Any(Holds) || texts.Any(Holds)) return Refusal;
        return texts.Contains(KindName) ? KindRefusal : null;
    }

    // Matched by identifier only, so a service's answer that carries a personal detail under no Thing's identifier passes.
    public string LeftOutOf(string answer)
    {
        JsonNode? whole;
        try
        {
            whole = JsonNode.Parse(answer);
        }
        catch (JsonException)
        {
            return answer;
        }
        return LeaveOut(whole) ? whole!.ToJsonString() : answer;
    }

    private static readonly string[] FieldsNamingAThing = ["Id", "ThingId", "SubjectId", "TargetId"];

    private bool LeaveOut(JsonNode? node)
    {
        var leftOut = false;
        if (node is JsonArray entries)
        {
            foreach (var held in entries.Where(NamesAThingHeld).ToList())
            {
                entries.Remove(held);
                leftOut = true;
            }
            foreach (var entry in entries) leftOut |= LeaveOut(entry);
        }
        else if (node is JsonObject fields)
            foreach (var field in fields) leftOut |= LeaveOut(field.Value);
        return leftOut;
    }

    private bool NamesAThingHeld(JsonNode? node) =>
        node is JsonObject fields && fields.Any(field =>
            FieldsNamingAThing.Contains(field.Key, StringComparer.OrdinalIgnoreCase)
            && field.Value is JsonValue value && value.TryGetValue<string>(out var text) && Holds(text));

    private static IEnumerable<string> TextsIn(string? json)
    {
        if (json is null) return [];
        try
        {
            return TextsWithin(JsonNode.Parse(json));
        }
        catch (JsonException)
        {
            return [json];
        }
    }

    private static IEnumerable<string> TextsWithin(JsonNode? node) => node switch
    {
        JsonArray entries => entries.SelectMany(TextsWithin),
        JsonObject fields => fields.SelectMany(field => TextsWithin(field.Value)),
        JsonValue value when value.TryGetValue<string>(out var text) => [text],
        _ => [],
    };
}
