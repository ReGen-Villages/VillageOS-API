using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using vos.PlatformClient;

namespace vos.Hypha.Registry;

// A deleted Thing is judged by every kind it ever had, as the platform judges one for its protected categories.
public sealed class KindsOfADeletedThing(MyceliumClient mycelium, PersonalDetails personal, IReadOnlyCollection<Guid> isPredicates)
{
    public const string NotKnownWhetherPersonal =
        "This Thing was deleted, and it cannot be told whether it ever was a personal detail. It is withheld.";

    private const string EarliestInstant = "0001-01-01T00:00:00Z";

    private sealed record EverRelated(Guid Id, Guid Subject, Guid Target);

    public async Task RefuseIfEverPersonalAsync(Guid thing, IReadOnlyCollection<Guid> isRelationshipsThen)
    {
        var marked = await KindsEverMarkedAsync();
        if (marked.Count == 0 && !personal.MarksAny) return;
        if (isRelationshipsThen.Count == 0) throw new McpException(NotKnownWhetherPersonal);

        var ofTheThing = await EveryRelationshipAsync([thing], isPredicates);
        if (isRelationshipsThen.Except(ofTheThing.Select(each => each.Id)).Any()) throw new McpException(NotKnownWhetherPersonal);

        var reached = new HashSet<Guid> { thing };
        var kinds = NotYetReached(ofTheThing, reached);
        while (kinds.Count > 0)
        {
            if (kinds.Any(kind => personal.Holds(kind) || marked.Contains(kind))) throw new McpException(PersonalDetails.Refusal);

            var above = await EveryRelationshipAsync(kinds, isPredicates);
            var standing = await ThingRelationships.NamesOfAsync(mycelium, kinds);
            if (kinds.Except(standing.Keys).Except(above.Select(each => each.Subject)).Any())
                throw new McpException(NotKnownWhetherPersonal);
            kinds = NotYetReached(above, reached);
        }
    }

    private static List<Guid> NotYetReached(IEnumerable<EverRelated> relationships, HashSet<Guid> reached) =>
        relationships.Select(each => each.Target).Where(reached.Add).ToList();

    private async Task<IReadOnlySet<Guid>> KindsEverMarkedAsync()
    {
        var binds = (await mycelium.GetThingByNameAsync("binds")).Identifiers;
        return (await EveryRelationshipAsync([PersonalDetails.Role], binds)).Select(each => each.Target).ToHashSet();
    }

    private async Task<IReadOnlyList<EverRelated>> EveryRelationshipAsync(
        IReadOnlyCollection<Guid> subjects, IReadOnlyCollection<Guid> predicates)
    {
        if (predicates.Count == 0) return [];

        var answered = await mycelium.ListChangesAsync(new JsonObject
        {
            ["Things"] = Identifiers(subjects),
            ["Properties"] = new JsonArray(),
            ["Predicates"] = Identifiers(predicates),
            ["Since"] = EarliestInstant,
        });
        if (answered.GetProperty("More").GetBoolean()) throw new McpException(NotKnownWhetherPersonal);

        return answered.GetProperty("Changes").EnumerateArray().Select(change =>
        {
            var relationship = change.GetProperty("Relationship");
            return new EverRelated(
                relationship.GetProperty("Id").GetGuid(),
                change.GetProperty("ThingId").GetGuid(),
                relationship.GetProperty("TargetId").GetGuid());
        }).ToList();
    }

    private static JsonArray Identifiers(IEnumerable<Guid> things) => [.. things.Select(id => (JsonNode)id.ToString())];
}
