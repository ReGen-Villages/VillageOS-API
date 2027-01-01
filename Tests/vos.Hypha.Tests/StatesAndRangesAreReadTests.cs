using System.Text.Json;
using FluentAssertions;
using vos.Hypha.Registry;
using Xunit;
using static vos.Hypha.Tests.AskingATool;
using static vos.Hypha.Tests.AThingAndOnePropertyAreReadTests;
using static vos.Hypha.Tests.AThingsRelationshipsAreListedAndWalkedTests;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests;

public class StatesAndRangesAreReadTests
{
    private const string Supply = "5c1d9e3f-7a2b-4c60-9d18-2e3f4a5b6c70";
    private const string TransitionsPath = $"/api/things/{UpperSpring}/state-transitions";
    private const string PeriodsPath = $"/api/things/{UpperSpring}/states/Low%20flow/occurrences";
    private const string Coverage =
        """{"From":"2026-07-01T00:00:00Z","To":"2026-09-01T00:00:00Z","RangesKeepingHistory":["Low flow"],"RangesKeepingNoHistory":["Warm"]}""";

    private const string Transitions = $$"""
        {"ThingName":"Upper spring","Coverage":{{Coverage}},"More":false,"Transitions":[
          {"At":"2026-07-04T09:00:00Z","Entered":["Low flow"],"Exited":["Full flow"],"States":["Low flow"],"TriggeringProperty":"flow","OldValue":4,"NewValue":1},
          {"At":"2026-07-19T16:30:00Z","Entered":[],"Exited":["Low flow"],"States":[],"TriggeringProperty":null,"OldValue":null,"NewValue":null}]}
        """;

    private const string Periods = $$"""
        {"ThingName":"Upper spring","Coverage":{{Coverage}},"More":true,"StateName":"Low flow","Occurrences":[
          {"EnteredAt":"2026-07-04T09:00:00Z","ExitedAt":"2026-07-19T16:30:00Z"},{"EnteredAt":"2026-08-02T11:00:00Z","ExitedAt":null}]}
        """;

    internal static Func<HttpRequestMessage, HttpResponseMessage> ASpringWithStates() => AModel(request => request.RequestUri!.AbsolutePath switch
    {
        TransitionsPath => Json(Transitions),
        PeriodsPath => Json(Periods),
        $"/api/things/{UpperSpring}/ranges" => Json("""
            {"OwnRanges":[{"Name":"Flowing","Criteria":"flow > 0","Wording":null}],
             "InheritedRanges":[{"SourceName":"Spring","Ranges":[{"Name":"Low flow","Criteria":"flow < 2","Wording":"the spring runs low"}],
               "Inherited":[{"SourceName":"Water source","Ranges":[{"Name":"Warm","Criteria":"temperature > 20","Wording":null}],"Inherited":[]}]}]}
            """),
        $"/api/things/{UpperSpring}/states" => Json("""
            {"CurrentStates":["Flowing"],"RangeEvaluations":[
              {"RangeName":"Flowing","IsActive":true,"Error":null},{"RangeName":"Low flow","IsActive":false,"Error":null},
              {"RangeName":"Warm","IsActive":false,"Error":"temperature is not known"}]}
            """),
        $"/api/relationships/{Supply}/ranges" => Json("""{"OwnRanges":[{"Name":"Shared","Criteria":"share < 1","Wording":null}]}"""),
        $"/api/relationships/{Supply}/states" => Json("""{"CurrentStates":["Shared"],"RangeEvaluations":[{"RangeName":"Shared","IsActive":true,"Error":null}]}"""),
        _ => AnUpperSpring(request),
    });

    private static IEnumerable<string?> Texts(JsonElement list) => list.EnumerateArray().Select(text => text.GetString());

    private static string QuerySentTo(ServerUnderTest server, string path) => Uri.UnescapeDataString(
        server.Mycelium.Requests.Single(request => request.RequestUri!.AbsolutePath == path).RequestUri!.Query);

    [Fact]
    public async Task Each_change_of_state_says_what_was_entered_and_left_and_the_value_that_caused_it()
    {
        await using var server = await StartAsync(ASpringWithStates());

        var read = await AnswerAsync(server, "state_history", ("thing", "Upper spring"), ("from", "2026-07-01"), ("limit", 9));

        read.GetProperty("name").GetString().Should().Be("Upper spring");
        read.GetProperty("from").GetDateTime().ToUniversalTime().Month.Should().Be(7);
        read.GetProperty("to").GetDateTime().ToUniversalTime().Month.Should().Be(9);
        Texts(read.GetProperty("keepNoHistory")).Should().Equal("Warm");
        read.GetProperty("periods").ValueKind.Should().Be(JsonValueKind.Null);
        var changes = read.GetProperty("changes").EnumerateArray().ToList();
        changes.Should().HaveCount(2);
        Texts(changes[0].GetProperty("entered")).Should().Equal("Low flow");
        Texts(changes[0].GetProperty("left")).Should().Equal("Full flow");
        changes[0].GetProperty("property").GetString().Should().Be("flow");
        changes[0].GetProperty("before").GetInt32().Should().Be(4);
        changes[0].GetProperty("after").GetInt32().Should().Be(1);
        read.GetProperty("moreExist").GetBoolean().Should().BeFalse();
        QuerySentTo(server, TransitionsPath).Should().Be("?from=2026-07-01T00:00:00.0000000Z&limit=9");
    }

