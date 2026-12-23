using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using ModelContextProtocol.Protocol;
using vos.Hypha.Registry;
using vos.Hypha.Tests.Pages;
using vos.Hypha.Tools.Generic;
using vos.Hypha.Tools.Pages;
using vos.Hypha.Tools.Process;
using vos.Tests.Shared;
using Xunit;
using static vos.Hypha.Tests.AThingsRelationshipsAreListedAndWalkedTests;

namespace vos.Hypha.Tests;

public class APersonalDetailIsWithheldTests
{
    private static readonly Guid PersonalDetailRole = Guid.Parse("2e154d0e-6477-5e2b-9d61-faf40f7d39d1");
    private const string Address = "rowan.ashdown@example.org";
    // No plus sign: an answer's JSON writes it as \u002B, so a search for the number would never find it.
    private const string Phone = "020 7946 0123";

    private sealed record HillFarm(AModelHeld Model, Guid Project, Guid Contact);

    private static HillFarm AHillFarm(bool marksItsPersonalDetails = true, bool aSecondSubmissionFromTheSameAddress = false)
    {
        var model = new AModelHeld();
        var binds = model.Thing("binds");
        var has = model.Thing("has");
        var role = model.Thing("personalDetail", PersonalDetailRole);
        var contactKind = model.Thing("Contact");
        var project = model.Thing("Hill farm project");
        var site = model.Thing("Hill farm");
        var contact = model.Thing(Address);
        if (marksItsPersonalDetails) model.Relate(role, binds, contactKind);
        model.Relate(model.Thing("connection", ServiceCalls.ConnectionRole), binds, model.Thing("Connection"));
        model.Relate(contact, model.Is, contactKind);
        model.Relate(contact, model.Is, model.Thing("Correspondent"));
        model.Relate(project, has, site);
        model.Relate(project, has, contact);
        model.Hold(contact, "email", Address);
        model.Hold(contact, "phone", Phone);
        if (aSecondSubmissionFromTheSameAddress) model.Relate(model.Thing(Address), model.Is, contactKind);
        return new HillFarm(model, project, contact);
    }

    private static string Whole(CallToolResult answer) => JsonSerializer.Serialize(answer);

    private static void ShouldBeWithheld(CallToolResult answer)
    {
        var whole = Whole(answer);
        whole.Should().NotContain(Address).And.NotContain(Phone);
        whole.Should().ContainEquivalentOf("withheld");
    }

    [Fact]
    public async Task A_contact_read_whole_is_refused_as_a_withheld_personal_detail()
    {
        var farm = AHillFarm();
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync("get_thing", new Dictionary<string, object?> { ["thing"] = farm.Contact.ToString() });

        answer.IsError.Should().BeTrue();
        ShouldBeWithheld(answer);
    }

    [Fact]
    public async Task A_contacts_email_address_is_refused_as_a_withheld_personal_detail()
    {
        var farm = AHillFarm();
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync(
            "read_property", new Dictionary<string, object?> { ["thing"] = farm.Contact.ToString(), ["path"] = "email" });

        answer.IsError.Should().BeTrue();
        ShouldBeWithheld(answer);
    }

    [Fact]
    public async Task A_relationship_to_a_contact_is_listed_as_withheld_without_the_contacts_name()
    {
        var farm = AHillFarm();
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync(
            "list_relationships", new Dictionary<string, object?> { ["thing"] = farm.Project.ToString() });

        answer.IsError.Should().NotBe(true);
        ShouldBeWithheld(answer);
        Whole(answer).Should().Contain("Hill farm");
    }

    [Fact]
    public async Task A_walk_that_reaches_a_contact_answers_it_as_withheld_without_its_name()
    {
        var farm = AHillFarm();
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync(
            "walk", new Dictionary<string, object?> { ["thing"] = farm.Project.ToString(), ["steps"] = new[] { Step("has") } });

        answer.IsError.Should().NotBe(true);
        ShouldBeWithheld(answer);
        Whole(answer).Should().Contain("Hill farm");
    }

    [Fact]
    public async Task Finding_Things_by_part_of_a_name_never_answers_a_contact()
    {
        var farm = AHillFarm();
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync(
            "find_things", new Dictionary<string, object?> { ["name_contains"] = "example.org" });

        answer.IsError.Should().NotBe(true, Whole(answer));
        Whole(answer).Should().NotContain(Address).And.NotContain(farm.Contact.ToString());
    }

