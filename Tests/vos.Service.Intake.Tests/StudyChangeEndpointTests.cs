using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;
using static vos.Service.Intake.Tests.StudyChangeModel;
using RefusalCode = vos.Service.Intake.Models.RefusalCode;

namespace vos.Service.Intake.Tests;

public class StudyChangeEndpointTests
{
    private static readonly string ThisAddress = BrokerSnapshot.AddressOn("Willow Bend");

    private readonly List<JsonElement> _fragments = [];

    private IntakeWebApplicationFactory Holding(Func<StudyChangeModel> model, Func<HttpResponseMessage>? written = null) => new()
    {
        HandlerCallback = request =>
        {
            if (!ModelStub.IsFragment(request)) return ModelStub.Json(model().Answer());
            lock (_fragments)
                _fragments.Add(JsonSerializer.Deserialize<JsonElement>(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult()));
            return written?.Invoke() ?? ModelStub.Json("{}");
        },
    };

    private static object Raise(int population) => new { thingId = Site, inputId = Population, value = population };

    private static async Task<HttpResponseMessage> SendAsync(
        IntakeWebApplicationFactory factory, HttpClient client, object body, string? ticketFor = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions/changes") { Content = JsonContent.Create(body) };
        request.Headers.Add(SubmissionTicket.HeaderName, await TicketFor(factory, client, ticketFor ?? ThisAddress));
        return await client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> ChangeAsync(
        IntakeWebApplicationFactory factory, HttpClient client, params object[] changes) =>
        SendAsync(factory, client, new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress, changes });

    private static async Task<string> TicketFor(IntakeWebApplicationFactory factory, HttpClient client, string emailAddress)
    {
        (await client.PostAsJsonAsync("/submissions/verification", new { emailAddress })).EnsureSuccessStatusCode();
        var exchanged = await client.PostAsJsonAsync("/submissions/ticket",
            new { emailAddress, code = factory.Mailer.CodeSentTo(emailAddress) });
        exchanged.EnsureSuccessStatusCode();
        return (await exchanged.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ticket").GetString()!;
    }

    [Fact]
    public async Task Several_changes_are_one_write_answered_with_a_fresh_ticket()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var response = await ChangeAsync(factory, client, Raise(800), new { thingId = Study, inputId = HasStreetLayout, chosenId = Radial });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("returnedToReview").GetBoolean().Should().BeFalse();
        response.Headers.GetValues(SubmissionTicket.HeaderName).Should().ContainSingle().Which.Should().NotBeEmpty();
        _fragments.Should().ContainSingle();
        _fragments[0].GetProperty("Things")[0].GetProperty("Properties").GetProperty("population").GetProperty("value").GetInt64().Should().Be(800);
    }

