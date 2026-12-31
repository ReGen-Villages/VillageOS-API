using System.Text.Json;
using FluentAssertions;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Tributary.Helpers;
using Xunit;

namespace vos.Service.Tributary.Tests;

// The kind relationships sit on the template a registration `is`, and the selector applies traverse rules
// before it closes over `is` ancestors. These pin both halves: the selector asked for, and the
// walk that reads the answer back out of the snapshot it returns.
public class EndpointKindResolverTests
{
    private static readonly Guid Registration = Guid.NewGuid();
    private static readonly Guid Template = Guid.NewGuid();
    private static readonly Guid RootTemplate = Guid.NewGuid();
    private static readonly Guid IsPredicate = Guid.NewGuid();
    private static readonly Guid AuthRole = Guid.NewGuid();
    private static readonly Guid TokenExchange = Guid.NewGuid();

    private static SnapshotThing Thing(Guid id, string name, params string[] properties) =>
        new(id, name, false,
            properties.ToDictionary(p => p, _ => new SnapshotProperty(default, null, null)),
            new Dictionary<string, InheritedPropertySet>(), [], []);

    private static SnapshotRelationship Edge(Guid subject, Guid predicate, Guid target) =>
        new(Guid.NewGuid(), null, subject, predicate, target,
            new Dictionary<string, SnapshotProperty>(), new Dictionary<string, InheritedPropertySet>(), []);

    private static SnapshotDocument Snapshot() => new(0,
        [
            Thing(Registration, "County Parcels"),
            Thing(Template, "EsriEndpoint"),
            Thing(RootTemplate, "Endpoint"),
            Thing(IsPredicate, "is"),
            Thing(AuthRole, "authenticatesBy"),
            Thing(TokenExchange, "TokenExchangeAuthentication", "tokenUrl", "tokenPath"),
        ],
        [
            Edge(Registration, IsPredicate, Template),
            Edge(Template, IsPredicate, RootTemplate),
            Edge(Template, AuthRole, TokenExchange),
        ]);

    [Fact]
    public void SelectorFor_WalksIsBeforeTheRoles_OrTheKindOnTheTemplateIsNeverReached()
    {
        var selector = EndpointKindResolver.SelectorFor(Registration);

        selector.Ids.Should().Equal(
            Registration, LandIntakeRoles.Observed.Id, LandIntakeRoles.Predicate.Id, LandIntakeRoles.HistorySource.Id,
            LandIntakeRoles.EntityKind.Id, LandIntakeRoles.FoundBy.Id, PlatformRoles.Licence.Id, PlatformRoles.Holding.Id);
        selector.IncludeRelationships.Should().BeTrue();
        selector.Traverse![0].Predicate.Should().Be("is");
        selector.Traverse.Select(rule => rule.Predicate).Should().Contain(EndpointKindRoles.All);
    }

    [Fact]
    public void SelectorFor_FollowsTheLicenceRoleAndThenTheHoldingRole_AndCarriesBothRelationshipsByRole()
    {
        var selector = EndpointKindResolver.SelectorFor(Registration);

        selector.Traverse!.Select(rule => rule.PredicateRole).OfType<Guid>()
            .Should().Equal(LandIntakeRoles.FoundBy.Id, PlatformRoles.Licence.Id, PlatformRoles.Holding.Id);
        selector.Traverse.Where(rule => rule.PredicateRole is not null)
            .Should().OnlyContain(rule => rule.Predicate == "" && rule.Direction == "outgoing" && rule.Depth == 1);
        selector.Relationships!.Select(rule => rule.PredicateRole).OfType<Guid>()
            .Should().Contain([PlatformRoles.Licence.Id, PlatformRoles.Holding.Id]);
    }

    // A predicate Thing is not pulled into a snapshot by being a predicate. Traversal adds the Things
    // a relationship points at, and the relationship rules add the relationships themselves — nothing adds
    // the Thing naming the relationship. Resolve matches on that name, so a predicate the selector does not
    // ask for by name is a role that silently matches nothing and reads as "reaches no kind".
    [Fact]
    public void SelectorFor_AsksForEveryPredicateResolveMatchesOn_ByName()
    {
        var selector = EndpointKindResolver.SelectorFor(Registration);

        selector.Names.Should().Contain("is", "the chain walk compares the predicate Thing's name");
        selector.Names.Should().Contain(EndpointKindRoles.All);
    }

