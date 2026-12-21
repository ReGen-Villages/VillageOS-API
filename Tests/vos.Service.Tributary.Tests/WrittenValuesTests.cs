using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using JsonataTransform = vos.Service.Shared.JsonataTransform;
using NSubstitute;
using vos.Service.Shared;
using vos.Service.Shared.Subscriptions;
using vos.Service.Tributary.Helpers;
using vos.Service.Tributary.Services;
using Xunit;
using static vos.Service.Tributary.Tests.MyceliumStub;

namespace vos.Service.Tributary.Tests;

// A call that names its subject reports the values it wrote. The discovery service resolves a
// fetched word into the relationship the model declares, and the fetch response is the one place it can learn
// the word from: an observation is accepted into a queue and applied later, so reading the model back
// straight after the call races the drainer. Tributary already knows what it submitted — this only
// hands it back. The bulk path, readings naming their own entities, keeps its counts-only summary: a
// fetched page of readings echoed back would put the whole page in every response.
public class WrittenValuesTests
{
    private static ObservationIngestService Ingest(out IEndpointMyceliumClient client)
    {
        client = Substitute.For<IEndpointMyceliumClient>();
        return new ObservationIngestService(client, Substitute.For<ISubscriptionClient>(), new ModelClock());
    }

    private static void SubjectPathAnswers(IEndpointMyceliumClient client, Guid subjectId)
    {
        var observedId = ObservedEdges.CreatedPredicateId;
        client.ApplyFragmentAsync(Arg.Any<object>()).Returns(true);
        client.RelateUnlessHeldAsync(Arg.Any<Guid>(), observedId, subjectId).Returns(true);
        client.SubmitObservationsAsync(subjectId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);
    }

    [Fact]
    public async Task A_subject_call_reports_the_values_it_wrote()
    {
        var subjectId = Guid.NewGuid();
        var sut = Ingest(out var client);
        SubjectPathAnswers(client, subjectId);

        var result = await sut.CreateObservationsAsync(
            Guid.NewGuid(),
            new JsonataTransform("{\"properties\":{\"flowRegime\":\"steady\",\"depthMetres\":2}}"),
            "{}", subjectId);

        result.Success.Should().BeTrue(result.Error);
        result.Written.Should().NotBeNull();
        // The values ride as the reshape's own JSON elements; the response serializes them verbatim.
        result.Written!["flowRegime"]!.ToString().Should().Be("steady");
        result.Written!.Should().ContainKey("depthMetres");
    }

    // A reshape that declined to claim anything — a provider hedge, a coordinate it cannot classify —
    // reports an empty set rather than nothing at all: the call succeeded and wrote no value, which a
    // reader must be able to tell from a call whose path never reports writes.
    [Fact]
    public async Task A_subject_call_that_wrote_nothing_reports_an_empty_set()
    {
        var subjectId = Guid.NewGuid();
        var sut = Ingest(out var client);
        SubjectPathAnswers(client, subjectId);

        var result = await sut.CreateObservationsAsync(
            Guid.NewGuid(), new JsonataTransform("{\"properties\":{}}"), "{}", subjectId);

        result.Success.Should().BeTrue(result.Error);
        result.Written.Should().NotBeNull();
        result.Written.Should().BeEmpty();
    }

    [Fact]
    public async Task The_bulk_reading_path_keeps_its_counts_only_summary()
    {
        var kind = new EntityKind(Guid.NewGuid(), Guid.NewGuid());
        var entityId = kind.IdentifierOf("Willow Bend spring");
        var sut = Ingest(out var client);
        client.ReadThingAsync(entityId)
            .Returns(ThingLookup.Found(new MyceliumClient.MyceliumThing(entityId, "Willow Bend spring")));
        var observedId = ObservedEdges.CreatedPredicateId;
        client.ApplyFragmentAsync(Arg.Any<object>()).Returns(true);
        client.RelateUnlessHeldAsync(Arg.Any<Guid>(), observedId, entityId).Returns(true);
        client.SubmitObservationsAsync(entityId, Arg.Any<IReadOnlyList<ObservationSample>>()).Returns(BrokerAnswer.Done);

        var result = await sut.CreateObservationsAsync(
            Guid.NewGuid(),
            new JsonataTransform("{\"name\":\"Willow Bend spring\",\"properties\":{\"flowRegime\":\"steady\"}}"),
            "{}", entityKind: kind);

        result.Success.Should().BeTrue(result.Error);
        result.Written.Should().BeNull();
    }