    [Fact]
    public async Task Finding_Things_of_the_kind_the_model_marks_as_personal_details_is_refused_as_withheld()
    {
        var farm = AHillFarm();
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync("find_things", new Dictionary<string, object?> { ["kind"] = "Contact" });

        answer.IsError.Should().BeTrue();
        ShouldBeWithheld(answer);
    }

    [Fact]
    public async Task Finding_Things_by_a_property_holding_an_email_address_never_answers_a_contact()
    {
        var farm = AHillFarm();
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync("find_things", new Dictionary<string, object?>
        {
            ["kind"] = "Correspondent", ["property"] = "email", ["property_value"] = Address,
        });

        answer.IsError.Should().NotBe(true);
        Whole(answer).Should().NotContain(Address).And.NotContain(farm.Contact.ToString());
    }

    [Fact]
    public async Task The_service_calls_on_a_contact_are_refused_as_a_withheld_personal_detail()
    {
        var farm = AHillFarm();
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync("show_calls", new Dictionary<string, object?> { ["thing"] = farm.Contact.ToString() });

        answer.IsError.Should().BeTrue();
        ShouldBeWithheld(answer);
    }

    [Theory]
    [InlineData("get_thing")]
    [InlineData("list_relationships")]
    [InlineData("explain")]
    [InlineData("list_inputs")]
    [InlineData("compare")]
    [InlineData("reset_input")]
    [InlineData("find_things")]
    public Task A_contact_asked_for_by_its_email_address_is_answered_as_a_name_no_Thing_holds(string tool) =>
        ShouldBeAnsweredAsANameNoThingHoldsAsync(AHillFarm(), tool);

    [Theory]
    [InlineData("get_thing")]
    [InlineData("list_relationships")]
    [InlineData("explain")]
    [InlineData("list_inputs")]
    [InlineData("compare")]
    [InlineData("reset_input")]
    [InlineData("find_things")]
    public Task Two_contacts_sharing_an_email_address_are_answered_as_a_name_no_Thing_holds(string tool) =>
        ShouldBeAnsweredAsANameNoThingHoldsAsync(AHillFarm(aSecondSubmissionFromTheSameAddress: true), tool);

    private static async Task ShouldBeAnsweredAsANameNoThingHoldsAsync(HillFarm farm, string tool)
    {
        const string NoOnesAddress = "nobody.here@example.org";
        // An editor's key, because a viewer's is refused reset_input before the Thing asked for is looked at.
        await using var server = await ServerUnderTest.StartAsync(ServerUnderTest.MyceliumFor(
            () => "editor", request => farm.Model.Answer(request) ?? new HttpResponseMessage(HttpStatusCode.NotFound)));

        var byTheAddress = await server.Client.CallToolAsync(tool, AskingFor(tool, Address));
        var byNoOnesAddress = await server.Client.CallToolAsync(tool, AskingFor(tool, NoOnesAddress));

        byTheAddress.IsError.Should().BeTrue();
        Whole(byTheAddress).Replace(Address, NoOnesAddress).Should().Be(Whole(byNoOnesAddress));
    }

    private static Dictionary<string, object?> AskingFor(string tool, string thing) => tool switch
    {
        "explain" => new() { ["thing"] = thing, ["figure"] = "rainfall" },
        "compare" => new() { ["things"] = new[] { thing, "Hill farm" } },
        "reset_input" => new() { ["thing"] = thing, ["input"] = "rainfall", ["reason"] = "the survey was redone" },
        "find_things" => new() { ["within"] = thing },
        _ => new() { ["thing"] = thing },
    };

    [Fact]
    public Task A_page_row_that_walks_from_a_project_to_its_contact_shows_no_personal_detail() =>
        APageRowThatReachesAContactShowsNoPersonalDetailAsync(drawsViews: false);

    [FactWhereTheViewIsBuilt]
    public Task What_a_view_is_handed_of_a_page_row_that_walks_to_a_contact_holds_no_personal_detail() =>
        APageRowThatReachesAContactShowsNoPersonalDetailAsync(drawsViews: true);

