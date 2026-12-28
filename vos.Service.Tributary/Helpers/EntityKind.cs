using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Tributary.Helpers;

public sealed record EntityKind(Guid KindId, Guid IsPredicateId)
{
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

        return TemplateChain.From(snapshot, endpointId, thingsById)
            .SelectMany(subjectId => snapshot.Relationships.Where(edge => edge.SubjectId == subjectId && edge.PredicateId == predicate.Id))
            .Select(edge => new EntityKind(edge.TargetId, isPredicateId))
            .FirstOrDefault();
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