    [Fact]
    public async Task The_periods_in_one_state_say_when_each_began_and_ended_and_that_older_ones_exist()
    {
        await using var server = await StartAsync(ASpringWithStates());

        var read = await AnswerAsync(server, "state_history", ("thing", "Upper spring"), ("state", "Low flow"));

        read.GetProperty("changes").ValueKind.Should().Be(JsonValueKind.Null);
        var periods = read.GetProperty("periods").EnumerateArray().ToList();
        periods.Select(period => period.GetProperty("entered").GetDateTime().Month).Should().Equal(7, 8);
        periods[1].GetProperty("left").ValueKind.Should().Be(JsonValueKind.Null, "the spring is still in the state");
        read.GetProperty("moreExist").GetBoolean().Should().BeTrue();
        Texts(read.GetProperty("notes")).Should().ContainSingle().Which.Should().Contain("left out");
        QuerySentTo(server, PeriodsPath).Should().Be("?limit=50");
    }

    [Fact]
    public async Task A_state_whose_range_keeps_no_history_is_said_to_be_unknown_and_not_never_held()
    {
        await using var server = await StartAsync(AModel(request =>
            request.RequestUri!.AbsolutePath == $"/api/things/{UpperSpring}/states/Warm/occurrences"
                ? Json($$"""{"ThingName":"Upper spring","Coverage":{{Coverage}},"More":false,"StateName":"Warm","Occurrences":[]}""")
                : AnUpperSpring(request)));

        var read = await AnswerAsync(server, "state_history", ("thing", "Upper spring"), ("state", "Warm"));

        Texts(read.GetProperty("notes")).Should().ContainSingle().Which.Should().Contain("\"Warm\"").And.Contain("keeps no history");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Low flow")]
    public async Task A_platform_that_does_not_take_a_limit_is_named_and_the_newest_are_kept(string? state)
    {
        await using var server = await StartAsync(AModel(request => request.RequestUri!.AbsolutePath switch
        {
            TransitionsPath => Json(Transitions.Replace("\"More\":false,", "")),
            PeriodsPath => Json(Periods.Replace("\"More\":true,", "")),
            _ => AnUpperSpring(request),
        }));

        var read = await AnswerAsync(server, "state_history", ("thing", "Upper spring"), ("state", state), ("limit", 1));

        read.GetProperty(state is null ? "changes" : "periods").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty(state is null ? "at" : "entered").GetDateTime().Day.Should().Be(state is null ? 19 : 2);
        read.GetProperty("moreExist").GetBoolean().Should().BeTrue();
        Texts(read.GetProperty("notes")).Should().Contain(note => note!.Contains("does not take a limit"));
    }

    [Fact]
    public async Task A_state_history_that_ends_before_it_begins_is_refused()
    {
        await using var server = await StartAsync(ASpringWithStates());

        (await RefusalAsync(server, "state_history", ("thing", "Upper spring"), ("from", "2026-09-02"), ("to", "2026-09-01")))
            .Should().Contain("ends before it begins");
    }

    [Theory]
    [InlineData("state_history", "state")]
    [InlineData("find_things", "in_state")]
    public async Task A_state_whose_name_cannot_stand_in_an_address_is_refused_with_the_reason(string tool, string argument)
    {
        await using var server = await StartAsync(ASpringWithStates());
        var asked = new List<(string, object?)> { (argument, "..") };
        if (tool == "state_history") asked.Add(("thing", "Upper spring"));

        (await RefusalAsync(server, tool, [.. asked])).Should().Contain("'..' cannot be asked for by name");
    }

    [Fact]
    public async Task Each_range_says_its_condition_where_it_comes_from_and_whether_it_holds_now()
    {
        await using var server = await StartAsync(ASpringWithStates());

        var read = await AnswerAsync(server, "list_ranges", ("thing", "Upper spring"));

        read.GetProperty("ranges").EnumerateArray().Select(range => (
                range.GetProperty("name").GetString(), range.GetProperty("condition").GetString(), range.GetProperty("wording").GetString(),
                range.GetProperty("inheritedFromName").GetString(), range.GetProperty("holds").ToString()))
            .Should().Equal(new (string?, string?, string?, string?, string)[]
            {
                ("Flowing", "flow > 0", null, null, "True"),
                ("Low flow", "flow < 2", "the spring runs low", "Spring", "False"),
                ("Warm", "temperature > 20", null, "Water source", ""),
            });
        read.GetProperty("ranges")[2].GetProperty("whyUnknown").GetString().Should().Be("temperature is not known");
        read.GetProperty("moreExist").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task The_ranges_of_a_relationship_are_listed()
    {
        await using var server = await StartAsync(ASpringWithStates());

        var read = await AnswerAsync(server, "list_ranges", ("relationship", Supply));

        var range = read.GetProperty("ranges").EnumerateArray().Should().ContainSingle().Subject;
        range.GetProperty("name").GetString().Should().Be("Shared");
        range.GetProperty("holds").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task More_ranges_than_the_limit_are_cut_and_said_to_exist()
    {
        await using var server = await StartAsync(ASpringWithStates());

        var read = await AnswerAsync(server, "list_ranges", ("thing", "Upper spring"), ("limit", 2));

        read.GetProperty("ranges").GetArrayLength().Should().Be(2);
        read.GetProperty("moreExist").GetBoolean().Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Ranges_are_asked_of_either_a_Thing_or_a_relationship(bool both)
    {
        await using var server = await StartAsync(ASpringWithStates());

        (await RefusalAsync(server, "list_ranges", ("thing", both ? "Upper spring" : null), ("relationship", both ? Supply : null)))
            .Should().Contain("either thing or relationship");
    }

    [Fact]
    public async Task Things_are_found_by_the_state_they_are_in_with_the_narrowing_sent_to_the_platform()
    {
        var hillside = AHillside();
        await using var server = await StartAsync(AModel(request => request.RequestUri!.AbsolutePath == "/api/states/Low%20flow/things"
            ? Json($$"""
                {"StateName":"Low flow","Things":[{"Id":"{{hillside.FirstSpring}}","Name":"Spring 1","Properties":{"flow":1} },
                  {"Id":"{{hillside.SecondSpring}}","Name":"Spring 2","Properties":{"flow":0} }]}
                """)
            : hillside.Model.Answer(request)));

        var read = await AnswerAsync(server, "find_things",
            ("in_state", "Low flow"), ("not_in_state", "Warm"), ("kind", "Spring"), ("within", "Hillside"), ("properties", new[] { "flow" }), ("limit", 1));

        var thing = read.GetProperty("things").EnumerateArray().Should().ContainSingle().Subject;
        thing.GetProperty("name").GetString().Should().Be("Spring 1");
        thing.GetProperty("properties").GetProperty("flow").GetInt32().Should().Be(1);
        read.GetProperty("moreExist").GetBoolean().Should().BeTrue();
        QuerySentTo(server, "/api/states/Low%20flow/things").Should().Be(
            $"?notIn=Warm&type=Spring&within={hillside.Catchment}&limit=2&properties=flow");
    }

    public static TheoryData<string, object?[]> StatesAskedForInAWayTheRouteCannotAnswer => new()
    {
        { "name_contains", ["in_state", "Low flow", "name_contains", "Spring"] },
        { "property_value", ["in_state", "Low flow", "kind", "Spring", "property", "flow", "property_value", "1"] },
        { "Give in_state beside not_in_state", ["not_in_state", "Warm"] },
        { "comma", ["in_state", "Low flow", "not_in_state", "Warm,Cold"] },
    };

    [Theory]
    [MemberData(nameof(StatesAskedForInAWayTheRouteCannotAnswer))]
    public async Task A_state_beside_a_narrowing_its_route_cannot_combine_is_refused(string reason, object?[] arguments)
    {
        await using var server = await StartAsync(ASpringWithStates());

        var refusal = await RefusalAsync(server, "find_things", [.. arguments.Chunk(2).Select(pair => ((string)pair[0]!, pair[1]))]);

        refusal.Should().Contain(reason);
        server.Mycelium.Requests.Should().NotContain(request => request.RequestUri!.AbsolutePath.StartsWith("/api/states"));
    }

    [Fact]
    public async Task The_states_and_ranges_of_a_personal_detail_are_withheld()
    {
        var model = new AModelHeld();
        var contactKind = model.Thing("Contact");
        var contact = model.Thing("Rowan");
        var spring = model.Thing("Spring 1");
        model.Relate(model.Thing("personalDetail", PersonalDetails.Role), model.Thing("binds"), contactKind);
        model.Relate(contact, model.Is, contactKind);
        await using var server = await StartAsync(AModel(request => request.RequestUri!.AbsolutePath == "/api/states/Reached/things"
            ? Json($$"""{"Things":[{"Id":"{{contact}}","Name":"Rowan","Properties":null},{"Id":"{{spring}}","Name":"Spring 1","Properties":null}]}""")
            : model.Answer(request)));

        var history = await RefusalAsync(server, "state_history", ("thing", contact.ToString()));
        var ranges = await RefusalAsync(server, "list_ranges", ("thing", contact.ToString()));
        var found = await AnswerAsync(server, "find_things", ("in_state", "Reached"));

        history.Should().Contain("withheld");
        ranges.Should().Contain("withheld");
        found.GetProperty("things").EnumerateArray().Select(thing => thing.GetProperty("name").GetString()).Should().Equal("Spring 1");
    }
}
