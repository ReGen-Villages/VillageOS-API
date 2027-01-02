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
using ZoneChange = vos.Service.Intake.Models.ZoneChange;

namespace vos.Service.Intake.Tests;

public class ZoneEditTests : SignedInStudyTests
{
    private const string SubmitterRoute = "/submissions/zones";
    private static readonly string ThisAddress =BrokerSnapshot.AddressOn("Willow Bend");
    private static readonly Guid FromAFile = new("3a0f4c0e-8f0e-4b53-9c1d-5a0c7c2f6b10");
    private static readonly Guid Border = Named("LeastDistanceToTheBorder");

    private static StudyChangeModel Model() => new StudyChangeModel().WithABorder().WithWhatZonesSay();

    private static object[] Triangle(double south = 10.0, double west = 20.0) =>
    [
        new { latitude = south, longitude = west }, new { latitude = south, longitude = west + 0.005 },
        new { latitude = south + 0.005, longitude = west + 0.005 },
    ];

    private async Task<(HttpResponseMessage Response, JsonElement Answer)> SubmitAsync(Func<StudyChangeModel> model, object? zone)
    {
        await using var factory = Holding(model);
        using var client = factory.CreateClient();
        var response = await AsSubmitterAsync(factory, client, zone);
        return (response, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    private static Task<HttpResponseMessage> AsSubmitterAsync(
        IntakeWebApplicationFactory factory, HttpClient client, object? zone, string submissionId = WillowBend.SubmissionId, string? ticketFor = null) =>
        PostWithATicketAsync(factory, client, SubmitterRoute, new { submissionId, emailAddress = ThisAddress, zone }, ticketFor ?? ThisAddress);

    private static async Task<HttpResponseMessage> AsReviewerAsync(HttpClient client, string? token, Guid? site = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/sites/{site ?? Site}/zones")
        {
            Content = JsonContent.Create(new { zone = new { corners = Triangle() } }),
        };
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    private async Task RefusedAsync(Func<StudyChangeModel> model, object? zone, string code)
    {
        var (response, answer) = await SubmitAsync(model, zone);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        answer.GetProperty("code").GetString().Should().Be(code);
        Fragments.Should().BeEmpty();
    }

    private JsonElement OnlyFragment() => JsonSerializer.Deserialize<JsonElement>(Fragments.Should().ContainSingle().Subject.Body);

    private static List<(Guid Subject, Guid Predicate, Guid Target)> Edges(JsonElement fragment, string list) =>
    [
        .. fragment.GetProperty(list).EnumerateArray()
            .Select(edge => (edge.GetProperty("Subject").GetGuid(), edge.GetProperty("Predicate").GetGuid(), edge.GetProperty("Target").GetGuid())),
    ];

    private static JsonElement? Written(JsonElement fragment, Guid thing, string property) => fragment.GetProperty("Things").EnumerateArray()
        .Where(written => written.GetProperty("Id").GetGuid() == thing && written.GetProperty("Properties").TryGetProperty(property, out _))
        .Select(written => (JsonElement?)written.GetProperty("Properties").GetProperty(property).GetProperty("value")).SingleOrDefault();

    private List<string> Withdrawn => [.. _asked.Where(asked => asked.Method == HttpMethod.Delete).Select(asked => asked.Path)];

    [Fact]
    public async Task A_drawn_zone_is_stored_on_the_site_as_a_planning_zone()
    {
        var (response, answer) = await SubmitAsync(Model, new { corners = Triangle() });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var fragment = OnlyFragment();
        Edges(fragment, "Relationships").Should().BeEquivalentTo(new[]
        {
            (Zone(1), Named("is"), Named("SiteLayerFeature")), (Zone(1), Named("ofLayerKind"), Named("PlanningZone")), (Site, Named("has"), Zone(1)),
        });
        Written(fragment, Zone(1), "geometry")!.Value.GetString().Should().Contain("[20,10],[20.005,10],[20.005,10.005],[20,10]");
        answer.GetProperty("zone").GetGuid().Should().Be(Zone(1));
        answer.GetProperty("returnedToReview").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Every_change_to_a_zone_has_the_ground_worked_out_again()
    {
        await SubmitAsync(Model, new { corners = Triangle() });

        Written(OnlyFragment(), Study, "siteLayersChangedAt").Should().NotBeNull();
    }

    [Fact]
    public async Task A_zone_may_be_drawn_with_its_uses_limits_and_source()
    {
        await SubmitAsync(Model, new
        {
            corners = Triangle(), usesNotAllowed = new[] { Named("HomesUse") }, source = "Plan 12",
            limits = new[] { new { limit = Border, figure = 6.5, source = "Plan 12, page 3" } },
        });

        var (fragment, limit) = (OnlyFragment(), LimitOfZone(Zone(1), "LeastDistanceToTheBorder"));
        Written(fragment, Zone(1), "statedSource")!.Value.GetString().Should().Be("Plan 12");
        Written(fragment, limit, "limitFigure")!.Value.GetDouble().Should().Be(6.5);
        Written(fragment, limit, "statedSource")!.Value.GetString().Should().Be("Plan 12, page 3");
        Edges(fragment, "Relationships").Should().Contain(
        [
            (Zone(1), Named("doesNotAllow"), Named("HomesUse")), (limit, Named("is"), Named("ZoneLimit")), (limit, Named("limits"), Border),
            (Zone(1), Named("has"), limit),
        ]);
    }

    [Fact]
    public async Task A_new_zone_takes_the_lowest_number_that_is_free()
    {
        var (_, answer) = await SubmitAsync(() => Model().WithAZone(Zone(1), south: 10.001).WithAZone(Zone(3), south: 10.002), new { corners = Triangle() });

        answer.GetProperty("zone").GetGuid().Should().Be(Zone(2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_same_zone_drawn_again_writes_nothing(bool geometryIsHeldAsText)
    {
        var (response, answer) = await SubmitAsync(
            () => Model().WithAZone(Zone(1), geometryIsHeldAsText: geometryIsHeldAsText), new { corners = Triangle() });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        answer.GetProperty("zone").GetGuid().Should().Be(Zone(1));
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task The_uses_a_zone_does_not_allow_are_replaced_by_the_whole_list()
    {
        await SubmitAsync(
            () => Model().WithAZone(FromAFile).Relate(FromAFile, "doesNotAllow", Named("HomesUse")),
            new { id = FromAFile, usesNotAllowed = new[] { Named("ParksUse") } });

        Edges(OnlyFragment(), "Relationships").Should().Equal((FromAFile, Named("doesNotAllow"), Named("ParksUse")));
        Edges(OnlyFragment(), "Retractions").Should().Equal((FromAFile, Named("doesNotAllow"), Named("HomesUse")));
    }

    [Fact]
    public async Task A_change_that_names_no_uses_leaves_them()
    {
        await SubmitAsync(
            () => Model().WithAZone(FromAFile).Relate(FromAFile, "doesNotAllow", Named("HomesUse")), new { id = FromAFile, source = "Plan 12" });

        Edges(OnlyFragment(), "Retractions").Should().BeEmpty();
        Written(OnlyFragment(), FromAFile, "statedSource")!.Value.GetString().Should().Be("Plan 12");
    }

    [Fact]
    public async Task A_limit_that_stands_takes_a_new_figure_and_keeps_its_source()
    {
        await SubmitAsync(
            () => Model().WithAZone(FromAFile).LimitingTheZone(FromAFile, "LeastDistanceToTheBorder", 5, "Plan 12"),
            new { id = FromAFile, limits = new[] { new { limit = Border, figure = 8 } } });

        var limit = LimitOfZone(FromAFile, "LeastDistanceToTheBorder");
        Written(OnlyFragment(), limit, "limitFigure")!.Value.GetDouble().Should().Be(8);
        Written(OnlyFragment(), limit, "statedSource").Should().BeNull();
        Edges(OnlyFragment(), "Relationships").Should().BeEmpty();
        Withdrawn.Should().BeEmpty();
    }

    [Fact]
    public async Task A_limit_without_a_figure_is_withdrawn_with_its_source()
    {
        await SubmitAsync(
            () => Model().WithAZone(FromAFile).LimitingTheZone(FromAFile, "LeastDistanceToTheBorder", 5, "Plan 12"),
            new { id = FromAFile, limits = new[] { new { limit = Border } } });

        var limit = LimitOfZone(FromAFile, "LeastDistanceToTheBorder");
        Edges(OnlyFragment(), "Retractions").Should().Equal((FromAFile, Named("has"), limit));
        Withdrawn.Should().Equal($"/api/things/{limit}/properties/statedSource");
    }

    [Fact]
    public async Task A_removed_zone_leaves_nothing_for_the_next_zone_of_its_number()
    {
        var (_, answer) = await SubmitAsync(
            () => Model().WithAZone(Zone(1)).Relate(Zone(1), "doesNotAllow", Named("HomesUse"))
                .LimitingTheZone(Zone(1), "LeastDistanceToTheBorder", 5, "Plan 12"),
            new { id = Zone(1), remove = true });

        Edges(OnlyFragment(), "Retractions").Should().BeEquivalentTo(new[]
        {
            (Site, Named("has"), Zone(1)), (Zone(1), Named("doesNotAllow"), Named("HomesUse")),
            (Zone(1), Named("has"), LimitOfZone(Zone(1), "LeastDistanceToTheBorder")),
        });
        answer.GetProperty("zone").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_zone_removed_twice_is_answered_and_writes_nothing()
    {
        var (response, _) = await SubmitAsync(Model, new { id = Zone(1), remove = true });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public Task A_layer_of_another_kind_is_not_changed_as_a_zone() =>
        RefusedAsync(() => Model().WithAZone(FromAFile, "FloodZone"), new { id = FromAFile, source = "Plan 12" }, "changeNotYours");

    [Fact]
    public Task A_zone_the_site_does_not_have_is_not_changed() =>
        RefusedAsync(Model, new { id = FromAFile, source = "Plan 12" }, "changeNotYours");

    [Fact]
    public Task A_zone_away_from_the_site_is_refused() =>
        RefusedAsync(Model, new { corners = Triangle(south: 11) }, "zoneOutsideTheSite");

    [Fact]
    public Task A_zone_on_a_site_without_a_border_is_refused() =>
        RefusedAsync(() => new StudyChangeModel().WithWhatZonesSay(), new { corners = Triangle() }, "noBorder");

    [Fact]
    public Task A_site_takes_no_more_zones_than_its_most() => RefusedAsync(
        () => Enumerable.Range(1, SubmissionLimits.MostDrawnZones).Aggregate(Model(), (model, number) => model.WithAZone(Zone(number), south: 10.001)),
        new { corners = Triangle() }, "zonesTooMany");

    [Theory]
    [InlineData("""{}""", "zoneUnreadable")]
    [InlineData("""{"corners":[]}""", "zoneUnreadable")]
    [InlineData("""{"corners":[null,null,null]}""", "zoneUnreadable")]
    [InlineData("""{"corners":[{"latitude":10,"longitude":20},{"latitude":10,"longitude":20},{"latitude":10,"longitude":20.001}]}""", "zoneUnreadable")]
    [InlineData("""{"corners":[{"latitude":100,"longitude":20},{"latitude":10,"longitude":20},{"latitude":10,"longitude":20.001}]}""", "fieldOutOfRange")]
    [InlineData("""{"remove":true}""", "fieldMissing")]
    [InlineData("null", "fieldMissing")]
    public Task A_zone_that_cannot_be_read_is_refused(string zone, string code) =>
        RefusedAsync(Model, JsonSerializer.Deserialize<JsonElement>(zone), code);

    [Fact]
    public Task A_use_the_model_does_not_offer_is_refused() => RefusedAsync(
        () => Model().WithAZone(FromAFile), new { id = FromAFile, usesNotAllowed = new[] { Border } }, "changeNotOffered");

    [Fact]
    public Task A_limit_the_model_does_not_offer_is_refused() => RefusedAsync(
        () => Model().WithAZone(FromAFile), new { id = FromAFile, limits = new[] { new { limit = Named("HomesUse"), figure = 1 } } }, "changeNotOffered");

    [Theory]
    [InlineData(-1)]
    [InlineData(1_000_001)]
    public Task A_figure_no_limit_can_have_is_refused(double figure) => RefusedAsync(
        () => Model().WithAZone(FromAFile), new { id = FromAFile, limits = new[] { new { limit = Border, figure } } }, "fieldOutOfRange");

    [Fact]
    public Task One_limit_named_twice_is_refused() => RefusedAsync(
        () => Model().WithAZone(FromAFile),
        new { id = FromAFile, limits = new[] { new { limit = Border, figure = 1 }, new { limit = Border, figure = 2 } } }, "changeUnreadable");

    [Fact]
    public async Task A_model_that_declares_no_zones_answers_that_the_service_is_unavailable()
    {
        var (response, _) = await SubmitAsync(() => Model().Unbound(LandIntakeRoles.PlanningZone), new { corners = Triangle() });

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_change_to_the_zones_returns_a_decided_submission_to_review()
    {
        var (_, answer) = await SubmitAsync(() => Model().Relate(Submission, "resolvedAs", Promoted), new { corners = Triangle() });

        answer.GetProperty("returnedToReview").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task A_reviewers_zone_is_written_under_the_persons_sign_in()
    {
        var person = AcceptedSignIn("ada", "editor");
        await using var factory = Holding(Model);
        using var client = factory.CreateClient();

        var response = await AsReviewerAsync(client, person);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Fragments.Should().ContainSingle().Which.Bearer.Should().Be(person);
        Edges(OnlyFragment(), "Relationships").Should().Contain((Submission, LastChangedBy, ReviewingSide));
    }

    [Fact]
    public async Task Another_submitters_site_takes_no_zone()
    {
        await using var factory = Holding(Model);
        using var client = factory.CreateClient();
        var zone = new { corners = Triangle() };

        var anothersReference = await AsSubmitterAsync(factory, client, zone, BrokerSnapshot.OtherSubmissionId);
        var anothersTicket = await AsSubmitterAsync(factory, client, zone, ticketFor: "someone@example.test");
        var noTicket = await client.PostAsJsonAsync(SubmitterRoute, new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress, zone });

        anothersReference.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await RefusalReading.ReadAsync(anothersReference)).Code.Should().Be("notYourSubmission");
        anothersTicket.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        noTicket.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        Fragments.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{"id":"3a0f4c0e-8f0e-4b53-9c1d-5a0c7c2f6b10","source":"Plan 12"}""", true)]
    [InlineData("""{"id":"3a0f4c0e-8f0e-4b53-9c1d-5a0c7c2f6b10","remove":true}""", false)]
    public async Task A_zone_of_another_site_is_neither_changed_nor_removed(string zone, bool isRefused)
    {
        var anotherSite = StableIdentity.Derive(BrokerSnapshot.OtherSubmissionId, "site");
        var (response, _) = await SubmitAsync(() => Model().WithAZone(FromAFile, site: anotherSite), JsonSerializer.Deserialize<JsonElement>(zone));

        response.StatusCode.Should().Be(isRefused ? HttpStatusCode.BadRequest : HttpStatusCode.OK);
        Fragments.Should().BeEmpty();
        Withdrawn.Should().BeEmpty();
    }

    [Fact]
    public async Task A_viewer_nobody_signed_in_and_an_unknown_site_change_no_zone()
    {
        await using var factory = Holding(Model);
        using var client = factory.CreateClient();

        (await AsReviewerAsync(client, AcceptedSignIn("ada", "viewer"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await AsReviewerAsync(client, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await AsReviewerAsync(client, AcceptedSignIn("ada", "editor"), Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.NotFound);
        Fragments.Should().BeEmpty();
    }

    [Fact]
    public void A_zone_is_asked_for_by_identifier_with_its_limits_and_nothing_else_the_site_has()
    {
        var model = Model().Build();
        var selector = new ZoneEdit(new ZoneChange(FromAFile, null, null, null, null), ZoneReader.Read(model), DateTimeOffset.UnixEpoch)
            .Selector(WillowBend.SubmissionId, StudyChangeReader.ReadInputs(model));

        selector.Ids.Should().Contain(
            [Site, Study, Submission, FromAFile, LimitOfZone(FromAFile, "MostHomesPerHectare"), Zone(1), Zone(SubmissionLimits.MostDrawnZones), Named("HomesUse")]);
        selector.Traverse.Should().NotContain(rule => rule.Predicate == SubmissionFragmentComposer.HasPredicateName);
        selector.Relationships.Should().Contain(rule => rule.Predicate == SubmissionFragmentComposer.HasPredicateName && rule.Direction == "incoming");
    }
}
