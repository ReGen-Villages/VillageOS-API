using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using vos.Service.Shared;
using Xunit;
using static vos.Service.Intake.Tests.StudyChangeModel;
using RefusalCode = vos.Service.Intake.Models.RefusalCode;

namespace vos.Service.Intake.Tests;

public class LayoutRequestTests : SignedInStudyTests
{
    private const string AskedForAt = "layoutAskedForAt";
    private static readonly string ThisAddress = BrokerSnapshot.AddressOn("Willow Bend");
    private static readonly DateTimeOffset ModelInstant = new(2031, 5, 4, 12, 0, 0, TimeSpan.Zero);

    private static async Task<HttpResponseMessage> AskAsSubmitterAsync(
        IntakeWebApplicationFactory factory, HttpClient client, string submissionId, string? ticketFor = null)
    {
        var address = ticketFor ?? ThisAddress;
        (await client.PostAsJsonAsync("/submissions/verification", new { emailAddress = address })).EnsureSuccessStatusCode();
        var exchanged = await client.PostAsJsonAsync("/submissions/ticket",
            new { emailAddress = address, code = factory.Mailer.CodeSentTo(address) });
        exchanged.EnsureSuccessStatusCode();
        var ticket = (await exchanged.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ticket").GetString()!;

        using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions/layout-request")
        {
            Content = JsonContent.Create(new { submissionId, emailAddress = ThisAddress }),
        };
        request.Headers.Add(SubmissionTicket.HeaderName, ticket);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> AskAsReviewerAsync(HttpClient client, string? token, Guid? site = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/sites/{site ?? Site}/layout-request");
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    private void OnlyTheRequestWasWritten(string bearer)
    {
        var written = Fragments.Should().ContainSingle().Subject;
        written.Bearer.Should().Be(bearer);
        var fragment = JsonSerializer.Deserialize<JsonElement>(written.Body);
        fragment.GetProperty("Relationships").GetArrayLength().Should().Be(0);
        fragment.GetProperty("Retractions").GetArrayLength().Should().Be(0);
        var study = fragment.GetProperty("Things").EnumerateArray().Should().ContainSingle().Subject;
        study.GetProperty("Id").GetGuid().Should().Be(Study);
        study.GetProperty("Name").GetString().Should().Be("Willow Bend Site Study");
        var property = study.GetProperty("Properties").EnumerateObject().Should().ContainSingle().Subject;
        property.Name.Should().Be(AskedForAt);
        property.Value.GetProperty("typeInfo").GetString().Should().Be("vos.DateTime");
        property.Value.GetProperty("value").GetDateTimeOffset().Should().Be(ModelInstant);
    }

    [Fact]
    public async Task A_submitters_request_dates_the_study_by_the_models_clock_and_leaves_a_decision_as_it_is()
    {
        await using var factory = Holding(() => new StudyChangeModel().Relate(Submission, "resolvedAs", Promoted));
        using var client = factory.CreateClient();
        factory.Services.GetRequiredService<ModelClock>().AnchorTo(ModelInstant, rate: 1);

        var response = await AskAsSubmitterAsync(factory, client, WillowBend.SubmissionId);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.GetValues(SubmissionTicket.HeaderName).Should().ContainSingle().Which.Should().NotBeEmpty();
        OnlyTheRequestWasWritten(bearer: ServiceToken);
    }

    [Theory]
    [InlineData("editor")]
    [InlineData("admin")]
    public async Task A_reviewers_request_is_written_under_the_persons_sign_in_and_leaves_a_decision_as_it_is(string role)
    {
        var person = AcceptedSignIn("ada", role);
        await using var factory = Holding(() => new StudyChangeModel().Relate(Submission, "resolvedAs", Promoted));
        using var client = factory.CreateClient();
        factory.Services.GetRequiredService<ModelClock>().AnchorTo(ModelInstant, rate: 1);

        var response = await AskAsReviewerAsync(client, person);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        OnlyTheRequestWasWritten(bearer: person);
    }

    [Fact]
    public async Task A_submitters_request_without_a_ticket_or_with_one_for_another_address_is_refused()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var without = await client.PostAsJsonAsync("/submissions/layout-request",
            new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress });
        var another = await AskAsSubmitterAsync(factory, client, WillowBend.SubmissionId, ticketFor: "someone@example.test");

        without.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        another.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await RefusalReading.ReadAsync(another)).Code.Should().Be(RefusalCode.AddressNotVerified);
        Fragments.Should().BeEmpty();
    }

    [Theory]
    [InlineData(BrokerSnapshot.OtherSubmissionId)]
    [InlineData("0c1d2e3f-0000-4000-8000-000000000000")]
    public async Task Another_submitters_reference_and_an_unknown_one_are_not_found(string submissionId)
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var response = await AskAsSubmitterAsync(factory, client, submissionId);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await RefusalReading.ReadAsync(response)).Code.Should().Be(RefusalCode.NotYourSubmission);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_site_whose_study_the_model_does_not_hold_gets_none_from_a_request()
    {
        await using var factory = Holding(() => new StudyChangeModel().Without(Study));
        using var client = factory.CreateClient();

        var response = await AskAsReviewerAsync(client, AcceptedSignIn("ada", "editor"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_site_no_submission_proposes_is_not_found()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var response = await AskAsReviewerAsync(client, AcceptedSignIn("ada", "editor"), site: Guid.NewGuid());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await RefusalReading.ReadAsync(response)).Code.Should().Be(RefusalCode.SiteNotSubmitted);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_viewer_may_not_ask_and_nobody_signed_in_is_asked_to_sign_in()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var viewer = await AskAsReviewerAsync(client, AcceptedSignIn("ada", "viewer"));
        var nobody = await AskAsReviewerAsync(client, token: null);

        viewer.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await RefusalReading.ReadAsync(viewer)).Code.Should().Be(RefusalCode.MayNotChange);
        nobody.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await RefusalReading.ReadAsync(nobody)).Code.Should().Be(RefusalCode.SignInRequired);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_request_the_model_refuses_is_answered_as_refused()
    {
        await using var factory = Holding(() => new(), written: () => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("no such property"),
        });
        using var client = factory.CreateClient();

        var response = await AskAsReviewerAsync(client, AcceptedSignIn("ada", "editor"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RefusalReading.ReadAsync(response)).Code.Should().Be(RefusalCode.ModelRefused);
    }

    [Theory]
    [InlineData("/submissions/layout-request", HttpStatusCode.Forbidden)]
    [InlineData("/sites/0c1d2e3f-0000-4000-8000-000000000000/layout-request", HttpStatusCode.Unauthorized)]
    public async Task It_counts_against_the_callers_budget(string route, HttpStatusCode refusedWith)
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var answers = new List<HttpStatusCode>();
        for (var attempt = 0; attempt <= RequestBudget.Fallback.RequestCount; attempt++)
            answers.Add((await client.PostAsJsonAsync(route, new { })).StatusCode);

        answers.SkipLast(1).Should().OnlyContain(status => status == refusedWith);
        answers[^1].Should().Be(HttpStatusCode.TooManyRequests);
    }
}
