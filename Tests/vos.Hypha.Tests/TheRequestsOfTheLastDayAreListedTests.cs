using System.Net;
using System.Text.Json;
using FluentAssertions;
using vos.Hypha.Registry;
using vos.Tests.Shared;
using Xunit;
using static vos.Hypha.Tests.AskingATool;
using static vos.Hypha.Tests.AThingAndOnePropertyAreReadTests;
using static vos.Hypha.Tests.AThingsRelationshipsAreListedAndWalkedTests;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests;

public class TheRequestsOfTheLastDayAreListedTests
{
    private const string Caller = "rowan@hillside.example";

    private sealed record HillsideAsked(AModelHeld Model, Guid Connection, Guid Spring, Guid Contact);

    private static HillsideAsked AHillsideAsked()
    {
        var model = new AModelHeld();
        var contactKind = model.Thing("Contact");
        var contact = model.Thing("Rowan");
        model.Relate(model.Thing("personalDetail", PersonalDetails.Role), model.Thing("binds"), contactKind);
        model.Relate(contact, model.Is, contactKind);
        return new HillsideAsked(model, model.Thing("Watershed"), model.Thing("Spring 1"), contact);
    }

    private static string Entry(Guid connection, int status, Guid? subject = null, int minute = 0, Guid? id = null) => $$"""
        {"Id":"{{id ?? Guid.NewGuid()}}","Time":"2026-09-01T08:{{minute:00}}:00+00:00","ModelId":"{{Guid.NewGuid()}}","ConnectionId":"{{connection}}",
         "ConnectionName":"Watershed","Caller":"{{Caller}}","SubjectId":{{(subject is null ? "null" : $"\"{subject}\"")}},"RelationshipId":null,
         "Status":{{status}},"DurationMilliseconds":120,"BodyBytes":710300701,"BodyKeptBytes":710300701}
        """;

    private static Func<HttpRequestMessage, HttpResponseMessage> Answering(HillsideAsked hillside, params string[] entries) =>
        AModel(request => request.RequestUri!.AbsolutePath == "/api/requests"
            ? Json($"[{string.Join(",", entries)}]")
            : hillside.Model.Answer(request));

    internal static Func<HttpRequestMessage, HttpResponseMessage> AModelWithOneRequest()
    {
        var hillside = AHillsideAsked();
        return Answering(hillside, Entry(hillside.Connection, 200));
    }

    private static string QueryOfTheRequests(ServerUnderTest server) =>
        server.Mycelium.Requests.Single(request => request.RequestUri!.AbsolutePath == "/api/requests").RequestUri!.Query;

    private static List<JsonElement> Requests(JsonElement answer) => answer.GetProperty("requests").EnumerateArray().ToList();

