using System.Net;
using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Tributary.Helpers;
using vos.Service.Tributary.Services;
using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace vos.Service.Tributary.Tests;

public class ObservationIngestServiceTests
{
    private static readonly EntityKind Kind = new(Guid.NewGuid(), Guid.NewGuid());

    private const string TheBrokersReason = "409: the stand-in refused this write";

    private static HttpRequestException Refusal(HttpStatusCode status = HttpStatusCode.Conflict) =>
        new($"The broker refused the write ({TheBrokersReason})", null, status);

    [Fact]
    public void TryTransform_WithValidJsonAndExpression_ReturnsNormalizedJson()
    {
        var sut = CreateService();
        var query = new JsonataTransform("{\"value\":hourly.temperature_2m[0]}");
        var upstream = """
        {
          "hourly": {
            "temperature_2m": [5.8, 6.1]
          }
        }
        """;

        var ok = sut.TryTransform(upstream, query, out var transformed, out var error);

        ok.Should().BeTrue();
        error.Should().BeEmpty();
        transformed.Should().Be("{\"value\":5.8}");
    }

    [Fact]
    public void TryTransform_WithNonJsonBody_ReturnsError()
    {
        var sut = CreateService();
        var query = new JsonataTransform("{\"x\":1}");

        var ok = sut.TryTransform("not-json", query, out _, out var error);

        ok.Should().BeFalse();
        error.Should().Contain("not valid JSON");
    }

    [Fact]
    public void TryTransform_AnExpressionMatchingNothing_IsANullAndNotTheWordUndefined()
    {
        var sut = CreateService();

        var ok = sut.TryTransform("{\"hourly\":{}}", new JsonataTransform("hourly.temperature_2m[0]"), out var transformed, out _);

        ok.Should().BeTrue();
        transformed.Should().Be("null");
    }

    [Fact]
    public void TryTransform_QueryEvalReturnsScalar_NormalizedToJson()
    {
        var sut = CreateService();
        var query = new JsonataTransform("x");

        var ok = sut.TryTransform("{\"x\":42}", query, out var transformed, out _);

        ok.Should().BeTrue();
        transformed.Should().Be("42");
    }

    [Fact]
    public void TryTransform_QueryReturnsRawStringConcat_TryNormalizeJsonFallsBackToSerialize()
    {
        var sut = CreateService();
        var query = new JsonataTransform("name & \"hello\"");

        var ok = sut.TryTransform("{\"name\":\"abc\"}", query, out var transformed, out _);

        ok.Should().BeTrue();
        transformed.Should().Be("\"abchello\"");
    }

    [Fact]
    public void TryTransform_QueryEvalThrows_ReturnsErrorFromOuterCatch()
    {
        var sut = CreateService();
        var query = new JsonataTransform("$noSuchFunction()");

        var ok = sut.TryTransform("{\"x\":1}", query, out _, out var error);

        ok.Should().BeFalse();
        error.Should().NotBeEmpty();
    }

    [Fact]
    public void Bug10633_TryTransform_RunningOutOfMemory_IsNotReportedAsAWrongRule()
    {
        var sut = CreateService(new ModelClock(new ClockOutOfMemory()));

        var reshape = () => sut.TryTransform("{}", new JsonataTransform("$millis()"), out _, out _);

        var thrown = reshape.Should().Throw<Exception>().Which;
        WithEveryErrorInside(thrown).Should().Contain(error => error is OutOfMemoryException);
    }

    private static IEnumerable<Exception> WithEveryErrorInside(Exception error)
    {
        for (var inside = error; inside is not null; inside = inside.InnerException)
            yield return inside;
    }

