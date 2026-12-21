using System.Net;
using System.Text;
using System.Text.Json;
using vos.Service.Delta.Models;
using vos.Service.Delta.Services;
using vos.Service.Shared;
using vos.Tests.Shared;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace vos.Service.Delta.Tests;

public class MyceliumClientTests
{

    [Fact]
    public async Task GetResolvedProperties_KeepsEachKeyAsTheBrokerNamedIt()
    {
        var thingId = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(request =>
            request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath == $"/api/things/{thingId}/properties"
                ? JsonResponse($$"""
                  {
                    "layer": { "Value": "4", "Type": "vos.String", "IsInherited": false, "InheritedFrom": null },
                    "EsriEndpoint.Endpoint.url": { "Value": "", "Type": "vos.String", "IsInherited": true, "InheritedFrom": "{{Guid.NewGuid()}}" }
                  }
                  """)
                : new HttpResponseMessage(HttpStatusCode.NotFound));

        var resolved = await CreateClient(handler).GetResolvedPropertiesAsync(thingId);

        resolved.Should().NotBeNull();
        resolved!.Keys.Should().BeEquivalentTo("layer", "EsriEndpoint.Endpoint.url");
        resolved["LAYER"].GetString().Should().Be("4", "a key is matched whatever its case");
    }

