using System.Text.Json;
using FluentAssertions;
using ModelContextProtocol.Protocol;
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
        model.Relate(contact, model.Is, contactKind);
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
    public async Task A_model_that_marks_no_personal_details_answers_its_contacts_as_before()
    {
        var farm = AHillFarm(marksItsPersonalDetails: false);
        await using var server = await ServerOn(farm.Model);

        var answer = await server.Client.CallToolAsync("get_thing", new Dictionary<string, object?> { ["thing"] = farm.Contact.ToString() });

        answer.IsError.Should().NotBe(true);
        Whole(answer).Should().Contain(Address).And.Contain(Phone);
    }
}
