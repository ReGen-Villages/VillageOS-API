using vos.Service.Shared.Subscriptions;

namespace vos.Service.Tributary.Helpers;

public sealed record RelatedEntry(string Role, string? Key, string Name, IReadOnlyDictionary<string, object?> Properties);

public sealed record RelatedKind(Guid PredicateId, Guid KindId);

public sealed record RelatedWrite(Guid Id, Guid KindId, Guid PredicateId, string Name, IReadOnlyDictionary<string, object?> Properties);

public sealed record RelatedPlan(IReadOnlyList<RelatedWrite> Writes, IReadOnlyList<string> LeftOut, IReadOnlyList<string> UnboundRoles);

public static class RelatedThings
{
    public static Guid IdentifierOf(Guid kindId, string key) => throw new NotImplementedException();

    public static SubscriptionSelector SelectorFor(Guid subjectId, IEnumerable<string> roleWords) =>
        throw new NotImplementedException();

    public static IReadOnlyDictionary<string, RelatedKind> Resolve(
        SnapshotDocument snapshot, Guid subjectId, IEnumerable<string> roleWords) =>
        throw new NotImplementedException();

    public static RelatedPlan Plan(IReadOnlyList<RelatedEntry> entries, IReadOnlyDictionary<string, RelatedKind> kinds) =>
        throw new NotImplementedException();
}
