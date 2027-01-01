using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using ModelContextProtocol.Protocol;
using vos.Hypha.Registry;
using Xunit;
using static vos.Hypha.Tests.AThingsRelationshipsAreListedAndWalkedTests;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests;

public class WhatChangedIsListedTests
{
    private const string Since = "2026-09-20";

    private sealed class AModelWithChanges
    {
        public AModelHeld Held { get; } = new();

        public Guid ReservoirKind { get; }

        public Guid North { get; }

        public Guid South { get; }

        public JsonNode? Asked { get; private set; }

        public List<JsonNode> SelectedWithKinds { get; } = [];

        public string Changes { get; set; } = """{"More":false,"Changes":[]}""";

        public AModelWithChanges()
        {
            ReservoirKind = Held.Thing("Reservoir");
            North = Held.Thing("North reservoir");
            South = Held.Thing("South reservoir");
            Held.Relate(North, Held.Is, ReservoirKind);
            Held.Relate(South, Held.Is, ReservoirKind);
        }

        public HttpResponseMessage Answer(HttpRequestMessage request)
        {
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/api/temporal/changes":
                    Asked = JsonNode.Parse(request.Content!.ReadAsStringAsync().Result);
                    return Json(Changes);
                case "/api/model/declarations":
                    return Json("""{"Declarations":{"Archetypes":[{"Name":"Reservoir","MemberCount":2},{"Name":"Spring","MemberCount":1}]}}""");
                case "/api/snapshots" when JsonNode.Parse(request.Content!.ReadAsStringAsync().Result) is { } selector
                    && selector["includeIsAncestors"]!.GetValue<bool>():
                    SelectedWithKinds.Add(selector);
                    return Json("""
                        {"snapshot":{"relationships":[],"things":[
                          {"Name":"Reservoir","Properties":{"capacity":{},"quantity":{}}},{"Name":"Water store","Properties":{"capacity":{},"material":{}}}]}}
                        """);
                default:
                    return Held.Answer(request) ?? new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        }

        public IEnumerable<string> AskedFor(string list) => Asked![list]!.AsArray().Select(entry => entry!.GetValue<string>());
    }

    private static Task<ServerUnderTest> ServerOn(AModelWithChanges model) => StartAsync(MyceliumFor(() => "viewer", model.Answer));

    internal static Func<HttpRequestMessage, HttpResponseMessage> AModelWithOneChange()
    {
        var model = new AModelWithChanges();
        model.Changes = $$"""
            {"More":false,"Changes":[{"At":"2026-09-20T12:16:48Z","ThingId":"{{model.North}}","ThingName":"North reservoir",
              "Property":"capacity","Before":null,"After":240,"Relationship":null}]}
            """;
        return model.Answer;
    }

    private static ValueTask<CallToolResult> AskAsync(ServerUnderTest server, params (string Name, object? Value)[] arguments) =>
        server.Client.CallToolAsync("what_changed", arguments.ToDictionary(argument => argument.Name, argument => argument.Value));

    private static async Task<JsonElement> ReadAsync(ServerUnderTest server, params (string Name, object? Value)[] arguments)
    {
        var answer = await AskAsync(server, arguments);
        answer.IsError.Should().NotBe(true, TextOf(answer));
        return JsonSerializer.SerializeToElement(answer.StructuredContent);
    }

    private static async Task<string> RefusalAsync(ServerUnderTest server, params (string Name, object? Value)[] arguments)
    {
        var answer = await AskAsync(server, arguments);
        answer.IsError.Should().BeTrue();
        return TextOf(answer);
    }

