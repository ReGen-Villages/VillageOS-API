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

public class ModelBridgeSaveTests
{
    private const string Saved = """{ "things": ["5a0f9a52-3d0e-4f55-9a4e-0c7a7f0f5b11"], "alreadyApplied": false }""";
    private const string SavedBefore = """{ "things": [], "alreadyApplied": true }""";

    private sealed class Platform(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal((HttpMethod.Post, "/api/model/parts"), (request.Method, request.RequestUri!.AbsolutePath));
            Asked.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return answer();
        }
    }

    private static HttpResponseMessage Answering(int status, string body) =>
        new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static async Task<NodeResponse> SavingAsync(Platform platform, string parts, PassedOnRequestDeadline? deadline = null)
    {
        var node = new ModelBridgeNode(new PerCallHttpClientFactory(platform), NullLogger<ModelBridgeNode>.Instance,
            "http://mycelium", launchToken: new LaunchToken("test-token"));
        var envelope = JsonSerializer.Deserialize<JsonElement>($$"""
            { "runId": "{{Guid.NewGuid()}}", "nodeId": "{{Guid.NewGuid()}}", "params": { "mode": "save" }, "inputs": { "parts": {{parts}} } }
            """);
        return await node.HandleNodeAsync(envelope, deadline ?? PassedOnRequestDeadline.None(CancellationToken.None));
    }

    private static JsonElement Output(NodeResponse response, string port) => JsonSerializer.SerializeToElement(response.Outputs[port]);

    [Theory]
    [InlineData("""["first.part.a", "second.part.b"]""")]
    [InlineData("""["first.part.a", null, ["second.part.b"]]""")]
    [InlineData("""{ "level": "first.part.a", "draw": "second.part.b" }""")]
    public async Task The_parts_are_saved_in_one_call_as_they_came(string parts)
    {
        var platform = new Platform(() => Answering(200, Saved));

        var response = await SavingAsync(platform, parts);

        Assert.Equal(NodeResponse.Succeeded, response.Result);
        Assert.Equal("""{"Parts":["first.part.a","second.part.b"]}""", Assert.Single(platform.Asked));
        Assert.False(Output(response, "alreadySaved").GetBoolean());
        Assert.Equal("5a0f9a52-3d0e-4f55-9a4e-0c7a7f0f5b11", Assert.Single(Output(response, "things").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task One_part_needs_no_list()
    {
        var platform = new Platform(() => Answering(200, Saved));

        await SavingAsync(platform, "\"only.part.a\"");

        Assert.Equal("""{"Parts":["only.part.a"]}""", Assert.Single(platform.Asked));
    }

    [Fact]
    public async Task What_was_saved_before_is_a_success()
    {
        var response = await SavingAsync(new Platform(() => Answering(200, SavedBefore)), "\"only.part.a\"");

        Assert.Equal(NodeResponse.Succeeded, response.Result);
        Assert.True(Output(response, "alreadySaved").GetBoolean());
    }

    // A box that finds its own earlier work proposes nothing.
    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[null, null]")]
    public async Task Where_no_box_proposed_anything_the_platform_is_not_asked(string parts)
    {
        var platform = new Platform(() => Answering(200, Saved));

        var response = await SavingAsync(platform, parts);

        Assert.Equal(NodeResponse.Succeeded, response.Result);
        Assert.True(Output(response, "alreadySaved").GetBoolean());
        Assert.Empty(platform.Asked);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("""["first.part.a", 7]""")]
    [InlineData("""{ "level": "first.part.a", "draw": 7 }""")]
    public async Task What_is_no_signed_part_is_not_sent(string parts)
    {
        var platform = new Platform(() => Answering(200, Saved));

        var response = await SavingAsync(platform, parts);

        Assert.Equal(NodeResponse.Failed, response.Result);
        Assert.Contains("parts", response.Error);
        Assert.Empty(platform.Asked);
    }

    [Theory]
    [InlineData(409, "/problems/fragment/relied-on-has-changed", FailureKinds.SomethingChanged, false)]
    [InlineData(409, "/problems/fragment/part-too-old", FailureKinds.SomethingChanged, false)]
    [InlineData(409, "/problems/fragment/record-holds-another-value", FailureKinds.RefusedByARule, false)]
    [InlineData(400, "/problems/fragment/declaration-refused", FailureKinds.RefusedByARule, false)]
    [InlineData(404, null, FailureKinds.RefusedByARule, false)]
    [InlineData(401, null, FailureKinds.NoRight, false)]
    [InlineData(403, "/problems/fragment/part-not-genuine", FailureKinds.NoRight, false)]
    [InlineData(408, null, FailureKinds.NotReached, true)]
    [InlineData(429, null, FailureKinds.NotReached, true)]
    [InlineData(500, null, FailureKinds.NotReached, true)]
    [InlineData(503, null, FailureKinds.NotReached, true)]
    public async Task A_refusal_names_its_kind_and_its_reason(int status, string? type, string kind, bool mayBeTriedAgain)
    {
        var body = JsonSerializer.Serialize(new { error = "the gauge is closed", type });

        var response = await SavingAsync(new Platform(() => Answering(status, body)), "\"only.part.a\"");

        Assert.Equal(NodeResponse.Failed, response.Result);
        Assert.Equal(kind, response.Kind);
        Assert.Contains("the gauge is closed", response.Error);
        Assert.Equal(mayBeTriedAgain, response.Retry is not null);
    }

    [Fact]
    public async Task A_refusal_that_is_no_JSON_is_of_the_kind_its_status_says()
    {
        var response = await SavingAsync(new Platform(() => Answering(400, "the gauge is closed")), "\"only.part.a\"");

        Assert.Equal(NodeResponse.Failed, response.Result);
        Assert.Equal(FailureKinds.RefusedByARule, response.Kind);
    }

    [Fact]
    public async Task A_wait_the_platform_asks_for_is_passed_on()
    {
        var busy = Answering(503, "{}");
        busy.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(7));

        var response = await SavingAsync(new Platform(() => busy), "\"only.part.a\"");

        Assert.Equal(7, response.Retry!.AfterSeconds);
    }

    [Fact]
    public async Task An_answer_that_never_came_is_of_the_kind_not_reached()
    {
        var response = await SavingAsync(new Platform(() => throw new HttpRequestException("no route to the platform")), "\"only.part.a\"");

        Assert.Equal(FailureKinds.NotReached, response.Kind);
        Assert.NotNull(response.Retry);
    }

    [Fact]
    public async Task An_answer_that_took_too_long_is_of_the_kind_not_reached()
    {
        var response = await SavingAsync(new Platform(() => throw new TaskCanceledException("too long")), "\"only.part.a\"");

        Assert.Equal(FailureKinds.NotReached, response.Kind);
        Assert.NotNull(response.Retry);
    }
}
