using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.ModelBridge.Services;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.ModelBridge.Tests;

public class ModelBridgeCopyTests
{
    private static readonly Guid Earlier = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Later = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid EarlierAnswer = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private const string Answered = """{ "answeredAt": { "Value": "2026-03-01T09:00:00Z" }, "failedWith": { "Value": "an older failure" } }""";
    private const string StillUnderWay = """{ "answeredAt": { "Value": null }, "failedWith": { "Value": null } }""";
    private const string NotDeclared = "{}";
    private const string Failed = """{ "answeredAt": { "Value": null }, "failedWith": { "Value": "503: the provider was away" } }""";
    private const string NothingCopied = """{ "Copied": false, "DiffersAt": "2020-01-01T00:00:00Z", "Series": [] }""";

    private const string BothSeriesHeld = """
        { "Copied": true, "DiffersAt": null, "Series": [
            { "Property": "level", "Readings": 2, "NewestAt": "2020-12-31T23:00:00Z", "Newest": 1.5 },
            { "Property": "grade", "Readings": 0, "NewestAt": "2020-12-31T23:00:00Z", "Newest": "High" } ] }
        """;

    private const string OneSeriesHeld = """
        { "Copied": true, "DiffersAt": null, "Series": [
            { "Property": "level", "Readings": 2, "NewestAt": "2020-12-31T23:00:00Z", "Newest": 1.5 },
            { "Property": "grade", "Readings": 0, "NewestAt": null, "Newest": null } ] }
        """;

    private const string Span = """, "from": "2020-01-01T00:00:00Z", "until": "2021-01-01T00:00:00Z", "whereEqual": "flow" """;

    private sealed class Platform(string record, Func<HttpResponseMessage> copyAnswer) : HttpMessageHandler
    {
        public List<string> CopiesAsked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            var held = $"/api/things/{EarlierAnswer}/properties/by-path/";
            if (path.StartsWith(held))
                return JsonDocument.Parse(record).RootElement.TryGetProperty(path[held.Length..], out var property)
                    ? Json(property.GetRawText())
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
            Assert.Equal((HttpMethod.Post, $"/api/things/{Later}/history/copy"), (request.Method, path));
            CopiesAsked.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return copyAnswer();
        }
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static async Task<NodeResponse> Asked(Platform platform, string span = "")
    {
        var node = new ModelBridgeNode(new PerCallHttpClientFactory(platform), NullLogger<ModelBridgeNode>.Instance,
            "http://mycelium", launchToken: new LaunchToken("test-token"));
        var envelope = JsonSerializer.Deserialize<JsonElement>($$"""
            { "runId": "{{Guid.NewGuid()}}", "nodeId": "{{Guid.NewGuid()}}", "params": { "mode": "copy" },
              "inputs": { "copy": {
                "call": { "endpointName": "Springs", "subjectId": "{{Later}}" },
                "copiedFrom": "{{Earlier}}", "copiedTo": "{{Later}}", "properties": ["level", "grade"],
                "answer": { "thingId": "{{EarlierAnswer}}", "answeredIn": "answeredAt", "failedIn": "failedWith" }{{span}} } } }
            """);
        return await node.HandleNodeAsync(envelope, PassedOnRequestDeadline.None(CancellationToken.None));
    }

    private static JsonElement Output(NodeResponse response, string port) => JsonSerializer.SerializeToElement(response.Outputs[port]);

    private static void HandsTheCallBack(NodeResponse response) =>
        Assert.Equal("Springs", Output(response, "call").GetProperty("endpointName").GetString());

    // Each copy answers only one of the two, and Phloem puts an empty place in the list of any port that is not a collection.
    [Theory]
    [InlineData(ModelBridgeNode.OutcomePort)]
    [InlineData(ModelBridgeNode.CallPort)]
    public void What_a_copy_answers_is_gathered_without_empty_places(string port)
    {
        var node = new ModelBridgeNode(new TestHttpClientFactory(new HttpClient()), NullLogger<ModelBridgeNode>.Instance, "http://mycelium");

        var declared = Assert.Single(node.Ports, one => one.PortName == port);

        Assert.Equal(("out", true), (declared.Direction, declared.Collection));
    }