    [Fact]
    public async Task Each_changed_value_says_what_it_was_before_and_after()
    {
        var model = new AModelWithChanges();
        model.Changes = $$"""
            {"More":true,"Changes":[{"At":"2026-09-20T12:16:48Z","ThingId":"{{model.North}}","ThingName":"North reservoir",
              "Property":"capacity","Before":220,"After":240,"Relationship":null}]}
            """;
        await using var server = await ServerOn(model);

        var read = await ReadAsync(server,
            ("since", Since), ("things", new[] { "North reservoir", model.South.ToString() }), ("properties", new[] { "capacity" }), ("limit", 1));

        var change = read.GetProperty("changes").EnumerateArray().Should().ContainSingle().Subject;
        change.GetProperty("thingName").GetString().Should().Be("North reservoir");
        change.GetProperty("property").GetString().Should().Be("capacity");
        change.GetProperty("before").GetInt32().Should().Be(220);
        change.GetProperty("after").GetInt32().Should().Be(240);
        change.GetProperty("relationship").ValueKind.Should().Be(JsonValueKind.Null);
        read.GetProperty("moreExist").GetBoolean().Should().BeTrue();
        read.GetProperty("notes")[0].GetString().Should().Contain("Older changes were left out");
        model.AskedFor("Things").Should().Equal(model.North.ToString(), model.South.ToString());
        model.AskedFor("Properties").Should().Equal("capacity");
        model.AskedFor("Predicates").Should().BeEmpty();
        model.Asked!["Limit"]!.GetValue<int>().Should().Be(1);
        model.Asked["Since"]!.GetValue<string>().Should().Be("2026-09-20T00:00:00.0000000Z");
        model.SelectedWithKinds.Should().BeEmpty("the properties were named");
    }

    [Fact]
    public async Task Every_Thing_of_a_kind_is_asked_about_with_every_property_the_kind_declares()
    {
        var model = new AModelWithChanges();
        await using var server = await ServerOn(model);

        var read = await ReadAsync(server, ("since", Since), ("kind", "Reservoir"));

        read.GetProperty("changes").GetArrayLength().Should().Be(0);
        read.GetProperty("since").GetDateTime().ToUniversalTime().Should().Be(new DateTime(2026, 9, 20, 0, 0, 0, DateTimeKind.Utc));
        model.AskedFor("Things").Should().BeEquivalentTo(model.North.ToString(), model.South.ToString());
        model.AskedFor("Properties").Should().BeEquivalentTo("capacity", "quantity", "material");
        model.SelectedWithKinds.Should().ContainSingle().Which["names"]!.AsArray().Select(name => name!.GetValue<string>()).Should().Equal("Reservoir");
    }

    [Fact]
    public async Task Relationships_made_and_withdrawn_name_the_far_end_unless_it_was_deleted()
    {
        var model = new AModelWithChanges();
        var feeds = model.Held.Thing("feeds");
        var basin = model.Held.Thing("Basin");
        string Change(Guid target, string name, bool withdrawn) => $$"""
            {"At":"2026-09-21T00:00:00Z","ThingId":"{{model.North}}","ThingName":"North reservoir","Property":null,"Before":null,"After":null,
             "Relationship":{"Id":"{{Guid.NewGuid()}}","PredicateId":"{{feeds}}","TargetId":"{{target}}","TargetName":"{{name}}","Withdrawn":{{(withdrawn ? "true" : "false")}} } }
            """;
        model.Changes = $$"""{"More":false,"Changes":[{{Change(basin, "Basin", false)}},{{Change(Guid.NewGuid(), "Rowan", true)}}]}""";
        await using var server = await ServerOn(model);

        var answer = await AskAsync(server, ("since", Since), ("things", new[] { "North reservoir" }), ("predicates", new[] { "feeds" }));

        var changes = JsonSerializer.SerializeToElement(answer.StructuredContent).GetProperty("changes").EnumerateArray()
            .Select(change => change.GetProperty("relationship")).ToList();
        changes.Select(each => (each.GetProperty("predicate").GetString(), each.GetProperty("thingName").GetString(), each.GetProperty("withdrawn").GetBoolean()))
            .Should().Equal(("feeds", "Basin", false), ("feeds", null, true));
        TextOf(answer).Should().NotContain("Rowan");
        model.AskedFor("Predicates").Should().Equal(feeds.ToString());
        model.AskedFor("Properties").Should().BeEmpty("only a predicate was asked about");
    }

