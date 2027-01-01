using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Xunit;
using static vos.Hypha.Tests.AThingAndOnePropertyAreReadTests;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests;

public class TheHistoryOfAPropertyIsReadTests
{
    private const string Spring = "7b2e4c6a-8d0f-4a12-b345-c6d7e8f90a11";
    private const string Supply = "5c1d9e3f-7a2b-4c60-9d18-2e3f4a5b6c70";
    private const string HistoryPath = $"/api/things/{UpperSpring}/properties/flow/history";
    private const string VersionsPath = $"/api/relationships/{Supply}/properties/share/versions";

    private static string Samples(int count, bool? more = false)
    {
        var answered = new JsonObject
        {
            ["entityId"] = UpperSpring,
            ["name"] = "Upper spring",
            ["property"] = "flow",
            ["count"] = count,
            ["samples"] = new JsonArray([.. Enumerable.Range(1, count).Select(day => new JsonObject
            {
                ["value"] = day, ["observedAt"] = $"2026-09-{day:00}T00:00:00Z", ["source"] = "observation",
            })]),
        };
        if (more is { } said) answered["more"] = said;
        return answered.ToJsonString();
    }

    private static Func<HttpRequestMessage, HttpResponseMessage> AModelAnswering(string path, string json) =>
        AModel(request => request.RequestUri!.AbsolutePath == path ? Json(json) : AnUpperSpring(request));

    internal static Func<HttpRequestMessage, HttpResponseMessage> AModelHoldingOneMeasuredFlow() =>
        AModelAnswering(HistoryPath, Samples(1));

    private static Task<JsonElement> ReadAsync(ServerUnderTest server, params (string Name, object? Value)[] arguments) =>
        AskingATool.AnswerAsync(server, "read_history", arguments);

    private static Task<string> RefusalAsync(ServerUnderTest server, params (string Name, object? Value)[] arguments) =>
        AskingATool.RefusalAsync(server, "read_history", arguments);

    private static IEnumerable<string?> Notes(JsonElement read) => read.GetProperty("notes").EnumerateArray().Select(note => note.GetString());

    private static HttpRequestMessage SentTo(ServerUnderTest server, string path) =>
        server.Mycelium.Requests.Single(request => request.RequestUri!.AbsolutePath == path);

    [Fact]
    public async Task Each_value_says_when_it_was_held_and_whether_it_was_stated_measured_or_removed()
    {
        await using var server = await StartAsync(AModelAnswering(HistoryPath, """
            {"name":"Upper spring","more":false,"samples":[
              {"value":3,"observedAt":"2026-09-01T00:00:00Z","source":"fact","writtenThrough":"Trellis"},
              {"value":4.5,"observedAt":"2026-09-02T00:00:00Z","source":"observation"},
              {"value":4.5,"observedAt":"2026-09-03T00:00:00Z","source":"retraction"}]}
            """));

        var read = await ReadAsync(server, ("thing", "Upper spring"), ("property", "flow"));

        read.GetProperty("name").GetString().Should().Be("Upper spring");
        read.GetProperty("moreExist").GetBoolean().Should().BeFalse();
        var values = read.GetProperty("values").EnumerateArray().ToList();
        values.Select(value => value.GetProperty("kind").GetString()).Should().Equal("stated", "measured", "removed");
        values.Select(value => value.GetProperty("at").GetDateTime().Day).Should().Equal(1, 2, 3);
        values[0].GetProperty("writtenThrough").GetString().Should().Be("Trellis");
        values[1].GetProperty("value").GetDouble().Should().Be(4.5);
        values[2].GetProperty("value").ValueKind.Should().Be(JsonValueKind.Null, "a removal leaves no value behind");
        Notes(read).Should().BeEmpty();
    }

    [Fact]
    public async Task A_history_that_ended_and_was_resumed_says_so_and_a_source_not_known_here_is_passed_on()
    {
        await using var server = await StartAsync(AModelAnswering(HistoryPath, """
            {"name":"Upper spring","more":false,"samples":[
              {"value":null,"observedAt":"2026-09-01T00:00:00Z","source":"historyEnded"},
              {"value":null,"observedAt":"2026-09-02T00:00:00Z","source":"historyResumed"},
              {"value":3,"observedAt":"2026-09-03T00:00:00Z","source":"forecast"}]}
            """));

        var read = await ReadAsync(server, ("thing", "Upper spring"), ("property", "flow"));

        read.GetProperty("values").EnumerateArray().Select(value => value.GetProperty("kind").GetString())
            .Should().Equal("history ended", "history resumed", "forecast");
    }