    private static async Task APageRowThatReachesAContactShowsNoPersonalDetailAsync(bool drawsViews)
    {
        const string Project = "00000000-0000-4000-8000-000000000201";
        const string Site = "00000000-0000-4000-8000-000000000202";
        const string Contact = "00000000-0000-4000-8000-000000000203";
        const string ProjectKind = "00000000-0000-4000-8000-000000000211";
        const string ContactKind = "00000000-0000-4000-8000-000000000212";
        const string Has = "00000000-0000-4000-8000-000000000221";
        const string AwaitingAReply = "ContactAwaitingAReply";
        var description = new JsonObject
        {
            ["title"] = "Projects",
            ["sections"] = new JsonArray(new JsonObject
            {
                ["widgets"] = new JsonArray(
                new JsonObject
                {
                    ["type"] = "table", ["title"] = "Awaiting a reply",
                    ["columns"] = new JsonArray(new JsonObject { ["key"] = "name", ["label"] = "Who" }),
                    ["rows"] = new JsonObject { ["kind"] = "stateList", ["state"] = AwaitingAReply },
                },
                new JsonObject
                {
                    ["type"] = "table", ["title"] = "Every project",
                    ["columns"] = new JsonArray(
                        new JsonObject { ["key"] = "name", ["label"] = "Project" }, new JsonObject { ["key"] = "holds", ["label"] = "Holds" }),
                    ["rows"] = new JsonObject
                    {
                        ["kind"] = "thingList", ["archetype"] = ProjectKind,
                        ["computed"] = new JsonArray(new JsonObject
                        {
                            ["key"] = "holds",
                            ["value"] = new JsonObject { ["kind"] = "related", ["via"] = new JsonArray(new JsonObject { ["predicate"] = Has }) },
                        }),
                    },
                }),
            }),
        };
        static JsonObject Text(string value) => new() { ["typeInfo"] = "vos.String", ["value"] = value };
        var selection = HandMadePages.SelectionWith(
            [
                HandMadePages.Thing(Project, "Hill farm project"), HandMadePages.Thing(Site, "Hill farm"),
                HandMadePages.Thing(Contact, Address, properties: new JsonObject { ["email"] = Text(Address), ["phone"] = Text(Phone) }),
                HandMadePages.Thing(ProjectKind, "Project", isKind: true), HandMadePages.Thing(ContactKind, "Contact", isKind: true),
                HandMadePages.Thing(Has, "has"), HandMadePages.Thing(PersonalDetailRole.ToString(), "personalDetail"),
            ],
            [
                (Has, HandMadePages.IsId, HandMadePages.PredicateKind), (Project, HandMadePages.IsId, ProjectKind),
                (Contact, HandMadePages.IsId, ContactKind), (Project, Has, Site), (Project, Has, Contact),
                (PersonalDetailRole.ToString(), HandMadePages.BindsId, ContactKind),
            ],
            (HandMadePages.FirstPageId, "Projects", description.ToJsonString()));
        await using var server = await ServerUnderTest.StartAsync(ServerUnderTest.MyceliumFor(() => "viewer", request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? ServerUnderTest.Json($$"""{"watermark":1,"snapshot":{{selection}}}""")
                : request.RequestUri.AbsolutePath == "/api/things" && request.RequestUri.Query.Contains($"boundBy={PersonalDetailRole}")
                    ? ServerUnderTest.Json($$"""{"Id":"{{ContactKind}}","Name":"Contact"}""")
                    : request.RequestUri.AbsolutePath == $"/api/states/{AwaitingAReply}/things"
                        ? ServerUnderTest.Json($$"""{"StateName":"{{AwaitingAReply}}","Things":[{"Id":"{{Contact}}","Name":"{{Address}}"}]}""")
                        : new HttpResponseMessage(HttpStatusCode.NotFound)),
            drawsViews ? APageIsHandedToAViewTests.DrawingViews() : null);

        var answer = await server.Client.CallToolAsync("read_page", new Dictionary<string, object?> { ["page"] = HandMadePages.FirstPageId });

        answer.IsError.Should().NotBe(true, Whole(answer));
        Whole(answer).Should().Contain("Hill farm project").And.NotContain(Address).And.NotContain(Phone);
        if (!drawsViews) return;

        var handed = JsonSerializer.Serialize(answer.StructuredContent);
        handed.Should().Contain("Hill farm project").And.Contain($"/api/states/{AwaitingAReply}/things").And.NotContain(Contact);
    }

