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

    private static readonly PersonalDetails None = new(null, new HashSet<Guid>());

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

    public bool Holds(Guid thing) => Things.Contains(thing);

    public bool Holds(string thing) => Guid.TryParse(thing, out var id) && Things.Contains(id);

    // A Thing asked for by name is refused as a name no Thing holds, so the answer never confirms whose details the model keeps.
    public void RefuseIfHeld(Guid thing, string asked, Func<string, string> noThingNamed)
    {
        if (Holds(thing)) throw new McpException(Guid.TryParse(asked, out _) ? Refusal : noThingNamed(asked));
    }

    public void RefuseIfTheKind(string? kind)
    {
        if (kind is not null && kind == KindName)
            throw new McpException($"The Things of kind {QuotedText.Of(kind)} are personal details, which are withheld from chat applications.");
    }
}
