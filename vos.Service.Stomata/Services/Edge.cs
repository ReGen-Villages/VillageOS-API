using vos.Service.Shared.Subscriptions;

namespace vos.Service.Stomata.Services;

public readonly record struct Edge(Guid Subject, Guid Predicate, Guid Target)
{
    public static HashSet<Edge> HeldIn(SnapshotDocument snapshot) =>
        [.. snapshot.Relationships.Select(edge => new Edge(edge.SubjectId, edge.PredicateId, edge.TargetId))];
}