    [Fact]
    public async Task An_answered_record_is_copied_and_the_outcome_keeps_the_instant_its_source_was_asked()
    {
        var platform = new Platform(Answered, () => Json(BothSeriesHeld));

        var response = await Asked(platform, Span);

        Assert.Equal(NodeResponse.Succeeded, response.Result);
        Assert.False(response.Outputs.ContainsKey("call"));
        var outcome = Output(response, "outcome");
        Assert.Equal("Springs", outcome.GetProperty("call").GetProperty("endpointName").GetString());
        Assert.Equal(Earlier, outcome.GetProperty("copiedFrom").GetGuid());
        Assert.Equal("2026-03-01T09:00:00Z", outcome.GetProperty("answeredAt").GetString());
        Assert.Equal(1.5, outcome.GetProperty("written").GetProperty("level").GetDouble());
        Assert.Equal("High", outcome.GetProperty("written").GetProperty("grade").GetString());

        var asked = JsonSerializer.Deserialize<JsonElement>(Assert.Single(platform.CopiesAsked));
        Assert.Equal(Earlier, asked.GetProperty("CopiedFrom").GetGuid());
        Assert.Equal(["level", "grade"], asked.GetProperty("Properties").EnumerateArray().Select(name => name.GetString()!));
        Assert.Equal("2020-01-01T00:00:00Z", asked.GetProperty("From").GetString());
        Assert.Equal("2021-01-01T00:00:00Z", asked.GetProperty("Until").GetString());
        Assert.Equal("flow", asked.GetProperty("WhereEqual").GetString());
    }

    private const string CopiedWhole = """, "propertiesCopiedWhole": ["basin"] """;

    [Fact]
    public async Task What_was_answered_beside_the_series_is_copied_whole_after_the_span_was_copied()
    {
        var platform = new Platform(Answered, () => Json(BothSeriesHeld));

        var response = await Asked(platform, Span + CopiedWhole);

        Assert.Equal(NodeResponse.Succeeded, response.Result);
        Assert.Equal(2, platform.CopiesAsked.Count);
        var whole = JsonSerializer.Deserialize<JsonElement>(platform.CopiesAsked[1]);
        Assert.Equal(["basin"], whole.GetProperty("Properties").EnumerateArray().Select(name => name.GetString()!));
        Assert.All(["From", "Until", "WhereEqual"], field => Assert.Equal(JsonValueKind.Null, whole.GetProperty(field).ValueKind));
    }

