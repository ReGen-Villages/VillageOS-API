using FluentAssertions;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Tributary.Helpers;
using vos.StableIdentifiers;
using Xunit;

namespace vos.Service.Tributary.Tests;

public class RelatedThingsTests
{
    private const string SourceRole = "hazardAssessmentDataSource";
    private const string ContactRole = "hazardAssessmentContact";

    private static readonly Guid Is = Guid.NewGuid();
    private static readonly Guid Binds = Guid.NewGuid();
    private static readonly Guid GradedFrom = Guid.NewGuid();
    private static readonly Guid ContactedThrough = Guid.NewGuid();
    private static readonly Guid AssessmentKind = Guid.NewGuid();
    private static readonly Guid SourceKind = Guid.NewGuid();
    private static readonly Guid ContactKind = Guid.NewGuid();
    private static readonly Guid Assessment = Guid.NewGuid();

    private static SnapshotThing Thing(Guid id, string name) =>
        new(id, name, false,
            new Dictionary<string, SnapshotProperty>(), new Dictionary<string, InheritedPropertySet>(), [], []);

    private static SnapshotRelationship Edge(Guid subject, Guid predicate, Guid target) =>
        new(Guid.NewGuid(), null, subject, predicate, target,
            new Dictionary<string, SnapshotProperty>(), new Dictionary<string, InheritedPropertySet>(), []);

    private static SnapshotDocument Model(params SnapshotRelationship[] more) =>
        new(0,
            [
                Thing(Is, PlatformPredicates.Is), Thing(Binds, RoleBindings.BindsPredicateName),
                Thing(GradedFrom, "gradedFrom"), Thing(ContactedThrough, "contactedThrough"),
                Thing(RoleIdentity.Of(SourceRole), SourceRole), Thing(RoleIdentity.Of(ContactRole), ContactRole),
                Thing(AssessmentKind, "HazardAssessment"), Thing(SourceKind, "HazardDataSource"), Thing(ContactKind, "HazardContact"),
                Thing(Assessment, "Flood at the site"),
            ],
            [
                Edge(Assessment, Is, AssessmentKind),
                Edge(RoleIdentity.Of(SourceRole), Binds, GradedFrom),
                Edge(RoleIdentity.Of(ContactRole), Binds, ContactedThrough),
                Edge(AssessmentKind, GradedFrom, SourceKind),
                Edge(AssessmentKind, ContactedThrough, ContactKind),
                .. more,
            ]);

    private static readonly IReadOnlyDictionary<string, RelatedKind> HazardKinds = new Dictionary<string, RelatedKind>
    {
        [SourceRole] = new(GradedFrom, SourceKind),
        [ContactRole] = new(ContactedThrough, ContactKind),
    };

    private static RelatedEntry Contact(string? key, string name = "Met office") =>
        new(ContactRole, key, name, new Dictionary<string, object?> { ["phoneNumber"] = "024177000" });

    private static RelatedEntry Source(string? key) =>
        new(SourceRole, key, key ?? "", new Dictionary<string, object?> { ["ownerOrganisation"] = "Muis-et-al" });

    [Fact]
    public void A_related_Things_identifier_is_the_standard_name_based_identifier_of_its_key_under_its_kind()
    {
        RelatedThings.IdentifierOf(SourceKind, "SS-GLOBAL-MUIS")
            .Should().Be(StableIdentifier.DeriveVersion5(SourceKind, "SS-GLOBAL-MUIS"));
    }

    [Fact]
    public void One_key_under_two_kinds_names_two_Things()
    {
        RelatedThings.IdentifierOf(SourceKind, "https://example.org")
            .Should().NotBe(RelatedThings.IdentifierOf(ContactKind, "https://example.org"));
    }

    [Fact]
    public void Two_assessments_naming_the_same_source_relate_to_one_Thing()
    {
        var first = RelatedThings.Plan([Source("SS-GLOBAL-MUIS")], HazardKinds);
        var second = RelatedThings.Plan([Source("SS-GLOBAL-MUIS")], HazardKinds);

        first.Writes.Single().Id.Should().Be(second.Writes.Single().Id);
    }

    [Fact]
    public void Two_contacts_with_one_name_and_different_addresses_are_two_Things()
    {
        var plan = RelatedThings.Plan(
            [Contact("http://www.ncms.ae", "Met office"), Contact("http://www.ncema.gov.ae", "Met office")], HazardKinds);

        plan.Writes.Select(write => write.Id).Distinct().Should().HaveCount(2);
    }

