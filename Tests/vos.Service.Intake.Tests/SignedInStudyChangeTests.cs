using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Shared.Roles;
using vos.Tests.Shared;
using Xunit;
using static vos.Service.Intake.Tests.StudyChangeModel;
using RefusalCode = vos.Service.Intake.Models.RefusalCode;

namespace vos.Service.Intake.Tests;

public class SignedInStudyChangeTests
{
    private static readonly Guid ServedModel = new("5b0f6b52-0c0e-4a7e-9a51-0f6f1f0e7a11");
    private static readonly Guid AnotherModel = new("c2a4a7a5-6f7d-4b1c-8a39-6f1f7c0d2b22");
    private static readonly DateTimeOffset Expiry = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly string ServiceToken = TestTokens.For(ServedModel, Expiry);

    private sealed record Asked(HttpMethod Method, string Path, string? Bearer, string Body);

    private readonly List<Asked> _asked = [];
    private readonly HashSet<string> _accepted = [];

    private static string SignIn(string name, string role, Guid? model = null, string kind = "user") =>
        TestTokens.Jwt(new Dictionary<string, object>
        {
            [ClaimTypes.Name] = name,
            [ClaimTypes.Role] = role,
            ["vos:token_type"] = kind,
            ["vos:model_id"] = (model ?? ServedModel).ToString(),
            ["exp"] = Expiry.ToUnixTimeSeconds(),
        });

    private string AcceptedSignIn(string name, string role, Guid? model = null, string kind = "user")
    {
        var token = SignIn(name, role, model, kind);
        _accepted.Add(token);
        return token;
    }

    private IntakeWebApplicationFactory Holding(Func<StudyChangeModel> model, HttpStatusCode? platformFails = null) => new()
    {
        Token = ServiceToken,
        HandlerCallback = request =>
        {
            var bearer = request.Headers.Authorization?.Parameter;
            var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "";
            lock (_asked) _asked.Add(new Asked(request.Method, request.RequestUri!.AbsolutePath, bearer, body));

            if (request.RequestUri!.AbsolutePath == "/api/models")
                return platformFails is { } failure ? new HttpResponseMessage(failure)
                    : bearer is not null && _accepted.Contains(bearer)
                        ? ModelStub.Json(JsonSerializer.Serialize(new[]
                        {
                            new { Id = ServedModel, Name = "Willow Bend" }, new { Id = AnotherModel, Name = "Alder Rise" },
                        }))
                        : new HttpResponseMessage(HttpStatusCode.Unauthorized);
            return ModelStub.IsFragment(request) ? ModelStub.Json("{}") : ModelStub.Json(model().Answer());
        },
    };

    private List<Asked> Fragments => _asked.Where(asked => asked.Path == "/api/model/fragment").ToList();

    private static async Task<HttpResponseMessage> ChangeAsync(
        HttpClient client, string? token, Guid? site = null, int population = 800, string prefix = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{prefix}/sites/{site ?? Site}/changes")
        {
            Content = JsonContent.Create(new { changes = new[] { new { thingId = Site, inputId = Population, value = population } } }),
        };
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    [Theory]
    [InlineData("editor")]
    [InlineData("admin")]
    public async Task A_change_is_written_under_the_persons_sign_in_as_the_reviewing_sides(string role)
    {
        var person = AcceptedSignIn("ada", role);
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var response = await ChangeAsync(client, person);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("returnedToReview").GetBoolean().Should().BeFalse();
        var written = Fragments.Should().ContainSingle().Subject;
        written.Bearer.Should().Be(person);
        JsonSerializer.Deserialize<JsonElement>(written.Body).GetProperty("Relationships").EnumerateArray()
            .Should().ContainSingle().Which.GetProperty("Target").GetGuid().Should().Be(ReviewingSide);
    }

    [Theory]
    [InlineData("/intake", "/intake", HttpStatusCode.OK)]
    [InlineData("/intake", "", HttpStatusCode.OK)]
    [InlineData(null, "/intake", HttpStatusCode.NotFound)]
    public async Task A_change_is_taken_under_a_path_prefix_only_where_the_service_is_started_with_it(
        string? startedWith, string sentTo, HttpStatusCode answered)
    {
        await using var factory = Holding(() => new());
        factory.PathPrefix = startedWith;
        using var client = factory.CreateClient();

        var response = await ChangeAsync(client, AcceptedSignIn("ada", "editor"), prefix: sentTo);

        response.StatusCode.Should().Be(answered);
    }

    [Fact]
    public async Task What_every_request_shares_is_read_under_the_services_own_key()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        (await ChangeAsync(client, AcceptedSignIn("ada", "editor"))).EnsureSuccessStatusCode();

        _asked.Where(asked => asked.Path == "/api/snapshots" && asked.Body.Contains(LandIntakeRoles.AdjustableBy.Id.ToString()))
            .Should().ContainSingle().Which.Bearer.Should().Be(ServiceToken);
    }

