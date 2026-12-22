using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Shared.Roles;
using Xunit;

namespace vos.Service.Intake.Tests;

public class StudyStepsEndpointTests
{
    private const string TicketHeader = "X-Submission-Ticket";

    private static readonly string ThisAddress = BrokerSnapshot.AddressOn("Willow Bend");
    private static readonly string OtherAddress = BrokerSnapshot.AddressOn("Alder Rise");
    private static readonly Guid ThisStudy = BrokerSnapshot.StudyOf(WillowBend.SubmissionId);
    private static readonly Guid OtherStudy = BrokerSnapshot.StudyOf(BrokerSnapshot.OtherSubmissionId);

    private static readonly Guid StartsWith = new("9440cb9b-9149-5b15-94a1-6ba2cf0e5b53");
    private static readonly Guid Shows = new("9097f1a9-e525-5d93-bdf0-133913bbe379");
    private static readonly Guid FollowedBy = new("d4c8ec53-bd92-5449-8738-4ce10da8d684");
    private static readonly Guid OpensWhen = new("78e1acc2-a72c-5a26-9ff5-0f1eca9a8f93");
    private static readonly Guid SiteBorderKnown = new("bb708ce6-cc33-5933-bd99-de87afa412d9");
    private static readonly Guid LocationPage = new("cf5412e6-90f7-5378-8fa2-554d3c3d5852");

    private static readonly Guid ProEdition = new("66c946c9-4ffc-5d80-8fbe-3f67ce91298c");
    private static readonly Guid ProLocation = new("e15b143f-1ba5-5e4b-8105-87d61c0c7d47");
    private static readonly Guid ProData = new("fa4fb4e3-ac4e-5cc5-9557-abbfa40fdd80");
    private static readonly Guid ProVillage = new("1b6a2a20-0913-5208-87f0-910d630725bf");
    private static readonly Guid ProLayout = new("82810bc0-53bf-5765-b458-6e8c1ff53d7c");
    private static readonly Guid ProTimeline = new("593515a0-861f-5ecd-bc9d-2216a3fd9e03");

    private static readonly Guid LiteEdition = new("b6722f7a-22cd-5026-a85a-352d4a3062b8");
    private static readonly Guid LiteLocation = new("88262979-0165-5061-b028-ed7d1a09f2c9");
    private static readonly Guid LiteData = new("8913e43d-92ba-573b-b8c6-9f1925107d10");
    private static readonly Guid LiteVillageLayout = new("71afec3d-c79d-5f83-99ae-c047c984eccf");
    private static readonly Guid LiteTimeline = new("0b903b75-3825-538d-a6fc-6328b506b62e");

    private static Dictionary<string, object> Worded(string english, string dutch) => new()
    {
        ["wording"] = new
        {
            typeInfo = "vos.String",
            value = JsonSerializer.Serialize(new Dictionary<string, string> { ["en"] = english, ["nl"] = dutch }),
        },
    };

    // The chain as the land-intake template writes it, its links added out of order so an answer in order
    // can only come from following them.
    private static BrokerSnapshot WithBothEditions() =>
        BrokerSnapshot.WithTwoSubmissions()
            .Thing(StartsWith, "startsWith")
            .Thing(Shows, "shows")
            .Thing(FollowedBy, "followedBy")
            .Thing(OpensWhen, "opensWhen")
            .Thing(SiteBorderKnown, "SiteBorderKnown")
            .Thing(LocationPage, "Location page", properties: Worded("Location", "Locatie"))
            .Bound(LandIntakeRoles.SubmitterLocationPage, LocationPage)
            .Thing(ProEdition, "Pro study edition", properties: Worded("Pro", "Pro"))
            .Thing(ProLocation, "Pro Location step", properties: Worded("Location", "Locatie"))
            .Thing(ProData, "Pro Data step", properties: Worded("Data", "Gegevens"))
            .Thing(ProVillage, "Pro Village step", properties: Worded("Village", "Dorp"))
            .Thing(ProLayout, "Pro Layout step", properties: Worded("Layout", "Indeling"))
            .Thing(ProTimeline, "Pro Timeline step", properties: Worded("Timeline", "Tijdlijn"))
            .Bound(LandIntakeRoles.SubmitterProStudyEdition, ProEdition)
            .Relate(ProLayout, FollowedBy, ProTimeline)
            .Relate(ProData, FollowedBy, ProVillage)
            .Relate(ProEdition, StartsWith, ProLocation)
            .Relate(ProVillage, FollowedBy, ProLayout)
            .Relate(ProLocation, FollowedBy, ProData)
            .Relate(ProLocation, Shows, LocationPage)
            .Relate(ProData, Shows, BrokerSnapshot.ProPage)
            .Relate(ProData, OpensWhen, SiteBorderKnown)
            .Thing(LiteEdition, "Lite study edition", properties: Worded("Lite", "Lite"))
            .Thing(LiteLocation, "Lite Location step", properties: Worded("Location", "Locatie"))
            .Thing(LiteData, "Lite Data step", properties: Worded("Data", "Gegevens"))
            .Thing(LiteVillageLayout, "Lite VillageLayout step", properties: Worded("Village and layout", "Dorp en indeling"))
            .Thing(LiteTimeline, "Lite Timeline step", properties: Worded("Timeline", "Tijdlijn"))
            .Bound(LandIntakeRoles.SubmitterLiteStudyEdition, LiteEdition)
            .Relate(LiteVillageLayout, FollowedBy, LiteTimeline)
            .Relate(LiteEdition, StartsWith, LiteLocation)
            .Relate(LiteData, FollowedBy, LiteVillageLayout)
            .Relate(LiteLocation, FollowedBy, LiteData)
            .Relate(LiteLocation, Shows, LocationPage)
            .Relate(LiteData, Shows, BrokerSnapshot.LitePage)
            .Relate(LiteData, OpensWhen, SiteBorderKnown);

