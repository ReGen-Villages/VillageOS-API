using System.Net;
using System.Net.Http.Headers;
using FluentAssertions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using vos.Hypha.Registry;
using Xunit;
using static vos.Hypha.Tests.Intake.IntakeServiceUnderTest;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests.Intake;

public class ASubmissionIsSentThroughTheIntakeServiceTests
{
    private const string AnswersACallWithInputRequired = "2026-07-28";

    private const string Submissions = "POST /api/submissions";
    private const string CodeRequests = "POST /api/submissions/assisted";
    private const string Findings = "POST /api/submissions/findings";

    private readonly IntakeServiceUnderTest _intake = new();

    private static readonly Dictionary<string, object?> ByEmail = new() { ["email_address"] = EmailAddress };

    private static readonly Dictionary<string, object?> UnderTheHandle = new() { ["handle"] = Handle };

    private static readonly object[] Corners =
    [
        new { latitude = 47.20, longitude = 8.10 }, new { latitude = 47.20, longitude = 8.11 },
        new { latitude = 47.21, longitude = 8.11 }, new { latitude = 47.21, longitude = 8.10 },
    ];

    private static Dictionary<string, object?> TheForm(object? parcel = null, string? digest = null)
    {
        var form = new Dictionary<string, object?>
        {
            ["project"] = new { name = "Riverside" },
            ["contact"] = new { name = "Ana Ferreira", emailAddress = EmailAddress },
        };
        if (parcel is not null) form["parcel"] = parcel;

        var arguments = new Dictionary<string, object?> { ["handle"] = Handle, ["form"] = form };
        if (digest is not null) arguments[Confirmation.DigestParameter] = digest;
        return arguments;
    }

    private static Dictionary<string, object?> TheResult(string page = "lite", int? limit = null)
    {
        var arguments = new Dictionary<string, object?>
        {
            ["handle"] = Handle, ["reference"] = "r1", ["email_address"] = EmailAddress, ["page"] = page,
        };
        if (limit is not null) arguments["limit"] = limit;
        return arguments;
    }

    private static HttpResponseMessage Refused(HttpStatusCode status, string body, int? retryAfterSeconds = null)
    {
        var refused = Json(body, status);
        if (retryAfterSeconds is { } seconds) refused.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
        return refused;
    }

    [Theory]
    [InlineData("viewer")]
    [InlineData("editor")]
    [InlineData("admin")]
    public async Task Every_person_with_an_account_is_offered_the_five_tools(string role)
    {
        await using var server = await _intake.StartAsync(role);

        (await server.ListedToolNamesAsync()).Should().Contain(SubmissionTools);
    }

    [Fact]
    public async Task Without_the_intake_services_address_none_is_offered_and_a_call_is_refused()
    {
        await using var server = await _intake.StartAsync("admin", intakeUrl: null);

        (await server.ListedToolNamesAsync()).Should().NotIntersectWith(SubmissionTools);
        TextOf(await server.Client.CallToolAsync(DescribeTheForm)).Should().Be(ToolListing.NotAvailable);
    }

    [Fact]
    public async Task The_form_is_described_with_its_fields_and_the_words_they_take_and_without_what_only_a_page_draws()
    {
        await using var server = await _intake.StartAsync();

        var answer = AnswerIn(await server.Client.CallToolAsync(DescribeTheForm));

        answer.GetProperty("fields")[0].GetProperty("field").GetString().Should().Be("project.name");
        answer.GetProperty("allocationCategories")[0].GetProperty("name").GetString().Should().Be("Orchard");
        answer.GetProperty("mostSitesStudiedTogether").GetInt32().Should().Be(5);
        answer.TryGetProperty("basemapSources", out _).Should().BeFalse();
    }

