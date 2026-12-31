using System.Text.Json;
using FluentAssertions;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.StableIdentifiers;
using Xunit;
using static vos.Service.Shared.Tests.DagNode.SnapshotOfAStudy;

namespace vos.Service.Shared.Tests.DagNode;

public class StudyFragmentTests
{
    private readonly SnapshotOfAStudy _model = new();

    [Fact]
    public void A_new_Thing_is_written_whole_with_an_identifier_that_follows_from_the_study()
    {
        var written = Write(fragment => fragment.HoldOnly([Tree], [ATree(1, 4.5)]));

        var identifier = StableIdentifier.DeriveVersion5(_model.Study, "tree:1");
        written.Things.Should().ContainSingle();
        written.Things[0].GetProperty("Id").GetGuid().Should().Be(identifier);
        written.Things[0].GetProperty("Name").GetString().Should().Be("Willow Bend Site Study tree 1");
        ValueOf(written.Things[0], "heightMetres").GetDouble().Should().Be(4.5);
        ValueOf(written.Things[0], "number").GetInt64().Should().Be(1);
        written.Relationships.Should().BeEquivalentTo(
        [
            new RelationshipEnds(identifier, _model.Is, _model.Bound(Tree)),
            new RelationshipEnds(_model.Study, _model.Bound(PlatformRoles.Holding), identifier),
        ]);
        written.Retractions.Should().BeEmpty();
    }

    [Fact]
    public void A_Thing_that_has_not_changed_is_not_written_again()
    {
        HoldATree(1, 4.5);

        var written = Write(fragment => fragment.HoldOnly([Tree], [ATree(1, 4.5)]));

        written.Things.Should().BeEmpty();
        written.Relationships.Should().BeEmpty();
        written.Retractions.Should().BeEmpty();
    }

    [Fact]
    public void Only_the_value_that_differs_is_written_to_the_Thing_found_by_its_number()
    {
        var promoted = HoldATree(1, 4.5);

        var written = Write(fragment => fragment.HoldOnly([Tree], [ATree(1, 6)]).Should().Equal(promoted));

        written.Things.Should().ContainSingle();
        written.Things[0].GetProperty("Id").GetGuid().Should().Be(promoted);
        written.Things[0].GetProperty("Name").GetString().Should().Be("a tree");
        written.Things[0].GetProperty("Properties").EnumerateObject().Select(property => property.Name).Should().Equal("heightMetres");
    }

    [Fact]
    public void What_is_no_longer_wanted_is_let_go_and_keeps_its_kind()
    {
        HoldATree(1, 4.5);
        var second = HoldATree(2, 4.5);

        var written = Write(fragment => fragment.HoldOnly([Tree], [ATree(1, 4.5)]));

        written.Retractions.Should().Equal(new RelationshipEnds(_model.Study, _model.Bound(PlatformRoles.Holding), second));
    }

    [Fact]
    public void A_kind_that_was_not_named_is_left_alone()
    {
        _model.Hold(_model.Study, _model.Bound(Bench), _model.Put(Guid.NewGuid(), "a bench", ("number", 1)));

        Write(fragment => fragment.HoldOnly([Tree], [])).Retractions.Should().BeEmpty();
    }

    [Fact]
    public void A_Thing_of_a_kind_under_the_one_named_is_neither_used_nor_let_go()
    {
        var oak = _model.Put(Guid.NewGuid(), "Oak");
        _model.Relate(oak, _model.Is, _model.Bound(Tree));
        _model.Hold(_model.Study, oak, _model.Put(Guid.NewGuid(), "an oak", ("number", 1), ("heightMetres", 4.5)));

        var written = Write(fragment => fragment.HoldOnly([Tree], [ATree(1, 4.5)]).Should().Equal(StableIdentifier.DeriveVersion5(_model.Study, "tree:1")));

        written.Retractions.Should().BeEmpty();
    }

    [Fact]
    public void A_Thing_the_study_let_go_is_held_again()
    {
        var letGo = ATreeLetGo(Guid.NewGuid());

        var written = Write(fragment => fragment.HoldOnly([Tree], [ATree(1, 4.5)]).Should().Equal(letGo));

        written.Things.Should().BeEmpty();
        written.Relationships.Should().Equal(new RelationshipEnds(_model.Study, _model.Bound(PlatformRoles.Holding), letGo));
    }

    [Fact]
    public void A_Thing_the_study_holds_is_used_before_one_it_let_go()
    {
        ATreeLetGo(StableIdentifier.DeriveVersion5(_model.Study, "tree:1"));
        var held = HoldATree(1, 4.5);

        var written = Write(fragment => fragment.HoldOnly([Tree], [ATree(1, 4.5)]).Should().Equal(held));

        written.Retractions.Should().BeEmpty();
    }

    [Fact]
    public void Things_with_the_same_number_are_told_apart_by_what_they_stand_for()
    {
        var (oak, elm) = (_model.Put(Guid.NewGuid(), "Oak"), _model.Put(Guid.NewGuid(), "Elm"));
        var oakTree = HoldATree(1, 4.5);
        _model.Relate(oakTree, _model.Bound(OfSpecies), oak);
        var withoutASpecies = HoldATree(1, 4.5);

        IReadOnlyList<Guid> identifiers = [];
        var written = Write(fragment => identifiers = fragment.HoldOnly(
            [Tree],
            [
                ATree(1, 4.5) with { StandsFor = (OfSpecies, elm) }, ATree(1, 4.5) with { StandsFor = (OfSpecies, oak) },
                ATree(1, 4.5) with { StandsFor = (OfSpecies, null) },
            ]));

        var elmTree = StableIdentifier.DeriveVersion5(_model.Study, $"tree:{elm}:1");
        identifiers.Should().Equal(elmTree, oakTree, withoutASpecies);
        written.Relationships.Should().Contain(new RelationshipEnds(elmTree, _model.Bound(OfSpecies), elm)).And.HaveCount(3);
        written.Retractions.Should().BeEmpty();
    }