    [Fact]
    public async Task Nothing_is_copied_whole_beside_a_span_that_is_handed_back()
    {
        var platform = new Platform(Answered, () => Json(NothingCopied));

        HandsTheCallBack(await Asked(platform, Span + CopiedWhole));

        Assert.Single(platform.CopiesAsked);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_span_whose_values_beside_the_series_were_not_copied_is_handed_back_and_not_answered(HttpStatusCode refusal)
    {
        var answers = new Queue<HttpResponseMessage>([Json(BothSeriesHeld), new HttpResponseMessage(refusal)]);

        var response = await Asked(new Platform(Answered, answers.Dequeue), Span + CopiedWhole);

        Assert.Equal(NodeResponse.Failed, response.Result);
        Assert.False(response.Outputs.ContainsKey(ModelBridgeNode.OutcomePort));
        HandsTheCallBack(response);
        Assert.Empty(answers);
    }

    [Fact]
    public async Task A_record_still_under_way_is_asked_about_again_in_a_minute_without_using_a_try_and_nothing_is_copied()
    {
        var platform = new Platform(StillUnderWay, () => Json(BothSeriesHeld));

        var response = await Asked(platform);

        Assert.Equal(NodeResponse.Failed, response.Result);
        Assert.Equal(new RetryAnswer(60, NothingSent: true), response.Retry);
        HandsTheCallBack(response);
        Assert.Empty(platform.CopiesAsked);
    }

    [Fact]
    public async Task A_record_that_failed_hands_the_call_back_at_once()
    {
        var platform = new Platform(Failed, () => Json(BothSeriesHeld));

        var response = await Asked(platform);

        Assert.Equal(NodeResponse.Succeeded, response.Result);
        HandsTheCallBack(response);
        Assert.False(response.Outputs.ContainsKey("outcome"));
        Assert.Empty(platform.CopiesAsked);
    }

    [Theory]
    [InlineData(NothingCopied)]
    [InlineData(OneSeriesHeld)]
    public async Task A_span_that_differs_or_lacks_a_series_is_handed_back(string answer)
    {
        var response = await Asked(new Platform(Answered, () => Json(answer)), Span);

        Assert.Equal(NodeResponse.Succeeded, response.Result);
        HandsTheCallBack(response);
        Assert.False(response.Outputs.ContainsKey("outcome"));
    }

    [Fact]
    public async Task Without_a_span_a_series_the_earlier_Thing_holds_nothing_of_is_answered_and_not_asked_for_again()
    {
        var response = await Asked(new Platform(Answered, () => Json(OneSeriesHeld)));

        Assert.Equal(NodeResponse.Succeeded, response.Result);
        Assert.False(response.Outputs.ContainsKey("call"));
        Assert.Equal(["level"], Output(response, "outcome").GetProperty("written").EnumerateObject().Select(value => value.Name));
    }

    [Fact]
    public async Task A_refused_copy_fails_and_hands_the_call_back()
    {
        var response = await Asked(new Platform(Answered, () => new HttpResponseMessage(HttpStatusCode.Forbidden)));

        Assert.Equal(NodeResponse.Failed, response.Result);
        Assert.Null(response.Retry);
        Assert.Contains("403", response.Error);
        HandsTheCallBack(response);
    }

    [Fact]
    public async Task A_record_that_cannot_be_read_fails_at_once_and_hands_the_call_back()
    {
        var response = await Asked(new Platform(NotDeclared, () => Json(BothSeriesHeld)));

        Assert.Equal(NodeResponse.Failed, response.Result);
        Assert.Null(response.Retry);
        Assert.Contains("answeredAt", response.Error);
        HandsTheCallBack(response);
    }

    [Fact]
    public async Task A_busy_platform_is_asked_again_after_the_wait_it_names()
    {
        var response = await Asked(new Platform(Answered, () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(1)) },
        }));

        Assert.Equal(NodeResponse.Failed, response.Result);
        Assert.Equal(new RetryAnswer(1), response.Retry);
        HandsTheCallBack(response);
    }

    [Fact]
    public async Task A_platform_that_cannot_be_reached_is_asked_again()
    {
        var response = await Asked(new Platform(Answered, () => throw new HttpRequestException("connection refused")));

        Assert.Equal(NodeResponse.Failed, response.Result);
        Assert.Equal(new RetryAnswer(null), response.Retry);
        HandsTheCallBack(response);
    }

    [Fact]
    public async Task A_copy_not_answered_in_time_is_asked_again()
    {
        var response = await Asked(new Platform(Answered, () => throw new TaskCanceledException("the request timed out")));

        Assert.Equal(NodeResponse.Failed, response.Result);
        Assert.Equal(new RetryAnswer(null), response.Retry);
        Assert.Contains("not copied in time", response.Error);
        HandsTheCallBack(response);
    }

    [Fact]
    public async Task A_copy_that_names_no_earlier_record_fails_and_says_what_it_takes()
    {
        var node = new ModelBridgeNode(new PerCallHttpClientFactory(new Platform(Answered, () => Json(BothSeriesHeld))),
            NullLogger<ModelBridgeNode>.Instance, "http://mycelium", launchToken: new LaunchToken("test-token"));
        var envelope = JsonSerializer.Deserialize<JsonElement>($$"""
            { "runId": "{{Guid.NewGuid()}}", "nodeId": "{{Guid.NewGuid()}}", "params": { "mode": "copy" }, "inputs": { "copy": {} } }
            """);

        var response = await node.HandleNodeAsync(envelope, PassedOnRequestDeadline.None(CancellationToken.None));

        Assert.Equal(NodeResponse.Failed, response.Result);
        Assert.Contains("'copy'", response.Error);
    }
}