    [Fact]
    public async Task The_forms_description_is_kept_so_the_budget_everyone_shares_is_not_spent_on_it()
    {
        await using var server = await _intake.StartAsync();

        await server.Client.CallToolAsync(DescribeTheForm);
        await server.Client.CallToolAsync(DescribeTheForm);

        _intake.Count("GET /api/submissions/form-description").Should().Be(1);
        _intake.Count("GET /api/submissions/form").Should().Be(1);
    }

    [Fact]
    public async Task Asking_for_a_code_answers_the_handle_and_the_page_at_the_intake_services_own_address()
    {
        await using var server = await _intake.StartAsync();

        var answer = AnswerIn(await server.Client.CallToolAsync(AskForACode, ByEmail));

        answer.GetProperty("handle").GetString().Should().Be(Handle);
        answer.GetProperty("page").GetString().Should().Be($"{Address}/submissions/assisted/{Link}");
        answer.GetProperty("validForSeconds").GetInt32().Should().Be(1800);
        _intake.Requests.Should().ContainSingle().Which.Body.Should().Contain(EmailAddress);
    }

    [Theory]
    [InlineData("accept")]
    [InlineData("decline")]
    public async Task A_chat_application_that_opens_links_is_sent_the_page_once_and_only_one_code_is_mailed(string personAnswered)
    {
        var opened = new List<ElicitRequestParams>();
        await using var server = await _intake.StartAsync(chatApplication: new McpClientOptions
        {
            ProtocolVersion = AnswersACallWithInputRequired,
            Capabilities = new ClientCapabilities { Elicitation = new ElicitationCapability { Url = new UrlElicitationCapability() } },
            Handlers = new McpClientHandlers
            {
                ElicitationHandler = (asked, _) =>
                {
                    opened.Add(asked!);
                    return ValueTask.FromResult(new ElicitResult { Action = personAnswered });
                },
            },
        });

        var answer = AnswerIn(await server.Client.CallToolAsync(AskForACode, ByEmail));

        var sent = opened.Should().ContainSingle().Subject;
        sent.Mode.Should().Be("url");
        sent.Url.Should().Be($"{Address}/submissions/assisted/{Link}");
        sent.Message.Should().NotContain(Link);
        answer.GetProperty("handle").GetString().Should().Be(Handle);
        answer.GetProperty("page").GetString().Should().EndWith(Link);
        _intake.Count(CodeRequests).Should().Be(1);
    }

    [Fact]
    public async Task When_no_more_codes_may_be_asked_for_the_person_is_told_how_long_to_wait_and_where_the_public_form_is()
    {
        _intake.Instead = route => route == CodeRequests
            ? Refused(HttpStatusCode.TooManyRequests, """{"code":"tooManyRequests","error":"Too many requests."}""", retryAfterSeconds: 420)
            : null;
        await using var server = await _intake.StartAsync();

        var refused = await server.Client.CallToolAsync(AskForACode, ByEmail);

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("Too many requests.").And.Contain("420 seconds").And.Contain(PublicForm);
    }

    [Fact]
    public async Task The_state_is_read_under_the_handle_with_each_site_the_person_ticked()
    {
        _intake.Sites = [Site("north field", 84.2, 4)];
        await using var server = await _intake.StartAsync();

        var answer = AnswerIn(await server.Client.CallToolAsync(ReadTheState, UnderTheHandle));

        answer.GetProperty("state").GetString().Should().Be("verified");
        answer.GetProperty("sites")[0].GetProperty("name").GetString().Should().Be("north field");
        _intake.Requests.Should().ContainSingle().Which.Handle.Should().Be(Handle);
    }