    [Fact]
    public async Task ExistingEntity_IsRelatedToTheEndpointThatWroteOntoIt()
    {
        var endpointThingId = Guid.NewGuid();
        var observedId = ObservedEdges.CreatedPredicateId;
        var client = Substitute.For<IEndpointMyceliumClient>();
        var entityId = Held(client, "Sensor-1");
        client.SubmitObservationsAsync(entityId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var query = new JsonataTransform("{\"name\":\"Sensor-1\",\"properties\":{\"temp\":5.8}}");
        var result = await sut.CreateObservationsAsync(endpointThingId, query, "{\"x\":1}", entityKind: Kind);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        await client.Received(1).RelateUnlessHeldAsync(endpointThingId, observedId, entityId);
    }

    [Fact]
    public async Task A_model_binding_no_observed_predicate_gets_one_created_and_bound_then_related_through()
    {
        var endpointThingId = Guid.NewGuid();
        var isPredicate = Guid.NewGuid();
        var binds = Guid.NewGuid();
        var predicateRoot = Guid.NewGuid();
        var client = Substitute.For<IEndpointMyceliumClient>();
        var entityId = Held(client, "Sensor-1");
        client.FindThingByNameAsync("is").Returns(ThingLookup.Found(new MyceliumClient.MyceliumThing(isPredicate, "is")));
        client.FindThingByNameAsync(RoleBindings.BindsPredicateName)
            .Returns(ThingLookup.Found(new MyceliumClient.MyceliumThing(binds, RoleBindings.BindsPredicateName)));
        object? applied = null;
        client.ApplyFragmentAsync(Arg.Do<object>(fragment => applied = fragment)).Returns(Task.CompletedTask);
        client.SubmitObservationsAsync(entityId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(endpointThingId,
            new JsonataTransform("{\"name\":\"Sensor-1\",\"properties\":{\"temp\":5.8}}"), "{\"x\":1}",
            alreadyObserved: new ObservedEdges(null, new HashSet<Guid>(), predicateRoot), entityKind: Kind);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        JsonSerializer.Serialize(applied).Should().Be(
            JsonSerializer.Serialize(ObservedEdges.CreationFragment(isPredicate, binds, predicateRoot)));
        await client.Received(1).RelateUnlessHeldAsync(endpointThingId, ObservedEdges.CreatedPredicateId, entityId);
    }

    [Fact]
    public async Task A_model_whose_role_binds_another_predicate_is_related_through_that_one_and_nothing_is_created()
    {
        var endpointThingId = Guid.NewGuid();
        var seenBy = Guid.NewGuid();
        var client = Substitute.For<IEndpointMyceliumClient>();
        var entityId = Held(client, "Sensor-1");
        client.SubmitObservationsAsync(entityId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(endpointThingId,
            new JsonataTransform("{\"name\":\"Sensor-1\",\"properties\":{\"temp\":5.8}}"), "{\"x\":1}",
            alreadyObserved: new ObservedEdges(seenBy, new HashSet<Guid>(), null), entityKind: Kind);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        await client.Received(1).RelateUnlessHeldAsync(endpointThingId, seenBy, entityId);
        await client.DidNotReceive().ApplyFragmentAsync(Arg.Any<object>());
    }

    [Fact]
    public async Task NamedEntity_TheCallsCancellationReachesTheWrite()
    {
        var observedId = ObservedEdges.CreatedPredicateId;
        using var call = new CancellationTokenSource();
        var client = Substitute.For<IEndpointMyceliumClient>();
        var entityId = Held(client, "Sensor-1", call.Token);
        client.SubmitObservationsAsync(entityId, Arg.Any<IReadOnlyList<ObservationSample>>(), call.Token).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var query = new JsonataTransform("{\"name\":\"Sensor-1\",\"properties\":{\"temp\":5.8}}");
        var result = await sut.CreateObservationsAsync(
            Guid.NewGuid(), query, "{\"x\":1}", cancellationToken: call.Token, entityKind: Kind);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        await client.Received(1).ApplyFragmentAsync(Arg.Any<object>(), call.Token);
        await client.Received(1).RelateUnlessHeldAsync(Arg.Any<Guid>(), observedId, entityId, call.Token);
        await client.Received(1).SubmitObservationsAsync(
            entityId, Arg.Any<IReadOnlyList<ObservationSample>>(), call.Token);
    }

    [Fact]
    public async Task SuppliedSubject_IsRelatedToTheEndpointThatWroteOntoIt()
    {
        var endpointThingId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var observedId = ObservedEdges.CreatedPredicateId;
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.SubmitObservationsAsync(subjectId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var query = new JsonataTransform("{\"properties\":{\"v\":1}}");
        var result = await sut.CreateObservationsAsync(endpointThingId, query, "{\"x\":1}", subjectId);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        await client.Received(1).RelateUnlessHeldAsync(endpointThingId, observedId, subjectId);
    }

    [Fact]
    public async Task PredicateCameFromTheSnapshot_TheEdgeGoesThroughItWithoutALookup()
    {
        // Every write onto a site a source has not been asked about before takes this path, so the
        // lookup it saves is not a rare one.
        var endpointThingId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var observedId = ObservedEdges.CreatedPredicateId;
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.SubmitObservationsAsync(subjectId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(
            endpointThingId, new JsonataTransform("{\"properties\":{\"v\":1}}"), "{\"x\":1}", subjectId,
            new ObservedEdges(observedId, new HashSet<Guid>(), null));

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        await client.Received(1).RelateUnlessHeldAsync(endpointThingId, observedId, subjectId);
        await client.DidNotReceive().FindThingByNameAsync(Arg.Any<string>());
    }

    [Fact]
    public async Task SuppliedSubjectAndTheEdgeIsRefused_WritesNoValuesEither()
    {
        // The relationship goes in before the values, so a refused relationship leaves nothing on the site that
        // cannot be walked back to what produced it.
        var subjectId = Guid.NewGuid();
        var observedId = ObservedEdges.CreatedPredicateId;
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.RelateUnlessHeldAsync(Arg.Any<Guid>(), observedId, subjectId).ThrowsAsync(Refusal());
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(
            Guid.NewGuid(), new JsonataTransform("{\"properties\":{\"v\":1}}"), "{\"x\":1}", subjectId);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("relate entity to endpoint").And.Contain(TheBrokersReason);
        await client.DidNotReceive().SubmitObservationsAsync(
            Arg.Any<Guid>(), Arg.Any<IReadOnlyList<ObservationSample>>());
    }

    [Fact]
    public async Task SubjectAlreadyObserved_WritesNoSecondEdge()
    {
        // Discovery run twice over one site. The values are written again; the relationship saying where they
        // came from is already there, and a second one beside it says nothing the first did not.
        var endpointThingId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.SubmitObservationsAsync(subjectId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var query = new JsonataTransform("{\"properties\":{\"v\":1}}");
        var result = await sut.CreateObservationsAsync(
            endpointThingId, query, "{\"x\":1}", subjectId, Already(subjectId));

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        result.ObservationsSubmitted.Should().Be(1);
        await client.DidNotReceive().RelateUnlessHeldAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>());
    }

    [Fact]
    public async Task SuppliedSubjectAndTheReadingCarriesNoValues_WritesNoEdge()
    {
        // A source can answer for a site it holds nothing about. A relationship here would say the source
        // produced a value for the site when it produced none.
        var client = Substitute.For<IEndpointMyceliumClient>();
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(
            Guid.NewGuid(), new JsonataTransform("{\"properties\":{}}"), "{\"x\":1}", Guid.NewGuid());

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        await client.DidNotReceive().RelateUnlessHeldAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>());
    }

    [Fact]
    public async Task ExistingEntity_WritesAllReadingsAsObservations_NoThingCreated()
    {
        var endpointThingId = Guid.NewGuid();
        var client = Substitute.For<IEndpointMyceliumClient>();
        var entityId = Held(client, "Sensor-1");
        client.SubmitObservationsAsync(entityId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var query = new JsonataTransform("readings.{\"name\":\"Sensor-1\",\"properties\":{\"temp\":temp},\"observedAt\":at}");
        var upstream = """{"readings":[{"temp":5.8,"at":"2026-03-03T00:00:00Z"},{"temp":6.1,"at":"2026-03-03T01:00:00Z"}]}""";

        var result = await sut.CreateObservationsAsync(
            endpointThingId, query, upstream, alreadyObserved: Already(entityId), entityKind: Kind);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        result.EntitiesTouched.Should().Be(1);
        result.ObservationsSubmitted.Should().Be(2);
        await client.DidNotReceive().ApplyFragmentAsync(Arg.Any<object>());
        await client.Received(1).SubmitObservationsAsync(entityId,
            Arg.Is<IReadOnlyList<ObservationSample>>(s => s.Count == 2 && s.All(x => x.Property == "temp")));
    }

    [Fact]
    public async Task NewEntity_IsWrittenWithItsFirstValuesAndItsKindInOneFragment_SetsMode_RelatesToSource_ObservesRemaining()
    {
        var endpointThingId = Guid.NewGuid();
        var entityId = Kind.IdentifierOf("Sensor-1");
        var observedId = ObservedEdges.CreatedPredicateId;
        var client = Substitute.For<IEndpointMyceliumClient>();
        var fragments = new List<string>();
        client.ApplyFragmentAsync(Arg.Do<object>(fragment => fragments.Add(JsonSerializer.Serialize(fragment)))).Returns(Task.CompletedTask);
        client.SubmitObservationsAsync(entityId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var query = new JsonataTransform("readings.{\"name\":\"Sensor-1\",\"properties\":{\"temp\":temp}}");
        var upstream = """{"readings":[{"temp":5.8},{"temp":6.1}]}""";

        var result = await sut.CreateObservationsAsync(endpointThingId, query, upstream, entityKind: Kind);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        result.EntitiesTouched.Should().Be(1);
        result.ObservationsSubmitted.Should().Be(1);
        fragments.Should().Contain(JsonSerializer.Serialize(
            Kind.Fragment("Sensor-1", new Dictionary<string, object?> { ["temp"] = JsonSerializer.SerializeToElement(5.8) })));
        await client.Received(1).SetPropertyModeAsync(entityId, "temp", "SampledByTime", 60);
        await client.Received(1).RelateUnlessHeldAsync(endpointThingId, observedId, entityId);
        await client.Received(1).SubmitObservationsAsync(entityId,
            Arg.Is<IReadOnlyList<ObservationSample>>(s => s.Count == 1));
    }

    [Fact]
    public async Task MultipleEntities_AreGroupedAndTouchedOnce()
    {
        var endpointThingId = Guid.NewGuid();
        var observedId = ObservedEdges.CreatedPredicateId;
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.SubmitObservationsAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var query = new JsonataTransform("items.{\"name\":name,\"properties\":{\"v\":value}}");
        var upstream = """{"items":[{"name":"A","value":1},{"name":"B","value":2},{"name":"A","value":3}]}""";

        var result = await sut.CreateObservationsAsync(endpointThingId, query, upstream, entityKind: Kind);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        result.EntitiesTouched.Should().Be(2); // A and B, each created once
        await client.Received(1).SetPropertyModeAsync(Kind.IdentifierOf("A"), "v", Arg.Any<string>(), Arg.Any<int?>());
        await client.Received(1).SetPropertyModeAsync(Kind.IdentifierOf("B"), "v", Arg.Any<string>(), Arg.Any<int?>());
        await client.Received(2).RelateUnlessHeldAsync(endpointThingId, observedId, Arg.Any<Guid>());
        await client.Received(3).ApplyFragmentAsync(Arg.Any<object>());
    }

    [Fact]
    public async Task A_bulk_fetch_whose_registration_names_no_kind_writes_nothing_and_reports_the_role_unbound()
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"Sensor-1\",\"properties\":{\"temp\":5.8}}"), "{\"x\":1}");

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        result.EntitiesTouched.Should().Be(0);
        result.UnboundRoles.Should().Equal(LandIntakeRoles.EntityKind.Word);
        client.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task ObservedAt_IsParsedFromReading()
    {
        IReadOnlyList<ObservationSample>? captured = null;
        var client = Substitute.For<IEndpointMyceliumClient>();
        var entityId = Held(client, "S");
        client.SubmitObservationsAsync(entityId, Arg.Do<IReadOnlyList<ObservationSample>>(s => captured = s)).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var query = new JsonataTransform("{\"name\":\"S\",\"properties\":{\"v\":1},\"observedAt\":\"2026-03-03T12:00:00Z\"}");
        var result = await sut.CreateObservationsAsync(
            Guid.NewGuid(), query, "{\"x\":1}", alreadyObserved: Already(entityId), entityKind: Kind);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        captured.Should().NotBeNull();
        captured![0].ObservedAt.Should().Be(new DateTime(2026, 3, 3, 12, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task ObservedAt_LeftUnsetWhenTheReadingNamesNoTime()
    {
        IReadOnlyList<ObservationSample>? captured = null;
        var client = Substitute.For<IEndpointMyceliumClient>();
        var entityId = Held(client, "S");
        client.SubmitObservationsAsync(entityId, Arg.Do<IReadOnlyList<ObservationSample>>(s => captured = s)).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var query = new JsonataTransform("{\"name\":\"S\",\"properties\":{\"v\":1}}");
        var result = await sut.CreateObservationsAsync(
            Guid.NewGuid(), query, "{\"x\":1}", alreadyObserved: Already(entityId), entityKind: Kind);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        captured.Should().NotBeNull();
        captured![0].ObservedAt.Should().BeNull(
            "Mycelium stamps an undated sample from the model clock, which a run can anchor away "
            + "from real time — stamping here would use this process's wall clock instead");
    }

    [Fact]
    public async Task TransformFails_ReturnsFailure_AndTouchesNothing()
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(), new JsonataTransform("$"), "not-json");

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("transform failed");
        result.Detail.Should().Contain("not valid JSON");
        client.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task TransformedOutputNotObjectOrArray_ReturnsFailure()
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(), new JsonataTransform("$"), "42");

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("not a valid reading array");
    }

    [Fact]
    public async Task ReadingMissingName_ReturnsFailure()
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(), new JsonataTransform("{\"properties\":{\"v\":1}}"), "{\"x\":1}");

        result.Success.Should().BeFalse();
        result.Detail.Should().Contain("missing a string 'name'");
    }

    [Fact]
    public async Task ReadingMissingProperties_ReturnsFailure()
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(), new JsonataTransform("{\"name\":\"X\"}"), "{\"x\":1}");

        result.Success.Should().BeFalse();
        result.Detail.Should().Contain("missing an object 'properties'");
    }