    [Fact]
    public async Task The_handle_response_carries_what_a_subject_call_wrote()
    {
        var thingId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var props = """
        {
          "Endpoint.url":               {"Value":"https://api.test/point"},
          "Endpoint.httpMethod":        {"Value":"GET"},
          "Endpoint.responseTransform": {"Value":"{\"properties\": {\"flowRegime\": regime}}"}
        }
        """;
        await using var factory = new TributaryWebApplicationFactory();
        await factory.InitializeAsync();
        factory.HandlerCallback = req =>
        {
            if (req.Method == HttpMethod.Post
                && req.RequestUri!.AbsolutePath == $"/api/things/{subjectId}/observations")
                return Json("""{"accepted":1}""");
            if (req.RequestUri!.Host == "api.test")
                return Json("""{"regime":"steady"}""");
            return RouteEndpoint(req, thingId, props)
                ?? RouteRelationshipWrite(req)
                ?? new HttpResponseMessage(HttpStatusCode.NotFound);
        };
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/handle", new { endpointName = "EP", subjectId });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("\"written\":{\"flowRegime\":\"steady\"}");
    }

    // Any snapshot read the stub answers binds no role, so the reviewer role is unbound.
    [Fact]
    public async Task The_handle_response_names_the_roles_the_model_does_not_bind()
    {
        var thingId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var props = """
        {
          "Endpoint.url":               {"Value":"https://api.test/point"},
          "Endpoint.httpMethod":        {"Value":"GET"},
          "Endpoint.responseTransform": {"Value":"{\"properties\": {\"flowRegime\": regime}, \"related\": [{\"role\": \"hazardAssessmentReviewer\", \"key\": \"x\", \"name\": \"Reviewer\", \"properties\": {}}]}"}
        }
        """;
        await using var factory = new TributaryWebApplicationFactory();
        await factory.InitializeAsync();
        factory.HandlerCallback = req =>
        {
            if (req.Method == HttpMethod.Post
                && req.RequestUri!.AbsolutePath == $"/api/things/{subjectId}/observations")
                return Json("""{"accepted":1}""");
            if (req.RequestUri!.Host == "api.test")
                return Json("""{"regime":"steady"}""");
            return RouteEndpoint(req, thingId, props)
                ?? RouteRelationshipWrite(req)
                ?? new HttpResponseMessage(HttpStatusCode.NotFound);
        };
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/handle", new { endpointName = "EP", subjectId });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("\"unboundRoles\":[\"hazardAssessmentReviewer\"]");
        body.Should().Contain("\"written\":{\"flowRegime\":\"steady\"}");
    }

    // The endpoint's own read never names the subject, so only the related read is answered with the hazard model.
    [Fact]
    public async Task The_handle_response_names_the_related_entries_left_out()
    {
        var thingId = Guid.NewGuid();
        var subjectId = HazardRelatedModel.Assessment;
        var props = """
        {
          "Endpoint.url":               {"Value":"https://api.test/point"},
          "Endpoint.httpMethod":        {"Value":"GET"},
          "Endpoint.responseTransform": {"Value":"{\"properties\": {\"hazardLevel\": level}, \"related\": [{\"role\": \"hazardAssessmentDataSource\", \"key\": \"SS-GLOBAL-MUIS\", \"name\": \"SS-GLOBAL-MUIS\", \"properties\": {}}, {\"role\": \"hazardAssessmentContact\", \"name\": \"Civil defence\", \"properties\": {}}]}"}
        }
        """;
        var hazardModel = JsonSerializer.Serialize(
            new SnapshotReadResult(0, HazardRelatedModel.Model()), JsonSerializerOptions.Web);
        await using var factory = new TributaryWebApplicationFactory();
        await factory.InitializeAsync();
        factory.HandlerCallback = req =>
        {
            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/api/snapshots"
                && req.Content!.ReadAsStringAsync().Result.Contains(subjectId.ToString()))
                return Json(hazardModel);
            if (req.Method == HttpMethod.Post
                && req.RequestUri!.AbsolutePath == $"/api/things/{subjectId}/observations")
                return Json("""{"accepted":1}""");
            if (req.RequestUri!.Host == "api.test")
                return Json("""{"level":"High"}""");
            return RouteEndpoint(req, thingId, props)
                ?? RouteRelationshipWrite(req)
                ?? new HttpResponseMessage(HttpStatusCode.NotFound);
        };
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/handle", new { endpointName = "EP", subjectId });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().MatchRegex("\"leftOut\":\\[\"[^\"]*hazardAssessmentContact[^\"]*Civil defence[^\"]*\"\\]");
        body.Should().Contain("\"unboundRoles\":[]");
    }
}
