using System.Text.Json;
using System.Text.Json.Nodes;

namespace vos.PlatformClient;

public sealed record RelationshipHeld(Guid Id, Guid SubjectId, Guid PredicateId, Guid TargetId, JsonElement AsAnswered);

// Held counts every relationship the read answered; Relationships holds as many of them as were asked for.
// Names holds the predicates and the far ends of those, and leaves out a Thing the platform did not answer.
public sealed record RelationshipsOfAThing(
    IReadOnlyList<RelationshipHeld> Relationships, int Held, IReadOnlyDictionary<Guid, string> Names)
{
    public bool MoreExist => Held > Relationships.Count;
}

public sealed record WalkStep(string Predicate, string Direction = RelationshipDirection.Outgoing, string? Kind = null);

// Reached counts the Things the last step reached; Things holds as many of them as were asked for. StoppedAtStep
// is the step, counted from one, that reached more Things than the walk may carry on from.
public sealed record Walked(
    IReadOnlyList<int> ReachedAtEachStep, IReadOnlyList<FoundThing> Things, int Reached, int? StoppedAtStep)
{
    public bool MoreExist => Reached > Things.Count;
}

public static class RelationshipDirection
{
    public const string Outgoing = "outgoing";
    public const string Incoming = "incoming";
    public const string Both = "both";

    public static bool IsOne(string direction) => direction is Outgoing or Incoming or Both;
}

public sealed class NoThingNamedException(string name) : Exception($"No Thing is named '{name}'.");

public static class ThingRelationships
{
    public static async Task<RelationshipsOfAThing> OfAsync(
        MyceliumClient mycelium, Guid thing, string? predicate = null, string direction = RelationshipDirection.Both,
        int? atMost = null)
    {
        var held = (await AlongAsync(mycelium, [thing], predicate, direction, kind: null))
            .OrderBy(each => each.PredicateId).ThenBy(each => each.Id).ToList();
        var shown = atMost is { } most ? held.Take(most).ToList() : held;
        var named = shown.SelectMany(each => new[] { each.SubjectId, each.PredicateId, each.TargetId })
            .Where(id => id != thing).ToHashSet();
        return new RelationshipsOfAThing(shown, held.Count, await NamesOfAsync(mycelium, named));
    }

    public static async Task<ILookup<Guid, Guid>> KindsOfAsync(MyceliumClient mycelium, IReadOnlyCollection<Guid> things) =>
        (await AlongAsync(mycelium, things, "is", RelationshipDirection.Outgoing, kind: null))
        .ToLookup(each => each.SubjectId, each => each.TargetId);

    public static async Task<Walked> WalkAsync(
        MyceliumClient mycelium, Guid from, IReadOnlyList<WalkStep> steps, int mostReachedAtAStep, int atMost)
    {
        var reachedAtEachStep = new List<int>();
        var standingOn = new HashSet<Guid> { from };
        foreach (var step in steps)
        {
            var reached = standingOn.Count == 0
                ? new HashSet<Guid>()
                : FarEnds(await AlongAsync(mycelium, standingOn, step.Predicate, step.Direction, step.Kind), standingOn, step.Direction);
            reachedAtEachStep.Add(reached.Count);
            if (reached.Count > mostReachedAtAStep)
                return new Walked(reachedAtEachStep, [], reached.Count, reachedAtEachStep.Count);
            standingOn = reached;
        }

        var shown = standingOn.Order().Take(atMost).ToList();
        var names = await NamesOfAsync(mycelium, shown);
        return new Walked(
            reachedAtEachStep,
            [.. shown.Select(id => new FoundThing(id.ToString(), names.GetValueOrDefault(id, "")))],
            standingOn.Count,
            null);
    }

    // The platform follows a rule naming a word no Thing carries to nothing and does not refuse it, so the words
    // are asked for by name in the same read and a word that came back with no Thing is refused here.
    private static async Task<List<RelationshipHeld>> AlongAsync(
        MyceliumClient mycelium, IReadOnlyCollection<Guid> from, string? predicate, string direction, string? kind)
    {
        var rule = new JsonObject { ["direction"] = direction };
        if (predicate is not null) rule["predicate"] = predicate;
        if (kind is not null) rule["farEndType"] = new JsonArray(kind);
        var words = new[] { predicate, kind }.OfType<string>().ToList();
        var selector = new JsonObject
        {
            ["ids"] = Identifiers(from),
            ["includeIsAncestors"] = false,
            ["relationships"] = new JsonArray(rule),
        };
        if (words.Count > 0) selector["names"] = new JsonArray([.. words.Select(word => (JsonNode)word)]);

        var selection = (await mycelium.ReadSelectionAsync(selector)).GetProperty("snapshot");
        var carried = selection.GetProperty("things").EnumerateArray()
            .Select(thing => thing.GetProperty("Name").GetString()).ToHashSet();
        if (words.FirstOrDefault(word => !carried.Contains(word)) is { } carriedByNoThing)
            throw new NoThingNamedException(carriedByNoThing);

        return
        [
            .. selection.GetProperty("relationships").EnumerateArray()
                .Select(each => new RelationshipHeld(
                    each.GetProperty("Id").GetGuid(), each.GetProperty("SubjectId").GetGuid(),
                    each.GetProperty("PredicateId").GetGuid(), each.GetProperty("TargetId").GetGuid(), each.Clone()))
                .Where(each => (direction != RelationshipDirection.Incoming && from.Contains(each.SubjectId))
                    || (direction != RelationshipDirection.Outgoing && from.Contains(each.TargetId))),
        ];
    }

    private static HashSet<Guid> FarEnds(IEnumerable<RelationshipHeld> relationships, HashSet<Guid> from, string direction)
    {
        var farEnds = new HashSet<Guid>();
        foreach (var each in relationships)
        {
            if (direction != RelationshipDirection.Incoming && from.Contains(each.SubjectId)) farEnds.Add(each.TargetId);
            if (direction != RelationshipDirection.Outgoing && from.Contains(each.TargetId)) farEnds.Add(each.SubjectId);
        }
        return farEnds;
    }

    public static async Task<IReadOnlyDictionary<Guid, string>> NamesOfAsync(MyceliumClient mycelium, IReadOnlyCollection<Guid> things)
    {
        if (things.Count == 0) return new Dictionary<Guid, string>();

        var selection = (await mycelium.ReadSelectionAsync(new JsonObject
        {
            ["ids"] = Identifiers(things),
            ["includeIsAncestors"] = false,
            ["includeRelationships"] = false,
        })).GetProperty("snapshot");
        return selection.GetProperty("things").EnumerateArray()
            .ToDictionary(thing => thing.GetProperty("Id").GetGuid(), thing => thing.GetProperty("Name").GetString() ?? "");
    }

    private static JsonArray Identifiers(IEnumerable<Guid> things) => [.. things.Order().Select(id => (JsonNode)id.ToString())];
}
