using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.StableIdentifiers;

namespace vos.Service.Tributary.Helpers;

public sealed record RelatedEntry(string Role, string? Key, string? Name, IReadOnlyDictionary<string, object?> Properties);

public sealed record RelatedKind(Guid PredicateId, Guid KindId);

public sealed record RelatedWrite(string Role, Guid Id, Guid KindId, Guid PredicateId, string Name, IReadOnlyDictionary<string, object?> Properties);

public sealed record RelatedPlan(IReadOnlyList<RelatedWrite> Writes, IReadOnlyList<string> LeftOut, IReadOnlyList<string> UnboundRoles);

public sealed record RelatedFragment(object Fragment, IReadOnlyList<string> LeftOut);

public static class RelatedThings
{
    public static Guid IdentifierOf(Guid kindId, string key) => StableIdentifier.DeriveVersion5(kindId, key);

    // Traverse rules compose over the set built so far, so the subject's kinds are reached before the bound predicates are followed from them.
    public static SubscriptionSelector SelectorFor(Guid subjectId, IEnumerable<string> roleWords)
    {
        var roleIds = roleWords.Select(RoleIdentity.Of).Distinct().ToList();
        return new SubscriptionSelector
        {
            Ids = [subjectId, .. roleIds],
            Names = [PlatformPredicates.Is, RoleBindings.BindsPredicateName],
            Traverse =
            [
                new TraverseRule { Predicate = PlatformPredicates.Is, Depth = TemplateChain.Depth },
                RoleBindings.FollowBindings,
                .. roleIds.Select(roleId => new TraverseRule { PredicateRole = roleId }),
            ],
            IncludeRelationships = true,
            Relationships =
            [
                new RelationshipRule { Predicate = PlatformPredicates.Is, Direction = "outgoing" },
                new RelationshipRule { Predicate = RoleBindings.BindsPredicateName, Direction = "outgoing" },
                .. roleIds.Select(roleId => new RelationshipRule { PredicateRole = roleId, Direction = "outgoing" }),
            ],
        };
    }

    public static IReadOnlyDictionary<string, RelatedKind> Resolve(
        SnapshotDocument snapshot, Guid subjectId, IEnumerable<string> roleWords)
    {
        var thingsById = snapshot.Things.ToDictionary(thing => thing.Id);
        // The subject itself is skipped: its own relationships along a bound predicate point at Things it already relates to, not at a kind.
        var kindsNearestFirst = TemplateChain.From(snapshot, subjectId, thingsById).Skip(1).ToList();
        var resolved = new Dictionary<string, RelatedKind>(StringComparer.Ordinal);

        foreach (var word in roleWords.Distinct(StringComparer.Ordinal))
        {
            if (snapshot.Bound(new Role(word, RoleIdentity.Of(word))) is not [var predicate]) continue;

            var declared = kindsNearestFirst
                .SelectMany(kindId => snapshot.Relationships.Where(edge => edge.SubjectId == kindId && edge.PredicateId == predicate.Id))
                .FirstOrDefault();
            if (declared is not null)
                resolved[word] = new RelatedKind(predicate.Id, declared.TargetId);
        }

        return resolved;
    }

    public static RelatedPlan Plan(IReadOnlyList<RelatedEntry> entries, IReadOnlyDictionary<string, RelatedKind> kinds)
    {
        var unbound = entries.Select(entry => entry.Role).Where(role => !kinds.ContainsKey(role)).Distinct(StringComparer.Ordinal).ToList();
        if (unbound.Count > 0)
            return new RelatedPlan([], [], unbound);

        var writes = new List<RelatedWrite>();
        var leftOut = new List<string>();
        var written = new HashSet<Guid>();

        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Key) || string.IsNullOrWhiteSpace(entry.Name))
            {
                leftOut.Add($"{entry.Role}: {(string.IsNullOrWhiteSpace(entry.Name) ? entry.Key : entry.Name)}");
                continue;
            }

            var kind = kinds[entry.Role];
            var id = IdentifierOf(kind.KindId, entry.Key);
            if (written.Add(id))
                writes.Add(new RelatedWrite(entry.Role, id, kind.KindId, kind.PredicateId, entry.Name, entry.Properties));
        }

        return new RelatedPlan(writes, leftOut, []);
    }

    public static SubscriptionSelector HeldSelectorFor(IEnumerable<RelatedWrite> writes) =>
        new() { Ids = [.. writes.Select(write => write.Id)] };

    // Each value carries the type its kind declares for its name, because the broker stores no value without one.
    // A value the Thing already holds is not sent, because the broker keeps a second history entry for a repeated full-history value.
    public static RelatedFragment Fragment(
        SnapshotDocument snapshot, SnapshotDocument held, Guid subjectId, Guid endpointId, Guid observedPredicateId,
        IReadOnlyList<RelatedWrite> writes)
    {
        var thingsById = snapshot.Things.ToDictionary(thing => thing.Id);
        var heldById = held.Things.ToDictionary(thing => thing.Id);
        var isPredicateId = snapshot.Relationships
            .Where(edge => edge.SubjectId == subjectId)
            .Select(edge => thingsById.GetValueOrDefault(edge.PredicateId))
            .First(predicate => predicate?.Name == PlatformPredicates.Is)!.Id;

        var things = new List<object>();
        var relationships = new List<object>();
        var leftOut = new List<string>();

        foreach (var write in writes)
        {
            var kind = thingsById.GetValueOrDefault(write.KindId);
            var heldThing = heldById.GetValueOrDefault(write.Id);
            var values = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var (name, value) in write.Properties)
            {
                if (heldThing?.StatedValue(name) is { } stated
                    && JsonElement.DeepEquals(stated.Value, JsonSerializer.SerializeToElement(value)))
                    continue;
                if (kind?.Properties.GetValueOrDefault(name)?.TypeInfo is { } type)
                    values[name] = new { typeInfo = type, value };
                else
                    leftOut.Add($"{write.Role}: {write.Name}: {name}");
            }

            things.Add(new { write.Id, write.Name, Properties = values });
            relationships.Add(new { Subject = write.Id, Predicate = isPredicateId, Target = write.KindId });
            relationships.Add(new { Subject = subjectId, Predicate = write.PredicateId, Target = write.Id });
            relationships.Add(new { Subject = endpointId, Predicate = observedPredicateId, Target = write.Id });
        }

        return new RelatedFragment(new { Name = "related", Things = things, Relationships = relationships }, leftOut);
    }
}