    private static IntakeWebApplicationFactory Holding(BrokerSnapshot model) => new()
    {
        HandlerCallback = request => ModelStub.IsDeclarationRead(request)
            ? ModelStub.Json(model.Opened())
            : new HttpResponseMessage(HttpStatusCode.OK),
    };

    private static async Task<string> TicketFor(
        IntakeWebApplicationFactory factory, HttpClient client, string emailAddress)
    {
        (await client.PostAsJsonAsync("/submissions/verification", new { emailAddress }))
            .EnsureSuccessStatusCode();
        var exchanged = await client.PostAsJsonAsync(
            "/submissions/ticket",
            new { emailAddress, code = factory.Mailer.CodeSentTo(emailAddress) });
        exchanged.EnsureSuccessStatusCode();
        return (await exchanged.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ticket").GetString()!;
    }

    private static async Task<HttpResponseMessage> AskAsync(
        BrokerSnapshot model, object asked, string ticketAddress, bool presentTicket = true)
    {
        await using var factory = Holding(model);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions/study-steps")
        {
            Content = JsonContent.Create(asked),
        };
        if (presentTicket) request.Headers.Add(TicketHeader, await TicketFor(factory, client, ticketAddress));
        var response = await client.SendAsync(request);
        await response.Content.LoadIntoBufferAsync();
        return response;
    }

    private static async Task<JsonElement> StepsAsync(BrokerSnapshot model, Role edition, string? submissionId)
    {
        var response = await AskAsync(
            model, new { edition = edition.Id, emailAddress = ThisAddress, submissionId }, ThisAddress);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("steps");
    }

    private static async Task<bool[]> OpensAsync(BrokerSnapshot model, string? submissionId = WillowBend.SubmissionId) =>
        [.. (await StepsAsync(model, LandIntakeRoles.SubmitterProStudyEdition, submissionId))
            .EnumerateArray().Select(step => step.GetProperty("opens").GetBoolean())];

    private static string English(JsonElement worded) => worded.GetProperty("wording").GetProperty("en").GetString()!;

    [Fact]
    public async Task The_pro_edition_answers_its_steps_in_the_order_its_chain_gives() =>
        (await StepsAsync(WithBothEditions(), LandIntakeRoles.SubmitterProStudyEdition, WillowBend.SubmissionId))
            .EnumerateArray().Select(English)
            .Should().Equal("Location", "Data", "Village", "Layout", "Timeline");

    [Fact]
    public async Task The_lite_edition_answers_its_steps_in_the_order_its_chain_gives() =>
        (await StepsAsync(WithBothEditions(), LandIntakeRoles.SubmitterLiteStudyEdition, WillowBend.SubmissionId))
            .EnumerateArray().Select(English)
            .Should().Equal("Location", "Data", "Village and layout", "Timeline");

    [Fact]
    public async Task Each_step_answers_the_role_of_the_page_it_shows_and_none_where_it_shows_no_page() =>
        (await StepsAsync(WithBothEditions(), LandIntakeRoles.SubmitterProStudyEdition, WillowBend.SubmissionId))
            .EnumerateArray()
            .Select(step => step.GetProperty("pageRole") is { ValueKind: JsonValueKind.String } role ? role.GetString() : null)
            .Should().Equal(
                LandIntakeRoles.SubmitterLocationPage.Id.ToString(), LandIntakeRoles.SubmitterProDataPage.Id.ToString(),
                null, null, null);

    [Fact]
    public async Task Each_step_and_the_edition_answer_their_wording_in_every_page_language()
    {
        var response = await AskAsync(
            WithBothEditions(),
            new { edition = LandIntakeRoles.SubmitterProStudyEdition.Id, emailAddress = ThisAddress, submissionId = WillowBend.SubmissionId },
            ThisAddress);
        var answered = await response.Content.ReadFromJsonAsync<JsonElement>();

        answered.GetProperty("wording").GetProperty("en").GetString().Should().Be("Pro");
        answered.GetProperty("steps")[1].GetProperty("wording").GetProperty("nl").GetString().Should().Be("Gegevens");
    }

    [Fact]
    public async Task Every_step_opens_once_the_study_holds_the_range_the_data_step_opens_when() =>
        (await OpensAsync(WithBothEditions().InState(ThisStudy, "SiteBorderKnown")))
            .Should().Equal(true, true, true, true, true);

    [Fact]
    public async Task A_closed_step_closes_every_step_after_it_gated_or_not() =>
        (await OpensAsync(WithBothEditions()))
            .Should().Equal(true, false, false, false, false);

    [Fact]
    public async Task A_study_holding_only_another_state_opens_nothing_after_the_first_step() =>
        (await OpensAsync(WithBothEditions().InState(ThisStudy, "EveryReadAnswered")))
            .Should().Equal(true, false, false, false, false);

    [Fact]
    public async Task Another_submitters_study_holding_the_range_opens_nothing_for_this_one() =>
        (await OpensAsync(WithBothEditions().InState(OtherStudy, "SiteBorderKnown")))
            .Should().Equal(true, false, false, false, false);

    [Fact]
    public async Task Without_a_confirmed_submission_every_step_after_the_first_is_closed() =>
        (await OpensAsync(WithBothEditions().InState(ThisStudy, "SiteBorderKnown"), submissionId: null))
            .Should().Equal(true, false, false, false, false);

    [Fact]
    public async Task A_live_ticket_is_renewed_on_each_answer()
    {
        var response = await AskAsync(
            WithBothEditions(),
            new { edition = LandIntakeRoles.SubmitterProStudyEdition.Id, emailAddress = ThisAddress, submissionId = WillowBend.SubmissionId },
            ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.Contains(TicketHeader).Should().BeTrue();
    }

    [Fact]
    public async Task A_request_carrying_no_ticket_is_refused() =>
        (await AskAsync(
            WithBothEditions(),
            new { edition = LandIntakeRoles.SubmitterProStudyEdition.Id, emailAddress = ThisAddress },
            ThisAddress, presentTicket: false))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

    [Fact]
    public async Task A_ticket_issued_against_another_address_is_refused() =>
        (await AskAsync(
            WithBothEditions(),
            new { edition = LandIntakeRoles.SubmitterProStudyEdition.Id, emailAddress = ThisAddress },
            OtherAddress))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

    [Fact]
    public async Task A_submission_another_address_made_is_refused_as_not_yours() =>
        (await AskAsync(
            WithBothEditions(),
            new { edition = LandIntakeRoles.SubmitterProStudyEdition.Id, emailAddress = ThisAddress, submissionId = BrokerSnapshot.OtherSubmissionId },
            ThisAddress))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

    public static TheoryData<Guid?> RolesNamingNoEdition => new() { LandIntakeRoles.SubmitterProDataPage.Id, new Guid("99999999-0000-4000-8000-000000000001"), null };

    [Theory]
    [MemberData(nameof(RolesNamingNoEdition))]
    public async Task A_request_naming_no_edition_is_refused(Guid? edition) =>
        (await AskAsync(WithBothEditions(), new { edition, emailAddress = ThisAddress }, ThisAddress))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

    [Fact]
    public async Task A_request_naming_no_address_is_refused() =>
        (await AskAsync(WithBothEditions(), new { edition = LandIntakeRoles.SubmitterProStudyEdition.Id }, ThisAddress))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

    [Fact]
    public async Task A_model_binding_no_edition_to_the_role_answers_that_it_cannot() =>
        (await AskAsync(
            WithBothEditions().Unbound(LandIntakeRoles.SubmitterProStudyEdition),
            new { edition = LandIntakeRoles.SubmitterProStudyEdition.Id, emailAddress = ThisAddress },
            ThisAddress))
            .StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
}