    [Fact]
    public async Task The_service_calls_on_a_project_name_a_contact_waiting_for_it_only_as_withheld()
    {
        const string Project = "00000000-0000-4000-8000-000000000301";
        const string Contact = "00000000-0000-4000-8000-000000000302";
        const string ContactKind = "00000000-0000-4000-8000-000000000311";
        const string ConnectionKind = "00000000-0000-4000-8000-000000000312";
        const string Awaits = "00000000-0000-4000-8000-000000000321";
        var awaitedThing = ServiceCalls.AwaitedThingRole.ToString();
        var selection = HandMadePages.SelectionWith(
            [
                HandMadePages.Thing(Project, "Hill farm project"), HandMadePages.Thing(Contact, Address),
                HandMadePages.Thing(ContactKind, "Contact", isKind: true), HandMadePages.Thing(ConnectionKind, "Connection", isKind: true),
                HandMadePages.Thing(Awaits, "awaits"), HandMadePages.Thing(PersonalDetailRole.ToString(), "personalDetail"),
                HandMadePages.Thing(awaitedThing, "awaitedThing"),
            ],
            [
                (Contact, HandMadePages.IsId, ContactKind), (Contact, Awaits, Project),
                (PersonalDetailRole.ToString(), HandMadePages.BindsId, ContactKind), (awaitedThing, HandMadePages.BindsId, Awaits),
            ]);
        await using var server = await ServerUnderTest.StartAsync(ServerUnderTest.MyceliumFor(() => "viewer", request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? ServerUnderTest.Json($$"""{"watermark":1,"snapshot":{{selection}}}""")
                : request.RequestUri.AbsolutePath == $"/api/things/{Project}"
                    ? ServerUnderTest.Json($$"""{"Id":"{{Project}}","Name":"Hill farm project"}""")
                    : request.RequestUri.Query == $"?boundBy={PersonalDetailRole}"
                        ? ServerUnderTest.Json($$"""{"Id":"{{ContactKind}}","Name":"Contact"}""")
                        : request.RequestUri.Query == $"?boundBy={ServiceCalls.ConnectionRole}"
                            ? ServerUnderTest.Json($$"""{"Id":"{{ConnectionKind}}","Name":"Connection"}""")
                            : new HttpResponseMessage(HttpStatusCode.NotFound)));

        var answer = await server.Client.CallToolAsync("show_calls", new Dictionary<string, object?> { ["thing"] = Project });

        answer.IsError.Should().NotBe(true, Whole(answer));
        ShouldBeWithheld(answer);
        Whole(answer).Should().Contain("Hill farm project");
    }

    private const string RelationshipToTheContact = "00000000-0000-4000-9000-000000000431";
    private const string RelationshipToTheSite = "00000000-0000-4000-9000-000000000432";
    private const string SiteHeldSince = "2019";