    [Fact]
    public async Task A_request_says_when_through_which_connection_for_which_Thing_and_how_it_ended()
    {
        var hillside = AHillsideAsked();
        var id = Guid.NewGuid();
        await using var server = await StartAsync(Answering(hillside, Entry(hillside.Connection, 502, hillside.Spring, 41, id)));

        var answer = await AnswerAsync(server, "list_requests");

        var request = Requests(answer).Should().ContainSingle().Subject;
        request.GetProperty("request").GetGuid().Should().Be(id);
        request.GetProperty("at").GetDateTime().ToUniversalTime().Minute.Should().Be(41);
        request.GetProperty("connection").GetString().Should().Be("Watershed");
        request.GetProperty("thingName").GetString().Should().Be("Spring 1");
        request.GetProperty("status").GetInt32().Should().Be(502);
        request.GetProperty("milliseconds").GetInt64().Should().Be(120);
        answer.GetProperty("moreExist").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Who_asked_and_the_size_of_what_they_sent_are_not_answered()
    {
        var hillside = AHillsideAsked();
        await using var server = await StartAsync(Answering(hillside, Entry(hillside.Connection, 200, hillside.Spring)));

        JsonSerializer.Serialize(await AskAsync(server, "list_requests")).Should().NotContain(Caller).And.NotContain("710300701");
    }

    [Fact]
    public async Task A_personal_detail_and_a_Thing_deleted_since_are_not_named()
    {
        var hillside = AHillsideAsked();
        var deleted = Guid.NewGuid();
        await using var server = await StartAsync(Answering(
            hillside, Entry(hillside.Connection, 200, hillside.Contact), Entry(hillside.Connection, 200, deleted)));

        var answer = await AskAsync(server, "list_requests");

        var requests = Requests(JsonSerializer.SerializeToElement(answer.StructuredContent));
        requests[0].GetProperty("thingName").GetString().Should().Be(PersonalDetails.Withheld);
        requests[1].GetProperty("thingName").ValueKind.Should().Be(JsonValueKind.Null);
        JsonSerializer.Serialize(answer).Should().NotContain("Rowan").And.NotContain(hillside.Contact.ToString()).And.NotContain(deleted.ToString());
    }

    [Fact]
    public async Task The_newest_up_to_the_limit_are_answered_and_it_says_more_exist()
    {
        var hillside = AHillsideAsked();
        await using var server = await StartAsync(Answering(
            hillside, Entry(hillside.Connection, 200, minute: 1), Entry(hillside.Connection, 200, minute: 2), Entry(hillside.Connection, 200, minute: 3)));

        var answer = await AnswerAsync(server, "list_requests", ("limit", 2));

        Requests(answer).Select(request => request.GetProperty("at").GetDateTime().Minute).Should().Equal(2, 3);
        answer.GetProperty("moreExist").GetBoolean().Should().BeTrue();
        QueryOfTheRequests(server).Should().Be("?limit=3");
    }

    [Fact]
    public async Task Only_the_failed_ones_are_answered_when_asked_for_and_no_answer_at_all_is_a_failure()
    {
        var hillside = AHillsideAsked();
        await using var server = await StartAsync(Answering(
            hillside, Entry(hillside.Connection, 200), Entry(hillside.Connection, 0), Entry(hillside.Connection, 404), Entry(hillside.Connection, 503)));

        var answer = await AnswerAsync(server, "list_requests", ("failed_only", true));

        Requests(answer).Select(request => request.GetProperty("status").GetInt32()).Should().Equal(0, 404, 503);
        QueryOfTheRequests(server).Should().Be("?limit=5000");
        answer.GetProperty("notes").EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public Task A_day_with_more_requests_than_are_looked_through_says_how_many_were() =>
        TestCulture.InAsync(TestCulture.CommaDecimal, async () =>
        {
            var hillside = AHillsideAsked();
            await using var server = await StartAsync(Answering(
                hillside, [.. Enumerable.Range(0, 5000).Select(_ => Entry(hillside.Connection, 200))]));

            var answer = await AnswerAsync(server, "list_requests", ("failed_only", true));

            Requests(answer).Should().BeEmpty();
            answer.GetProperty("notes").EnumerateArray().Select(note => note.GetString()).Should().ContainSingle().Which.Should().Contain("5,000");
        });

    [Fact]
    public async Task A_connection_given_by_name_narrows_the_requests()
    {
        var hillside = AHillsideAsked();
        await using var server = await StartAsync(Answering(hillside, Entry(hillside.Connection, 200)));

        await AnswerAsync(server, "list_requests", ("connection", "Watershed"));

        QueryOfTheRequests(server).Should().Be($"?limit=51&connection={hillside.Connection}");
    }

    [Fact]
    public async Task One_request_is_read_by_its_identifier()
    {
        var hillside = AHillsideAsked();
        var id = Guid.NewGuid();
        await using var server = await StartAsync(AModel(request => request.RequestUri!.AbsolutePath == $"/api/requests/{id}"
            ? Json(Entry(hillside.Connection, 200, hillside.Contact, id: id))
            : hillside.Model.Answer(request)));

        var answer = await AnswerAsync(server, "list_requests", ("request", id.ToString()));

        var request = Requests(answer).Should().ContainSingle().Subject;
        request.GetProperty("request").GetGuid().Should().Be(id);
        request.GetProperty("thingName").GetString().Should().Be(PersonalDetails.Withheld);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "No request")]
    [InlineData(HttpStatusCode.Gone, "no longer kept")]
    public async Task A_request_that_cannot_be_read_says_whether_it_was_never_there_or_is_no_longer_kept(HttpStatusCode status, string said)
    {
        await using var server = await StartAsync(AModel(request =>
            request.RequestUri!.AbsolutePath.StartsWith("/api/requests/") ? new HttpResponseMessage(status) : AHillsideAsked().Model.Answer(request)));

        (await RefusalAsync(server, "list_requests", ("request", Guid.NewGuid().ToString()))).Should().Contain(said);
    }

    [Theory]
    [InlineData("request", "yesterday's", "identifier")]
    [InlineData("connection", "Watershed", "request")]
    public async Task A_request_that_is_no_identifier_or_stands_beside_another_narrowing_is_refused(string beside, string value, string said)
    {
        await using var server = await StartAsync(AModelWithOneRequest());
        (string, object?)[] arguments = beside == "request"
            ? [("request", value)]
            : [("request", Guid.NewGuid().ToString()), (beside, value)];

        (await RefusalAsync(server, "list_requests", arguments)).Should().Contain(said);

        server.Mycelium.Requests.Should().NotContain(request => request.RequestUri!.AbsolutePath.StartsWith("/api/requests"));
    }
}
