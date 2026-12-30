namespace vos.Service.Shared.Subscriptions;

// Written as it stands into a fragment's Relationships and Retractions, which name a relationship by these three.
public readonly record struct RelationshipEnds(Guid Subject, Guid Predicate, Guid Target)
{
    public static HashSet<RelationshipEnds> HeldIn(SnapshotDocument snapshot) =>
        [.. snapshot.Relationships.Select(edge => new RelationshipEnds(edge.SubjectId, edge.PredicateId, edge.TargetId))];
}