    [Fact]
    public async Task The_limit_and_the_window_are_sent_to_the_platform_in_universal_time()
    {
        await using var server = await StartAsync(AModelAnswering(HistoryPath, Samples(2)));

        var read = await ReadAsync(server,
            ("thing", UpperSpring), ("property", "flow"), ("from", "2026-09-01"), ("to", "2026-09-03T02:00:00+02:00"), ("limit", 7));

        Uri.UnescapeDataString(SentTo(server, HistoryPath).RequestUri!.Query).Should().Be(
            "?from=2026-09-01T00:00:00.0000000Z&to=2026-09-03T00:00:00.0000000Z&limit=7");
        read.GetProperty("from").GetDateTime().ToUniversalTime().Should().Be(new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc));
        read.GetProperty("to").GetDateTime().ToUniversalTime().Should().Be(new DateTime(2026, 9, 3, 0, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task A_history_the_platform_cut_says_that_older_values_exist()
    {
        await using var server = await StartAsync(AModelAnswering(HistoryPath, Samples(3, more: true)));

        var read = await ReadAsync(server, ("thing", UpperSpring), ("property", "flow"), ("limit", 3));

        read.GetProperty("moreExist").GetBoolean().Should().BeTrue();
        Notes(read).Should().ContainSingle().Which.Should().Contain("Older values were left out");
    }

    [Theory]
    [InlineData(5, 2, true)]
    [InlineData(2, 2, false)]
    public async Task A_platform_that_does_not_take_a_limit_is_named_and_the_newest_values_are_kept(int held, int limit, bool moreExist)
    {
        await using var server = await StartAsync(AModelAnswering(HistoryPath, Samples(held, more: null)));

        var read = await ReadAsync(server, ("thing", UpperSpring), ("property", "flow"), ("limit", limit));

        read.GetProperty("values").EnumerateArray().Select(value => value.GetProperty("value").GetInt32())
            .Should().Equal(Enumerable.Range(held - limit + 1, limit));
        read.GetProperty("moreExist").GetBoolean().Should().Be(moreExist);
        Notes(read).Should().Contain(note => note!.Contains("does not take a limit"));
    }

    [Fact]
    public async Task A_value_taken_from_a_kind_names_the_kind_that_holds_its_history()
    {
        await using var server = await StartAsync(AModel(request => request.RequestUri!.AbsolutePath switch
        {
            HistoryPath => Json(Samples(0)),
            $"/api/things/{UpperSpring}/properties/by-path/flow" =>
                Json($$"""{"Path":"Spring.flow","Value":4.5,"Type":"vos.Double","IsInherited":true,"InheritedFrom":"{{Spring}}"}"""),
            $"/api/things/{Spring}" => Json($$"""{"Id":"{{Spring}}","Name":"Spring","IsArchetype":true}"""),
            _ => AnUpperSpring(request),
        }));

        var read = await ReadAsync(server, ("thing", UpperSpring), ("property", "flow"));

        read.GetProperty("values").GetArrayLength().Should().Be(0);
        Notes(read).Should().ContainSingle().Which.Should().Contain("\"Spring\"").And.Contain(Spring);
    }

    [Fact]
    public async Task A_relationships_property_is_read_from_its_versions()
    {
        await using var server = await StartAsync(AModel(request => request.RequestUri!.AbsolutePath switch
        {
            VersionsPath => Json("""
                {"PropertyName":"share","More":false,"Versions":[
                  {"Timestamp":"2026-09-01T00:00:00Z","Value":0.4,"WrittenThrough":"Trellis"},
                  {"Timestamp":"2026-09-05T00:00:00Z","Value":0.6}]}
                """),
            _ => null,
        }));

        var read = await ReadAsync(server, ("relationship", Supply), ("property", "share"), ("from", "2026-09-01"), ("limit", 9));

        Uri.UnescapeDataString(SentTo(server, VersionsPath).RequestUri!.Query).Should().Be("?startTime=2026-09-01T00:00:00.0000000Z&limit=9");
        read.GetProperty("name").ValueKind.Should().Be(JsonValueKind.Null);
        var values = read.GetProperty("values").EnumerateArray().ToList();
        values.Select(value => value.GetProperty("value").GetDouble()).Should().Equal(0.4, 0.6);
        values.Should().OnlyContain(value => value.GetProperty("kind").ValueKind == JsonValueKind.Null, "the platform does not say it there");
    }

    [Theory]
    [InlineData(Supply, "", false)]
    [InlineData(Spring, "supplies", true)]
    public async Task A_relationships_history_says_when_its_values_are_its_kinds(string holder, string name, bool said)
    {
        await using var server = await StartAsync(AModel(request => request.RequestUri!.AbsolutePath == VersionsPath
            ? Json($$"""{"HeldBy":{"Id":"{{holder}}","Name":"{{name}}"},"More":false,"Versions":[{"Timestamp":"2026-09-01T00:00:00Z","Value":0.4}]}""")
            : null));

        var read = await ReadAsync(server, ("relationship", Supply), ("property", "share"));

        Notes(read).Any(note => note!.Contains("held by \"supplies\"")).Should().Be(said);
    }

    [Fact]
    public async Task More_periods_than_the_limit_answers_the_latest_and_says_so()
    {
        await using var server = await StartAsync(AModel(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/time" => Json("""{"Now":"2026-09-04T00:00:00Z"}"""),
            "/api/temporal/reduce" => Json("""
                {"Name":"Upper spring","Groups":[{"Key":"2026-09-01","Value":1},{"Key":"2026-09-02","Value":2},{"Key":"2026-09-03","Value":3}],
                 "StartTime":"2026-09-01T00:00:00Z","EndTime":"2026-09-04T00:00:00Z"}
                """),
            _ => AnUpperSpring(request),
        }));

        var read = await ReadAsync(server,
            ("thing", UpperSpring), ("property", "flow"), ("from", "2026-09-01"), ("by", "day"), ("function", "sum"), ("limit", 2));

        read.GetProperty("figures").EnumerateArray().Select(figure => figure.GetProperty("period").GetString())
            .Should().Equal("2026-09-02", "2026-09-03");
        read.GetProperty("moreExist").GetBoolean().Should().BeTrue();
        Notes(read).Should().Contain(note => note!.Contains("Earlier periods were left out"));
    }

    [Theory]
    [InlineData("2026-09-05", "ends before it begins")]
    [InlineData("1900-01-01", "further back")]
    public async Task Periods_that_begin_after_now_or_too_far_back_are_refused(string from, string reason)
    {
        await using var server = await StartAsync(AModel(request => request.RequestUri!.AbsolutePath == "/api/time"
            ? Json("""{"Now":"2026-09-04T00:00:00Z"}""")
            : AnUpperSpring(request)));

        var refusal = await RefusalAsync(server,
            ("thing", UpperSpring), ("property", "flow"), ("from", from), ("by", "year"), ("function", "Count"));

        refusal.Should().Contain(reason);
        server.Mycelium.Requests.Should().NotContain(request => request.RequestUri!.AbsolutePath == "/api/temporal/reduce");
    }

    [Fact]
    public async Task One_figure_for_each_month_reaches_back_from_the_models_own_clock()
    {
        const string Reduce = "/api/temporal/reduce";
        string? asked = null;
        await using var server = await StartAsync(AModel(request =>
        {
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/api/time":
                    return Json("""{"Now":"2031-03-11T00:00:00+00:00","Rate":60,"Simulated":true}""");
                case Reduce:
                    asked = request.Content!.ReadAsStringAsync().Result;
                    return Json("""
                        {"Name":"Upper spring","Groups":[{"Key":"2031-01","Value":4.25},{"Key":"2031-02","Value":5}],"Samples":90,
                         "StartTime":"2031-01-01T00:00:00Z","EndTime":"2031-03-11T00:00:00Z"}
                        """);
                default:
                    return AnUpperSpring(request);
            }
        }));

        var read = await ReadAsync(server,
            ("thing", UpperSpring), ("property", "flow"), ("from", "2031-01-01"), ("by", "month"), ("function", "Average"));

        var question = JsonNode.Parse(asked!)!;
        question["ThingId"]!.GetValue<string>().Should().Be(UpperSpring);
        question["Property"]!.GetValue<string>().Should().Be("flow");
        question["WindowSeconds"]!.GetValue<int>().Should().Be(69 * 24 * 60 * 60);
        question["Steps"]!.AsArray().Should().ContainSingle();
        question["Steps"]![0]!["Fold"]!.GetValue<string>().Should().Be("Month");
        question["Steps"]![0]!["Function"]!.GetValue<string>().Should().Be("Average");
        read.GetProperty("values").ValueKind.Should().Be(JsonValueKind.Null);
        var figures = read.GetProperty("figures").EnumerateArray().ToList();
        figures.Select(figure => figure.GetProperty("period").GetString()).Should().Equal("2031-01", "2031-02");
        figures.Select(figure => figure.GetProperty("value").GetDecimal()).Should().Equal(4.25m, 5m);
        read.GetProperty("to").GetDateTime().ToUniversalTime().Month.Should().Be(3);
        Notes(read).Should().ContainSingle().Which.Should().Contain("Coordinated Universal Time");
    }

    [Theory]
    [InlineData("yesterday")]
    [InlineData("09/01/2026")]
    [InlineData("10:00")]
    public async Task An_instant_that_cannot_be_read_is_refused_and_no_history_is_asked_for(string from)
    {
        await using var server = await StartAsync(AModelAnswering(HistoryPath, Samples(1)));

        var refusal = await RefusalAsync(server, ("thing", UpperSpring), ("property", "flow"), ("from", from));

        refusal.Should().Contain("from").And.Contain(from).And.Contain("2026-01-15");
        server.Mycelium.Requests.Should().NotContain(request => request.RequestUri!.AbsolutePath == HistoryPath);
    }

    public static TheoryData<string, string, object?[]> QuestionsThatCannotBeAnswered => new()
    {
        { "a window that ends before it begins", "ends before it begins", ["from", "2026-09-02", "to", "2026-09-01"] },
        { "an end beside periods", "up to now", ["from", "2026-09-01", "to", "2026-09-02", "by", "day", "function", "Sum"] },
        { "periods without a beginning", "Give from", ["by", "day", "function", "Sum"] },
        { "periods without a function", "Give function", ["from", "2026-09-01", "by", "day"] },
        { "a function without periods", "Give by", ["function", "Sum"] },
        { "a period that is none", "hour, day, month or year", ["from", "2026-09-01", "by", "week", "function", "Sum"] },
        { "a function that is none", "Average, Min, Max, Sum or Count", ["from", "2026-09-01", "by", "day", "function", "Median"] },
    };

    [Theory]
    [MemberData(nameof(QuestionsThatCannotBeAnswered))]
    public async Task A_question_the_platform_cannot_answer_is_refused_with_the_reason(string what, string reason, object?[] arguments)
    {
        await using var server = await StartAsync(AModelAnswering(HistoryPath, Samples(1)));
        var asked = arguments.Chunk(2).Select(pair => ((string)pair[0]!, pair[1])).Append(("thing", UpperSpring)).Append(("property", "flow"));

        var refusal = await RefusalAsync(server, [.. asked]);

        refusal.Should().Contain(reason, what);
    }

    [Fact]
    public async Task Periods_are_refused_for_a_relationship()
    {
        await using var server = await StartAsync(AModel(_ => null));

        var refusal = await RefusalAsync(server,
            ("relationship", Supply), ("property", "share"), ("from", "2026-09-01"), ("by", "day"), ("function", "Sum"));

        refusal.Should().Contain("only for a Thing's property");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Either_a_Thing_or_a_relationship_is_named_and_not_both(bool both)
    {
        await using var server = await StartAsync(AModel(AnUpperSpring));

        var refusal = await RefusalAsync(server,
            ("thing", both ? UpperSpring : null), ("relationship", both ? Supply : null), ("property", "flow"));

        refusal.Should().Contain("either thing or relationship");
    }

    [Fact]
    public async Task A_property_the_platform_does_not_find_is_refused()
    {
        await using var server = await StartAsync(AModel(request => request.RequestUri!.AbsolutePath == HistoryPath
            ? Json("""{"error":"Property not found: flow"}""", HttpStatusCode.NotFound)
            : AnUpperSpring(request)));

        (await RefusalAsync(server, ("thing", UpperSpring), ("property", "flow"))).Should().Contain("Property not found: flow");
    }

    [Theory]
    [InlineData("thing")]
    [InlineData("relationship")]
    public async Task The_history_of_a_personal_detail_is_withheld(string asked)
    {
        const string Phone = "020 7946 0123";
        var model = new AThingsRelationshipsAreListedAndWalkedTests.AModelHeld();
        var contactKind = model.Thing("Contact");
        var contact = model.Thing("Rowan");
        var project = model.Thing("Hill farm project");
        model.Relate(model.Thing("personalDetail", Registry.PersonalDetails.Role), model.Thing("binds"), contactKind);
        model.Relate(contact, model.Is, contactKind);
        var names = model.Relate(project, model.Thing("names"), contact);
        await using var server = await StartAsync(AModel(request =>
            request.RequestUri!.AbsolutePath.EndsWith("/history", StringComparison.Ordinal)
                || request.RequestUri.AbsolutePath.EndsWith("/versions", StringComparison.Ordinal)
                ? Json($$"""{"more":false,"samples":[{"value":"{{Phone}}","observedAt":"2026-09-01T00:00:00Z","source":"fact"}],"Versions":[{"Value":"{{Phone}}","Timestamp":"2026-09-01T00:00:00Z"}]}""")
                : request.RequestUri.AbsolutePath == $"/api/relationships/{names}"
                    ? Json($$"""{"Id":"{{names}}","SubjectId":"{{project}}","PredicateId":"{{Guid.NewGuid()}}","TargetId":"{{contact}}"}""")
                    : model.Answer(request)));

        var refusal = await RefusalAsync(server, (asked, (asked == "thing" ? contact : names).ToString()), ("property", "phone"));

        refusal.Should().Contain("withheld").And.NotContain(Phone);
    }
}