    [Fact]
    public async Task Sending_shows_each_sites_area_and_corners_first_and_sends_only_on_the_digest()
    {
        _intake.Sites = [Site("north field", 84.25, 4), Site("south field", 12, 7, part: 2)];
        await using var server = await _intake.StartAsync();

        var shown = AnswerIn(await server.Client.CallToolAsync(SendTheForm, TheForm()));

        shown.GetProperty("sent").GetBoolean().Should().BeFalse();
        shown.GetProperty("refusal").GetString().Should()
            .Contain("\"north field\"").And.Contain("84.25 hectares").And.Contain("4 corners")
            .And.Contain("\"south field\", part 2").And.Contain("12 hectares").And.Contain("7 corners")
            .And.Contain("Riverside").And.Contain(EmailAddress);
        _intake.Count(Submissions).Should().Be(0);

        var sent = AnswerIn(await server.Client.CallToolAsync(
            SendTheForm, TheForm(digest: shown.GetProperty("digest").GetString())));

        sent.GetProperty("sent").GetBoolean().Should().BeTrue();
        var posted = _intake.Requests.Single(asked => asked.Route == Submissions);
        posted.Handle.Should().Be(Handle);
        posted.Body.Should().Contain("Riverside");
    }

    [Fact]
    public async Task A_boundary_given_in_the_form_is_measured_as_the_model_measures_it()
    {
        await using var server = await _intake.StartAsync();

        var shown = AnswerIn(await server.Client.CallToolAsync(SendTheForm, TheForm(new { boundary = Corners })));

        shown.GetProperty("refusal").GetString().Should().Contain(" 84 hectares").And.Contain("4 corners");
    }

    [Fact]
    public async Task A_boundary_that_ends_where_it_starts_counts_that_corner_once()
    {
        await using var server = await _intake.StartAsync();

        var shown = AnswerIn(await server.Client.CallToolAsync(
            SendTheForm, TheForm(new { boundary = (object[])[.. Corners, Corners[0]] })));

        shown.GetProperty("refusal").GetString().Should().Contain(" 84 hectares").And.Contain("4 corners");
    }

    [Fact]
    public async Task Of_two_boundaries_in_one_parcel_the_last_is_measured_because_the_intake_service_reads_that_one()
    {
        await using var server = await _intake.StartAsync();

        var shown = AnswerIn(await server.Client.CallToolAsync(
            SendTheForm, TheForm(new Dictionary<string, object> { ["Boundary"] = Corners[..3], ["boundary"] = Corners })));

        shown.GetProperty("refusal").GetString().Should().Contain("4 corners");
    }

    public static TheoryData<object?> NotACorner => new() { null, new { latitude = 47.20 }, new { latitude = "north", longitude = 8.10 } };

    [Theory]
    [MemberData(nameof(NotACorner))]
    public async Task A_corner_without_both_its_figures_is_refused_before_the_person_is_shown_an_area(object? corner)
    {
        await using var server = await _intake.StartAsync();

        var refused = await server.Client.CallToolAsync(
            SendTheForm, TheForm(new { boundary = (object?[])[.. Corners, corner] }));

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("needs a latitude and a longitude");
    }

    [Fact]
    public async Task A_site_the_file_does_not_name_is_shown_in_words_and_a_name_in_the_letters_it_was_written_in()
    {
        _intake.Sites = [Site(null, 84, 4), Site("Åsgård", 12, 7)];
        await using var server = await _intake.StartAsync();

        var shown = AnswerIn(await server.Client.CallToolAsync(SendTheForm, TheForm()));

        shown.GetProperty("refusal").GetString().Should()
            .Contain("a site the file does not name: 84 hectares").And.Contain("\"Åsgård\": 12 hectares");
    }

    [Fact]
    public async Task A_boundary_that_changed_since_the_person_saw_it_is_shown_again()
    {
        await using var server = await _intake.StartAsync();
        var shown = AnswerIn(await server.Client.CallToolAsync(SendTheForm, TheForm(new { boundary = Corners })));
        object[] reversed = [.. Corners.Reverse()];

        var again = AnswerIn(await server.Client.CallToolAsync(
            SendTheForm, TheForm(new { boundary = reversed }, shown.GetProperty("digest").GetString())));

        again.GetProperty("sent").GetBoolean().Should().BeFalse();
        _intake.Count(Submissions).Should().Be(0);
    }

