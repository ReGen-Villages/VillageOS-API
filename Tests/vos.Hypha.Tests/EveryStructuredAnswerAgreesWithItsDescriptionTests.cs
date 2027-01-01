using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using vos.PlatformClient;
using Xunit;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests;

public class EveryStructuredAnswerAgreesWithItsDescriptionTests
{
    public static TheoryData<string> StructuredTools => new()
    {
        "find_things", "describe_model", "get_thing", "read_property", "read_at", "read_history", "what_changed",
        "state_history", "list_ranges", "list_relationships", "walk", "platform_status", "list_requests",
    };

    private static Func<HttpRequestMessage, HttpResponseMessage> AModelToDescribe() =>
        AModelIsDescribedAndThingsAreFoundTests.AModel(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/model/declarations" => Json(AModelIsDescribedAndThingsAreFoundTests.Declarations),
            "/api/properties/types" => Json("""["vos.String","vos.Integer"]"""),
            "/api/things" => AModelIsDescribedAndThingsAreFoundTests.AsThePlatformLists(
                request, AModelIsDescribedAndThingsAreFoundTests.Things(1)),
            _ => null,
        });

    private static HttpResponseMessage? AnUpperSpringWithItsOwnFlow(HttpRequestMessage request) =>
        request.RequestUri!.PathAndQuery == $"/api/things/{AThingAndOnePropertyAreReadTests.UpperSpring}/properties/by-path/flow"
            ? Json("""{"Path":"flow","Value":4.5,"Type":"vos.Double","IsInherited":false,"InheritedFrom":null}""")
            : AThingAndOnePropertyAreReadTests.AnUpperSpring(request);

    private static async Task<(ServerUnderTest Server, Dictionary<string, object?> Arguments)> AskedOfAsync(string tool)
    {
        var hillside = AThingsRelationshipsAreListedAndWalkedTests.AHillside();
        return tool switch
        {
            "find_things" => (await StartAsync(AModelToDescribe()), new() { ["name_contains"] = "Spring" }),
            "describe_model" => (await StartAsync(AModelToDescribe()), new()),
            "get_thing" => (await StartAsync(AThingAndOnePropertyAreReadTests.AModel(AnUpperSpringWithItsOwnFlow)),
                new() { ["thing"] = AThingAndOnePropertyAreReadTests.UpperSpring }),
            "read_property" => (await StartAsync(AThingAndOnePropertyAreReadTests.AModel(AnUpperSpringWithItsOwnFlow)),
                new() { ["path"] = "flow", ["thing"] = AThingAndOnePropertyAreReadTests.UpperSpring }),
            "read_at" => (await AThingIsReadAsItWasTests.ServerOn(AThingIsReadAsItWasTests.AReservoirOfTwoKinds().Past),
                new() { ["thing"] = "North reservoir", ["at"] = "2026-03-01" }),
            "what_changed" => (await StartAsync(WhatChangedIsListedTests.AModelWithOneChange()),
                new() { ["since"] = "2026-09-20", ["kind"] = "Reservoir" }),
            "state_history" or "list_ranges" => (await StartAsync(StatesAndRangesAreReadTests.ASpringWithStates()),
                new() { ["thing"] = "Upper spring" }),
            "platform_status" => (await StartAsync(ThePlatformsStatusIsReadTests.APlatform()), new()),
            "list_requests" => (await StartAsync(TheRequestsOfTheLastDayAreListedTests.AModelWithOneRequest()), new()),
            "read_history" => (await StartAsync(TheHistoryOfAPropertyIsReadTests.AModelHoldingOneMeasuredFlow()),
                new() { ["property"] = "flow", ["thing"] = AThingAndOnePropertyAreReadTests.UpperSpring }),
            "list_relationships" => (await AThingsRelationshipsAreListedAndWalkedTests.ServerOn(hillside.Model),
                new() { ["thing"] = hillside.Reservoir.ToString() }),
            "walk" => (await AThingsRelationshipsAreListedAndWalkedTests.ServerOn(hillside.Model),
                AThingsRelationshipsAreListedAndWalkedTests.Walk(
                    hillside.Catchment, AThingsRelationshipsAreListedAndWalkedTests.Step("supplies", "incoming"))),
            _ => throw new ArgumentException($"No answer is arranged for {tool}.", nameof(tool)),
        };
    }

    [Theory]
    [MemberData(nameof(StructuredTools))]
    public async Task An_answer_with_an_empty_field_holds_every_field_its_tool_describes_as_required(string tool)
    {
        var (server, arguments) = await AskedOfAsync(tool);
        await using var _ = server;
        var described = (await server.Client.ListToolsAsync()).Single(listed => listed.Name == tool).ProtocolTool.OutputSchema;

        var answer = await server.Client.CallToolAsync(tool, arguments);

        answer.IsError.Should().NotBe(true, ServerUnderTest.TextOf(answer));
        described.Should().NotBeNull();
        var structured = JsonSerializer.SerializeToElement(answer.StructuredContent);
        Disagreements(described!.Value, structured, tool).Should().BeEmpty();
        Nulls(structured).Should().NotBeEmpty("the answer must hold an empty field for this to test anything");
    }

    [Fact]
    public void Every_tool_that_describes_its_answer_is_asked_above()
    {
        using var services = new ServiceCollection()
            .AddPlatformServer(new MyceliumClient(MyceliumUrl, ApiKey))
            .Services.BuildServiceProvider();

        services.GetServices<McpServerTool>()
            .Where(tool => tool.ProtocolTool.OutputSchema is not null)
            .Select(tool => tool.ProtocolTool.Name)
            .Should().BeEquivalentTo(StructuredTools.Select(row => (string)row[0]));
    }

    [Fact]
    public void A_required_field_left_out_and_a_null_the_description_does_not_allow_are_each_a_disagreement()
    {
        var described = JsonDocument.Parse("""
            {
              "type": "object",
              "properties": {
                "name": { "type": "string" },
                "toNarrow": { "type": ["string", "null"] },
                "things": { "type": "array", "items": { "type": "object", "properties": { "id": { "type": "string" } }, "required": ["id"] } },
                "properties": true
              },
              "required": ["name", "toNarrow", "things"]
            }
            """).RootElement;

        Disagreements(described, JsonDocument.Parse(
                """{"name":"Hillside","toNarrow":null,"things":[{"id":"a"}],"properties":{"flow":4.5}}""").RootElement, "answer")
            .Should().BeEmpty();
        Disagreements(described, JsonDocument.Parse("""{"name":null,"things":[{}]}""").RootElement, "answer")
            .Should().BeEquivalentTo(
                "answer.name is null, which its description does not allow",
                "answer.toNarrow is required and left out",
                "answer.things[0].id is required and left out");
    }

    private static IEnumerable<string> Disagreements(JsonElement described, JsonElement answered, string at)
    {
        if (described.ValueKind == JsonValueKind.True) return [];
        if (answered.ValueKind == JsonValueKind.Null)
            return AllowsNull(described) ? [] : [$"{at} is null, which its description does not allow"];

        var found = new List<string>();
        if (answered.ValueKind == JsonValueKind.Object && described.TryGetProperty("properties", out var fields))
        {
            if (described.TryGetProperty("required", out var required))
                found.AddRange(required.EnumerateArray().Select(name => name.GetString()!)
                    .Where(name => !answered.TryGetProperty(name, out _))
                    .Select(name => $"{at}.{name} is required and left out"));
            foreach (var field in answered.EnumerateObject())
                if (fields.TryGetProperty(field.Name, out var fieldDescribed))
                    found.AddRange(Disagreements(fieldDescribed, field.Value, $"{at}.{field.Name}"));
        }

        if (answered.ValueKind == JsonValueKind.Array && described.TryGetProperty("items", out var items))
            found.AddRange(answered.EnumerateArray().SelectMany((item, index) => Disagreements(items, item, $"{at}[{index}]")));
        return found;
    }

    private static bool AllowsNull(JsonElement described) =>
        !described.TryGetProperty("type", out var type)
        || type.ValueKind == JsonValueKind.String && type.GetString() == "null"
        || type.ValueKind == JsonValueKind.Array && type.EnumerateArray().Any(each => each.GetString() == "null");

    private static IEnumerable<JsonElement> Nulls(JsonElement answered) => answered.ValueKind switch
    {
        JsonValueKind.Null => [answered],
        JsonValueKind.Object => answered.EnumerateObject().SelectMany(field => Nulls(field.Value)),
        JsonValueKind.Array => answered.EnumerateArray().SelectMany(Nulls),
        _ => [],
    };
}