    [Fact]
    public void One_answer_naming_a_Thing_twice_writes_it_once()
    {
        var plan = RelatedThings.Plan([Contact("http://www.ncms.ae"), Contact("http://www.ncms.ae")], HazardKinds);

        plan.Writes.Should().ContainSingle();
    }

    [Fact]
    public void Each_write_carries_the_kind_the_predicate_and_what_the_source_stated()
    {
        var write = RelatedThings.Plan([Source("SS-GLOBAL-MUIS")], HazardKinds).Writes.Single();

        write.KindId.Should().Be(SourceKind);
        write.PredicateId.Should().Be(GradedFrom);
        write.Name.Should().Be("SS-GLOBAL-MUIS");
        write.Properties.Should().ContainKey("ownerOrganisation").WhoseValue.Should().Be("Muis-et-al");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_contact_with_no_key_is_left_out_and_named_and_the_rest_is_still_written(string? key)
    {
        var plan = RelatedThings.Plan([Contact(key, "Civil defence"), Source("SS-GLOBAL-MUIS")], HazardKinds);

        plan.Writes.Should().ContainSingle().Which.KindId.Should().Be(SourceKind);
        plan.LeftOut.Should().ContainSingle().Which.Should().Contain(ContactRole).And.Contain("Civil defence");
    }

    [Fact]
    public void An_entry_whose_role_the_model_does_not_bind_writes_nothing_of_the_reading_and_names_the_role()
    {
        var plan = RelatedThings.Plan(
            [Source("SS-GLOBAL-MUIS"), new RelatedEntry("hazardAssessmentReviewer", "x", "Reviewer", new Dictionary<string, object?>())],
            HazardKinds);

        plan.Writes.Should().BeEmpty();
        plan.UnboundRoles.Should().Equal("hazardAssessmentReviewer");
    }

    [Fact]
    public void A_role_reaches_its_kind_through_the_predicate_it_binds_and_the_subjects_kind_declares()
    {
        var kinds = RelatedThings.Resolve(Model(), Assessment, [SourceRole, ContactRole]);

        kinds[SourceRole].Should().Be(new RelatedKind(GradedFrom, SourceKind));
        kinds[ContactRole].Should().Be(new RelatedKind(ContactedThrough, ContactKind));
    }

    [Fact]
    public void A_declaration_on_a_kind_further_up_the_subjects_chain_is_found()
    {
        var gradedAssessmentKind = Guid.NewGuid();
        var model = Model() with
        {
            Things = [.. Model().Things, Thing(gradedAssessmentKind, "GradedHazardAssessment")],
            Relationships =
            [
                .. Model().Relationships.Where(edge => !(edge.SubjectId == Assessment && edge.PredicateId == Is)),
                Edge(Assessment, Is, gradedAssessmentKind),
                Edge(gradedAssessmentKind, Is, AssessmentKind),
            ],
        };

        RelatedThings.Resolve(model, Assessment, [SourceRole])[SourceRole].KindId.Should().Be(SourceKind);
    }

    [Fact]
    public void A_role_the_model_binds_to_nothing_is_not_resolved()
    {
        var kinds = RelatedThings.Resolve(Model(), Assessment, ["hazardAssessmentReviewer"]);

        kinds.Should().NotContainKey("hazardAssessmentReviewer");
    }

    [Fact]
    public void A_role_whose_predicate_the_subjects_kind_does_not_declare_is_not_resolved()
    {
        var otherSubject = Guid.NewGuid();
        var model = Model() with { Things = [.. Model().Things, Thing(otherSubject, "A site")] };

        RelatedThings.Resolve(model, otherSubject, [SourceRole]).Should().NotContainKey(SourceRole);
    }

    [Fact]
    public void The_read_asks_for_the_subject_and_each_role_and_follows_the_subjects_kinds_and_the_roles_bindings()
    {
        var selector = RelatedThings.SelectorFor(Assessment, [SourceRole, ContactRole]);

        selector.Ids.Should().Contain([Assessment, RoleIdentity.Of(SourceRole), RoleIdentity.Of(ContactRole)]);
        selector.Traverse.Should().Contain(RoleBindings.FollowBindings);
        selector.Traverse.Should().Contain(rule => rule.Predicate == PlatformPredicates.Is);
        selector.IncludeRelationships.Should().BeTrue();
    }
}
