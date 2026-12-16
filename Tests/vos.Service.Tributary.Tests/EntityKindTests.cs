using System.Text.Json;
using FluentAssertions;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Tributary.Helpers;
using Xunit;

namespace vos.Service.Tributary.Tests;

public class EntityKindTests
{
    private static readonly Guid Registration = Guid.NewGuid();
    private static readonly Guid Template = Guid.NewGuid();
    private static readonly Guid RootTemplate = Guid.NewGuid();
    private static readonly Guid IsPredicate = Guid.NewGuid();
    private static readonly Guid BindsPredicate = Guid.NewGuid();
    private static readonly Guid EntityKindPredicate = Guid.NewGuid();
    private static readonly Guid Spring = Guid.NewGuid();
    private static readonly Guid Well = Guid.NewGuid();

    private static SnapshotThing Thing(Guid id, string name) =>
        new(id, name, false, new Dictionary<string, SnapshotProperty>(), new Dictionary<string, InheritedPropertySet>(), [], []);

    private static SnapshotRelationship Edge(Guid subject, Guid predicate, Guid target) =>
        new(Guid.NewGuid(), null, subject, predicate, target,
            new Dictionary<string, SnapshotProperty>(), new Dictionary<string, InheritedPropertySet>(), []);

    private static SnapshotDocument Model(
        bool roleBindsThePredicate = true, bool registrationHasATemplate = true, int thingsNamedIs = 1,
        params (Guid Subject, Guid Kind)[] named) => new(0,
        [
            Thing(Registration, "Willow Bend gauges"),
            Thing(Template, "GaugeEndpoint"),
            Thing(RootTemplate, "Endpoint"),
            .. Enumerable.Range(0, thingsNamedIs).Select(index => Thing(index == 0 ? IsPredicate : Guid.NewGuid(), PlatformPredicates.Is)),
            Thing(BindsPredicate, RoleBindings.BindsPredicateName),
            Thing(EntityKindPredicate, LandIntakeRoles.EntityKind.Word),
            Thing(LandIntakeRoles.EntityKind.Id, "EntityKind"),
            Thing(Spring, "Spring"),
            Thing(Well, "Well"),
        ],
        [
            .. registrationHasATemplate
                ? [Edge(Registration, IsPredicate, Template), Edge(Template, IsPredicate, RootTemplate)]
                : Array.Empty<SnapshotRelationship>(),
            .. roleBindsThePredicate
                ? [Edge(LandIntakeRoles.EntityKind.Id, BindsPredicate, EntityKindPredicate)]
                : Array.Empty<SnapshotRelationship>(),
            .. named.Select(declaration => Edge(declaration.Subject, EntityKindPredicate, declaration.Kind)),
        ]);

    [Fact]
    public void A_kind_named_on_the_template_is_the_kind_of_the_registrations_entities()
    {
        EntityKind.Of(Model(named: (RootTemplate, Spring)), Registration)
            .Should().Be(new EntityKind(Spring, IsPredicate));
    }

    [Fact]
    public void A_kind_the_registration_names_itself_is_read_before_its_templates()
    {
        EntityKind.Of(Model(named: [(Template, Well), (Registration, Spring)]), Registration)!.KindId.Should().Be(Spring);
    }

    [Fact]
    public void A_registration_with_no_template_reads_is_from_the_one_thing_of_that_name()
    {
        EntityKind.Of(Model(registrationHasATemplate: false, named: (Registration, Well)), Registration)
            .Should().Be(new EntityKind(Well, IsPredicate));
    }

    [Fact]
    public void A_relationship_whose_predicate_is_not_in_the_model_is_passed_over_when_reading_is()
    {
        var model = Model(registrationHasATemplate: false, named: (Registration, Well));
        var withAnUnknownPredicate = model with
        {
            Relationships = [.. model.Relationships, Edge(Registration, Guid.NewGuid(), Spring)],
        };

        EntityKind.Of(withAnUnknownPredicate, Registration).Should().Be(new EntityKind(Well, IsPredicate));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_registration_with_no_template_in_a_model_without_exactly_one_thing_named_is_has_no_kind(int thingsNamedIs)
    {
        EntityKind.Of(Model(registrationHasATemplate: false, thingsNamedIs: thingsNamedIs, named: (Registration, Well)), Registration)
            .Should().BeNull();
    }

    [Fact]
    public void A_registration_naming_no_kind_has_none()
    {
        EntityKind.Of(Model(), Registration).Should().BeNull();
    }

    [Fact]
    public void A_model_binding_no_entity_kind_predicate_has_no_kind_for_any_registration()
    {
        EntityKind.Of(Model(roleBindsThePredicate: false, named: (Registration, Spring)), Registration).Should().BeNull();
    }

    [Fact]
    public void A_new_entity_is_one_fragment_holding_it_its_first_values_and_its_kind()
    {
        var kind = new EntityKind(Spring, IsPredicate);
        var values = new Dictionary<string, object?> { ["flowLitresPerSecond"] = 2.5, ["condition"] = "clear" };

        var written = JsonSerializer.SerializeToElement(kind.Fragment("Willow Bend spring", values));

        var entityId = RelatedThings.IdentifierOf(Spring, "Willow Bend spring");
        var thing = written.GetProperty("Things").EnumerateArray().ToList().Should().ContainSingle().Which;
        thing.GetProperty("Id").GetGuid().Should().Be(entityId);
        thing.GetProperty("Name").GetString().Should().Be("Willow Bend spring");
        var properties = thing.GetProperty("Properties");
        properties.GetProperty("flowLitresPerSecond").GetProperty("typeInfo").GetString().Should().Be("vos.Double");
        properties.GetProperty("flowLitresPerSecond").GetProperty("value").GetDouble().Should().Be(2.5);
        properties.GetProperty("condition").GetProperty("typeInfo").GetString().Should().Be("vos.String");
        var relationship = written.GetProperty("Relationships").EnumerateArray().ToList().Should().ContainSingle().Which;
        relationship.GetProperty("Subject").GetGuid().Should().Be(entityId);
        relationship.GetProperty("Predicate").GetGuid().Should().Be(IsPredicate);
        relationship.GetProperty("Target").GetGuid().Should().Be(Spring);
    }

    [Fact]
    public void An_entity_is_identified_by_the_version_5_identifier_of_its_kind_and_its_name()
    {
        new EntityKind(Spring, IsPredicate).IdentifierOf("Willow Bend spring")
            .Should().Be(RelatedThings.IdentifierOf(Spring, "Willow Bend spring"))
            .And.NotBe(new EntityKind(Well, IsPredicate).IdentifierOf("Willow Bend spring"));
    }
}