    [Fact]
    public async Task A_decided_submission_returns_to_review()
    {
        await using var factory = Holding(() => new StudyChangeModel().Relate(Submission, "resolvedAs", Promoted));
        using var client = factory.CreateClient();

        var response = await ChangeAsync(client, AcceptedSignIn("ada", "editor"));

        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("returnedToReview").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task A_change_outside_the_bounds_is_refused_with_its_reason()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var response = await ChangeAsync(client, AcceptedSignIn("ada", "editor"), population: 0);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var (code, values) = await RefusalReading.ReadAsync(response);
        code.Should().Be(RefusalCode.ChangesRefused);
        values.GetProperty("changes")[0].GetProperty("code").GetString().Should().Be(RefusalCode.ChangeOutOfRange);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_viewer_and_a_sign_in_for_another_model_may_not_change_a_study()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        foreach (var token in new[] { AcceptedSignIn("ada", "viewer"), AcceptedSignIn("ada", "editor", AnotherModel) })
        {
            var response = await ChangeAsync(client, token);

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await RefusalReading.ReadAsync(response)).Code.Should().Be(RefusalCode.MayNotChange);
        }
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task No_sign_in_one_the_platform_refuses_and_one_that_is_no_persons_are_asked_to_sign_in()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        foreach (var token in new[]
                 {
                     null, SignIn("ada", "editor"), AcceptedSignIn("ada", "editor", kind: "service"), AcceptedSignIn("ada", "editor", kind: "api_key"),
                 })
        {
            var response = await ChangeAsync(client, token);

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await RefusalReading.ReadAsync(response)).Code.Should().Be(RefusalCode.SignInRequired);
        }
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_platform_that_cannot_answer_is_unavailable()
    {
        await using var factory = Holding(() => new(), HttpStatusCode.ServiceUnavailable);
        using var client = factory.CreateClient();

        (await ChangeAsync(client, SignIn("ada", "editor"))).StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task A_site_no_submission_proposes_is_not_found()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var response = await ChangeAsync(client, AcceptedSignIn("ada", "editor"), site: Guid.NewGuid());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await RefusalReading.ReadAsync(response)).Code.Should().Be(RefusalCode.SiteNotSubmitted);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_made_up_name_in_a_refused_sign_in_gets_no_budget_of_its_own()
    {
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();

        var answers = new List<HttpStatusCode>();
        for (var attempt = 0; attempt <= RequestBudget.Fallback.RequestCount; attempt++)
            answers.Add((await ChangeAsync(client, SignIn($"made-up-{attempt}", "editor"))).StatusCode);

        answers.SkipLast(1).Should().OnlyContain(status => status == HttpStatusCode.Unauthorized);
        answers[^1].Should().Be(HttpStatusCode.TooManyRequests);
    }

    // A sign-in's first request counts against the source address, because the platform has not accepted it yet.
    [Fact]
    public async Task An_accepted_sign_in_is_counted_by_its_account()
    {
        var (ada, ben) = (AcceptedSignIn("ada", "editor"), AcceptedSignIn("ben", "editor"));
        await using var factory = Holding(() => new());
        using var client = factory.CreateClient();
        (await ChangeAsync(client, ada)).EnsureSuccessStatusCode();
        (await ChangeAsync(client, ben)).EnsureSuccessStatusCode();

        var answers = new List<HttpStatusCode>();
        for (var attempt = 0; attempt <= RequestBudget.Fallback.RequestCount; attempt++)
            answers.Add((await ChangeAsync(client, ada)).StatusCode);

        answers.SkipLast(1).Should().OnlyContain(status => status == HttpStatusCode.OK);
        answers[^1].Should().Be(HttpStatusCode.TooManyRequests);
        (await ChangeAsync(client, ben)).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
