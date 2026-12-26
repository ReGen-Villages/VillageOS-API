using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Forage.Services;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Forage.Tests.Services;

// The bodies here are written the way the broker answers — PascalCase, the naming policy it shares with
// the seed files — rather than the camelCase most of the platform's JSON reads in.
public class MyceliumRelationshipClientTests
{
    private const string CoverageName = "Willow Bend × NASAPOWERClimateAverages";

    private static MyceliumRelationshipClient Client(
        HttpMessageHandler handler, ILogger<MyceliumRelationshipClient>? logger = null) =>
        new(new PerCallHttpClientFactory(handler),
            logger ?? NullLogger<MyceliumRelationshipClient>.Instance,
            "http://localhost:7243",
            new LaunchToken("test-token"));

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task WriteCoverageAsync_SendsEveryRecordAndItsRelationshipsAsOneFragmentUnderTheIdentifiersGiven()
    {
        var (record, second, predicate, target) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        HttpRequestMessage? sent = null;
        string? body = null;
        var handler = new MockHttpMessageHandler(request =>
        {
            sent = request;
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return Json(HttpStatusCode.OK, "{}");
        });

        var written = await Client(handler).WriteCoverageAsync(
            [new CoverageRecord(record, CoverageName, [(predicate, target)]), new CoverageRecord(second, "Willow Bend × SoilGrids", [(predicate, target)])],
            default);

        written.Should().BeTrue();
        handler.Requests.Should().ContainSingle();
        sent!.Method.Should().Be(HttpMethod.Post);
        sent.RequestUri!.AbsolutePath.Should().Be("/api/model/fragment");
        using var fragment = System.Text.Json.JsonDocument.Parse(body!);
        fragment.RootElement.GetProperty("things").EnumerateArray()
            .Select(thing => (thing.GetProperty("id").GetGuid(), thing.GetProperty("name").GetString()))
            .Should().Equal((record, CoverageName), (second, "Willow Bend × SoilGrids"));
        fragment.RootElement.GetProperty("relationships").EnumerateArray()
            .Select(relationship => (relationship.GetProperty("subject").GetGuid(), relationship.GetProperty("predicate").GetGuid(), relationship.GetProperty("target").GetGuid()))
            .Should().Equal((record, predicate, target), (second, predicate, target));
    }

    [Fact]
    public async Task WriteCoverageAsync_AnswersFalseAndSaysWhyWhenTheBrokerRefusesTheFragment()
    {
        var logger = new CapturingLogger<MyceliumRelationshipClient>();
        var handler = new MockHttpMessageHandler(_ => Json(HttpStatusCode.BadRequest, """{"error":"no such predicate"}"""));

        var written = await Client(handler, logger).WriteCoverageAsync([new CoverageRecord(Guid.NewGuid(), CoverageName, [])], default);

        written.Should().BeFalse();
        logger.Lines.Should().ContainSingle().Which.Should().Contain("no such predicate");
    }

    [Fact]
    public async Task RelateAsync_WritesTheRelationshipItNamesAsAFragmentReplacingNothing()
    {
        var (subject, predicate, target) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var handler = new MockHttpMessageHandler(_ => Json(HttpStatusCode.OK, "{}"));

        (await Client(handler).RelateAsync(subject, predicate, target, default)).Should().BeTrue();

        var write = RelationshipWrite.In(handler.Requests.Should().ContainSingle().Subject);
        write!.Relationship.Should().Be((subject, predicate, target));
        write.Replaced.Should().BeEmpty();
    }

    [Fact]
    public async Task WriteCoverageAsync_AnswersFalseWhenTheBrokerCannotBeReached()
    {
        var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("the broker is not listening"));

        var written = await Client(handler).WriteCoverageAsync([new CoverageRecord(Guid.NewGuid(), CoverageName, [])], default);

        written.Should().BeFalse();
    }

    [Fact]
    public async Task WriteRelationshipAsync_RefusedWrite_LogsTheStatusAndTheModelsReason()
    {
        var logger = new CapturingLogger<MyceliumRelationshipClient>();
        var handler = new MockHttpMessageHandler(_ => Json(HttpStatusCode.BadRequest,
            """
            {"error":"A Thing cannot be related to itself."}
            """));

        var related = await Client(handler, logger).WriteRelationshipAsync(
            "'steady' for Willow Bend spring", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [], default);

        related.Should().Be(new WriteOutcome(WriteAnswer.Rejected, "A Thing cannot be related to itself."));
        logger.Lines.Should().ContainSingle().Which.Should()
            .Contain("BadRequest").And.Contain("related to itself",
                "a refusal logged without its reason cannot be told apart from any other");
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, WriteAnswer.Refused)]
    [InlineData(HttpStatusCode.BadRequest, WriteAnswer.Rejected)]
    [InlineData(HttpStatusCode.Unauthorized, WriteAnswer.Unanswered)]
    [InlineData(HttpStatusCode.ServiceUnavailable, WriteAnswer.Unanswered)]
    public async Task WriteRelationshipAsync_AnswersWhatTheStatusMeansWithThePlatformsWords(HttpStatusCode status, WriteAnswer answer)
    {
        var handler = new MockHttpMessageHandler(_ => Json(status, """{"error":"the platform's words"}"""));

        var related = await Client(handler).WriteRelationshipAsync("'steady' for Willow Bend spring", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [], default);

        related.Should().Be(new WriteOutcome(answer, "the platform's words"));
    }

    [Fact]
    public async Task WriteRelationshipAsync_ATransportFailureIsUnanswered()
    {
        var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("connection refused"));

        var related = await Client(handler).WriteRelationshipAsync("'steady' for Willow Bend spring", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [], default);

        related.Answer.Should().Be(WriteAnswer.Unanswered);
    }
}