    private static Task<ServerUnderTest> AProjectRelatedToItsSiteAndItsContact()
    {
        const string Project = "00000000-0000-4000-8000-000000000401";
        const string Contact = "00000000-0000-4000-8000-000000000402";
        const string Site = "00000000-0000-4000-8000-000000000403";
        const string ContactKind = "00000000-0000-4000-8000-000000000411";
        const string Has = "00000000-0000-4000-8000-000000000421";
        var selection = HandMadePages.SelectionWith(
            [HandMadePages.Thing(Contact, Address), HandMadePages.Thing(ContactKind, "Contact", isKind: true)],
            [(Contact, HandMadePages.IsId, ContactKind)]);
        HttpResponseMessage Relationship(string id, string target) => ServerUnderTest.Json(
            $$$"""{"Id":"{{{id}}}","SubjectId":"{{{Project}}}","PredicateId":"{{{Has}}}","TargetId":"{{{target}}}","Properties":{}}""");
        HttpResponseMessage Held(string value) =>
            ServerUnderTest.Json($$"""{"Path":"held","Value":"{{value}}","Type":"vos.String","IsInherited":false}""");

        return ServerUnderTest.StartAsync(ServerUnderTest.MyceliumFor(() => "viewer", request =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/snapshots" => ServerUnderTest.Json($$"""{"watermark":1,"snapshot":{{selection}}}"""),
                "/api/things" when request.RequestUri.Query == $"?boundBy={PersonalDetailRole}" =>
                    ServerUnderTest.Json($$"""{"Id":"{{ContactKind}}","Name":"Contact"}"""),
                "/api/relationships/" + RelationshipToTheContact => Relationship(RelationshipToTheContact, Contact),
                "/api/relationships/" + RelationshipToTheSite => Relationship(RelationshipToTheSite, Site),
                "/api/relationships/" + RelationshipToTheContact + "/properties/by-path/held" => Held(Phone),
                "/api/relationships/" + RelationshipToTheSite + "/properties/by-path/held" => Held(SiteHeldSince),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            }));
    }

    private static ValueTask<CallToolResult> ReadHeldOnAsync(ServerUnderTest server, string relationship) =>
        server.Client.CallToolAsync("read_property", new Dictionary<string, object?> { ["relationship"] = relationship, ["path"] = "held" });

    [Fact]
    public async Task A_property_of_a_relationship_to_a_contact_is_refused_as_withheld()
    {
        await using var server = await AProjectRelatedToItsSiteAndItsContact();

        var answer = await ReadHeldOnAsync(server, RelationshipToTheContact);

        answer.IsError.Should().BeTrue(Whole(answer));
        ShouldBeWithheld(answer);
    }

    [Fact]
    public async Task A_property_of_a_relationship_touching_no_contact_is_read_in_a_model_that_marks_its_contacts()
    {
        await using var server = await AProjectRelatedToItsSiteAndItsContact();

        var answer = await ReadHeldOnAsync(server, RelationshipToTheSite);

        answer.IsError.Should().NotBe(true, Whole(answer));
        Whole(answer).Should().Contain(SiteHeldSince);
    }

    [Fact]
    public async Task A_property_of_a_relationship_the_model_does_not_hold_is_answered_as_nothing_at_the_path()
    {
        await using var server = await AProjectRelatedToItsSiteAndItsContact();

        var answer = await ReadHeldOnAsync(server, "00000000-0000-4000-9000-000000000439");

        answer.IsError.Should().BeTrue(Whole(answer));
        Whole(answer).Should().Contain(ThingTools.NothingAtThePath);
    }

    [Fact]
    public async Task A_name_a_contact_shares_with_one_other_Thing_is_answered_as_that_Thing()
    {
        var farm = AHillFarm();
        var other = farm.Model.Thing(Address);
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync("get_thing", new Dictionary<string, object?> { ["thing"] = Address });

        answer.IsError.Should().NotBe(true, Whole(answer));
        Whole(answer).Should().Contain(other.ToString()).And.NotContain(farm.Contact.ToString()).And.NotContain(Phone);
    }

    [Fact]
    public async Task A_name_a_contact_shares_with_several_other_Things_lists_only_them()
    {
        var farm = AHillFarm();
        var first = farm.Model.Thing(Address);
        var second = farm.Model.Thing(Address);
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync("get_thing", new Dictionary<string, object?> { ["thing"] = Address });

        answer.IsError.Should().BeTrue(Whole(answer));
        Whole(answer).Should().Contain(first.ToString()).And.Contain(second.ToString()).And.NotContain(farm.Contact.ToString());
    }

    private static readonly Guid ContactOnAPage = Guid.Parse("00000000-0000-4000-8000-000000000501");
    private static readonly Guid ProjectOnAPage = Guid.Parse("00000000-0000-4000-8000-000000000502");

    private static (MyceliumPageReads Reads, MockHttpMessageHandler Mycelium) PageReadsWithholdingTheContact(string answer)
    {
        var mycelium = new MockHttpMessageHandler(request => request.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenRoute.Granted(ServerUnderTest.TokenFor("viewer"))
            : ServerUnderTest.Json(answer));
        var personal = new PersonalDetails("Contact", new HashSet<Guid> { ContactOnAPage });
        return (new MyceliumPageReads(ServerProgram.ClientFor(ServerUnderTest.MyceliumUrl, ServerUnderTest.ApiKey, mycelium), personal), mycelium);
    }

    public static TheoryData<string, string, string?> PageReadsNamingTheContact => new()
    {
        { "GET", $"/api/things/{ContactOnAPage}/ranges", null },
        { "POST", "/api/temporal/reduce", $$"""{"thingId":"{{ContactOnAPage}}","property":"phone","windowSeconds":86400}""" },
        { "POST", "/api/temporal/aggregate", """{"function":"Count","memberType":"Contact","timestampProperty":"receivedAt","windowSeconds":86400,"bucketSeconds":3600}""" },
        { "POST", "/api/endpoints/replies", $$"""{"to":"{{ContactOnAPage}}"}""" },
        { "POST", "/api/endpoints/replies", $$"""{"to":["{{ProjectOnAPage}}","{{ContactOnAPage}}"]}""" },
        { "POST", "/api/endpoints/replies", ContactOnAPage.ToString() },
    };

    [Theory]
    [MemberData(nameof(PageReadsNamingTheContact))]
    public async Task A_page_read_naming_a_contact_or_its_kind_is_refused_as_withheld_and_never_asked(string method, string path, string? body)
    {
        var (reads, mycelium) = PageReadsWithholdingTheContact($$"""{"Name":"{{Address}}","phone":"{{Phone}}"}""");

        Func<Task<string>> reading = () =>
            method == "GET" ? reads.GetAsync(path, CancellationToken.None) : reads.PostAsync(path, body!, CancellationToken.None);

        await reading.Should().ThrowAsync<InvalidOperationException>().WithMessage("*withheld*");
        reads.Refused.Should().ContainSingle().Which.Should().Contain("withheld");
        mycelium.Requests.Should().NotContain(request => request.RequestUri!.AbsolutePath == path);
    }

    [Fact]
    public async Task A_service_answer_leaves_out_every_entry_naming_a_contact()
    {
        var (reads, _) = PageReadsWithholdingTheContact(
            $$"""{"rows":[{"id":"{{ContactOnAPage}}","name":"{{Address}}"},{"id":"{{ProjectOnAPage}}","name":"Hill farm project"}]}""");

        var answer = await reads.PostAsync("/api/endpoints/replies", $$"""{"project":"{{ProjectOnAPage}}"}""", CancellationToken.None);

        answer.Should().Contain("Hill farm project").And.NotContain(Address);
    }

    [Fact]
    public async Task A_service_answer_that_is_not_JSON_is_passed_on_as_it_came()
    {
        var (reads, _) = PageReadsWithholdingTheContact("accepted");

        var answer = await reads.PostAsync("/api/endpoints/replies", $$"""{"project":"{{ProjectOnAPage}}"}""", CancellationToken.None);

        answer.Should().Be("accepted");
    }

    [Fact]
    public void A_service_call_whose_connection_service_or_watcher_is_a_contact_names_it_only_as_withheld()
    {
        var contact = new NamedThing(ContactOnAPage, Address);
        var project = new NamedThing(ProjectOnAPage, "Hill farm project");
        var call = new ServiceCall(
            Guid.Parse("00000000-0000-4000-8000-000000000503"), contact, contact, "a person", false, null, "Done", false, false, 1,
            null, null, null, null, [contact, project]);

        var shown = ServiceCalls.Withholding(
            new ServiceCallsOnAThing(project, [call], []), new PersonalDetails("Contact", new HashSet<Guid> { ContactOnAPage }));

        var shownCall = shown.Calls.Should().ContainSingle().Subject;
        shownCall.Connection.Should().Be(contact with { Name = PersonalDetails.Withheld });
        shownCall.Service.Should().Be(contact with { Name = PersonalDetails.Withheld });
        shownCall.AlsoWatching.Should().Equal(contact with { Name = PersonalDetails.Withheld }, project);
    }

    [Fact]
    public async Task A_page_read_naming_no_contact_is_answered_as_the_platform_answered_it()
    {
        const string Answered = """{"Name":"Hill farm project","rainfall":412}""";
        var (reads, _) = PageReadsWithholdingTheContact(Answered);

        var answer = await reads.PostAsync(
            "/api/temporal/reduce", $$"""{"thingId":"{{ProjectOnAPage}}","property":"rainfall","windowSeconds":86400}""", CancellationToken.None);

        answer.Should().Be(Answered);
    }

    [Fact]
    public async Task A_model_that_marks_no_personal_details_answers_its_contacts_as_before()
    {
        var farm = AHillFarm(marksItsPersonalDetails: false);
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync("get_thing", new Dictionary<string, object?> { ["thing"] = farm.Contact.ToString() });

        answer.IsError.Should().NotBe(true);
        Whole(answer).Should().Contain(Address).And.Contain(Phone);
    }
}