    [Fact]
    public void SelectorFor_CarriesIsEachKindRoleAndBindsOutgoingAndNothingIncoming()
    {
        var selector = EndpointKindResolver.SelectorFor(Registration);

        selector.Relationships.Should().NotBeNullOrEmpty();
        selector.Relationships!.Select(rule => rule.Predicate)
            .Should().Contain(["is", RoleBindings.BindsPredicateName, .. EndpointKindRoles.All]);
        selector.Relationships.Should().OnlyContain(rule => rule.Direction == "outgoing");
        selector.IncludeRelationships.Should().BeTrue("the broker refuses rules beside no relationships");
    }

    [Fact]
    public void SelectorFor_CarriesTheSharedRuleForBinds()
    {
        EndpointKindResolver.SelectorFor(Registration).Relationships.Should().Contain(RoleBindings.CarryBindings);
    }

    [Fact]
    public void SelectorFor_CarriesTheKindEachTemplateNamesForItsEntities_ByRole()
    {
        var selector = EndpointKindResolver.SelectorFor(Registration);

        selector.Relationships.Should().ContainSingle(rule => rule.PredicateRole == LandIntakeRoles.EntityKind.Id)
            .Which.Direction.Should().Be("outgoing");
    }

    [Fact]
    public void Resolve_SnapshotWithoutThePredicateThings_ReachesNothing()
    {
        // The failure the selector exists to prevent, checked here so the two cannot come apart unnoticed.
        var snapshot = Snapshot();
        snapshot.Things.RemoveAll(thing => thing.Name is "is" or "authenticatesBy");

        EndpointKindResolver.Resolve(snapshot, Registration).Should().BeEmpty();
    }

    [Fact]
    public void Resolve_KindDeclaredOnTheTemplate_IsReachedFromTheRegistration()
    {
        var resolved = EndpointKindResolver.Resolve(Snapshot(), Registration);

        resolved[EndpointKindRoles.Authentication].Name.Should().Be("TokenExchangeAuthentication");
    }

    [Fact]
    public void Resolve_ATemplateReachedAlongAPredicateNamedIs_IsNotWalked()
    {
        var snapshot = Snapshot();
        var recased = snapshot with
        {
            Things = [.. snapshot.Things.Select(thing => thing.Id == IsPredicate ? thing with { Name = "Is" } : thing)],
        };

        EndpointKindResolver.Resolve(recased, Registration).Should()
            .NotContainKey(EndpointKindRoles.Authentication, "Thing names are matched exactly, case included");
    }

    [Fact]
    public void Resolve_AKindAlongARoleNamedInAnotherCase_IsNotAKind()
    {
        var snapshot = Snapshot();
        var recased = snapshot with
        {
            Things = [.. snapshot.Things.Select(thing => thing.Id == AuthRole ? thing with { Name = "AuthenticatesBy" } : thing)],
        };

        EndpointKindResolver.Resolve(recased, Registration).Should().NotContainKey(EndpointKindRoles.Authentication);
        EndpointKindRoles.IsRole("AuthenticatesBy").Should().BeFalse();
    }

    [Fact]
    public void Resolve_TheKindsRequirements_ComeFromThePropertiesItDeclares()
    {
        EndpointKindResolver.Resolve(Snapshot(), Registration)[EndpointKindRoles.Authentication]
            .Requires.Should().BeEquivalentTo("tokenUrl", "tokenPath");
    }

    [Fact]
    public void Resolve_RoleNoKindIsReachedFor_IsAbsentRatherThanEmpty()
    {
        // Reaching nothing and reaching a kind that requires nothing are different answers, and only
        // the second is a decision the model made.
        EndpointKindResolver.Resolve(Snapshot(), Registration)
            .Should().NotContainKey(EndpointKindRoles.Paging);
    }

