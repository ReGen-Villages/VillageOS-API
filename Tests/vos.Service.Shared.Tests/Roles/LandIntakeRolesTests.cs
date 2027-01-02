using FluentAssertions;
using vos.Service.Shared.Roles;
using Xunit;

namespace vos.Service.Shared.Tests.Roles;

// The identifiers are written out beside their words so a reader of the file sees both, and this holds the two
// together: a role whose identifier is not the standard version 5 identifier of its word would select a Thing no
// template declares, and every reader of that role would find the model binding nothing.
public class LandIntakeRolesTests
{
    private static readonly IReadOnlyList<Role> Roles = [.. LandIntakeRoles.All, .. PlatformRoles.All];

    public static IEnumerable<object[]> EveryRole() => Roles.Select(role => new object[] { role });

    [Theory]
    [MemberData(nameof(EveryRole))]
    public void A_role_is_identified_by_the_version_5_identifier_of_its_word(Role role)
    {
        role.Id.Should().Be(RoleIdentity.Of(role.Word), $"the role {role.Word}");
    }

    [Fact]
    public void No_two_roles_share_a_word_or_an_identifier()
    {
        Roles.Select(role => role.Word).Should().OnlyHaveUniqueItems();
        Roles.Select(role => role.Id).Should().OnlyHaveUniqueItems();
    }

    // The identifiers the platform's templates declare, copied from land-intake.template.json,
    // site-analysis.template.json and open-data-sources.template.json, so a derivation that drifted from the platform's would be caught here.
    [Theory]
    [InlineData("siteStudy", "e9036a23-21c1-5956-b0d8-a212e8ad8272")]
    [InlineData("proposedSite", "ac8f6596-7dd4-53bb-bcc9-01d3f7b78b5b")]
    [InlineData("placeNesting", "c3c9edde-b271-5a52-8f23-cc6bae9ea1d1")]
    [InlineData("rulesBinding", "2a001af2-68af-55fa-ad18-91d29d3de4d6")]
    [InlineData("shownUnder", "70b382c6-edfa-5295-9b43-de0471b147a4")]
    [InlineData("appliesTo", "793e1740-4d2f-5224-8fdb-e966530860bb")]
    [InlineData("covers", "c899aca2-c5e3-5668-9122-62719a431d96")]
    [InlineData("resolvedBy", "ef723e95-87a4-576e-9ef2-bd060f75e249")]
    [InlineData("resolvesOnto", "3ad9e09e-0a78-5e86-9a24-40ff47fccf3f")]
    [InlineData("historySource", "db993771-bdc0-513f-a5c2-dab3e999471d")]
    [InlineData("slopeClass", "5d4a58bc-6177-5b10-8619-f78851d54173")]
    [InlineData("slopeClassShare", "35b8a44c-d5ff-5dc3-bc31-d53e596854a8")]
    [InlineData("aspectDirection", "ee170eb3-5323-5601-88be-9c764477c447")]
    [InlineData("aspectShare", "eaff61c7-9ed9-5c26-9040-42c88f5d8f99")]
    [InlineData("landCoverRaster", "e04416cd-ece6-5a3b-895f-5a550f4a1065")]
    [InlineData("licence", "bfb62f83-4059-5c4d-93bb-2f2cee7a4e6f")]
    [InlineData("holding", "d04c93e4-ff1c-50f8-92bb-facbf2c208ff")]
    [InlineData("sharedBetweenGroups", "71a1cb8c-47ee-50a1-a6d2-b96e82e2f870")]
    [InlineData("awaitingDiscovery", "27ac891f-4f5e-5c34-8aee-f64dc4c1e120")]
    [InlineData("entityKind", "22867a92-fb79-54fd-b024-eb52e0c66bc7")]
    [InlineData("adjustableBy", "7c909c7b-521e-5266-a5da-e391d8b84543")]
    [InlineData("submitter", "5059dc1b-9e15-57e7-872b-66426c15f266")]
    [InlineData("highestHeldBy", "08a322e3-69d2-58aa-878d-a5640708515e")]
    [InlineData("overlayCategory", "08efd0e6-e68f-5a8c-ae1d-cbd3ece427ec")]
    [InlineData("villageElement", "9ffb0852-e892-5fa2-8176-2461555237f7")]
    [InlineData("animalHerd", "4c600427-95b6-5aed-9aeb-3b6a716e89e5")]
    [InlineData("reservoir", "42272bdf-41f8-500a-90fe-9c1097c09293")]
    [InlineData("apartmentType", "538beb9e-4af8-5822-bd0e-b702a957d8ce")]
    [InlineData("foodCoverageLevel", "62ec0235-6c67-51d1-9623-f2a0408da00c")]
    [InlineData("systemLand", "44eadfc1-0fdb-519b-8f87-01e1c9ed2755")]
    [InlineData("villageEntrance", "5e9633a4-947b-5e98-a60f-8d1205cbe2da")]
    [InlineData("assumptionGroup", "392253d4-13ad-5ca5-85f3-b6355851d8ec")]
    [InlineData("groupedUnder", "ded90924-1379-55e3-aa56-05bf8a4f3889")]
    [InlineData("licenceState", "0a3f3dc6-1eb1-548e-9d3a-a91f199dcb21")]
    [InlineData("inState", "d82aa2a0-f30e-5a15-be17-c7ad66d0deea")]
    [InlineData("licenceHeld", "278df66e-19b5-5a68-b010-60f115411017")]
    [InlineData("submitterProVillagePage","efa2310e-df63-5454-bd80-1f3a975b5e63")]
    [InlineData("submitterProLayoutPage", "381caf4a-3745-5607-85cf-acf9bb147118")]
    [InlineData("publicPagePostPause", "15b8523d-2def-59f4-90bc-9ddd66f6dda5")]
    [InlineData("yearsComparedBy", "7be0ee8f-50c8-562d-8abb-6f5bd4807125")]
    [InlineData("sharedWhereEqual", "2db17f63-dc25-550c-840a-50e68c49ea19")]
    public void The_derivation_agrees_with_the_identifiers_the_templates_declare(string word, string declared)
    {
        RoleIdentity.Of(word).Should().Be(Guid.Parse(declared));
    }
}