    [Theory]
    [InlineData("waiting", "has not typed the code")]
    [InlineData("ended", "Ask for a new code")]
    public async Task Nothing_is_shown_or_sent_before_the_code_is_typed_or_after_the_end(string state, string said)
    {
        _intake.State = state;
        await using var server = await _intake.StartAsync();

        var refused = await server.Client.CallToolAsync(SendTheForm, TheForm(new { boundary = Corners }));

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain(said);
        _intake.Count(Submissions).Should().Be(0);
    }

    [Fact]
    public async Task A_form_with_no_boundary_and_no_site_ticked_is_refused_before_the_person_is_asked()
    {
        await using var server = await _intake.StartAsync();

        var refused = await server.Client.CallToolAsync(SendTheForm, TheForm());

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("no boundary");
    }

    [Fact]
    public async Task A_sending_that_stopped_part_way_says_why_and_how_many_of_how_many_were_sent()
    {
        _intake.Sites = [Site("north field", 84, 4), Site("south field", 12, 7)];
        _intake.Instead = route => route == Submissions
            ? Refused(HttpStatusCode.TooManyRequests,
                """{"code":"tooManyRequests","error":"Too many submissions. Try again in 60 seconds.","submissions":[{"reference":"r1","sent":true},{"reference":"r2","sent":false}]}""")
            : null;
        await using var server = await _intake.StartAsync();
        var digest = AnswerIn(await server.Client.CallToolAsync(SendTheForm, TheForm())).GetProperty("digest").GetString();

        var stopped = AnswerIn(await server.Client.CallToolAsync(SendTheForm, TheForm(digest: digest)));

        stopped.GetProperty("sent").GetBoolean().Should().BeFalse();
        stopped.GetProperty("refusal").GetString().Should().Contain("1 of 2").And.Contain("Try again in 60 seconds");
        stopped.GetProperty("submissions").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task The_assistant_is_given_the_reason_a_file_was_not_kept_and_is_asked_to_tell_the_person()
    {
        const string reason = "The file was not kept: the model declares no place for one.";
        _intake.Sites = [Site("north field", 84, 4)];
        _intake.Instead = route => route == Submissions
            ? Json($$"""{"submissions":[{"reference":"r1","sent":true,"fileNotKept":"{{reason}}"}]}""")
            : null;
        await using var server = await _intake.StartAsync();
        var digest = AnswerIn(await server.Client.CallToolAsync(SendTheForm, TheForm())).GetProperty("digest").GetString();

        var sent = AnswerIn(await server.Client.CallToolAsync(SendTheForm, TheForm(digest: digest)));

        sent.GetProperty("submissions")[0].GetProperty("fileNotKept").GetString().Should().Be(reason);
        (await server.Client.ListToolsAsync()).Single(tool => tool.Name == SendTheForm).Description
            .Should().Contain("fileNotKept").And.Contain("tell the person");
    }

    [Fact]
    public async Task A_site_already_sent_is_not_shown_as_one_to_send()
    {
        _intake.Sites = [Site("north field", 84, 4, sent: true), Site("south field", 12, 7)];
        await using var server = await _intake.StartAsync();

        var shown = AnswerIn(await server.Client.CallToolAsync(SendTheForm, TheForm()));

        shown.GetProperty("refusal").GetString().Should().Contain("south field").And.NotContain("north field");
    }

    [Fact]
    public async Task When_every_ticked_site_was_sent_already_nothing_is_sent_again()
    {
        _intake.Sites = [Site("north field", 84, 4, sent: true)];
        await using var server = await _intake.StartAsync();

        var refused = await server.Client.CallToolAsync(SendTheForm, TheForm());

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("sent already");
        _intake.Count(Submissions).Should().Be(0);
    }

    [Fact]
    public async Task A_boundary_is_not_sent_when_the_model_measures_land_in_a_way_the_server_does_not_know()
    {
        _intake.Instead = route => route == "GET /api/submissions/form"
            ? Json("""
                {
                  "allocationCategories": [], "hazardTypes": [], "hazardLevels": [], "boundarySources": [], "defaultProgramme": [],
                  "areaMethod": "aMethodDeclaredLater", "mostSitesStudiedTogether": 5
                }
                """)
            : null;
        await using var server = await _intake.StartAsync();

        var refused = await server.Client.CallToolAsync(SendTheForm, TheForm(new { boundary = Corners }));

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("the area cannot be shown").And.Contain("Nothing was sent");
        _intake.Count(Submissions).Should().Be(0);
    }

    [Fact]
    public async Task An_answer_to_a_sending_that_the_intake_service_did_not_write_is_told_as_a_refusal_with_its_status()
    {
        _intake.Sites = [Site("north field", 84, 4)];
        _intake.Instead = route => route == Submissions
            ? new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("<html>Bad gateway</html>") }
            : null;
        await using var server = await _intake.StartAsync();
        var digest = AnswerIn(await server.Client.CallToolAsync(SendTheForm, TheForm())).GetProperty("digest").GetString();

        var refused = await server.Client.CallToolAsync(SendTheForm, TheForm(digest: digest));

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("refused with status 502").And.NotContain("html");
    }

