using FluentAssertions;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using Xunit;
using static vos.Service.Shared.Tests.DagNode.SnapshotOfAStudy;

namespace vos.Service.Shared.Tests.DagNode;

public class StudyReadingTests
{
    private readonly SnapshotOfAStudy _model = new();

    [Fact]
    public void The_study_and_the_site_it_studies_are_found()
    {
        var reading = Read();

        reading.Study.Id.Should().Be(_model.Study);
        reading.Site!.Id.Should().Be(_model.Site);
    }

    [Fact]
    public void What_a_Thing_holds_is_found_by_its_kind_and_by_any_kind_above_that()
    {
        var oak = _model.Put(Guid.NewGuid(), "Oak");
        _model.Relate(oak, _model.Is, _model.Bound(Tree));
        var tree = _model.Hold(_model.Study, _model.Bound(Tree), _model.Put(Guid.NewGuid(), "a tree"));
        var oakTree = _model.Hold(_model.Study, oak, _model.Put(Guid.NewGuid(), "an oak"));
        _model.Hold(_model.Study, _model.Bound(Bench), _model.Put(Guid.NewGuid(), "a bench"));
        _model.Hold(_model.Site, _model.Bound(Tree), _model.Put(Guid.NewGuid(), "a tree of the site"));

        var reading = Read();

        reading.HeldBy(reading.Study, Tree).Select(thing => thing.Id).Should().BeEquivalentTo([tree, oakTree]);
        reading.KindsOf(oakTree).Should().Equal(oak, _model.Bound(Tree));
    }

    [Fact]
    public void Nothing_is_held_by_a_site_that_is_not_known() => Read().HeldBy(null, Tree).Should().BeEmpty();

    [Fact]
    public void Kinds_that_stand_under_each_other_do_not_stop_the_reading()
    {
        var other = _model.Put(Guid.NewGuid(), "Other");
        _model.Relate(other, _model.Is, _model.Bound(Tree));
        _model.Relate(_model.Bound(Tree), _model.Is, other);

        Read().IsOfKind(other, Bench).Should().BeFalse();
    }

    [Fact]
    public void A_target_the_snapshot_does_not_carry_is_named_but_not_read()
    {
        var species = Guid.NewGuid();
        _model.Relate(_model.Study, _model.Bound(OfSpecies), species);

        var reading = Read();

        reading.TargetsOf(_model.Study, OfSpecies).Should().Equal(species);
        reading.Along(reading.Study, OfSpecies).Should().BeEmpty();
    }

    [Fact]
    public void A_study_the_model_does_not_hold_is_refused_by_its_identifier()
    {
        var unknown = Guid.NewGuid();

        var read = () => StudyReading.Of(_model.Document(), unknown, TestRoles, "the trees");

        read.Should().Throw<NodeFailedException>().WithMessage($"*{unknown}*the trees*");
    }

    [Fact]
    public void Every_role_the_model_does_not_declare_is_named_in_one_refusal()
    {
        _model.Undeclare(Tree);
        _model.Undeclare(PlatformRoles.Holding);

        FluentActions.Invoking(Read).Should().Throw<NodeFailedException>().WithMessage("*holding*tree*the trees*");
    }

    [Fact]
    public void A_model_without_the_predicate_for_kinds_is_refused()
    {
        _model.TakeAwayTheIsPredicate();

        FluentActions.Invoking(Read).Should().Throw<NodeFailedException>().WithMessage("*no is,*");
    }

    [Fact]
    public void The_selector_asks_for_each_role_once_and_carries_the_relationships_named()
    {
        var selector = StudyReading.Selector(_model.Study, [.. TestRoles, PlatformRoles.Holding], [OfSpecies, PlatformRoles.Holding], [], [OfSpecies], []);

        selector.Ids.Should().OnlyHaveUniqueItems().And.Contain([_model.Study, Tree.Id, LandIntakeRoles.StudiedSite.Id]);
        selector.Relationships!.Select(rule => rule.PredicateRole).OfType<Guid>().Should()
            .BeEquivalentTo([LandIntakeRoles.StudiedSite.Id, PlatformRoles.Holding.Id, OfSpecies.Id]);
        selector.Traverse!.Select(rule => rule.PredicateRole).Should().Equal(LandIntakeRoles.StudiedSite.Id, PlatformRoles.Holding.Id, null, OfSpecies.Id);
        selector.BoundTypes.Should().BeEmpty();
    }

    [Fact]
    public void The_places_round_the_site_are_walked_for_tables_after_what_the_study_and_its_site_hold()
    {
        var selector = StudyReading.Selector(_model.Study, TestRoles, [], [], [], [Bench]);

        selector.BoundTypes.Should().Equal(Bench.Id);
        selector.Traverse!.Select(rule => rule.PredicateRole).Should()
            .Equal(LandIntakeRoles.StudiedSite.Id, PlatformRoles.Holding.Id, LandIntakeRoles.PlaceNesting.Id, null);
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(2, 2)]
    public void What_the_study_and_its_site_hold_is_followed_as_deep_as_the_step_asks(int? asked, int depth)
    {
        var selector = asked is { } deep
            ? StudyReading.Selector(_model.Study, TestRoles, [], [], [], [], deep)
            : StudyReading.Selector(_model.Study, TestRoles, [], [], [], []);

        selector.Traverse!.Single(rule => rule.PredicateRole == PlatformRoles.Holding.Id).Depth.Should().Be(depth);
    }

    [Fact]
    public void What_the_study_let_go_is_looked_for_from_what_it_holds_and_before_the_kinds_are_read()
    {
        var selector = StudyReading.Selector(_model.Study, TestRoles, [OfSpecies], [OfSpecies], [], []);

        selector.Traverse!.Select(rule => (rule.PredicateRole, rule.Direction)).Should().Equal(
            (LandIntakeRoles.StudiedSite.Id, "outgoing"), (PlatformRoles.Holding.Id, "outgoing"), (OfSpecies.Id, "incoming"), (null, "outgoing"));
    }

    [Fact]
    public void Things_of_a_nearest_kind_are_found_whether_the_study_holds_them_or_not_and_without_those_of_a_kind_under_it()
    {
        var oak = _model.Put(Guid.NewGuid(), "Oak");
        _model.Relate(oak, _model.Is, _model.Bound(Tree));
        _model.Hold(_model.Study, oak, _model.Put(Guid.NewGuid(), "an oak"));
        var held = _model.Hold(_model.Study, _model.Bound(Tree), _model.Put(Guid.NewGuid(), "a tree"));
        var letGo = _model.Put(Guid.NewGuid(), "a tree let go");
        _model.Relate(letGo, _model.Is, _model.Bound(Tree));

        Read().OfNearestKind(Tree).Select(thing => thing.Id).Should().BeEquivalentTo([oak, held, letGo]);
    }

    private StudyReading Read() => StudyReading.Of(_model.Document(), _model.Study, TestRoles, "the trees");
}
