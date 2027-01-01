using System.Text.Json;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Shared.Tests.DagNode;

public sealed class SnapshotOfAStudy
{
    public static readonly Role Tree = Named("tree");
    public static readonly Role Bench = Named("bench");
    public static readonly Role OfSpecies = Named("ofSpecies");
    public static readonly IReadOnlyList<Role> TestRoles = [Tree, Bench, OfSpecies];

    private readonly Guid _binds = Guid.NewGuid();
    private readonly Dictionary<Guid, SnapshotThing> _things = [];
    private readonly List<RelationshipEnds> _relationships = [];
    private readonly Dictionary<Role, Guid> _bound = [];

    public SnapshotOfAStudy()
    {
        Put(_binds, RoleBindings.BindsPredicateName);
        Put(Is, "is");
        foreach (var role in TestRoles.Concat([LandIntakeRoles.SiteStudy, LandIntakeRoles.StudiedSite, PlatformRoles.Holding]))
        {
            _bound[role] = Put(Guid.NewGuid(), role.Word);
            Put(role.Id, role.Word);
            Relate(role.Id, _binds, _bound[role]);
        }

        Study = Put(Guid.NewGuid(), "Willow Bend Site Study");
        Site = Put(Guid.NewGuid(), "Willow Bend");
        Relate(Study, Is, Bound(LandIntakeRoles.SiteStudy));
        Relate(Study, Bound(LandIntakeRoles.StudiedSite), Site);
    }

    public Guid Is { get; } = Guid.NewGuid();
    public Guid Study { get; }
    public Guid Site { get; }

    public static Role Named(string word) => new(word, RoleIdentity.Of(word));

    public Guid Bound(Role role) => _bound[role];

    public Guid Put(Guid id, string name, params (string Property, object? Value)[] properties)
    {
        _things[id] = new(
            id, name, false, properties.ToDictionary(property => property.Property, property => new SnapshotProperty(JsonSerializer.SerializeToElement(property.Value), null, null)),
            null, [], null);
        return id;
    }

    public Guid Hold(Guid holder, Guid kind, Guid held)
    {
        Relate(holder, Bound(PlatformRoles.Holding), held);
        Relate(held, Is, kind);
        return held;
    }

    public void Relate(Guid subject, Guid predicate, Guid target) => _relationships.Add(new(subject, predicate, target));

    public void Undeclare(Role role) => _relationships.RemoveAll(edge => edge.Subject == role.Id);

    public void TakeAwayTheIsPredicate() => _things.Remove(Is);

    public SnapshotDocument Document() => new(
        1, [.. _things.Values],
        [.. _relationships.Select(edge => new SnapshotRelationship(Guid.NewGuid(), null, edge.Subject, edge.Predicate, edge.Target, [], null, []))]);
}
