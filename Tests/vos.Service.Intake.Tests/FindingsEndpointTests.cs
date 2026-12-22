using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Intake.Services;
using vos.Service.Shared.Roles;
using Xunit;

namespace vos.Service.Intake.Tests;

// The route that answers the person who submitted, and nobody else. It demands no credential for the same
// reason the submission route demands none — the page asking is a stranger's browser — so what stands in
// place of one is the pair it checks: the reference names a submission, the ticket proves a mailbox, and
// the submission has to name that mailbox.
public class FindingsEndpointTests
{
    private const string TicketHeader = "X-Submission-Ticket";

    private static readonly string ThisAddress = BrokerSnapshot.AddressOn("Willow Bend");
    private static readonly Guid ThisSite = BrokerSnapshot.SiteOf(WillowBend.SubmissionId);
    private static readonly Guid OtherSite = BrokerSnapshot.SiteOf(BrokerSnapshot.OtherSubmissionId);

    // A broker holding two submissions. The declaration read is answered whole; the findings
    // read is answered with what a walk rooted at the site the selector names would have reached, which
    // is what the platform does with the selector this service sends.
    private static IntakeWebApplicationFactory Holding(BrokerSnapshot? model = null) => new()
    {
        HandlerCallback = request => Answer(request, model ?? BrokerSnapshot.WithTwoSubmissions()),
    };

    private static HttpResponseMessage Answer(HttpRequestMessage request, BrokerSnapshot model)
    {
        if (ModelStub.IsDeclarationRead(request))
            return ModelStub.Json(Reading(request, model));
        if (request.RequestUri!.AbsolutePath.EndsWith("/ranges", StringComparison.Ordinal))
            return ModelStub.Json("""{"ThingId":"x","ThingName":"Study","OwnRanges":[],"InheritedRanges":[]}""");
        if (IsRelationshipRead(request))
            return model.RelationshipRead(Guid.Parse(request.RequestUri!.Segments[^1])) is { } read
                ? ModelStub.Json(read)
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        return new HttpResponseMessage(HttpStatusCode.OK);
    }

    // The platform resolves a selector into an object closure. A selector rooted at one site reaches that
    // site and what its walks lead to; the declaration read walks no page predicate and takes the model whole.
    private static string Reading(HttpRequestMessage request, BrokerSnapshot model)
    {
        var asked = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
        using var selector = JsonDocument.Parse(asked);
        return BrokerSnapshot.RootedAt(selector.RootElement) is { } site ? model.OpenedReaching(site) : model.Opened();
    }

    private static Task<HttpResponseMessage> AskAsync(
        IntakeWebApplicationFactory factory, HttpClient client, string submissionId, string emailAddress,
        string? ticket = null) =>
        AskForAsync(factory, client, new { submissionId, emailAddress, page = LandIntakeRoles.SubmitterProDataPage.Id }, emailAddress, ticket);

    private static async Task<HttpResponseMessage> AskForAsync(
        IntakeWebApplicationFactory factory, HttpClient client, object asked, string emailAddress, string? ticket = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions/findings")
        {
            Content = JsonContent.Create(asked),
        };
        if (ticket is not null) request.Headers.Add(TicketHeader, ticket);
        else request.Headers.Add(TicketHeader, await TicketFor(factory, client, emailAddress));
        return await client.SendAsync(request);
    }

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

    [Fact]
    public async Task A_submitter_reads_the_page_the_model_declares_and_the_site_it_is_about()
    {
        await using var factory = Holding();
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var answered = await response.Content.ReadFromJsonAsync<JsonElement>();
        answered.GetProperty("specification").GetString().Should().Contain("Site submission");
        answered.GetProperty("scopeId").GetString().Should().Be(ThisSite.ToString());
        Identifiers(answered, "things").Should().Contain(ThisSite.ToString());
    }