    [Fact]
    public async Task A_refused_change_is_named_by_its_place_and_nothing_is_written()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var response = await ChangeAsync(factory, client, Raise(800), new { thingId = Site, inputId = HouseholdSize, value = 0 });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var (code, values) = await RefusalReading.ReadAsync(response);
        code.Should().Be(RefusalCode.ChangesRefused);
        var refused = values.GetProperty("changes").EnumerateArray().Should().ContainSingle().Subject;
        refused.GetProperty("index").GetInt32().Should().Be(1);
        refused.GetProperty("code").GetString().Should().Be(RefusalCode.ChangeOutOfRange);
        _fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_request_with_no_ticket_is_refused()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/submissions/changes",
            new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress, changes = new[] { Raise(800) } });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _fragments.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/submissions/changes")]
    [InlineData("/submissions/changes/history")]
    public async Task It_counts_against_the_callers_budget(string route)
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var answers = new List<HttpStatusCode>();
        for (var attempt = 0; attempt <= RequestBudget.Fallback.RequestCount; attempt++)
        {
            var response = await client.PostAsJsonAsync(route, new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress });
            answers.Add(response.StatusCode);
        }

        answers.SkipLast(1).Should().OnlyContain(status => status == HttpStatusCode.Forbidden);
        answers[^1].Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task A_ticket_for_another_address_is_refused()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var response = await SendAsync(factory, client,
            new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress, changes = new[] { Raise(800) } },
            ticketFor: "someone@example.test");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await RefusalReading.ReadAsync(response)).Code.Should().Be(RefusalCode.AddressNotVerified);
        _fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task Another_submitters_reference_an_unknown_one_and_a_cleared_one_read_the_same()
    {
        var cleared = false;
        await using var factory = Holding(() => cleared ? new StudyChangeModel().Without(Site) : new());
        using var client = factory.CreateClient();
        async Task<(HttpStatusCode, string)> AnswerFor(string submissionId)
        {
            var response = await SendAsync(factory, client, new { submissionId, emailAddress = ThisAddress, changes = new[] { Raise(800) } });
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        var others = await AnswerFor(BrokerSnapshot.OtherSubmissionId);
        var unknown = await AnswerFor("0c1d2e3f-0000-4000-8000-000000000000");
        cleared = true;
        var clearedAnswer = await AnswerFor(WillowBend.SubmissionId);

        others.Item1.Should().Be(HttpStatusCode.NotFound);
        unknown.Should().Be(others);
        clearedAnswer.Should().Be(others);
        _fragments.Should().BeEmpty();
    }

    public static TheoryData<int, string> ListsRefused => new()
    {
        { 0, RefusalCode.FieldMissing },
        { SubmissionLimits.MostChanges + 1, RefusalCode.FieldTooMany },
    };

    [Theory]
    [MemberData(nameof(ListsRefused))]
    public async Task A_list_with_no_change_or_too_many_is_refused(int count, string refusal)
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var response = await ChangeAsync(factory, client, [.. Enumerable.Range(0, count).Select(_ => Raise(800))]);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RefusalReading.ReadAsync(response)).Code.Should().Be(refusal);
        _fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_decided_submission_says_it_returned_to_review()
    {
        var decided = true;
        await using var factory = Holding(
            () => decided ? new StudyChangeModel().Relate(Submission, "resolvedAs", Promoted) : new(),
            () => { decided = false; return ModelStub.Json("{}"); });
        using var client = factory.CreateClient();

        var response = await ChangeAsync(factory, client, Raise(800));

        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("returnedToReview").GetBoolean().Should().BeTrue();
        _fragments.Should().ContainSingle("the change and the return are one write");
    }

    // The decision covers the study as it was before the change, so the submission has to wait again.
    [Fact]
    public async Task A_decision_made_while_the_change_was_written_is_withdrawn_too()
    {
        var decided = false;
        await using var factory = Holding(
            () => decided ? new StudyChangeModel().Relate(Submission, "resolvedAs", Rejected) : new(),
            () => { decided = !decided; return ModelStub.Json("{}"); });
        using var client = factory.CreateClient();

        var response = await ChangeAsync(factory, client, Raise(800));

        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("returnedToReview").GetBoolean().Should().BeTrue();
        _fragments.Should().HaveCount(2);
        _fragments[1].GetProperty("Things").GetArrayLength().Should().Be(0);
        _fragments[1].GetProperty("Retractions")[0].GetProperty("Target").GetGuid().Should().Be(Rejected);
    }

    [Fact]
    public async Task A_change_whose_later_decision_could_not_be_withdrawn_fails_and_is_completed_by_sending_it_again()
    {
        var writes = 0;
        await using var factory = Holding(
            () => writes == 0
                ? new StudyChangeModel()
                : new StudyChangeModel().Stating(Site, "population", 800).Relate(Submission, "resolvedAs", Rejected),
            () => ++writes == 2 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : ModelStub.Json("{}"));
        using var client = factory.CreateClient();

        var failed = await ChangeAsync(factory, client, Raise(800));
        var repeated = await ChangeAsync(factory, client, Raise(800));

        failed.IsSuccessStatusCode.Should().BeFalse();
        repeated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await repeated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("returnedToReview").GetBoolean().Should().BeTrue();
        _fragments[2].GetProperty("Things").GetArrayLength().Should().Be(0);
        _fragments[2].GetProperty("Retractions")[0].GetProperty("Target").GetGuid().Should().Be(Rejected);
    }

    [Fact]
    public async Task A_stated_value_is_removed_after_the_other_changes_are_written_and_a_failed_removal_is_completed_by_a_repeat()
    {
        var asked = new List<string>();
        var stated = new StudyChangeModel().Stating(Study, "townhomeLevels", 3);
        await using var factory = new IntakeWebApplicationFactory
        {
            HandlerCallback = request =>
            {
                if (request.Method == HttpMethod.Delete)
                {
                    asked.Add(request.RequestUri!.AbsolutePath);
                    return asked.Count(path => path != "fragment") == 1
                        ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : ModelStub.Json("{}");
                }
                if (!ModelStub.IsFragment(request)) return ModelStub.Json(stated.Answer());
                asked.Add("fragment");
                stated.Stating(Site, "population", 800);
                return ModelStub.Json("{}");
            },
        };
        using var client = factory.CreateClient();
        object[] changes = [new { thingId = Study, inputId = Levels, withdraw = true }, Raise(800)];

        var failed = await ChangeAsync(factory, client, changes);
        var repeated = await ChangeAsync(factory, client, changes);

        failed.IsSuccessStatusCode.Should().BeFalse();
        repeated.StatusCode.Should().Be(HttpStatusCode.OK);
        var removal = $"/api/things/{Study}/properties/townhomeLevels";
        asked.Should().Equal("fragment", removal, removal);
    }

    // The model's figure moves with the first write, so the second is judged on the room the first left.
    [Fact]
    public async Task Two_requests_at_once_on_one_study_are_judged_one_after_the_other()
    {
        var room = 40.0;
        await using var factory = Holding(
            () => new StudyChangeModel().Stating(UrbanLand, "mostSharePercent", room).Stating(FoodLand, "mostSharePercent", 30 + room),
            () =>
            {
                Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200)).GetAwaiter().GetResult();
                room = 30.0;
                return ModelStub.Json("{}");
            });
        using var client = factory.CreateClient();
        var ticket = await TicketFor(factory, client, ThisAddress);
        async Task<HttpStatusCode> Raised(Guid land, int share)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions/changes")
            {
                Content = JsonContent.Create(new
                {
                    submissionId = WillowBend.SubmissionId,
                    emailAddress = ThisAddress,
                    changes = new[] { new { thingId = land, inputId = Share, value = share } },
                }),
            };
            request.Headers.Add(SubmissionTicket.HeaderName, ticket);
            return (await client.SendAsync(request)).StatusCode;
        }

        var answers = await Task.WhenAll(Task.Run(() => Raised(UrbanLand, 40)), Task.Run(() => Raised(FoodLand, 70)));

        answers.Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.BadRequest]);
        _fragments.Should().ContainSingle();
    }

    [Fact]
    public async Task A_model_that_cannot_answer_is_unavailable_and_says_nothing_of_itself()
    {
        await using var factory = Holding(() => new StudyChangeModel().Unbound(vos.Service.Shared.Roles.LandIntakeRoles.AdjustableBy));
        using var client = factory.CreateClient();

        var response = await ChangeAsync(factory, client, Raise(800));

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("adjustableBy");
    }

    [Fact]
    public async Task What_the_model_refuses_is_answered_with_its_reason()
    {
        await using var factory = Holding(() => new(),
            () => new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("the rule allows one") });
        using var client = factory.CreateClient();

        var response = await ChangeAsync(factory, client, Raise(800));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RefusalReading.ReadAsync(response)).Code.Should().Be(RefusalCode.ModelRefused);
    }
}
