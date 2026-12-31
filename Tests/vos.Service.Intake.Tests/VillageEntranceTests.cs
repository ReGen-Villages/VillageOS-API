using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Intake.Helpers;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using Xunit;
using static vos.Service.Intake.Tests.StudyChangeModel;
using EntranceChange = vos.Service.Intake.Models.EntranceChange;
using RefusalCode = vos.Service.Intake.Models.RefusalCode;

namespace vos.Service.Intake.Tests;

public class VillageEntranceTests : SignedInStudyTests
{
    private const string SubmitterRoute = "/submissions/entrances";
    private static readonly string ThisAddress = BrokerSnapshot.AddressOn("Willow Bend");
    private static readonly object InsideNearTheSouthSide = new { latitude = 10.001, longitude = 20.004 };

    private static Task<HttpResponseMessage> AsSubmitterAsync(
        IntakeWebApplicationFactory factory, HttpClient client, object? entrance, string submissionId = WillowBend.SubmissionId, string? ticketFor = null) =>
        PostWithATicketAsync(factory, client, SubmitterRoute, new { submissionId, emailAddress = ThisAddress, entrance }, ticketFor ?? ThisAddress);

    private static async Task<HttpResponseMessage> AsReviewerAsync(HttpClient client, string? token, object entrance, Guid? site = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/sites/{site ?? Site}/entrances") { Content = JsonContent.Create(new { entrance }) };
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    private async Task<(HttpResponseMessage Response, JsonElement Answer)> SubmitAsync(Func<StudyChangeModel> model, object? entrance)
    {
        await using var factory = Holding(model);
        using var client = factory.CreateClient();
        var response = await AsSubmitterAsync(factory, client, entrance);
        return (response, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    private JsonElement OnlyFragment() => JsonSerializer.Deserialize<JsonElement>(Fragments.Should().ContainSingle().Subject.Body);

    private static List<(Guid Subject, Guid Predicate, Guid Target)> Edges(JsonElement fragment, string list) =>
    [
        .. fragment.GetProperty(list).EnumerateArray()
            .Select(edge => (edge.GetProperty("Subject").GetGuid(), edge.GetProperty("Predicate").GetGuid(), edge.GetProperty("Target").GetGuid())),
    ];

    private static long HubsWritten(JsonElement fragment) =>
        fragment.GetProperty("Things")[0].GetProperty("Properties").GetProperty("mobilityHubs").GetProperty("value").GetInt64();

    private static (Guid Id, long? Number, double Latitude, double Longitude) EntranceIn(JsonElement fragment)
    {
        var thing = fragment.GetProperty("Things").EnumerateArray().Should().ContainSingle().Subject;
        var properties = thing.GetProperty("Properties");
        return (
            thing.GetProperty("Id").GetGuid(),
            properties.TryGetProperty("number", out var number) ? number.GetProperty("value").GetInt64() : null,
            properties.GetProperty("latitude").GetProperty("value").GetDouble(), properties.GetProperty("longitude").GetProperty("value").GetDouble());
    }

    [Fact]
    public async Task A_marked_entrance_is_stored_at_the_nearest_point_of_the_border()
    {
        var (response, answer) = await SubmitAsync(() => new StudyChangeModel().WithABorder(), InsideNearTheSouthSide);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var fragment = OnlyFragment();
        var entrance = EntranceIn(fragment);
        entrance.Id.Should().Be(Entrance(1));
        entrance.Number.Should().Be(1);
        entrance.Latitude.Should().BeApproximately(10.0, 1e-9);
        entrance.Longitude.Should().BeApproximately(20.004, 1e-9);
        Edges(fragment, "Relationships").Should().BeEquivalentTo(new[]
        {
            (Entrance(1), Named("is"), Named("VillageEntrance")), (Study, Named("has"), Entrance(1)),
        });
        answer.GetProperty("entrance").GetProperty("number").GetInt64().Should().Be(1);
        answer.GetProperty("entrance").GetProperty("latitude").GetDouble().Should().Be(entrance.Latitude);
        answer.GetProperty("returnedToReview").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task A_new_entrance_takes_the_lowest_number_that_is_free()
    {
        await SubmitAsync(() => new StudyChangeModel().WithABorder().WithAnEntrance(1, 10.0, 20.002).WithAnEntrance(3, 10.01, 20.002), InsideNearTheSouthSide);

        EntranceIn(OnlyFragment()).Number.Should().Be(2);
    }

    [Fact]
    public async Task A_moved_entrance_stays_the_same_Thing()
    {
        var (response, _) = await SubmitAsync(
            () => new StudyChangeModel().WithABorder().WithAnEntrance(1, 10.0, 20.002).WithAnEntrance(2, 10.01, 20.002),
            new { number = 2, latitude = 10.005, longitude = 20.009 });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var fragment = OnlyFragment();
        var entrance = EntranceIn(fragment);
        entrance.Id.Should().Be(Entrance(2));
        entrance.Latitude.Should().BeApproximately(10.005, 1e-9);
        entrance.Longitude.Should().BeApproximately(20.01, 1e-9);
        Edges(fragment, "Retractions").Should().BeEmpty();
    }

    [Fact]
    public async Task A_removed_entrance_is_taken_out_of_the_study()
    {
        var (response, answer) = await SubmitAsync(
            () => new StudyChangeModel().WithABorder().WithAnEntrance(1, 10.0, 20.002), new { number = 1, remove = true });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var fragment = OnlyFragment();
        fragment.GetProperty("Things").GetArrayLength().Should().Be(0);
        Edges(fragment, "Relationships").Should().BeEmpty();
        Edges(fragment, "Retractions").Should().Equal((Study, Named("has"), Entrance(1)));
        answer.GetProperty("entrance").ValueKind.Should().Be(JsonValueKind.Null);
    }

    private static StudyChangeModel WithASwitchedEntrance(int? mobilityHubs)
    {
        var model = new StudyChangeModel().WithABorder().WithAnEntrance(1, 10.0, 20.002);
        return mobilityHubs is { } stated ? model.Stating(Entrance(1), "mobilityHubs", stated) : model;
    }

    // Written although the kind says the same, because an entrance removed earlier may have left a 0 under this number.
    [Theory]
    [InlineData("""{"latitude":10.001,"longitude":20.004}""", 1)]
    [InlineData("""{"latitude":10.001,"longitude":20.004,"mobilityHub":false}""", 0)]
    public async Task A_new_entrance_always_states_whether_it_has_a_mobility_hub(string entrance, int stated)
    {
        var (_, answer) = await SubmitAsync(() => new StudyChangeModel().WithABorder(), JsonSerializer.Deserialize<JsonElement>(entrance));

        HubsWritten(OnlyFragment()).Should().Be(stated);
        answer.GetProperty("entrance").GetProperty("mobilityHub").GetBoolean().Should().Be(stated == 1);
    }

    [Theory]
    [InlineData(null, false, 0)]
    [InlineData(1, false, 0)]
    [InlineData(0, true, 1)]
    public async Task The_mobility_hub_of_an_entrance_is_switched_by_its_number_alone(int? held, bool asked, int stated)
    {
        var (response, answer) = await SubmitAsync(() => WithASwitchedEntrance(held), new { number = 1, mobilityHub = asked });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var thing = OnlyFragment().GetProperty("Things").EnumerateArray().Should().ContainSingle().Subject;
        thing.GetProperty("Id").GetGuid().Should().Be(Entrance(1));
        thing.GetProperty("Properties").EnumerateObject().Select(property => property.Name).Should().Equal("mobilityHubs");
        HubsWritten(OnlyFragment()).Should().Be(stated);
        var entrance = answer.GetProperty("entrance");
        (entrance.GetProperty("number").GetInt32(), entrance.GetProperty("latitude").GetDouble(), entrance.GetProperty("longitude").GetDouble(),
            entrance.GetProperty("mobilityHub").GetBoolean()).Should().Be((1, 10.0, 20.002, asked));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task A_switch_that_stands_already_writes_nothing(int? held, bool asked)
    {
        var (response, _) = await SubmitAsync(() => WithASwitchedEntrance(held), new { number = 1, mobilityHub = asked });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_moved_entrance_keeps_its_switch()
    {
        var (_, answer) = await SubmitAsync(() => WithASwitchedEntrance(0), new { number = 1, latitude = 10.005, longitude = 20.009 });

        OnlyFragment().GetProperty("Things")[0].GetProperty("Properties").TryGetProperty("mobilityHubs", out _).Should().BeFalse();
        answer.GetProperty("entrance").GetProperty("mobilityHub").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task An_entrance_may_be_moved_and_switched_in_one_request()
    {
        await SubmitAsync(() => WithASwitchedEntrance(1), new { number = 1, latitude = 10.005, longitude = 20.009, mobilityHub = false });

        EntranceIn(OnlyFragment()).Longitude.Should().BeApproximately(20.01, 1e-9);
        HubsWritten(OnlyFragment()).Should().Be(0);
    }

    [Theory]
    [InlineData("""{"number":2,"remove":true}""")]
    [InlineData("""{"number":1,"latitude":10.0,"longitude":20.0}""")]
    [InlineData("""{"latitude":10.0,"longitude":20.0}""")]
    public async Task A_request_sent_again_writes_nothing(string entrance)
    {
        var (response, _) = await SubmitAsync(
            () => new StudyChangeModel().WithABorder().WithAnEntrance(1, 10.0, 20.0), JsonSerializer.Deserialize<JsonElement>(entrance));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Fragments.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{"latitude":10.001,"longitude":20.004}""")]
    [InlineData("""{"number":1,"remove":true}""")]
    public async Task A_change_to_the_entrances_returns_a_decided_submission_to_review(string entrance)
    {
        var (_, answer) = await SubmitAsync(
            () => new StudyChangeModel().WithABorder().WithAnEntrance(1, 10.0, 20.002).Relate(Submission, "resolvedAs", Promoted),
            JsonSerializer.Deserialize<JsonElement>(entrance));

        answer.GetProperty("returnedToReview").GetBoolean().Should().BeTrue();
        var written = JsonSerializer.Deserialize<JsonElement>(Fragments[0].Body);
        Edges(written, "Retractions").Should().Contain((Submission, ResolvedAs, Promoted));
        Edges(written, "Relationships").Should().Contain((Submission, FormerlyResolvedAs, Promoted));
    }

    [Theory]
    [InlineData("""{"latitude":10.001,"longitude":20.004}""")]
    [InlineData("""{"number":1,"remove":true}""")]
    public async Task A_reviewers_entrance_is_written_under_the_persons_sign_in_as_the_reviewing_sides_change(string entrance)
    {
        var person = AcceptedSignIn("ada", "editor");
        await using var factory = Holding(() => new StudyChangeModel().WithABorder().WithAnEntrance(1, 10.0, 20.002));
        using var client = factory.CreateClient();

        var response = await AsReviewerAsync(client, person, JsonSerializer.Deserialize<JsonElement>(entrance));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Fragments.Should().ContainSingle().Which.Bearer.Should().Be(person);
        Edges(OnlyFragment(), "Relationships").Should().Contain((Submission, LastChangedBy, ReviewingSide));
    }

    [Theory]
    [InlineData("null", RefusalCode.FieldMissing)]
    [InlineData("""{"remove":true}""", RefusalCode.FieldMissing)]
    [InlineData("""{"latitude":10.001}""", RefusalCode.PositionMissing)]
    [InlineData("""{"latitude":91,"longitude":20}""", RefusalCode.PositionMissing)]
    [InlineData("""{"latitude":10,"longitude":-181}""", RefusalCode.PositionMissing)]
    [InlineData("""{"number":2,"latitude":10.001,"longitude":20.004}""", RefusalCode.ChangeNotYours)]
    [InlineData("""{"number":2,"mobilityHub":true}""", RefusalCode.ChangeNotYours)]
    [InlineData("""{"number":1}""", RefusalCode.PositionMissing)]
    [InlineData("""{"mobilityHub":true}""", RefusalCode.PositionMissing)]
    [InlineData("""{"number":1,"latitude":10.001,"mobilityHub":true}""", RefusalCode.PositionMissing)]
    public async Task A_change_that_cannot_be_made_is_refused_and_writes_nothing(string entrance, string code)
    {
        var (response, answer) = await SubmitAsync(
            () => new StudyChangeModel().WithABorder().WithAnEntrance(1, 10.0, 20.002), JsonSerializer.Deserialize<JsonElement>(entrance));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        answer.GetProperty("code").GetString().Should().Be(code);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task An_entrance_past_the_most_a_study_takes_is_refused()
    {
        var (response, answer) = await SubmitAsync(
            () => Enumerable.Range(1, SubmissionLimits.MostEntrances)
                .Aggregate(new StudyChangeModel().WithABorder(), (model, number) => model.WithAnEntrance(number, 10.01, 20 + 0.0001 * number)),
            InsideNearTheSouthSide);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        answer.GetProperty("code").GetString().Should().Be(RefusalCode.EntrancesTooMany);
        answer.GetProperty("values").GetProperty("most").GetInt32().Should().Be(SubmissionLimits.MostEntrances);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_site_without_a_border_takes_no_entrance()
    {
        var (response, answer) = await SubmitAsync(
            () => new StudyChangeModel().WithABorder().Without(StableIdentity.Derive(WillowBend.SubmissionId, "parcel")), InsideNearTheSouthSide);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        answer.GetProperty("code").GetString().Should().Be(RefusalCode.NoBorder);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_model_without_the_kind_of_an_entrance_cannot_take_one()
    {
        var (response, _) = await SubmitAsync(() => new StudyChangeModel().WithABorder().Unbound(LandIntakeRoles.VillageEntrance), InsideNearTheSouthSide);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task Another_submitters_study_takes_no_entrance()
    {
        await using var factory = Holding(() => new StudyChangeModel().WithABorder());
        using var client = factory.CreateClient();

        var anothersReference = await AsSubmitterAsync(factory, client, InsideNearTheSouthSide, BrokerSnapshot.OtherSubmissionId);
        var anothersTicket = await AsSubmitterAsync(factory, client, InsideNearTheSouthSide, ticketFor: "someone@example.test");
        var noTicket = await client.PostAsJsonAsync(
            SubmitterRoute, new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress, entrance = InsideNearTheSouthSide });

        anothersReference.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await RefusalReading.ReadAsync(anothersReference)).Code.Should().Be(RefusalCode.NotYourSubmission);
        anothersTicket.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        noTicket.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_viewer_nobody_signed_in_and_an_unknown_site_change_no_entrance()
    {
        await using var factory = Holding(() => new StudyChangeModel().WithABorder());
        using var client = factory.CreateClient();

        (await AsReviewerAsync(client, AcceptedSignIn("ada", "viewer"), InsideNearTheSouthSide)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await AsReviewerAsync(client, token: null, InsideNearTheSouthSide)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await AsReviewerAsync(client, AcceptedSignIn("ada", "editor"), InsideNearTheSouthSide, Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.NotFound);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public void The_entrances_are_asked_for_by_identifier_and_nothing_else_the_study_has()
    {
        var selector = new EntranceEdit(new EntranceChange(null, 10, 20))
            .Selector(WillowBend.SubmissionId, StudyChangeReader.ReadInputs(new StudyChangeModel().Build()));

        selector.Ids.Should().Contain([Site, Study, Submission, Entrance(1), Entrance(SubmissionLimits.MostEntrances), LandIntakeRoles.VillageEntrance.Id]);
        selector.Traverse.Should().NotContain(rule => rule.Predicate == SubmissionFragmentComposer.HasPredicateName && rule.Direction != "incoming");
        selector.Relationships.Should().Contain(rule => rule.Predicate == SubmissionFragmentComposer.HasPredicateName && rule.Direction == "incoming");
    }
}
