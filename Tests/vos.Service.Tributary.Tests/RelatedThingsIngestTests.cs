using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using vos.Service.Shared;
using vos.Service.Shared.Subscriptions;
using vos.Service.Tributary.Helpers;
using vos.Service.Tributary.Services;
using Xunit;
using static vos.Service.Tributary.Tests.HazardRelatedModel;

namespace vos.Service.Tributary.Tests;

public class RelatedThingsIngestTests
{
    private const string Grading = "\"properties\":{\"hazardLevel\":\"High\"}";
    private const string SourceEntry =
        "{\"role\":\"hazardAssessmentDataSource\",\"key\":\"SS-GLOBAL-MUIS\",\"name\":\"SS-GLOBAL-MUIS\",\"properties\":{\"ownerOrganisation\":\"Muis-et-al\"}}";

    private static string ContactEntry(string? key) =>
        "{\"role\":\"hazardAssessmentContact\","
        + (key is null ? "" : $"\"key\":\"{key}\",")
        + "\"name\":\"Met office\",\"properties\":{\"phoneNumber\":\"024177000\"}}";

    private static readonly string BothRelated = $"{{{Grading},\"related\":[{SourceEntry},{ContactEntry("https://met.example/")}]}}";

    private readonly Guid _endpoint = Guid.NewGuid();
    private readonly IEndpointMyceliumClient _client = Substitute.For<IEndpointMyceliumClient>();
    private readonly ISubscriptionClient _snapshots = Substitute.For<ISubscriptionClient>();
    private readonly List<object> _fragments = [];

    public RelatedThingsIngestTests()
    {
        _client.ApplyFragmentAsync(Arg.Do<object>(_fragments.Add), Arg.Any<CancellationToken>()).Returns(true);
        _client.RelateUnlessHeldAsync(default, default, default, default).ReturnsForAnyArgs(true);
        _client.SubmitObservationsAsync(default, default!, default).ReturnsForAnyArgs(BrokerAnswer.Done);
        _client.FindThingByNameAsync(PlatformPredicates.Is, Arg.Any<CancellationToken>())
            .Returns(ThingLookup.Found(new MyceliumClient.MyceliumThing(Is, PlatformPredicates.Is)));
        _snapshots.ReadSnapshotAsync(Arg.Any<SubscriptionSelector>(), Arg.Any<CancellationToken>())
            .Returns(new SnapshotReadResult(0, Model()));
    }

    private Task<ObservationIngestResult> Ingest(
        string reading, bool observedPredicateKnown = true, ISubscriptionClient? snapshots = null) =>
        new ObservationIngestService(_client, snapshots ?? _snapshots, new ModelClock()).CreateObservationsAsync(
            _endpoint, new JsonataTransform(reading), "{\"x\":1}", Assessment,
            alreadyObserved: new ObservedEdges(
                observedPredicateKnown ? ObservedEdges.CreatedPredicateId : null, new HashSet<Guid> { Assessment }, null));

    private JsonElement RelatedFragment() =>
        JsonSerializer.SerializeToElement(_fragments.Should().ContainSingle().Subject);