    [Fact]
    public void The_only_Thing_of_its_kind_needs_no_number()
    {
        var theTree = ATree(1, 4.5) with { Number = null, Words = "tree" };

        var written = Write(fragment => fragment.HoldOnly([Tree], [theTree])).Things.Should().ContainSingle().Subject;

        written.GetProperty("Id").GetGuid().Should().Be(StableIdentifier.DeriveVersion5(_model.Study, "tree"));
        written.GetProperty("Properties").EnumerateObject().Select(property => property.Name).Should().Equal("heightMetres");

        var promoted = _model.Hold(_model.Study, _model.Bound(Tree), _model.Put(Guid.NewGuid(), "the tree", ("heightMetres", 4.5)));
        Write(fragment => fragment.HoldOnly([Tree], [theTree]).Should().Equal(promoted)).Things.Should().BeEmpty();
    }

    [Fact]
    public void A_figure_of_the_study_is_written_only_where_it_differs()
    {
        _model.Put(_model.Study, "Willow Bend Site Study", ("trees", 3), ("shade", 0.5), ("oldest", 80), ("newest", null));

        var written = Write(fragment =>
        {
            fragment.State("trees", WrittenValue.Whole(3));
            fragment.State("shade", WrittenValue.Decimal(0.6));
            fragment.State("oldest", WrittenValue.Whole(null));
            fragment.State("newest", WrittenValue.Whole(null));
            fragment.State("neverStated", WrittenValue.Mark(null));
        });

        var study = written.Things.Should().ContainSingle().Subject;
        study.GetProperty("Id").GetGuid().Should().Be(_model.Study);
        study.GetProperty("Properties").EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo("shade", "oldest");
        ValueOf(study, "oldest").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_shape_is_the_same_whether_the_model_answers_it_as_a_shape_or_as_text(bool asText)
    {
        double[][] line = [[8.1, 47.2], [8.2, 47.3]];
        object shape = new { type = "LineString", coordinates = line };
        _model.Put(_model.Study, "Willow Bend Site Study", ("hedge", asText ? JsonSerializer.Serialize(shape) : shape));

        Write(fragment => fragment.State("hedge", WrittenValue.Shape("LineString", line))).Things.Should().BeEmpty();
        Write(fragment => fragment.State("hedge", WrittenValue.Shape("LineString", new double[][] { [8.1, 47.2], [8.2, 47.4] }))).Things.Should().ContainSingle();
        Write(fragment => fragment.State("hedge", WrittenValue.NoShape)).Things.Should().ContainSingle();
    }

    [Fact]
    public void A_relationship_is_added_and_taken_back_until_only_the_wanted_ones_are_left()
    {
        var (kept, dropped, added) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        _model.Relate(_model.Study, _model.Bound(OfSpecies), kept);
        _model.Relate(_model.Study, _model.Bound(OfSpecies), dropped);

        var written = Write(fragment => fragment.RelateOnlyTo(_model.Study, OfSpecies, [kept, added, added]));

        written.Relationships.Should().Equal(new RelationshipEnds(_model.Study, _model.Bound(OfSpecies), added));
        written.Retractions.Should().Equal(new RelationshipEnds(_model.Study, _model.Bound(OfSpecies), dropped));
    }

    private static NumberedThing ATree(long number, double heightMetres) =>
        new(Tree, number, $"tree {number}", new Dictionary<string, WrittenValue> { ["heightMetres"] = WrittenValue.Decimal(heightMetres) });

    private static JsonElement ValueOf(JsonElement thing, string property) => thing.GetProperty("Properties").GetProperty(property).GetProperty("value");

    private Guid HoldATree(long number, double heightMetres) =>
        _model.Hold(_model.Study, _model.Bound(Tree), _model.Put(Guid.NewGuid(), "a tree", ("number", number), ("heightMetres", heightMetres)));

    private Guid ATreeLetGo(Guid identifier)
    {
        _model.Relate(_model.Put(identifier, "a tree", ("number", 1), ("heightMetres", 4.5)), _model.Is, _model.Bound(Tree));
        return identifier;
    }

    private (IReadOnlyList<JsonElement> Things, IReadOnlyList<RelationshipEnds> Relationships, IReadOnlyList<RelationshipEnds> Retractions) Write(
        Action<StudyFragment> write)
    {
        var fragment = new StudyFragment(StudyReading.Of(_model.Document(), _model.Study, TestRoles, "the trees"));
        write(fragment);
        var written = JsonSerializer.SerializeToElement(fragment.Written("trees counted"));
        return ([.. written.GetProperty("Things").EnumerateArray()], EndsIn("Relationships"), EndsIn("Retractions"));

        IReadOnlyList<RelationshipEnds> EndsIn(string part) => written.GetProperty(part).Deserialize<List<RelationshipEnds>>()!;
    }
}