    [Fact]
    public async Task GetResolvedProperties_NonSuccessStatus_ReturnsNull()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        (await CreateClient(handler).GetResolvedPropertiesAsync(Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public async Task GetResolvedProperties_NonObjectBody_ReturnsNull()
    {
        var handler = new MockHttpMessageHandler(_ => JsonResponse("[1,2,3]"));
        (await CreateClient(handler).GetResolvedPropertiesAsync(Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public async Task GetResolvedProperties_TransportThrows_ReturnsNull()
    {
        var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("boom"));
        (await CreateClient(handler).GetResolvedPropertiesAsync(Guid.NewGuid())).Should().BeNull();
    }

    [Theory]
    [InlineData("""{"Name":"NoIdHere"}""")]
    [InlineData("""{"Id":"not-a-guid","Name":"X"}""")]
    [InlineData("""{"Id":"0f8b8e4c-6a4f-4d0e-9a51-2a8d2b0c7e11"}""")]
    [InlineData("[1,2,3]")]
    public async Task CreateThing_AnAcceptedAnswerThatNamesNoThing_Throws(string answer)
    {
        var handler = new MockHttpMessageHandler(_ => JsonResponse(answer));

        var refused = await CreateClient(handler).Invoking(client => client.CreateThingAsync(new() { Name = "X" }))
            .Should().ThrowAsync<HttpRequestException>();

        refused.Which.Message.Should().Contain("\"X\"");
    }

    [Fact]
    public async Task CreateThing_CaseInsensitiveIdNameKeys_ParsesThing()
    {
        var id = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(_ =>
            JsonResponse($$"""{"id":"{{id}}","name":"lower"}"""));
        var result = await CreateClient(handler).CreateThingAsync(new() { Name = "lower" });
        result.Should().NotBeNull();
        result!.Value.Name.Should().Be("lower");
    }

    [Fact]
    public async Task CreateThing_PropertiesObjectPresent_PopulatesEveryValueKind()
    {
        // One property of each kind of JSON value, so every case of TryParseThing's property reading is
        // reached: string, whole number, decimal, true, false, null, and anything else.
        var id = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(_ => JsonResponse($$"""
        {
          "Id":"{{id}}",
          "Name":"WithProps",
          "Properties":{
            "s": "hello",
            "i": 42,
            "d": 3.14,
            "t": true,
            "f": false,
            "n": null,
            "arr": [1,2]
          }
        }
        """));

        var result = await CreateClient(handler).CreateThingAsync(new() { Name = "WithProps" });

        result.Should().NotBeNull();
        result!.Value.Properties["s"].Should().Be("hello");
        result.Value.Properties["i"].Should().Be(42L);
        result.Value.Properties["d"].Should().Be(3.14);
        result.Value.Properties["t"].Should().Be(true);
        result.Value.Properties["f"].Should().Be(false);
        result.Value.Properties["n"].Should().BeNull();
        // An array is none of the kinds above, so it is kept as its raw JSON text.
        result.Value.Properties["arr"].Should().Be("[1,2]");
    }

    [Fact]
    public async Task CreateThingAsync_WhenMyceliumReturnsThing_ReturnsParsedThing()
    {
        var thingId = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(request =>
        {
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/api/things")
            {
                var json = $$"""
                {
                  "Id":"{{thingId}}",
                  "Name":"Endpoint",
                  "Properties":{"url":"https://api.example.com","httpMethod":"GET"}
                }
                """;
                return JsonResponse(json);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var sut = CreateClient(handler);
        var result = await sut.CreateThingAsync(new RegisterEndpointRequest
        {
            Name = "Endpoint",
            Properties = new Dictionary<string, object> { ["url"] = "https://api.example.com", ["httpMethod"] = "GET" }
        });

        result.Should().NotBeNull();
        result!.Value.Id.Should().Be(thingId);
        result.Value.Properties["httpMethod"].Should().Be("GET");
    }

    private const string TheBrokersReason = "Property url is not a valid address";

    private static HttpResponseMessage Refusal(HttpStatusCode status) =>
        new(status) { Content = new StringContent($$"""{"error":"{{TheBrokersReason}}"}""", Encoding.UTF8, "application/json") };

    public static TheoryData<string> EveryWrite => new() { "create a thing", "delete a thing", "set a property", "create a relationship" };

    private static Task Write(MyceliumClient client, string write) => write switch
    {
        "create a thing" => client.CreateThingAsync(new() { Name = "X" }),
        "delete a thing" => client.DeleteThingAsync(Guid.NewGuid()),
        "set a property" => client.SetThingPropertyAsync(Guid.NewGuid(), "url", "not-a-url"),
        _ => client.CreateRelationshipAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
    };

    [Theory]
    [MemberData(nameof(EveryWrite))]
    public async Task A_write_the_broker_refuses_throws_with_its_status_and_reason(string write)
    {
        var handler = new MockHttpMessageHandler(_ => Refusal(HttpStatusCode.BadRequest));

        var refused = await CreateClient(handler).Invoking(client => Write(client, write)).Should().ThrowAsync<HttpRequestException>();

        refused.Which.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        refused.Which.Message.Should().Contain(TheBrokersReason);
    }

    [Theory]
    [MemberData(nameof(EveryWrite))]
    public async Task A_write_the_broker_cannot_be_reached_for_throws(string write)
    {
        var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("broker unreachable"));

        var failed = await CreateClient(handler).Invoking(client => Write(client, write)).Should().ThrowAsync<HttpRequestException>();

        failed.Which.Message.Should().Contain("broker unreachable");
    }

    [Fact]
    public async Task DeleteThingAsync_HappyPath_DoesNotThrow()
    {
        var id = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(req =>
            req.Method == HttpMethod.Delete && req.RequestUri!.AbsolutePath == $"/api/things/{id}"
                ? new HttpResponseMessage(HttpStatusCode.OK)
                : new HttpResponseMessage(HttpStatusCode.NotFound));

        await CreateClient(handler).Invoking(client => client.DeleteThingAsync(id)).Should().NotThrowAsync();
    }

    [Fact]
    public async Task SetThingPropertyAsync_HappyPath_DoesNotThrow()
    {
        var id = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(req =>
            req.Method == HttpMethod.Put && req.RequestUri!.AbsolutePath == $"/api/things/{id}/properties"
                ? new HttpResponseMessage(HttpStatusCode.OK)
                : new HttpResponseMessage(HttpStatusCode.NotFound));

        await CreateClient(handler).Invoking(client => client.SetThingPropertyAsync(id, "url", "https://x")).Should().NotThrowAsync();
    }

    // Bodies are captured camelCase, per PutAsJsonAsync's Web policy.

    [Theory]
    [InlineData("a string value", "vos.String", "\"a string value\"")]
    [InlineData(true, "vos.Boolean", "true")]
    [InlineData(false, "vos.Boolean", "false")]
    [InlineData(42, "vos.Double", "42")]
    [InlineData(42L, "vos.Double", "42")]
    [InlineData(3.5, "vos.Double", "3.5")]
    public async Task SetThingPropertyAsync_PlainPrimitive_SendsThePlatformsTypeName(
        object value, string expectedType, string expectedValueJson)
    {
        var body = await CaptureSetPropertyBody(value);
        body.Should().Contain($"\"type\":\"{expectedType}\"");
        body.Should().Contain($"\"value\":{expectedValueJson}");
    }

    [Fact]
    public async Task SetThingPropertyAsync_NullValue_SendsAString()
    {
        var body = await CaptureSetPropertyBody(null);
        body.Should().Contain("\"type\":\"vos.String\"");
        body.Should().Contain("\"value\":null");
    }

    [Theory]
    [InlineData("\"hello\"", "vos.String", "\"hello\"")]
    [InlineData("42", "vos.Double", "42")]
    [InlineData("3.5", "vos.Double", "3.5")]
    [InlineData("true", "vos.Boolean", "true")]
    [InlineData("false", "vos.Boolean", "false")]
    [InlineData("null", "vos.String", "null")]
    [InlineData("[1,2,3]", "vos.String", "\"[1,2,3]\"")]
    public async Task SetThingPropertyAsync_JsonElementValue_SendsThePlatformsTypeName(
        string elementJson, string expectedType, string expectedValueJson)
    {
        var element = JsonDocument.Parse(elementJson).RootElement;
        var body = await CaptureSetPropertyBody(element);
        body.Should().Contain($"\"type\":\"{expectedType}\"");
        body.Should().Contain($"\"value\":{expectedValueJson}");
    }

    [Fact]
    public async Task SetThingPropertyAsync_AWholeNumberTooLargeForADouble_IsSentExactly()
    {
        var body = await CaptureSetPropertyBody(JsonDocument.Parse("9007199254740993").RootElement);

        body.Should().Contain("\"value\":9007199254740993");
    }

    [Theory]
    [InlineData("\"hello\"")]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("{\"x\":1}")]
    public async Task SetThingPropertyAsync_SendsOnlyTypeNamesTheSharedListHolds(string elementJson)
    {
        var body = JsonDocument.Parse(await CaptureSetPropertyBody(JsonDocument.Parse(elementJson).RootElement)).RootElement;

        TypedProperties.TypeNames.Should().Contain(body.GetProperty("type").GetString());
    }

    [Fact]
    public async Task CreateRelationshipAsync_WhenMyceliumReturnsCreated_DoesNotThrow()
    {
        var handler = new MockHttpMessageHandler(request =>
        {
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/api/relationships")
                return new HttpResponseMessage(HttpStatusCode.Created);

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        await CreateClient(handler).Invoking(client => client.CreateRelationshipAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()))
            .Should().NotThrowAsync();
    }

    private static MyceliumClient CreateClient(HttpMessageHandler handler)
    {
        var factory = new PerCallHttpClientFactory(handler);
        var logger = Substitute.For<ILogger<MyceliumClient>>();
        return new MyceliumClient(factory, logger, "http://localhost", new LaunchToken("test-token"));
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private static async Task<string> CaptureSetPropertyBody(object? value)
    {
        string captured = string.Empty;
        var thingId = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(req =>
        {
            if (req.Method == HttpMethod.Put && req.RequestUri!.AbsolutePath == $"/api/things/{thingId}/properties")
            {
                captured = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? string.Empty;
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        await CreateClient(handler).SetThingPropertyAsync(thingId, "p", value);
        return captured;
    }
}