    // The judged Thing's ranges travel with the reading: a verdict reads its target off the comparison a
    // range makes, and those ranges sit on an archetype rather than on the Thing.
    [Fact]
    public async Task The_ranges_of_the_thing_the_analysis_judged_travel_with_it()
    {
        await using var factory = Holding();
        using var client = factory.CreateClient();

        var answered = await (await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress))
            .Content.ReadFromJsonAsync<JsonElement>();

        answered.GetProperty("ranges").EnumerateObject().Select(range => range.Name).Should()
            .Equal(BrokerSnapshot.StudyOf(WillowBend.SubmissionId).ToString());
    }

    [Fact]
    public async Task Nothing_of_another_submitters_land_is_in_the_answer()
    {
        await using var factory = Holding();
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain(OtherSite.ToString()).And.NotContain("Alder Rise");
    }

    [Fact]
    public async Task No_contact_detail_is_in_the_answer()
    {
        await using var factory = Holding();
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain(ThisAddress, "the address is what the ticket is checked against, not something answered back");
        body.Should().NotContain(BrokerSnapshot.ContactOf(WillowBend.SubmissionId).ToString());
    }

    // The read naming the contact carries the address a ticket is checked against. The declarations a form
    // needs are held between requests; this one is not, so nothing personal outlives the request.
    [Fact]
    public async Task The_read_naming_the_contact_is_made_again_on_every_request()
    {
        var contact = BrokerSnapshot.ContactOf(WillowBend.SubmissionId).ToString();
        var readsNamingTheContact = 0;
        var model = BrokerSnapshot.WithTwoSubmissions();
        await using var factory = new IntakeWebApplicationFactory
        {
            HandlerCallback = request =>
            {
                if (request.Method == HttpMethod.Post
                    && request.Content!.ReadAsStringAsync().GetAwaiter().GetResult().Contains(contact, StringComparison.OrdinalIgnoreCase))
                    readsNamingTheContact++;
                return Answer(request, model);
            },
        };
        using var client = factory.CreateClient();

        await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);
        await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        readsNamingTheContact.Should().Be(2);
    }

    [Fact]
    public async Task A_request_carrying_no_ticket_is_refused()
    {
        await using var factory = Holding();
        using var client = factory.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions/findings")
        {
            Content = JsonContent.Create(new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress }),
        };
        var refused = await client.SendAsync(request);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_ticket_issued_against_another_address_is_refused()
    {
        await using var factory = Holding();
        using var client = factory.CreateClient();
        var ticket = await TicketFor(factory, client, "somebody.else@example.pt");

        var refused = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress, ticket);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // Whoever holds a mailbox may ask about any reference they like. What they are told is the same
    // whether the reference exists or not, or answering would say which references exist to anybody who
    // tried one.
    [Fact]
    public async Task A_reference_belonging_to_somebody_else_and_a_reference_belonging_to_nobody_read_alike()
    {
        await using var factory = Holding();
        using var client = factory.CreateClient();

        var somebodyElses = await AskAsync(factory, client, BrokerSnapshot.OtherSubmissionId, ThisAddress);
        var nobodys = await AskAsync(factory, client, "00000000-0000-0000-0000-000000000000", ThisAddress);

        somebodyElses.StatusCode.Should().Be(HttpStatusCode.NotFound);
        nobodys.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await somebodyElses.Content.ReadAsStringAsync()).Should()
            .Be(await nobodys.Content.ReadAsStringAsync());
    }

    // A submission cleared at the end of its retention period is out of the live model, so the reference
    // and the address name nothing — which is what the same wording says.
    [Fact]
    public async Task A_submission_already_cleared_reads_as_one_that_never_existed()
    {
        await using var factory = Holding();
        using var client = factory.CreateClient();
        var whileItStood = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);
        whileItStood.StatusCode.Should().Be(HttpStatusCode.OK);

        await using var afterDisposal = Holding(BrokerSnapshot.WithTwoSubmissions().Without(ThisSite));
        using var later = afterDisposal.CreateClient();
        var response = await AskAsync(afterDisposal, later, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should()
            .Contain(SubmissionFindingsService.NotYourSubmission);
    }

    // A deployment fault, not a request anybody can correct — and a stranger is told neither what is wrong
    // nor anything about the model they asked about.
    [Fact]
    public async Task A_model_never_seeded_for_this_answers_that_it_cannot_and_says_no_more()
    {
        await using var factory = Holding(BrokerSnapshot.WithTwoSubmissions()
            .Unbound(LandIntakeRoles.SubmitterProDataPage).Unbound(FindingsReader.PersonalDetailRole));
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain(LandIntakeRoles.SubmitterProDataPage.Word).And.NotContain("archetype");
    }

    [Fact]
    public async Task A_page_listing_with_no_walk_a_kind_not_shared_between_groups_answers_that_it_cannot_and_says_no_more()
    {
        var listingEveryParcel = $$$"""
            {"title": "Site submission",
             "sections": [{"title": "The land", "widgets": [
               {"type": "table", "title": "Parcels", "rows": {"kind": "thingList", "archetype": "{{{BrokerSnapshot.ParcelArchetype}}}"}}]}]}
            """;
        await using var factory = Holding(BrokerSnapshot.WithTwoSubmissions().HoldingOwn(
            BrokerSnapshot.ProPage, FindingsReader.SpecificationProperty, new { typeInfo = "vos.String", value = listingEveryParcel }));
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain("Parcel").And.NotContain("shared");
    }

    [Fact]
    public async Task A_page_listing_with_no_walk_a_kind_shared_between_groups_answers_with_each_of_its_members()
    {
        var sharedKinds = Guid.NewGuid();
        var landCoverClass = Guid.NewGuid();
        var woodland = Guid.NewGuid();
        var listingEveryLandCoverClass = $$$"""
            {"title": "Site submission",
             "sections": [{"title": "The land", "widgets": [
               {"type": "table", "title": "Land cover", "rows": {"kind": "thingList", "archetype": "{{{landCoverClass}}}"}},
               {"type": "verdict", "title": "What the analysis says",
                "value": {"kind": "verdict", "via": [{"predicate": "{{{BrokerSnapshot.StudiesPredicate}}}", "direction": "in"}],
                          "states": [{"state": "EnergyNetPositive", "reads": "the site makes what it uses"}]}}]}]}
            """;
        await using var factory = Holding(BrokerSnapshot.WithTwoSubmissions()
            .Thing(sharedKinds, "Classification", isArchetype: true)
            .Thing(landCoverClass, "LandCoverClass", isArchetype: true)
            .Thing(woodland, "Woodland")
            .Relate(landCoverClass, BrokerSnapshot.IsPredicate, sharedKinds)
            .Relate(woodland, BrokerSnapshot.IsPredicate, landCoverClass)
            .Bound(PlatformRoles.SharedBetweenGroups, sharedKinds)
            .HoldingOwn(BrokerSnapshot.ProPage, FindingsReader.SpecificationProperty, new { typeInfo = "vos.String", value = listingEveryLandCoverClass }));
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var answered = await response.Content.ReadFromJsonAsync<JsonElement>();
        Identifiers(answered, "things").Should().Contain(woodland.ToString()).And.Contain(ThisSite.ToString());
    }

    [Fact]
    public async Task Each_page_is_drawn_from_the_page_its_role_binds()
    {
        await using var factory = Holding();
        using var client = factory.CreateClient();

        var response = await AskForAsync(factory, client,
            new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress, page = LandIntakeRoles.SubmitterLiteDataPage.Id },
            ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("specification").GetString()
            .Should().Be(BrokerSnapshot.LitePageSpecification);
    }

    // Refused before the model is read, so a stranger's request never reaches the personal-detail archetype or
    // anything else a project binds.
    [Theory]
    [InlineData("2e154d0e-6477-5e2b-9d61-faf40f7d39d1")]
    [InlineData("3a2e1317-ea1d-5f38-be9d-6c2faf0a30a7")]
    [InlineData("0f6a3b2c-9d1e-4f8a-b7c6-5e4d3c2b1a09")]
    [InlineData(null)]
    public async Task A_request_naming_no_declared_page_is_refused_before_the_model_is_read(string? page)
    {
        var modelReads = 0;
        await using var factory = new IntakeWebApplicationFactory
        {
            HandlerCallback = request =>
            {
                if (ModelStub.IsDeclarationRead(request)) modelReads++;
                return Answer(request, BrokerSnapshot.WithTwoSubmissions());
            },
        };
        using var client = factory.CreateClient();

        var response = await AskForAsync(factory, client,
            new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress, page = page is null ? (Guid?)null : Guid.Parse(page) },
            ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("pageNotOffered");
        modelReads.Should().Be(0);
    }

    // The broker being unreachable is a deployment's problem, not the caller's, and is answered the way
    // an unseeded model is.
    [Fact]
    public async Task A_model_this_service_cannot_read_answers_that_it_cannot_and_says_no_more()
    {
        await using var factory = new IntakeWebApplicationFactory
        {
            HandlerCallback = request => ModelStub.IsDeclarationRead(request)
                ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
                : new HttpResponseMessage(HttpStatusCode.OK),
        };
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("subscription");
    }

    private static readonly Guid FirstReadOutstanding = new("77777777-0000-4000-8000-000000000001");

    private static BrokerSnapshot WithARangeTheAwaitingDiscoveryRoleBinds() =>
        BrokerSnapshot.WithTwoSubmissions()
            .Thing(FirstReadOutstanding, "FirstReadOutstanding")
            .Bound(LandIntakeRoles.AwaitingDiscovery, FirstReadOutstanding);

    private static async Task<bool> AwaitsDiscoveryAsync(BrokerSnapshot model)
    {
        await using var factory = Holding(model);
        using var client = factory.CreateClient();

        var answered = await (await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress))
            .Content.ReadFromJsonAsync<JsonElement>();

        return answered.GetProperty("awaitsDiscovery").GetBoolean();
    }

    [Fact]
    public async Task A_site_holding_the_state_the_awaiting_discovery_role_binds_is_answered_as_awaiting_discovery() =>
        (await AwaitsDiscoveryAsync(WithARangeTheAwaitingDiscoveryRoleBinds().InState(ThisSite, "FirstReadOutstanding")))
            .Should().BeTrue();

    [Fact]
    public async Task A_site_holding_only_another_state_is_answered_as_not_awaiting_discovery() =>
        (await AwaitsDiscoveryAsync(WithARangeTheAwaitingDiscoveryRoleBinds().InState(ThisSite, "EveryReadAnswered")))
            .Should().BeFalse();

    [Fact]
    public async Task Another_site_awaiting_discovery_does_not_make_this_one_await_it() =>
        (await AwaitsDiscoveryAsync(WithARangeTheAwaitingDiscoveryRoleBinds().InState(OtherSite, "FirstReadOutstanding")))
            .Should().BeFalse();

    private static bool IsRelationshipRead(HttpRequestMessage request) =>
        request.Method == HttpMethod.Get
        && request.RequestUri!.AbsolutePath.StartsWith("/api/relationships/", StringComparison.Ordinal);

    private static readonly Guid DiscoveredBy = new("77777777-0000-4000-8000-000000000002");
    private static readonly Guid DiscoveringConnection = new("77777777-0000-4000-8000-000000000003");
    private static readonly Guid DiscoveryCall = new("77777777-0000-4000-8000-000000000004");

    private static BrokerSnapshot AwaitingDiscoveryWithACall(string enteredState, string callState, string siteState = "FirstReadOutstanding") =>
        WithARangeTheAwaitingDiscoveryRoleBinds()
            .InState(ThisSite, siteState)
            .Thing(DiscoveredBy, "discoveredBy")
            .Bound(PlatformRoles.CallRecord, DiscoveredBy)
            .Thing(DiscoveringConnection, "discoversSite")
            .CallRecord(DiscoveryCall, ThisSite, DiscoveredBy, DiscoveringConnection, enteredState, callState);

    private static async Task<(bool Stopped, int RelationshipReads)> DiscoveryStoppedAsync(
        BrokerSnapshot model,
        Guid? unreadableRecord = null)
    {
        var relationshipReads = 0;
        await using var factory = new IntakeWebApplicationFactory
        {
            HandlerCallback = request =>
            {
                if (!IsRelationshipRead(request)) return Answer(request, model);
                Interlocked.Increment(ref relationshipReads);
                return Guid.Parse(request.RequestUri!.Segments[^1]) == unreadableRecord
                    ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    : Answer(request, model);
            },
        };
        using var client = factory.CreateClient();

        var answered = await (await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress))
            .Content.ReadFromJsonAsync<JsonElement>();

        return (answered.GetProperty("discoveryStopped").GetBoolean(), relationshipReads);
    }

    [Fact]
    public async Task A_site_whose_discovery_call_the_platform_blocked_is_answered_as_discovery_stopped() =>
        (await DiscoveryStoppedAsync(AwaitingDiscoveryWithACall("FirstReadOutstanding", "Blocked"))).Stopped
            .Should().BeTrue();

    [Fact]
    public async Task A_discovery_call_still_being_made_is_answered_as_discovery_not_stopped() =>
        (await DiscoveryStoppedAsync(AwaitingDiscoveryWithACall("FirstReadOutstanding", "Sent"))).Stopped
            .Should().BeFalse();

    [Fact]
    public async Task A_call_record_the_intake_cannot_read_is_passed_over_and_a_blocked_one_beside_it_still_stops_discovery()
    {
        var unreadable = Guid.NewGuid();
        var model = AwaitingDiscoveryWithACall("FirstReadOutstanding", "Blocked")
            .CallRecord(unreadable, ThisSite, DiscoveredBy, DiscoveringConnection, "FirstReadOutstanding", "Sent");

        var (stopped, relationshipReads) = await DiscoveryStoppedAsync(model, unreadable);

        stopped.Should().BeTrue();
        relationshipReads.Should().Be(2);
    }

    [Fact]
    public async Task A_blocked_call_record_the_intake_cannot_read_does_not_stop_discovery() =>
        (await DiscoveryStoppedAsync(AwaitingDiscoveryWithACall("FirstReadOutstanding", "Blocked"), DiscoveryCall)).Stopped
            .Should().BeFalse();

    [Fact]
    public async Task A_blocked_call_entered_for_another_range_does_not_stop_discovery() =>
        (await DiscoveryStoppedAsync(AwaitingDiscoveryWithACall("EveryReadAnswered", "Blocked"))).Stopped
            .Should().BeFalse();

    [Fact]
    public async Task A_site_not_awaiting_discovery_reads_no_call_record_and_is_answered_as_discovery_not_stopped()
    {
        var (stopped, relationshipReads) = await DiscoveryStoppedAsync(
            AwaitingDiscoveryWithACall("FirstReadOutstanding", "Blocked", siteState: "EveryReadAnswered"));

        stopped.Should().BeFalse();
        relationshipReads.Should().Be(0);
    }

    [Fact]
    public async Task A_model_binding_no_awaiting_discovery_role_answers_the_page_and_that_the_site_does_not_await_discovery()
    {
        var model = BrokerSnapshot.WithTwoSubmissions().InState(ThisSite, "FirstReadOutstanding");
        await using var factory = Holding(model);
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var answered = await response.Content.ReadFromJsonAsync<JsonElement>();
        answered.GetProperty("awaitsDiscovery").GetBoolean().Should().BeFalse();
        Identifiers(answered, "things").Should().Contain(ThisSite.ToString());
    }

    // A verdict the model holds still reads without the target it names, so a Thing whose ranges the
    // broker will not answer about leaves that row without its figure rather than refusing the page.
    [Fact]
    public async Task Ranges_the_broker_refuses_leave_the_page_standing()
    {
        var model = BrokerSnapshot.WithTwoSubmissions();
        await using var factory = new IntakeWebApplicationFactory
        {
            HandlerCallback = request => request.RequestUri!.AbsolutePath.EndsWith("/ranges", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : Answer(request, model),
        };
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var answered = await response.Content.ReadFromJsonAsync<JsonElement>();
        answered.GetProperty("ranges").EnumerateObject().Should().BeEmpty();
        Identifiers(answered, "things").Should().Contain(ThisSite.ToString());
    }

    // A read made once goes through the route that registers nothing: there is no subscription to release,
    // and nothing left for the broker to check on every later write.
    [Fact]
    public async Task A_findings_read_registers_nothing_on_the_broker()
    {
        var paths = new List<string>();
        var model = BrokerSnapshot.WithTwoSubmissions();
        await using var factory = new IntakeWebApplicationFactory
        {
            HandlerCallback = request =>
            {
                paths.Add(request.RequestUri!.AbsolutePath);
                return Answer(request, model);
            },
        };
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        paths.Should().NotContain(path => path.StartsWith("/api/subscriptions", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_page_that_takes_edits_is_answered_the_names_of_its_inputs_until_it_says_that_it_holds_them()
    {
        var (names, depth) = (Guid.NewGuid(), Guid.NewGuid());
        const string takingEdits = """
            {"title": "Village", "sections": [{"widgets": [{"type": "inputs", "fields": [
              {"via": [{"predicate": "11111111-1111-1111-1111-111111111111", "direction": "in"}], "property": "depthMetres"}]}]}]}
            """;
        var model = BrokerSnapshot.WithTwoSubmissions()
            .Thing(names, "PropertyName", isArchetype: true)
            .Thing(depth, "SiteStudy depthMetres", properties: BrokerSnapshot.Stating(("namedProperty", "depthMetres", null)))
            .Relate(depth, BrokerSnapshot.IsPredicate, names)
            .Bound(LandIntakeRoles.PropertyName, names)
            .HoldingOwn(BrokerSnapshot.ProPage, FindingsReader.SpecificationProperty, new { typeInfo = "vos.String", value = takingEdits });
        var asksForNames = new List<bool>();
        await using var factory = new IntakeWebApplicationFactory
        {
            HandlerCallback = request =>
            {
                if (!ModelStub.IsDeclarationRead(request)) return Answer(request, model);
                using var selector = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                if (BrokerSnapshot.RootedAt(selector.RootElement) is not null)
                    asksForNames.Add(selector.RootElement.TryGetProperty("boundTypes", out var kinds) && kinds.ValueKind == JsonValueKind.Array);
                return ModelStub.Json(model.Opened());
            },
        };
        using var client = factory.CreateClient();
        var (submissionId, emailAddress, page) = (WillowBend.SubmissionId, ThisAddress, LandIntakeRoles.SubmitterProDataPage.Id);

        var first = await AskForAsync(factory, client, new { submissionId, emailAddress, page }, emailAddress);
        var again = await AskForAsync(factory, client, new { submissionId, emailAddress, page, namesHeld = true }, emailAddress);

        Identifiers((await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("names"), "things").Should().Equal(depth.ToString());
        (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("names").ValueKind.Should().Be(JsonValueKind.Null);
        asksForNames.Should().Equal(true, false);
    }

    [Fact]
    public async Task It_counts_against_the_callers_budget()
    {
        await using var factory = Holding();
        using var client = factory.CreateClient();

        HttpResponseMessage? refused = null;
        for (var attempt = 0; attempt <= RequestBudget.Fallback.RequestCount; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions/findings")
            {
                Content = JsonContent.Create(new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress }),
            };
            refused = await client.SendAsync(request);
        }

        refused!.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    private static IEnumerable<string> Identifiers(JsonElement answered, string section) =>
        answered.GetProperty(section).EnumerateArray().Select(thing => thing.GetProperty("Id").GetString()!);
}
