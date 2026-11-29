namespace vos.Service.Shared.Subscriptions;

public static class TemplateChain
{
    // An endpoint catalogue is a shallow hierarchy — a root, a source type, and a registration is the
    // shape a seed declares. This is far deeper than any real chain and costs one set expansion per
    // unused level, which is cheaper than a second round trip to discover the chain's true length.
    public const int Depth = 16;

    // The Thing and then its templates, nearest first, so the closest declaration wins —
    // the same closest-ancestor-wins rule a narrowed property follows.
    public static IEnumerable<Guid> From(SnapshotDocument snapshot, Guid start, IReadOnlyDictionary<Guid, SnapshotThing> thingsById)
    {
        var seen = new HashSet<Guid>();
        var frontier = new Queue<Guid>();
        frontier.Enqueue(start);

        while (frontier.Count > 0)
        {
            var current = frontier.Dequeue();
            if (!seen.Add(current)) continue;
            yield return current;

            foreach (var edge in snapshot.Relationships)
                if (edge.SubjectId == current
                    && thingsById.TryGetValue(edge.PredicateId, out var predicate)
                    && string.Equals(predicate.Name, PlatformPredicates.Is, StringComparison.Ordinal))
                    frontier.Enqueue(edge.TargetId);
        }
    }
}