    [Fact]
    public async Task Asking_about_the_whole_model_is_refused_with_the_kinds_to_choose_from()
    {
        var model = new AModelWithChanges();
        await using var server = await ServerOn(model);

        var refusal = await RefusalAsync(server, ("since", Since));

        refusal.Should().Contain("\"Reservoir\"").And.Contain("\"Spring\"");
        model.Asked.Should().BeNull();
    }

    public static TheoryData<string, object?[]> QuestionsThatCannotBeAnswered => new()
    {
        { "either things or kind", ["things", new[] { "North reservoir" }, "kind", "Reservoir"] },
        { "Give kind beside within", ["things", new[] { "North reservoir" }, "within", "Hillside"] },
        { "1,000", ["things", Enumerable.Range(0, 1001).Select(number => $"Spring {number}").ToArray()] },
        { "'flows'", ["things", new[] { "North reservoir" }, "predicates", new[] { "flows" }] },
    };

    [Theory]
    [MemberData(nameof(QuestionsThatCannotBeAnswered))]
    public async Task A_question_that_cannot_be_answered_is_refused_with_the_reason(string reason, object?[] arguments)
    {
        var model = new AModelWithChanges();
        await using var server = await ServerOn(model);

        var refusal = await RefusalAsync(server,
            [.. arguments.Chunk(2).Select(pair => ((string)pair[0]!, pair[1])).Append(("since", Since))]);

        refusal.Should().Contain(reason);
        model.Asked.Should().BeNull();
    }

    [Fact]
    public async Task A_kind_with_more_Things_than_the_platform_takes_is_refused_and_not_cut_silently()
    {
        var model = new AModelWithChanges();
        for (var number = 0; number < 999; number++)
            model.Held.Relate(model.Held.Thing($"Reservoir {number}"), model.Held.Is, model.ReservoirKind);
        await using var server = await ServerOn(model);

        var refusal = await RefusalAsync(server, ("since", Since), ("kind", "Reservoir"));

        refusal.Should().Contain("1,000").And.Contain("within");
        model.Asked.Should().BeNull();
    }

    [Fact]
    public async Task A_kind_with_no_Things_is_answered_as_one_and_the_platform_is_not_asked_for_changes()
    {
        var model = new AModelWithChanges();
        model.Held.Thing("Pond");
        await using var server = await ServerOn(model);

        var read = await ReadAsync(server, ("since", Since), ("kind", "Pond"));

        read.GetProperty("notes")[0].GetString().Should().Contain("\"Pond\"");
        model.Asked.Should().BeNull();
    }

    [Fact]
    public async Task Personal_details_are_neither_asked_about_nor_named()
    {
        var model = new AModelWithChanges();
        var contactKind = model.Held.Thing("Contact");
        var contact = model.Held.Thing("Rowan");
        var names = model.Held.Thing("names");
        model.Held.Relate(model.Held.Thing("personalDetail", PersonalDetails.Role), model.Held.Thing("binds"), contactKind);
        model.Held.Relate(contact, model.Held.Is, contactKind);
        model.Held.Relate(contact, model.Held.Is, model.ReservoirKind);
        model.Changes = $$"""
            {"More":false,"Changes":[{"At":"2026-09-21T00:00:00Z","ThingId":"{{model.North}}","ThingName":"North reservoir","Property":null,"Before":null,"After":null,
             "Relationship":{"Id":"{{Guid.NewGuid()}}","PredicateId":"{{names}}","TargetId":"{{contact}}","TargetName":"Rowan","Withdrawn":false} }]}
            """;
        await using var server = await ServerOn(model);

        var ofTheKind = await RefusalAsync(server, ("since", Since), ("kind", "Contact"));
        var byName = await RefusalAsync(server, ("since", Since), ("things", new[] { contact.ToString() }));
        var answer = await AskAsync(server, ("since", Since), ("kind", "Reservoir"), ("predicates", new[] { "names" }));

        ofTheKind.Should().Contain("withheld");
        byName.Should().Contain("withheld");
        TextOf(answer).Should().Contain(PersonalDetails.Withheld).And.NotContain("Rowan");
        model.AskedFor("Things").Should().NotContain(contact.ToString());
    }
}