    [Fact]
    public void Resolve_RegistrationDeclaringItsOwnKind_BeatsTheTemplates()
    {
        var overridden = Guid.NewGuid();
        var snapshot = Snapshot();
        snapshot.Things.Add(Thing(overridden, "NoAuth"));
        snapshot.Relationships.Insert(0, Edge(Registration, AuthRole, overridden));

        EndpointKindResolver.Resolve(snapshot, Registration)[EndpointKindRoles.Authentication]
            .Name.Should().Be("NoAuth");
    }

    [Fact]
    public void MissingRequirements_EndpointSupplyingEverything_NamesNothing()
    {
        var kind = new ResolvedKind("TokenExchangeAuthentication", ["tokenUrl", "tokenPath"]);

        EndpointKindResolver.MissingRequirements(kind, Effective(
            ("tokenUrl", "https://example.test/token"), ("tokenPath", "access_token")))
            .Should().BeEmpty();
    }

    [Fact]
    public void MissingRequirements_KeyDeclaredButLeftBlank_CountsAsNotSupplied()
    {
        var kind = new ResolvedKind("TokenExchangeAuthentication", ["tokenUrl", "tokenPath"]);

        EndpointKindResolver.MissingRequirements(kind, Effective(
            ("tokenUrl", "  "), ("tokenPath", "access_token")))
            .Should().Equal("tokenUrl");
    }

    [Fact]
    public void MissingRequirements_NoKindReached_NamesNothing()
    {
        EndpointKindResolver.MissingRequirements(null, Effective()).Should().BeEmpty();
    }

    private static readonly Guid HistoryKind = Guid.NewGuid();
    private static readonly Guid BindsPredicate = Guid.NewGuid();

    private static SnapshotDocument WithHistoryKind(Guid registrationIs, bool roleBindsTheKind) => new(0,
        [
            Thing(Registration, "ClimateHistory"),
            Thing(Template, "EsriEndpoint"),
            Thing(HistoryKind, "HistoryEndpoint"),
            Thing(RootTemplate, "Endpoint"),
            Thing(IsPredicate, "is"),
            Thing(BindsPredicate, RoleBindings.BindsPredicateName),
            Thing(LandIntakeRoles.HistorySource.Id, "HistorySource"),
        ],
        [
            Edge(Registration, IsPredicate, registrationIs),
            Edge(HistoryKind, IsPredicate, RootTemplate),
            Edge(Template, IsPredicate, RootTemplate),
            .. roleBindsTheKind ? [Edge(LandIntakeRoles.HistorySource.Id, BindsPredicate, HistoryKind)] : Array.Empty<SnapshotRelationship>(),
        ]);

    [Fact]
    public void An_endpoint_of_the_kind_the_history_source_role_binds_is_a_history_source()
    {
        EndpointKindResolver.IsHistorySource(WithHistoryKind(HistoryKind, roleBindsTheKind: true), Registration)
            .Should().BeTrue();
    }

    [Fact]
    public void An_endpoint_of_another_kind_is_not_a_history_source()
    {
        EndpointKindResolver.IsHistorySource(WithHistoryKind(Template, roleBindsTheKind: true), Registration)
            .Should().BeFalse();
    }

    // A model seeded before the role existed binds nothing, and its sources keep the readings route.
    [Fact]
    public void An_endpoint_in_a_model_binding_no_history_source_kind_is_not_a_history_source()
    {
        EndpointKindResolver.IsHistorySource(WithHistoryKind(HistoryKind, roleBindsTheKind: false), Registration)
            .Should().BeFalse();
    }

    // Handed back as a view nothing can write to, which is what the call path holds and what the
    // check has to be able to read without copying.
    private static IReadOnlyDictionary<string, JsonElement> Effective(params (string Key, string Value)[] entries) =>
        entries.ToDictionary(
            entry => entry.Key,
            entry => JsonDocument.Parse($"\"{entry.Value}\"").RootElement,
            StringComparer.OrdinalIgnoreCase);
}
