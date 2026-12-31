using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Tributary.Helpers;

// With FoundByProperty a reading lands on the held Thing of the kind that states its name there, and none is created.
public sealed record EntityKind(Guid KindId, Guid IsPredicateId, string? FoundByProperty = null)
{
    private const string NamedProperty = "namedProperty";

    public SubscriptionSelector HeldThingsSelector() =>
        new() { TypeIds = [KindId], IncludeIsAncestors = false, IncludeRelationships = false };

    // A name that two Things state is left out, because nothing says which of them the reading is about.
    public IReadOnlyDictionary<string, Guid> HeldThingsByName(SnapshotDocument held) =>
        held.Things
            .Where(thing => !thing.IsArchetype)
            .Select(thing => (thing.Id, Name: thing.StatedText(FoundByProperty!)))
            .Where(thing => !string.IsNullOrEmpty(thing.Name))
            .GroupBy(thing => thing.Name!, StringComparer.Ordinal)
            .Where(named => named.Count() == 1)
            .ToDictionary(named => named.Key, named => named.Single().Id, StringComparer.Ordinal);

    public Guid IdentifierOf(string name) => RelatedThings.IdentifierOf(KindId, name);

    public object Fragment(string name, IReadOnlyDictionary<string, object?> firstValues) => new
    {
        Name = "entity",
        Things = new[] { new { Id = IdentifierOf(name), Name = name, Properties = TypedProperties.Typed(firstValues) } },
        Relationships = new[] { new { Subject = IdentifierOf(name), Predicate = IsPredicateId, Target = KindId } },
    };

    public static EntityKind? Of(SnapshotDocument snapshot, Guid endpointId)
    {
        if (snapshot.Bound(LandIntakeRoles.EntityKind) is not [var predicate]) return null;
        var thingsById = snapshot.Things.ToDictionary(thing => thing.Id);
        if (IsPredicateIn(snapshot, thingsById) is not { } isPredicateId) return null;

        var chain = TemplateChain.From(snapshot, endpointId, thingsById).ToList();
        IEnumerable<Guid> Reached(Guid predicateId) =>
            chain.SelectMany(subjectId => snapshot.Relationships.Where(edge => edge.SubjectId == subjectId && edge.PredicateId == predicateId))
                .Select(edge => edge.TargetId);

        var foundBy = snapshot.Bound(LandIntakeRoles.FoundBy) is [var foundByPredicate]
            ? Reached(foundByPredicate.Id).Select(id => thingsById.GetValueOrDefault(id)?.StatedText(NamedProperty) ?? "").FirstOrDefault()
            : null;
        return Reached(predicate.Id).Select(kindId => new EntityKind(kindId, isPredicateId, foundBy)).FirstOrDefault();
    }

    // A registration with no template carries no `is` relationship to take the predicate from.
    private static Guid? IsPredicateIn(SnapshotDocument snapshot, IReadOnlyDictionary<Guid, SnapshotThing> thingsById)
    {
        var walked = snapshot.Relationships
            .Select(edge => thingsById.GetValueOrDefault(edge.PredicateId))
            .FirstOrDefault(predicate => predicate?.Name == PlatformPredicates.Is);
        if (walked is not null) return walked.Id;
        return snapshot.Things.Where(thing => thing.Name == PlatformPredicates.Is).ToList() is [var only] ? only.Id : null;
    }
}