    private static JsonElement Member(JsonElement element, string name) =>
        element.EnumerateObject()
            .Single(member => string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase))
            .Value;

    private static IEnumerable<JsonElement> Each(JsonElement fragment, string name) => Member(fragment, name).EnumerateArray();

    private static string Text(JsonElement element, string name) => Member(element, name).ToString();

    private static IEnumerable<(Guid Subject, Guid Predicate, Guid Target)> Relationships(JsonElement fragment) =>
        Each(fragment, "Relationships").Select(relationship => (
            Guid.Parse(Text(relationship, "Subject")),
            Guid.Parse(Text(relationship, "Predicate")),
            Guid.Parse(Text(relationship, "Target"))));

    private static Guid SourceThing => RelatedThings.IdentifierOf(SourceKind, "SS-GLOBAL-MUIS");
    private static Guid ContactThing => RelatedThings.IdentifierOf(ContactKind, "https://met.example/");

    [Fact]
    public async Task A_reading_naming_related_Things_writes_each_with_its_kind_and_the_subjects_relationship_in_one_fragment()
    {
        var result = await Ingest(BothRelated);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        var fragment = RelatedFragment();
        Each(fragment, "Things").Select(thing => (Guid.Parse(Text(thing, "Id")), Text(thing, "Name")))
            .Should().BeEquivalentTo([(SourceThing, "SS-GLOBAL-MUIS"), (ContactThing, "Met office")]);
        Relationships(fragment).Should().Contain([
            (SourceThing, Is, SourceKind),
            (ContactThing, Is, ContactKind),
            (Assessment, GradedFrom, SourceThing),
            (Assessment, ContactedThrough, ContactThing),
        ]);
    }

    [Fact]
    public async Task Each_related_Thing_carries_the_values_the_source_stated()
    {
        await Ingest(BothRelated);

        var contact = Each(RelatedFragment(), "Things").Single(thing => Guid.Parse(Text(thing, "Id")) == ContactThing);
        Text(contact, "Properties").Should().Contain("phoneNumber").And.Contain("024177000");
    }

    [Fact]
    public async Task Each_related_value_carries_the_type_its_kind_declares()
    {
        await Ingest(BothRelated);

        var source = Each(RelatedFragment(), "Things").Single(thing => Guid.Parse(Text(thing, "Id")) == SourceThing);
        Text(Member(Member(source, "Properties"), "ownerOrganisation"), "typeInfo").Should().Be(TextType);
    }

    [Fact]
    public async Task A_value_the_kind_does_not_declare_is_left_out_and_named_and_the_rest_is_written()
    {
        const string sourceWithUndeclared =
            "{\"role\":\"hazardAssessmentDataSource\",\"key\":\"SS-GLOBAL-MUIS\",\"name\":\"SS-GLOBAL-MUIS\",\"properties\":{\"ownerOrganisation\":\"Muis-et-al\",\"licence\":\"open\"}}";

        var result = await Ingest($"{{{Grading},\"related\":[{sourceWithUndeclared}]}}");

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        result.LeftOut.Should().ContainSingle().Which.Should().Contain(SourceRole).And.Contain("licence");
        var source = Each(RelatedFragment(), "Things").Single();
        Text(source, "Properties").Should().Contain("ownerOrganisation").And.NotContain("licence");
    }

    [Fact]
    public async Task Each_related_Thing_is_observed_by_the_endpoint_in_the_same_fragment()
    {
        await Ingest(BothRelated);

        Relationships(RelatedFragment()).Should().Contain([
            (_endpoint, ObservedEdges.CreatedPredicateId, SourceThing),
            (_endpoint, ObservedEdges.CreatedPredicateId, ContactThing),
        ]);
    }

    [Fact]
    public async Task The_related_Things_are_written_after_the_subjects_values()
    {
        await Ingest(BothRelated);

        Received.InOrder(() =>
        {
            _client.SubmitObservationsAsync(Assessment, Arg.Any<IReadOnlyList<ObservationSample>>(), Arg.Any<CancellationToken>());
            _client.ApplyFragmentAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task The_read_asks_for_the_subject_and_the_roles_the_reading_names_once()
    {
        await Ingest(BothRelated);

        var expected = RelatedThings.SelectorFor(Assessment, [SourceRole, ContactRole]);
        await _snapshots.Received(1).ReadSnapshotAsync(
            Arg.Is<SubscriptionSelector>(selector =>
                selector.Ids!.ToHashSet().SetEquals(expected.Ids!)
                && selector.Traverse!.Count == expected.Traverse!.Count),
            Arg.Any<CancellationToken>());
    }

    private void SourceAlreadyHolds(string ownerOrganisation) =>
        _snapshots.ReadSnapshotAsync(
                Arg.Is<SubscriptionSelector>(selector => selector.Ids!.Contains(SourceThing)), Arg.Any<CancellationToken>())
            .Returns(new SnapshotReadResult(0, new SnapshotDocument(0,
                [
                    Thing(SourceThing, "SS-GLOBAL-MUIS") with
                    {
                        Properties = new Dictionary<string, SnapshotProperty>
                        {
                            ["ownerOrganisation"] = new(JsonSerializer.SerializeToElement(ownerOrganisation), TextType, null),
                        },
                    },
                ],
                [])));

    [Fact]
    public async Task The_related_Things_are_read_by_their_identifiers_before_any_write()
    {
        await Ingest(BothRelated);

        Received.InOrder(() =>
        {
            _snapshots.ReadSnapshotAsync(
                Arg.Is<SubscriptionSelector>(selector =>
                    selector.Ids!.ToHashSet().SetEquals(new[] { SourceThing, ContactThing })),
                Arg.Any<CancellationToken>());
            _client.SubmitObservationsAsync(Assessment, Arg.Any<IReadOnlyList<ObservationSample>>(), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task A_value_the_related_Thing_already_holds_is_not_written_again()
    {
        SourceAlreadyHolds("Muis-et-al");

        var result = await Ingest(BothRelated);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        var things = Each(RelatedFragment(), "Things").ToList();
        Text(things.Single(thing => Guid.Parse(Text(thing, "Id")) == SourceThing), "Properties")
            .Should().NotContain("ownerOrganisation");
        Text(things.Single(thing => Guid.Parse(Text(thing, "Id")) == ContactThing), "Properties")
            .Should().Contain("phoneNumber");
        Relationships(RelatedFragment()).Should().Contain((Assessment, GradedFrom, SourceThing));
    }

    [Fact]
    public async Task A_value_that_differs_from_the_one_the_related_Thing_holds_is_written()
    {
        SourceAlreadyHolds("An earlier owner");

        await Ingest(BothRelated);

        var source = Each(RelatedFragment(), "Things").Single(thing => Guid.Parse(Text(thing, "Id")) == SourceThing);
        Text(source, "Properties").Should().Contain("Muis-et-al");
    }

    [Fact]
    public async Task A_read_of_the_related_Things_the_broker_cannot_answer_now_fails_as_one_to_try_again_and_writes_nothing()
    {
        _snapshots.ReadSnapshotAsync(
                Arg.Is<SubscriptionSelector>(selector => selector.Ids!.Contains(SourceThing)), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("busy", null, HttpStatusCode.ServiceUnavailable));

        var result = await Ingest(BothRelated);

        result.Success.Should().BeFalse();
        result.CanBeTriedAgain.Should().BeTrue();
        await _client.DidNotReceiveWithAnyArgs().SubmitObservationsAsync(default, default!, default);
        _fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_read_of_the_related_Things_before_the_broker_gives_a_token_fails_as_one_to_try_again_and_writes_nothing()
    {
        var snapshots = new SubscriptionClient(
            Substitute.For<IHttpClientFactory>(), NullLogger.Instance, "http://broker.invalid",
            tokenProvider: () => Task.FromResult<string?>(null));

        var result = await Ingest(BothRelated, snapshots: snapshots);

        result.Success.Should().BeFalse();
        result.CanBeTriedAgain.Should().BeTrue();
        await _client.DidNotReceiveWithAnyArgs().SubmitObservationsAsync(default, default!, default);
        _fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_reading_naming_no_related_Thing_reads_nothing_more_and_writes_no_fragment()
    {
        var result = await Ingest($"{{{Grading}}}");

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        await _snapshots.DidNotReceiveWithAnyArgs().ReadSnapshotAsync(default!, default);
        _fragments.Should().BeEmpty();
        await _client.Received(1).SubmitObservationsAsync(
            Assessment, Arg.Any<IReadOnlyList<ObservationSample>>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_related_entry_with_no_key_is_left_out_and_named_and_the_grading_and_the_rest_are_written(string? key)
    {
        var result = await Ingest($"{{{Grading},\"related\":[{SourceEntry},{ContactEntry(key)}]}}");

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        result.LeftOut.Should().ContainSingle().Which.Should().Contain(ContactRole).And.Contain("Met office");
        await _client.Received(1).SubmitObservationsAsync(
            Assessment, Arg.Any<IReadOnlyList<ObservationSample>>(), Arg.Any<CancellationToken>());
        Each(RelatedFragment(), "Things").Select(thing => Guid.Parse(Text(thing, "Id")))
            .Should().Equal(SourceThing);
    }

    [Fact]
    public async Task A_related_entry_with_no_name_is_left_out_and_named_by_its_key_and_the_rest_is_written()
    {
        const string unnamedContact =
            "{\"role\":\"hazardAssessmentContact\",\"key\":\"https://met.example/\",\"properties\":{\"phoneNumber\":\"024177000\"}}";

        var result = await Ingest($"{{{Grading},\"related\":[{SourceEntry},{unnamedContact}]}}");

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        result.LeftOut.Should().ContainSingle().Which.Should().Contain(ContactRole).And.Contain("https://met.example/");
        Each(RelatedFragment(), "Things").Select(thing => Guid.Parse(Text(thing, "Id")))
            .Should().Equal(SourceThing);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[{\"key\":\"x\",\"name\":\"x\",\"properties\":{}}]")]
    [InlineData("[{\"role\":\"hazardAssessmentContact\",\"key\":\"x\",\"name\":\"x\"}]")]
    public async Task A_related_list_that_is_not_a_list_of_entries_with_a_role_and_values_fails_the_reshape_and_writes_nothing(string related)
    {
        var result = await Ingest($"{{{Grading},\"related\":{related}}}");

        result.Success.Should().BeFalse();
        result.Detail.Should().Contain("related");
        await _snapshots.DidNotReceiveWithAnyArgs().ReadSnapshotAsync(default!, default);
        await _client.DidNotReceiveWithAnyArgs().SubmitObservationsAsync(default, default!, default);
    }

    [Fact]
    public async Task A_role_the_model_does_not_bind_writes_no_related_Thing_names_the_role_and_still_writes_the_grading()
    {
        var reviewer = "{\"role\":\"hazardAssessmentReviewer\",\"key\":\"x\",\"name\":\"Reviewer\",\"properties\":{}}";

        var result = await Ingest($"{{{Grading},\"related\":[{SourceEntry},{reviewer}]}}");

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        result.UnboundRoles.Should().Equal("hazardAssessmentReviewer");
        _fragments.Should().BeEmpty();
        await _client.Received(1).SubmitObservationsAsync(
            Assessment, Arg.Any<IReadOnlyList<ObservationSample>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_refused_related_fragment_fails_the_call_with_the_brokers_reason()
    {
        _client.ApplyFragmentAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("400: a related Thing names no kind", null, HttpStatusCode.BadRequest));

        var result = await Ingest(BothRelated);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("related").And.Contain("a related Thing names no kind");
    }

    [Fact]
    public async Task A_related_write_whose_observed_predicate_the_model_refuses_fails_the_call_naming_the_predicate_and_the_reason()
    {
        _client.ApplyFragmentAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("400: the predicate is refused", null, HttpStatusCode.BadRequest));

        var result = await Ingest(BothRelated, observedPredicateKnown: false);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain($"'{ObservedEdges.PredicateName}' predicate").And.Contain("the predicate is refused");
    }

    [Fact]
    public async Task A_read_of_the_roles_and_the_subjects_kinds_the_broker_cannot_answer_now_fails_as_one_to_try_again_and_writes_nothing()
    {
        _snapshots.ReadSnapshotAsync(Arg.Any<SubscriptionSelector>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("busy", null, HttpStatusCode.ServiceUnavailable));

        var result = await Ingest(BothRelated);

        result.Success.Should().BeFalse();
        result.CanBeTriedAgain.Should().BeTrue();
        await _client.DidNotReceiveWithAnyArgs().SubmitObservationsAsync(default, default!, default);
        _fragments.Should().BeEmpty();
    }
}
