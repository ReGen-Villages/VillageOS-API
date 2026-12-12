using FluentAssertions;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.Service.Shared.Tests.Subscriptions;

public class RoleMembersTests
{
    private sealed class Snapshot
    {
        private readonly List<SnapshotThing> _things = [];
        private readonly List<SnapshotRelationship> _edges = [];
        private readonly Guid _is = Guid.NewGuid();
        private readonly Guid _binds = Guid.NewGuid();

        public Snapshot()
        {
            Thing(_is, PlatformPredicates.Is);
            Thing(_binds, RoleBindings.BindsPredicateName);
        }

        public Guid Bound(Role role, string name)
        {
            var kind = Kind(name);
            Thing(role.Id, role.Word);
            Relate(role.Id, _binds, kind);
            return kind;
        }

        public Guid Kind(string name, params Guid[] above)
        {
            var kind = Guid.NewGuid();
            Thing(kind, name, isArchetype: true);
            foreach (var parent in above) Relate(kind, _is, parent);
            return kind;
        }

        public Guid Member(string name, params Guid[] kinds)
        {
            var member = Guid.NewGuid();
            Thing(member, name);
            foreach (var kind in kinds) Relate(member, _is, kind);
            return member;
        }

        public SnapshotDocument Document() => new(1, _things, _edges);

        private void Thing(Guid id, string name, bool isArchetype = false) =>
            _things.Add(new SnapshotThing(id, name, isArchetype, [], null, [], null));

        private void Relate(Guid subject, Guid predicate, Guid target) =>
            _edges.Add(new SnapshotRelationship(Guid.NewGuid(), null, subject, predicate, target, [], null, []));
    }

    [Fact]
    public void A_member_beneath_a_narrower_kind_is_a_member_of_the_kind_the_role_binds()
    {
        var snapshot = new Snapshot();
        var runoffClass = snapshot.Bound(LandIntakeRoles.RunoffClass, "RunoffClass");
        var flowingClass = snapshot.Kind("FlowingRunoffClass", runoffClass);
        var channelledClass = snapshot.Kind("ChannelledRunoffClass", flowingClass);
        var direct = snapshot.Member("no runoff", runoffClass);
        var oneKindBelow = snapshot.Member("shallow runoff", flowingClass);
        var twoKindsBelow = snapshot.Member("flow path", channelledClass);

        var members = RoleMembers.Of(snapshot.Document(), LandIntakeRoles.RunoffClass);

        members.Select(member => member.Id).Should().BeEquivalentTo([direct, oneKindBelow, twoKindsBelow]);
    }

    [Fact]
    public void The_kinds_in_between_and_a_kind_beside_the_bound_one_are_not_members()
    {
        var snapshot = new Snapshot();
        var runoffClass = snapshot.Bound(LandIntakeRoles.RunoffClass, "RunoffClass");
        snapshot.Kind("FlowingRunoffClass", runoffClass);
        var beside = snapshot.Kind("DesignStorm");
        snapshot.Member("one in five", beside);

        RoleMembers.Of(snapshot.Document(), LandIntakeRoles.RunoffClass).Should().BeEmpty();
    }
}