    [Fact]
    public async Task ReadingNotAnObject_ReturnsFailure()
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(), new JsonataTransform("[\"not-an-object\"]"), "{\"x\":1}");

        result.Success.Should().BeFalse();
        result.Detail.Should().Contain("must be a JSON object");
    }

    [Fact]
    public async Task CreateEntityFails_ReturnsFailure()
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.ApplyFragmentAsync(Arg.Any<object>()).ThrowsAsync(Refusal());
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"X\",\"properties\":{\"v\":1}}"), "{\"x\":1}", entityKind: Kind);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("Failed to create entity thing").And.Contain(TheBrokersReason);
        result.Detail.Should().Be("X");
        result.CanBeTriedAgain.Should().BeFalse("the broker refused the write; it was not out of reach");
        await client.DidNotReceive().SetPropertyModeAsync(
            Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int?>());
    }

    [Fact]
    public async Task ObservedPredicateCreationRefused_ReturnsFailure()
    {
        var entityId = Kind.IdentifierOf("E");
        var client = Substitute.For<IEndpointMyceliumClient>();
        var applied = 0;
        client.ApplyFragmentAsync(Arg.Any<object>()).Returns(_ => ++applied == 1 ? Task.CompletedTask : Task.FromException(Refusal()));
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"E\",\"properties\":{\"v\":1}}"), "{\"x\":1}", entityKind: Kind);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("create the 'observed' predicate and bind its role").And.Contain(TheBrokersReason);
    }

    [Fact]
    public async Task RelateFails_ReturnsFailure()
    {
        var entityId = Kind.IdentifierOf("E");
        var observedId = ObservedEdges.CreatedPredicateId;
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.RelateUnlessHeldAsync(Arg.Any<Guid>(), observedId, entityId).ThrowsAsync(Refusal());
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"E\",\"properties\":{\"v\":1}}"), "{\"x\":1}", entityKind: Kind);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("relate entity to endpoint").And.Contain(TheBrokersReason);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    public async Task AFirstSightingTheBrokerFailsOn_CanBeTriedAgainOnlyWhereTheBrokerMaySucceedLater(
        HttpStatusCode? status, bool canBeTriedAgain)
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.ApplyFragmentAsync(Arg.Any<object>()).ThrowsAsync(new HttpRequestException("the broker could not be reached", null, status));
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"E\",\"properties\":{\"v\":1}}"), "{\"x\":1}", entityKind: Kind);

        result.Success.Should().BeFalse();
        result.CanBeTriedAgain.Should().Be(canBeTriedAgain);
    }

    [Fact]
    public async Task ARefusedPropertyModeFailsTheFirstSightingWithTheBrokersWords()
    {
        var entityId = Kind.IdentifierOf("E");
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.SetPropertyModeAsync(entityId, "v", Arg.Any<string>(), Arg.Any<int?>()).ThrowsAsync(Refusal(HttpStatusCode.BadRequest));
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"E\",\"properties\":{\"v\":1}}"), "{\"x\":1}", entityKind: Kind);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("'v'").And.Contain(TheBrokersReason);
        result.Detail.Should().Be("E");
        await client.DidNotReceive().RelateUnlessHeldAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await client.DidNotReceive().SubmitObservationsAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyList<ObservationSample>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SubmitObservationsFails_ReturnsFailure()
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        var entityId = Held(client, "S");
        client.SubmitObservationsAsync(entityId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(new BrokerAnswer(false, Refused));
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"S\",\"properties\":{\"v\":1}}"), "{\"x\":1}",
            alreadyObserved: Already(entityId), entityKind: Kind);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("submit observations").And.Contain(Refused);
        result.Detail.Should().Be("S");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadingsOfANamedEntityTheBrokerFailsOn_CanBeTriedAgainOnlyWhereItHadNoRoom(bool hadNoRoom)
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        var entityId = Held(client, "S");
        client.SubmitObservationsAsync(entityId, Arg.Any<IReadOnlyList<ObservationSample>>())
            .Returns(new BrokerAnswer(false, "HTTP 503", CanBeTriedAgain: true, HadNoRoom: hadNoRoom));
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"S\",\"properties\":{\"v\":1}}"), "{\"x\":1}",
            alreadyObserved: Already(entityId), entityKind: Kind);

        result.Success.Should().BeFalse();
        result.CanBeTriedAgain.Should().Be(hadNoRoom);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadingsOfTheSubjectTheBrokerFailsOn_CanBeTriedAgainOnlyWhereItHadNoRoom(bool hadNoRoom)
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        var subjectId = Guid.NewGuid();
        client.SubmitObservationsAsync(subjectId, Arg.Any<IReadOnlyList<ObservationSample>>())
            .Returns(new BrokerAnswer(false, "HTTP 503", CanBeTriedAgain: true, HadNoRoom: hadNoRoom));
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"properties\":{\"v\":1}}"), "{\"x\":1}", subjectId, Already(subjectId));

        result.Success.Should().BeFalse();
        result.CanBeTriedAgain.Should().Be(hadNoRoom);
    }

    private const string Refused = "403: The service Tributary may not write v on S, of kinds Gauge.";

    [Fact]
    public async Task NameResolvedAndTheReadingCarriesNoValues_StillCountsTheEntityItResolved()
    {
        // The name path counts the entity it resolved, whether or not the reading gave it anything
        // to write. The subject path resolves nothing and so counts nothing — the two summaries
        // deliberately differ, and PerSiteIngestTests pins the other half.
        var client = Substitute.For<IEndpointMyceliumClient>();
        Held(client, "S");
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"S\",\"properties\":{}}"), "{\"x\":1}", entityKind: Kind);

        result.Success.Should().BeTrue();
        result.EntitiesTouched.Should().Be(1);
        result.ObservationsSubmitted.Should().Be(0);
        await client.DidNotReceive().SubmitObservationsAsync(
            Arg.Any<Guid>(), Arg.Any<IReadOnlyList<ObservationSample>>());
        await client.DidNotReceive().RelateUnlessHeldAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>());
    }

    [Fact]
    public async Task ObserveValueAsync_OneSampleLandsOnTheSubject_CarryingTheTimeItIsAbout()
    {
        var endpointThingId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var observedId = ObservedEdges.CreatedPredicateId;
        var depicted = new DateTime(1998, 6, 15, 0, 0, 0, DateTimeKind.Utc);
        IReadOnlyList<ObservationSample>? written = null;
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.SubmitObservationsAsync(subjectId, Arg.Do<IReadOnlyList<ObservationSample>>(s => written = s))
            .Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var failure = await sut.ObserveValueAsync(
            endpointThingId, subjectId, "surfaceMap", "sha256:abc", depicted,
            new ObservedEdges(observedId, new HashSet<Guid>(), null));

        failure.Should().BeNull();
        written.Should().ContainSingle().Which.Should().Be(new ObservationSample("surfaceMap", "sha256:abc", depicted));
        await client.Received(1).RelateUnlessHeldAsync(endpointThingId, observedId, subjectId);
    }

    [Fact]
    public async Task ObserveValueAsync_NoTime_LeavesTheSampleForTheModelClock()
    {
        var subjectId = Guid.NewGuid();
        IReadOnlyList<ObservationSample>? written = null;
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.SubmitObservationsAsync(subjectId, Arg.Do<IReadOnlyList<ObservationSample>>(s => written = s))
            .Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var failure = await sut.ObserveValueAsync(
            Guid.NewGuid(), subjectId, "surfaceMap", "sha256:abc", observedAt: null, Already(subjectId));

        failure.Should().BeNull();
        written.Should().ContainSingle().Which.ObservedAt.Should().BeNull();
    }

    [Fact]
    public async Task ObserveValueAsync_SubjectAlreadyObserved_WritesNoSecondEdge()
    {
        var subjectId = Guid.NewGuid();
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.SubmitObservationsAsync(subjectId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var failure = await sut.ObserveValueAsync(
            Guid.NewGuid(), subjectId, "surfaceMap", "sha256:abc", null, Already(subjectId));

        failure.Should().BeNull();
        await client.DidNotReceive().RelateUnlessHeldAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>());
    }

    // The relationship goes in before the value, so a refused relationship leaves nothing that cannot be walked back.
    [Fact]
    public async Task ObserveValueAsync_EdgeRefused_WritesNoValueEither()
    {
        var subjectId = Guid.NewGuid();
        var observedId = ObservedEdges.CreatedPredicateId;
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.RelateUnlessHeldAsync(Arg.Any<Guid>(), observedId, subjectId).ThrowsAsync(Refusal());
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var failure = await sut.ObserveValueAsync(
            Guid.NewGuid(), subjectId, "surfaceMap", "sha256:abc", null,
            new ObservedEdges(observedId, new HashSet<Guid>(), null));

        failure.Should().Contain(TheBrokersReason);
        await client.DidNotReceive().SubmitObservationsAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyList<ObservationSample>>());
    }

    [Fact]
    public async Task ObserveValueAsync_SubmitRefused_SaysSo()
    {
        var subjectId = Guid.NewGuid();
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.SubmitObservationsAsync(subjectId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(new BrokerAnswer(false, Refused));
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var failure = await sut.ObserveValueAsync(
            Guid.NewGuid(), subjectId, "surfaceMap", "sha256:abc", null, Already(subjectId));

        failure.Should().Contain(Refused);
    }

    [Fact]
    public async Task SuppliedSubject_SubmitRefused_CarriesTheBrokersReason()
    {
        var subjectId = Guid.NewGuid();
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.SubmitObservationsAsync(subjectId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(new BrokerAnswer(false, Refused));
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(
            Guid.NewGuid(), new JsonataTransform("{\"properties\":{\"v\":1}}"), "{\"x\":1}", subjectId, Already(subjectId));

        result.Success.Should().BeFalse();
        result.Error.Should().Contain(Refused);
    }

    // A source declaring "assessedOn": $now() in its responseTransform is stamping a value the model will
    // hold, so the instant has to be the model's — not the instant on whichever machine is playing the run.
    [Fact]
    public async Task AnInstantTheTransformNames_IsTheModelsAndNotThisMachines()
    {
        var modelInstant = new DateTimeOffset(2019, 4, 1, 9, 0, 0, TimeSpan.Zero);
        var clock = new ModelClock();
        clock.AnchorTo(modelInstant, rate: 0);

        var subjectId = Guid.NewGuid();
        var client = Substitute.For<IEndpointMyceliumClient>();
        IReadOnlyList<ObservationSample>? submitted = null;
        client.SubmitObservationsAsync(subjectId, Arg.Do<IReadOnlyList<ObservationSample>>(s => submitted = s))
            .Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), clock);

        var result = await sut.CreateObservationsAsync(
            Guid.NewGuid(),
            new JsonataTransform("{\"properties\":{\"assessedOn\":$now()}}"),
            "{\"x\":1}",
            subjectId,
            Already(subjectId));

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        var stamped = (JsonElement)submitted.Should().ContainSingle().Which.Value!;
        stamped.GetString().Should().Be("2019-04-01T09:00:00.000Z");
    }

    [Fact]
    public async Task Bug9948_an_entity_the_broker_cannot_read_is_reported_failed_and_nothing_is_written()
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.ReadThingAsync(Kind.IdentifierOf("Sensor-1")).Returns(ThingLookup.Failed("HTTP 503", canBeTriedAgain: true));
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"Sensor-1\",\"properties\":{\"temp\":5.8}}"), "{\"x\":1}", entityKind: Kind);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("HTTP 503");
        result.Detail.Should().Be("Sensor-1");
        result.CanBeTriedAgain.Should().BeTrue();
        await client.DidNotReceive().ApplyFragmentAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await client.DidNotReceive().SubmitObservationsAsync(
            Arg.Any<Guid>(), Arg.Any<IReadOnlyList<ObservationSample>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Bug9948_a_thing_of_the_same_name_under_another_identifier_is_not_written_onto()
    {
        var endpointThingId = Guid.NewGuid();
        var namedAlike = Guid.NewGuid();
        var entityId = Kind.IdentifierOf("Sensor-1");
        var client = Substitute.For<IEndpointMyceliumClient>();
        client.FindThingByNameAsync("Sensor-1", Arg.Any<CancellationToken>())
            .Returns(ThingLookup.Found(new MyceliumClient.MyceliumThing(namedAlike, "Sensor-1")));
        client.SubmitObservationsAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(endpointThingId,
            new JsonataTransform("readings.{\"name\":\"Sensor-1\",\"properties\":{\"temp\":temp}}"),
            """{"readings":[{"temp":5.8},{"temp":6.1}]}""",
            alreadyObserved: Already(entityId), entityKind: Kind);

        result.Success.Should().BeTrue($"{result.Error} {result.Detail}");
        await client.Received(1).SubmitObservationsAsync(entityId, Arg.Any<IReadOnlyList<ObservationSample>>());
        await client.DidNotReceive().SubmitObservationsAsync(
            namedAlike, Arg.Any<IReadOnlyList<ObservationSample>>(), Arg.Any<CancellationToken>());
        await client.DidNotReceive().FindThingByNameAsync("Sensor-1", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Bug9948_a_failed_lookup_of_the_is_predicate_creates_no_second_one()
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        Held(client, "Sensor-1");
        client.FindThingByNameAsync(PlatformPredicates.Is).Returns(ThingLookup.Failed("HTTP 500", canBeTriedAgain: true));
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"Sensor-1\",\"properties\":{\"temp\":5.8}}"), "{\"x\":1}", entityKind: Kind);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("create the 'observed' predicate and bind its role");
        await client.DidNotReceive().ApplyFragmentAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Bug9948_a_failed_lookup_of_the_binds_predicate_creates_no_second_one()
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        Held(client, "Sensor-1");
        client.FindThingByNameAsync(RoleBindings.BindsPredicateName)
            .Returns(ThingLookup.Failed("409: Two Things are named binds.", canBeTriedAgain: false));
        var sut = new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());

        var result = await sut.CreateObservationsAsync(Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"Sensor-1\",\"properties\":{\"temp\":5.8}}"), "{\"x\":1}", entityKind: Kind);

        result.Success.Should().BeFalse();
        await client.DidNotReceive().ApplyFragmentAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    private static Guid Held(IEndpointMyceliumClient client, string name, CancellationToken cancellationToken = default)
    {
        var entityId = Kind.IdentifierOf(name);
        client.ReadThingAsync(entityId, cancellationToken)
            .Returns(ThingLookup.Found(new MyceliumClient.MyceliumThing(entityId, name)));
        return entityId;
    }

    private static ObservationIngestService CreateService(ModelClock? clock = null)
    {
        var client = Substitute.For<IEndpointMyceliumClient>();
        return new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), clock ?? new ModelClock());
    }

    // The endpoint is already related to these Things — the ordinary state of every run after the
    // first. A test about the observations themselves says so rather than stub the relationship write.
    private static ObservedEdges Already(params Guid[] thingIds) => new(Guid.NewGuid(), thingIds.ToHashSet(), null);
}
