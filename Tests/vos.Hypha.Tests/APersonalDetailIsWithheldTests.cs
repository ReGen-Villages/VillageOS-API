using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using ModelContextProtocol.Protocol;
using vos.Hypha.Tests.Pages;
using vos.Hypha.Tools.Process;
using Xunit;
using static vos.Hypha.Tests.AThingsRelationshipsAreListedAndWalkedTests;

namespace vos.Hypha.Tests;

public class APersonalDetailIsWithheldTests
{
    private static readonly Guid PersonalDetailRole = Guid.Parse("2e154d0e-6477-5e2b-9d61-faf40f7d39d1");
    private const string Address = "rowan.ashdown@example.org";
    private const string Phone = "+44 20 7946 0123";

    private sealed record HillFarm(AModelHeld Model, Guid Project, Guid Contact);

    private static HillFarm AHillFarm(bool marksItsPersonalDetails = true)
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
    public async Task A_contact_asked_for_by_its_email_address_is_answered_as_a_name_no_Thing_holds(string tool)
    {
        const string NoOnesAddress = "nobody.here@example.org";
        var farm = AHillFarm();
        await using var server = await ServerOn(farm.Model);

        var byTheAddress = await server.Client.CallToolAsync(tool, new Dictionary<string, object?> { ["thing"] = Address });
        var byNoOnesAddress = await server.Client.CallToolAsync(tool, new Dictionary<string, object?> { ["thing"] = NoOnesAddress });

        byTheAddress.IsError.Should().BeTrue();
        Whole(byTheAddress).Replace(Address, NoOnesAddress).Should().Be(Whole(byNoOnesAddress));
    }

    [Fact]
    public async Task A_page_row_that_walks_from_a_project_to_its_contact_shows_no_personal_detail()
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
                        ["kind"] = "thingList", ["archetype"] = "Project",
                        ["computed"] = new JsonArray(new JsonObject
                        {
                            ["key"] = "holds",
                            ["value"] = new JsonObject { ["kind"] = "related", ["via"] = new JsonArray(new JsonObject { ["predicate"] = "has" }) },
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
                        : new HttpResponseMessage(HttpStatusCode.NotFound)));

        var answer = await server.Client.CallToolAsync("read_page", new Dictionary<string, object?> { ["page"] = HandMadePages.FirstPageId });

        answer.IsError.Should().NotBe(true, Whole(answer));
        Whole(answer).Should().Contain("Hill farm project").And.NotContain(Address).And.NotContain(Phone);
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