    [Theory]
    [InlineData("lite", "5bf9dc23-f819-5480-9cc4-b57cec64540c")]
    [InlineData("pro", "f7976253-aff8-5f8e-b5cf-dd822312c2ee")]
    public async Task The_result_is_read_for_the_page_asked_without_how_the_page_is_laid_out(string page, string role)
    {
        await using var server = await _intake.StartAsync();

        var answer = AnswerIn(await server.Client.CallToolAsync(ReadTheResult, TheResult(page)));

        answer.GetProperty("things").GetArrayLength().Should().Be(2);
        answer.GetProperty("awaitsDiscovery").GetBoolean().Should().BeTrue();
        answer.TryGetProperty("specification", out _).Should().BeFalse();
        var asked = _intake.Requests.Single(request => request.Route == Findings);
        asked.Handle.Should().Be(Handle);
        asked.Body.Should().Contain(role).And.Contain("\"r1\"").And.Contain(EmailAddress);
    }

    [Fact]
    public async Task A_result_of_more_Things_than_the_limit_says_how_many_there_are()
    {
        await using var server = await _intake.StartAsync();

        var answer = AnswerIn(await server.Client.CallToolAsync(ReadTheResult, TheResult(limit: 1)));

        answer.GetProperty("things").GetArrayLength().Should().Be(1);
        answer.GetProperty("thingsInAll").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task A_page_that_is_neither_lite_nor_pro_is_refused_before_the_service_is_asked()
    {
        await using var server = await _intake.StartAsync();

        var refused = await server.Client.CallToolAsync(ReadTheResult, TheResult("everything"));

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("lite").And.Contain("pro");
        _intake.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task No_request_carries_a_credential_of_the_platforms()
    {
        await using var server = await _intake.StartAsync();

        await server.Client.CallToolAsync(DescribeTheForm);
        await server.Client.CallToolAsync(AskForACode, ByEmail);
        await server.Client.CallToolAsync(ReadTheState, UnderTheHandle);
        await server.Client.CallToolAsync(SendTheForm, TheForm(new { boundary = Corners }));
        await server.Client.CallToolAsync(ReadTheResult, TheResult());

        _intake.Requests.Should().HaveCountGreaterThan(4).And.OnlyContain(asked => !asked.CarriesACredential);
    }

    [Fact]
    public async Task A_service_that_does_not_answer_is_named_in_words()
    {
        _intake.Instead = _ => throw new HttpRequestException("connection refused at 10.0.0.7");
        await using var server = await _intake.StartAsync();

        var failed = await server.Client.CallToolAsync(DescribeTheForm);

        failed.IsError.Should().BeTrue();
        TextOf(failed).Should().Contain("The intake service did not answer").And.NotContain("10.0.0.7");
    }
}
