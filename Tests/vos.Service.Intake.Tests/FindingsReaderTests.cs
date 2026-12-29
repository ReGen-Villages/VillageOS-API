using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.Service.Intake.Tests;

// What a submitter's page is drawn from, and — the half that matters more — what it is not. Read over a
// snapshot in the shape the broker writes one, because the answer carries that shape through untouched.
public class FindingsReaderTests
{
    private static readonly Guid ThisContact = BrokerSnapshot.ContactOf(WillowBend.SubmissionId);
    private static readonly Guid ThisSite = BrokerSnapshot.SiteOf(WillowBend.SubmissionId);
    private static readonly Guid OtherSite = BrokerSnapshot.SiteOf(BrokerSnapshot.OtherSubmissionId);

    public static TheoryData<string, string> EachPage() => new()
    {
        { LandIntakeRoles.SubmitterProDataPage.Word, BrokerSnapshot.PageSpecification },
        { LandIntakeRoles.SubmitterLiteDataPage.Word, BrokerSnapshot.LitePageSpecification },
    };

    private static Role Page(string word) => LandIntakeRoles.SubmitterPages.Single(role => role.Word == word);

    [Theory]
    [MemberData(nameof(EachPage))]
    public void It_reads_the_page_asked_for_and_the_address_the_submission_names(string page, string specification)
    {
        using var model = BrokerSnapshot.WithTwoSubmissions().Parsed();

        var declared = FindingsReader.ReadDeclarations(model.RootElement, ThisContact, Page(page));

        declared.Specification.Should().Be(specification);
        declared.PersonalDetailArchetype.Should().Be(BrokerSnapshot.ContactArchetype);
        declared.ContactAddress.Should().Be(BrokerSnapshot.AddressOn("Willow Bend"));
    }

    // A deployment that was never seeded for this, not a request anybody can correct.
    [Fact]
    public void It_reads_the_name_of_the_range_the_awaiting_discovery_role_binds()
    {
        var range = Guid.NewGuid();
        using var model = BrokerSnapshot.WithTwoSubmissions()
            .Thing(range, "FirstReadOutstanding")
            .Bound(LandIntakeRoles.AwaitingDiscovery, range)
            .Parsed();

        var declared = FindingsReader.ReadDeclarations(model.RootElement, ThisContact, LandIntakeRoles.SubmitterProDataPage);

        declared.AwaitingDiscoveryState.Should().Be("FirstReadOutstanding");
    }

    [Fact]
    public void It_reads_no_state_from_a_model_binding_the_awaiting_discovery_role_to_two_ranges()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        using var model = BrokerSnapshot.WithTwoSubmissions()
            .Thing(first, "FirstReadOutstanding")
            .Thing(second, "SecondReadOutstanding")
            .Bound(LandIntakeRoles.AwaitingDiscovery, first)
            .Bound(LandIntakeRoles.AwaitingDiscovery, second)
            .Parsed();

        var declared = FindingsReader.ReadDeclarations(model.RootElement, ThisContact, LandIntakeRoles.SubmitterProDataPage);

        declared.AwaitingDiscoveryState.Should().BeNull();
    }

    [Fact]
    public void A_state_held_by_another_thing_the_site_reaches_is_not_the_sites_own()
    {
        var study = BrokerSnapshot.StudyOf(WillowBend.SubmissionId);
        using var whole = BrokerSnapshot.WithTwoSubmissions()
            .InState(ThisSite, "EveryReadAnswered")
            .InState(study, "FirstReadOutstanding")
            .Parsed();
        using var model = OnlyReaching(whole.RootElement, ThisSite);
        var things = FindingsReader.ThingsToAnswerWith(model.RootElement, BrokerSnapshot.ContactArchetype);

        Identifiers(things).Should().Contain(study);
        FindingsReader.HoldsState(things, ThisSite, "FirstReadOutstanding").Should().BeFalse();
    }

    [Fact]
    public void It_refuses_a_model_binding_the_page_asked_for_to_nothing()
    {
        using var model = BrokerSnapshot.WithTwoSubmissions().Unbound(LandIntakeRoles.SubmitterProDataPage).Parsed();

        var refusal = Assert.Throws<ModelNotSeededError>(() =>
            FindingsReader.ReadDeclarations(model.RootElement, ThisContact, LandIntakeRoles.SubmitterProDataPage));

        refusal.Message.Should().Contain(LandIntakeRoles.SubmitterProDataPage.Word);
    }

    [Fact]
    public void It_refuses_a_model_binding_the_personal_detail_role_to_nothing()
    {
        using var model = BrokerSnapshot.WithTwoSubmissions().Unbound(FindingsReader.PersonalDetailRole).Parsed();

        var refusal = Assert.Throws<ModelNotSeededError>(() =>
            FindingsReader.ReadDeclarations(model.RootElement, ThisContact, LandIntakeRoles.SubmitterProDataPage));

        refusal.Message.Should().Contain(FindingsReader.PersonalDetailRole.Word);
    }

    // Which of them was meant is not this service's to guess, and guessing would draw one submitter a page
    // somebody authored for a different reader.
    [Fact]
    public void It_refuses_a_model_binding_the_page_asked_for_to_two_pages()
    {
        var secondPage = Guid.NewGuid();
        using var model = BrokerSnapshot.WithTwoSubmissions()
            .Thing(secondPage, "A second page", properties: new Dictionary<string, object>
            {
                [FindingsReader.SpecificationProperty] = new { typeInfo = "vos.String", value = "{}" },
            })
            .Bound(LandIntakeRoles.SubmitterProDataPage, secondPage)
            .Parsed();

        Assert.Throws<ModelNotSeededError>(() =>
            FindingsReader.ReadDeclarations(model.RootElement, ThisContact, LandIntakeRoles.SubmitterProDataPage));
    }

    [Fact]
    public void It_refuses_a_model_binding_the_personal_detail_role_to_two_archetypes()
    {
        var people = Guid.NewGuid();
        using var model = BrokerSnapshot.WithTwoSubmissions()
            .Thing(people, "People", isArchetype: true)
            .Bound(FindingsReader.PersonalDetailRole, people)
            .Parsed();

        Assert.Throws<ModelNotSeededError>(() =>
            FindingsReader.ReadDeclarations(model.RootElement, ThisContact, LandIntakeRoles.SubmitterProDataPage));
    }

    // Only the declared pages may be asked for, so a request cannot reach the personal-detail archetype, or any
    // other Thing a project binds, by naming its role.
    [Theory]
    [InlineData("f7976253-aff8-5f8e-b5cf-dd822312c2ee", "submitterProDataPage")]
    [InlineData("5bf9dc23-f819-5480-9cc4-b57cec64540c", "submitterLiteDataPage")]
    [InlineData("953d7334-e109-5e42-ac34-6b6addfbe680", "submitterLocationPage")]
    [InlineData("efa2310e-df63-5454-bd80-1f3a975b5e63", "submitterProVillagePage")]
    [InlineData("381caf4a-3745-5607-85cf-acf9bb147118", "submitterProLayoutPage")]
    [InlineData("2e154d0e-6477-5e2b-9d61-faf40f7d39d1", null)]
    [InlineData("3a2e1317-ea1d-5f38-be9d-6c2faf0a30a7", null)]
    [InlineData("0f6a3b2c-9d1e-4f8a-b7c6-5e4d3c2b1a09", null)]
    [InlineData(null, null)]
    public void Only_a_declared_page_role_is_offered(string? asked, string? offered)
    {
        (FindingsReader.OfferedPage(asked is null ? null : Guid.Parse(asked))?.Word).Should().Be(offered);
    }

    // The address alone needs no page, so a model binding none still answers whose submission it is.
    [Fact]
    public void The_contacts_address_is_read_with_no_role_bound()
    {
        using var model = BrokerSnapshot.WithTwoSubmissions()
            .Unbound(LandIntakeRoles.SubmitterProDataPage)
            .Unbound(LandIntakeRoles.SubmitterLiteDataPage)
            .Unbound(FindingsReader.PersonalDetailRole)
            .Parsed();

        FindingsReader.ReadContactAddress(model.RootElement, ThisContact).Should().Be(BrokerSnapshot.AddressOn("Willow Bend"));
    }

    [Fact]
    public void A_contact_holding_nothing_has_no_address()
    {
        using var model = BrokerSnapshot.WithTwoSubmissions().Without(ThisContact).Thing(ThisContact, "Willow Bend Contact").Parsed();

        FindingsReader.ReadContactAddress(model.RootElement, ThisContact).Should().BeNull();
    }

    [Fact]
    public void A_contact_whose_overrides_name_no_address_has_none()
    {
        using var model = BrokerSnapshot.WithTwoSubmissions()
            .Without(ThisContact)
            .Thing(ThisContact, "Willow Bend Contact", overriding: new Dictionary<string, object>
            {
                ["preferredLanguage"] = new { typeInfo = "vos.String", value = "pt" },
            })
            .Parsed();

        FindingsReader.ReadContactAddress(model.RootElement, ThisContact).Should().BeNull();
    }

    [Fact]
    public void It_refuses_a_page_carrying_no_specification()
    {
        var bare = Guid.NewGuid();
        using var model = BrokerSnapshot.WithTwoSubmissions()
            .Unbound(LandIntakeRoles.SubmitterProDataPage)
            .Thing(bare, "A page with nothing to draw")
            .Bound(LandIntakeRoles.SubmitterProDataPage, bare)
            .Parsed();

        var refusal = Assert.Throws<ModelNotSeededError>(() =>
            FindingsReader.ReadDeclarations(model.RootElement, ThisContact, LandIntakeRoles.SubmitterProDataPage));

        refusal.Message.Should().Contain($"carries no '{FindingsReader.SpecificationProperty}'");
    }

    [Fact]
    public void A_contact_the_model_does_not_hold_has_no_address()
    {
        using var model = BrokerSnapshot.WithTwoSubmissions().Without(ThisContact).Parsed();

        FindingsReader.ReadContactAddress(model.RootElement, ThisContact).Should().BeNull();
    }

    // The one contact and nothing it relates to: its relationships would say what its site holds, to a read that
    // answers nobody.
    [Fact]
    public void The_address_read_asks_for_the_one_contact_and_nothing_else()
    {
        var selector = FindingsReader.ContactSelector(ThisContact);

        selector.Ids.Should().Equal(ThisContact);
        selector.Names.Should().BeNull();
        selector.Traverse.Should().BeNull();
        selector.IncludeRelationships.Should().BeFalse();
        selector.IncludeIsAncestors.Should().BeFalse();
        selector.Types.Should().BeNull();
        selector.All.Should().BeFalse();
    }

    // The roles are what the reader asks for, so a model calling its page and its contact archetype anything
    // still answers — and the binding is read off the role Thing's own relationship, never off a name.
    [Fact]
    public void It_reads_a_page_and_an_archetype_of_other_names_through_their_roles()
    {
        var page = Guid.NewGuid();
        var people = Guid.NewGuid();
        using var model = BrokerSnapshot.WithTwoSubmissions()
            .Unbound(LandIntakeRoles.SubmitterProDataPage).Unbound(FindingsReader.PersonalDetailRole)
            .Thing(page, "What the land says", properties: new Dictionary<string, object>
            {
                [FindingsReader.SpecificationProperty] = new { typeInfo = "vos.String", value = "{}" },
            })
            .Thing(people, "People", isArchetype: true)
            .Bound(LandIntakeRoles.SubmitterProDataPage, page)
            .Bound(FindingsReader.PersonalDetailRole, people)
            .Parsed();

        var declared = FindingsReader.ReadDeclarations(model.RootElement, ThisContact, LandIntakeRoles.SubmitterProDataPage);

        declared.Specification.Should().Be("{}");
        declared.PersonalDetailArchetype.Should().Be(people);
    }

    // The role Things by identifier with their bindings followed, the one contact, and only the `binds`
    // relationships: the contact's own relationships would say what its site holds, to a read that answers
    // nobody.
    [Fact]
    public void The_declaration_read_asks_for_the_page_asked_for_the_two_roles_it_reads_and_the_one_contact_and_nothing_else()
    {
        var selector = FindingsReader.DeclarationSelector(ThisContact, LandIntakeRoles.SubmitterLiteDataPage);

        selector.Ids.Should().Equal(
            ThisContact, LandIntakeRoles.SubmitterLiteDataPage.Id, FindingsReader.PersonalDetailRole.Id,
            LandIntakeRoles.AwaitingDiscovery.Id);
        selector.Names.Should().Equal(RoleBindings.BindsPredicateName);
        selector.Traverse.Should().Equal(RoleBindings.FollowBindings);
        selector.Relationships.Should().Equal(RoleBindings.CarryBindings);
        selector.IncludeIsAncestors.Should().BeFalse();
        selector.Types.Should().BeNull();
        selector.All.Should().BeFalse();
    }

    private static readonly string Has = BrokerSnapshot.HasPredicate.ToString();
    private static readonly string ObtainedBy = BrokerSnapshot.ObtainedByPredicate.ToString();
    private static readonly string Studies = BrokerSnapshot.StudiesPredicate.ToString();

    // Every predicate the page walks, in the direction it walks it — and the `is` relationship, without which no
    // Thing in the answer can be told what it is.
    [Fact]
    public void The_findings_read_follows_the_edges_the_page_walks_by_their_identifiers()
    {
        var selector = FindingsReader.FindingsSelector(ThisSite, BrokerSnapshot.PageSpecification);

        selector.Ids.Should().Equal(ThisSite, BrokerSnapshot.StudiesPredicate, BrokerSnapshot.HasPredicate, BrokerSnapshot.ObtainedByPredicate);
        selector.Names.Should().Equal("is");
        selector.Traverse!.Should().BeEquivalentTo(
        [
            new { Predicate = Has, Direction = "outgoing" },
            new { Predicate = ObtainedBy, Direction = "outgoing" },
            new { Predicate = Studies, Direction = "incoming" },
        ], options => options.ExcludingMissingMembers());
    }

    // Without rules the platform answers every relationship touching anything reached, and the archetypes are
    // reached through their members: every other submitter's study arrives as an `is` edge on the shared
    // archetype. The rules name the walked predicates in their walked directions, and `is` outgoing from what
    // was reached, which is the edge the reader finds personal details through.
    [Fact]
    public void The_findings_read_carries_only_the_relationships_the_page_walks()
    {
        var selector = FindingsReader.FindingsSelector(ThisSite, BrokerSnapshot.PageSpecification);

        selector.IncludeRelationships.Should().BeTrue();
        selector.IncludeIsAncestors.Should().BeTrue("the reader walks `is` edges to the archetype carrying personal details");
        selector.Relationships.Should().BeEquivalentTo(
        [
            new { Predicate = Has, Direction = "outgoing" },
            new { Predicate = ObtainedBy, Direction = "outgoing" },
            new { Predicate = Studies, Direction = "incoming" },
            new { Predicate = "is", Direction = "outgoing" },
        ], options => options.ExcludingMissingMembers());
    }

    [Fact]
    public void A_page_offering_levers_also_carries_the_edges_that_name_its_inputs()
    {
        var offeringLevers = BrokerSnapshot.PageSpecification.Replace(
            "\"reads\": \"the site makes what it uses\"",
            "\"reads\": \"the site makes what it uses\", \"levers\": {\"raise\": \"More {term}\", \"lower\": \"Less {term}\"}");

        var selector = FindingsReader.FindingsSelector(ThisSite, offeringLevers);

        selector.Relationships.Should().ContainEquivalentOf(
            new { Predicate = FindingsReader.NamesPropertyOfPredicate, Direction = "outgoing" }, options => options.ExcludingMissingMembers());
        selector.Relationships.Should().ContainEquivalentOf(
            new { Predicate = RoleBindings.BindsPredicateName, Direction = "outgoing" }, options => options.ExcludingMissingMembers());
    }

    [Fact]
    public void A_page_offering_levers_also_reads_the_names_its_inputs_are_given_and_the_archetypes_they_name()
    {
        var offeringLevers = BrokerSnapshot.PageSpecification.Replace(
            "\"reads\": \"the site makes what it uses\"",
            "\"reads\": \"the site makes what it uses\", \"levers\": {\"raise\": \"More {term}\", \"lower\": \"Less {term}\"}");

        var selector = FindingsReader.FindingsSelector(ThisSite, offeringLevers);

        selector.BoundTypes.Should().Equal(FindingsReader.PropertyNameRole.Id);
        selector.Ids.Should().StartWith([ThisSite, FindingsReader.PropertyNameRole.Id]);
        selector.Names.Should().Contain(FindingsReader.NamesPropertyOfPredicate)
            .And.Contain(RoleBindings.BindsPredicateName);
        selector.Traverse![^2].Should().BeEquivalentTo(
            new { Predicate = FindingsReader.NamesPropertyOfPredicate, Direction = "outgoing", Depth = 1 });
        selector.Traverse![^1].Should().Be(RoleBindings.FollowBindings);
    }

    [Fact]
    public void A_page_offering_no_levers_reads_no_names()
    {
        var selector = FindingsReader.FindingsSelector(ThisSite, BrokerSnapshot.PageSpecification);

        selector.BoundTypes.Should().BeNull();
        selector.Ids.Should().NotContain(FindingsReader.PropertyNameRole.Id);
        selector.Names.Should().NotContain(FindingsReader.NamesPropertyOfPredicate)
            .And.NotContain(RoleBindings.BindsPredicateName);
    }

    private const string ChosenAlong = "3b1c0f6e-52a7-4d0e-9d51-6f0f3f1f7a11";

    private const string AForm =
        $$"""{"type": "inputs", "fields": [{"property": "foodShare"}, {"predicate": "{{ChosenAlong}}"}]}""";

    private const string AnEditableTable =
        """{"type": "table", "rows": {"kind": "thingList", "archetype": "Home"}, "columns": [{"key": "count", "label": "Homes", "editable": true}]}""";

    private const string ATableOfFigures =
        """{"type": "table", "rows": {"kind": "thingList", "archetype": "Home"}, "columns": [{"key": "count", "label": "Homes", "editable": false}]}""";

    private const string Shares =
        """{"type": "shareBoxes", "rows": {"kind": "thingList", "archetype": "Allocation"}, "property": "share", "labelKey": "name", "colourKey": "colour"}""";

    private const string ACheckList =
        """{"type": "checkList", "rows": {"kind": "thingList", "archetype": "Element"}, "property": "chosen", "inForceKey": "included", "labelKey": "name", "groupKey": "group", "groups": []}""";

    private static string PageTaking(string widget) =>
        BrokerSnapshot.PageSpecification.Replace("\"widgets\": [", $"\"widgets\": [{widget}, ");

    [Theory]
    [InlineData(AForm)]
    [InlineData(AnEditableTable)]
    [InlineData(Shares)]
    [InlineData(ACheckList)]
    public void A_page_that_takes_edits_also_reads_who_may_set_each_input_what_bounds_it_and_where_its_value_comes_from(string widget)
    {
        var selector = FindingsReader.FindingsSelector(ThisSite, PageTaking(widget));

        Role[] followed =
        [
            LandIntakeRoles.AdjustableBy, LandIntakeRoles.HighestHeldBy, LandIntakeRoles.FallsBackTo, LandIntakeRoles.SourceStatus,
            LandIntakeRoles.RestsOn, LandIntakeRoles.MeasuredIn,
        ];
        Role[] recognised =
            [LandIntakeRoles.Submitter, LandIntakeRoles.Unsourced, LandIntakeRoles.NumberWithoutUnit, LandIntakeRoles.YesOrNo];
        selector.BoundTypes.Should().Equal(FindingsReader.PropertyNameRole.Id);
        selector.Names.Should().Contain(FindingsReader.NamesPropertyOfPredicate);
        selector.Ids.Should().Contain(followed.Concat(recognised).Select(role => role.Id));
        foreach (var role in followed)
        {
            selector.Traverse!.Should().Contain(rule => rule.PredicateRole == role.Id && rule.Direction == "outgoing" && rule.Depth == 1);
            selector.Relationships!.Should().Contain(rule => rule.PredicateRole == role.Id && rule.Direction == "outgoing");
        }
        selector.Traverse![^1].Should().Be(RoleBindings.FollowBindings);
    }

    [Fact]
    public void A_page_that_offers_a_choice_reads_who_may_make_it()
    {
        FindingsReader.FindingsSelector(ThisSite, PageTaking(AForm)).Ids.Should().Contain(Guid.Parse(ChosenAlong));
    }

    [Fact]
    public void A_choice_is_read_from_the_Thing_its_field_walks_to()
    {
        const string held = "9d2f6a80-1a51-4d4c-8f55-0c9b7f4c7b21";
        var form = $$"""{"type": "inputs", "fields": [{"via": [{"predicate": "{{held}}"}], "predicate": "{{ChosenAlong}}"}]}""";

        var followed = FindingsReader.FindingsSelector(ThisSite, PageTaking(form)).Traverse!.Select(rule => rule.Predicate).ToList();

        followed.IndexOf(held).Should().BeGreaterThanOrEqualTo(0);
        followed.LastIndexOf(ChosenAlong).Should().BeGreaterThan(followed.IndexOf(held));
        followed.Should().ContainSingle(predicate => predicate == ChosenAlong);
    }

    [Fact]
    public void A_page_that_takes_no_edits_reads_nothing_about_who_may_set_an_input()
    {
        foreach (var specification in (string[])[BrokerSnapshot.PageSpecification, PageTaking(ATableOfFigures)])
            FindingsReader.FindingsSelector(ThisSite, specification).Ids.Should()
                .NotContain(LandIntakeRoles.AdjustableBy.Id).And.NotContain(LandIntakeRoles.Submitter.Id);
    }

    [Fact]
    public void A_page_that_holds_the_names_of_its_inputs_asks_for_who_may_set_them_and_for_no_name_again()
    {
        var selector = FindingsReader.FindingsSelector(ThisSite, PageTaking(AForm), namesHeld: true);

        selector.BoundTypes.Should().BeNull();
        selector.Traverse.Should().NotContain(rule =>
            rule.Predicate == FindingsReader.NamesPropertyOfPredicate || rule.PredicateRole != null);
        selector.Relationships!.Where(rule => rule.PredicateRole != null).Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new RelationshipRule { PredicateRole = LandIntakeRoles.AdjustableBy.Id, Direction = "incoming" });
        selector.Ids.Should().Contain([FindingsReader.PropertyNameRole.Id, LandIntakeRoles.AdjustableBy.Id, LandIntakeRoles.Submitter.Id]);
    }

    [Fact]
    public void Who_may_set_an_input_is_answered_without_its_name_where_the_page_holds_that()
    {
        var (name, adjustableBy, submitter) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        using var model = new BrokerSnapshot()
            .Thing(adjustableBy, "adjustableBy").Thing(submitter, "Submitter")
            .Bound(LandIntakeRoles.AdjustableBy, adjustableBy).Bound(LandIntakeRoles.Submitter, submitter)
            .Relate(name, adjustableBy, submitter).Parsed();

        var marks = FindingsReader.WhoMaySetInputsNotAnswered(
            model.RootElement, FindingsReader.ThingsToAnswerWith(model.RootElement, BrokerSnapshot.ContactArchetype));

        marks.Should().ContainSingle().Which.GetProperty("SubjectId").GetGuid().Should().Be(name);
    }

    private static readonly Guid ClassNamedByIdentifier = Guid.NewGuid();

    private static readonly string PageBindingNamedThings = $$"""
        {"title": "Site submission",
         "sections": [{"title": "Climate", "widgets": [
           {"type": "heatmap", "title": "Temperature by hour",
            "value": {"kind": "history", "property": "temperatureCelsius", "steps": [{"fold": "monthOfYear,hourOfDay", "function": "Average"}]},
            "classes": [
              {"label": "Under 10", "to": {"kind": "property", "thing": "Under10DegreesCelsius", "property": "belowCelsius"}, "colour": "#9ec5f4"},
              {"label": "10 and over", "from": {"kind": "property", "thing": "{{ClassNamedByIdentifier}}", "property": "atLeastCelsius"}, "colour": "#3987e5"}]},
           {"type": "kpi", "title": "Stated area", "value": {"kind": "property", "thing": "$scope", "property": "statedAreaHectares"} }]}]}
        """;

    [Fact]
    public void A_thing_a_binding_names_is_read_by_its_identifier_and_not_by_a_name()
    {
        var selector = FindingsReader.FindingsSelector(ThisSite, PageBindingNamedThings);

        selector.Names.Should().NotContain("Under10DegreesCelsius").And.NotContain("$scope");
        selector.Ids.Should().Equal(ThisSite, ClassNamedByIdentifier);
    }

    private static readonly Guid CoverageRole = Guid.NewGuid();
    private static readonly Guid SourceRole = Guid.NewGuid();
    private static readonly Guid VariableRole = Guid.NewGuid();
    private static readonly Guid LicenceRole = Guid.NewGuid();

    private static string WithSources(string specification)
    {
        var page = JsonNode.Parse(specification)!.AsObject();
        page["sources"] = new JsonObject
        {
            ["coverage"] = CoverageRole.ToString(),
            ["source"] = SourceRole.ToString(),
            ["variable"] = VariableRole.ToString(),
            ["licence"] = LicenceRole.ToString(),
            ["resolvedAt"] = "resolvedAt",
            ["name"] = "wording",
            ["propertyName"] = "propertyName",
            ["credit"] = "creditLine",
        };
        return page.ToJsonString();
    }

    [Fact]
    public void A_page_writing_sources_follows_each_step_after_its_walks_by_the_role_that_binds_its_predicate()
    {
        var plain = FindingsReader.FindingsSelector(ThisSite, BrokerSnapshot.PageSpecification);

        var selector = FindingsReader.FindingsSelector(ThisSite, WithSources(BrokerSnapshot.PageSpecification));

        selector.Ids.Should().StartWith([ThisSite, CoverageRole, SourceRole, VariableRole, LicenceRole]);
        selector.Names.Should().Contain(RoleBindings.BindsPredicateName);
        selector.Traverse!.Take(plain.Traverse!.Count).Should().BeEquivalentTo(plain.Traverse, options => options.WithStrictOrdering());
        selector.Traverse!.Skip(plain.Traverse!.Count).Should().BeEquivalentTo(
            [
                new TraverseRule { PredicateRole = CoverageRole, Direction = "incoming", Depth = 1 },
                new TraverseRule { PredicateRole = SourceRole, Direction = "outgoing", Depth = 1 },
                new TraverseRule { PredicateRole = VariableRole, Direction = "outgoing", Depth = 1 },
                new TraverseRule { PredicateRole = LicenceRole, Direction = "outgoing", Depth = 1 },
                RoleBindings.FollowBindings,
            ],
            options => options.WithStrictOrdering());
        selector.Relationships.Should().ContainEquivalentOf(
            new { Predicate = "", PredicateRole = CoverageRole, Direction = "incoming" }, options => options.ExcludingMissingMembers());
        selector.Relationships.Should().ContainEquivalentOf(
            new { Predicate = "", PredicateRole = SourceRole, Direction = "outgoing" }, options => options.ExcludingMissingMembers());
        selector.Relationships.Should().ContainEquivalentOf(
            new { Predicate = "", PredicateRole = VariableRole, Direction = "outgoing" }, options => options.ExcludingMissingMembers());
        selector.Relationships.Should().ContainEquivalentOf(
            new { Predicate = "", PredicateRole = LicenceRole, Direction = "outgoing" }, options => options.ExcludingMissingMembers());
        selector.Relationships.Should().ContainEquivalentOf(
            new { Predicate = RoleBindings.BindsPredicateName, Direction = "outgoing" }, options => options.ExcludingMissingMembers());
    }

    [Fact]
    public void A_page_writing_no_sources_follows_no_role()
    {
        var selector = FindingsReader.FindingsSelector(ThisSite, BrokerSnapshot.PageSpecification);

        selector.Traverse!.Should().NotContain(rule => rule.PredicateRole != null);
        selector.Relationships!.Should().NotContain(rule => rule.PredicateRole != null);
    }

    // A selector naming the archetypes would answer with every Thing of that kind, which in a staging
    // model is every other submitter's land.
    [Fact]
    public void The_findings_read_names_no_archetype_to_be_answered_with_the_members_of()
    {
        var selector = FindingsReader.FindingsSelector(ThisSite, BrokerSnapshot.PageSpecification);

        selector.Types.Should().BeNull();
        selector.All.Should().BeFalse();
    }

    private static readonly Guid HazardAssessment = Guid.NewGuid();
    private static readonly Guid DesignStrategyGroup = new("0d000000-0000-4000-8000-000000000000");
    private static readonly Guid Assesses = new("a5000000-0000-4000-8000-000000000000");
    private static readonly Guid MeasuredBy = new("b0000000-0000-4000-8000-000000000000");
    private static readonly Guid InSector = Guid.NewGuid();
    private static readonly Guid WindRoseCell = new("0e000000-0000-4000-8000-000000000000");

    // The platform follows each rule from everything the rules before it reached, so a walk asked for before the
    // walk leading to it reaches nothing.
    private static readonly string RowsAssessingAKindMeasuredBySomething = $$$"""
        {"sections": [{"widgets": [
          {"type": "table",
           "rows": {"kind": "thingList", "archetype": "{{{HazardAssessment}}}", "scope": {"viaPredicate": "{{{Has}}}"},
                    "computed": [{"key": "measure", "value": {"kind": "related",
                                  "via": [{"predicate": "{{{Assesses}}}"}, {"predicate": "{{{MeasuredBy}}}"}]}}]}}]}]}
        """;

    [Fact]
    public void The_findings_read_follows_each_walk_after_the_walks_leading_to_it()
    {
        var selector = FindingsReader.FindingsSelector(ThisSite, RowsAssessingAKindMeasuredBySomething);

        selector.Traverse!.Select(rule => rule.Predicate).Should().Equal(Has, Assesses.ToString(), MeasuredBy.ToString());
    }

    [Fact]
    public void A_walk_taken_again_further_from_the_site_is_followed_again_there()
    {
        var specification = $$$"""
            {"sections": [{"widgets": [{"type": "kpi",
              "value": {"kind": "related", "via": [{"predicate": "{{{Has}}}"}, {"predicate": "{{{Assesses}}}"}, {"predicate": "{{{Has}}}"}]}}]}]}
            """;

        var selector = FindingsReader.FindingsSelector(ThisSite, specification);

        selector.Traverse!.Select(rule => rule.Predicate).Should().Equal(Has, Assesses.ToString(), Has);
        selector.Relationships!.Select(rule => rule.Predicate).Should().Equal(Has, Assesses.ToString(), "is");
        selector.Ids.Should().Equal(ThisSite, BrokerSnapshot.HasPredicate, Assesses);
    }

    [Fact]
    public void A_walk_naming_its_predicate_by_name_is_not_followed()
    {
        const string specification = """
            {"sections": [{"widgets": [{"type": "kpi", "value": {"kind": "related", "via": [{"predicate": "has"}]}}]}]}
            """;

        var selector = FindingsReader.FindingsSelector(ThisSite, specification);

        selector.Traverse.Should().BeEmpty();
        selector.Names.Should().Equal("is");
    }

    private static readonly string CellsListedWithNoWalk = $$$"""
        {"sections": [{"widgets": [
          {"type": "verdict", "value": {"kind": "verdict", "via": [{"predicate": "{{{Studies}}}", "direction": "in"}]}},
          {"type": "table", "rows": {"kind": "thingList", "archetype": "{{{HazardAssessment}}}", "scope": {"viaPredicate": "{{{Has}}}"} }},
          {"type": "table", "rows": {"kind": "thingList", "archetype": "{{{BrokerSnapshot.ParcelArchetype}}}", "via": [{"predicate": "{{{Has}}}"}]}},
          {"type": "polarShares", "cells": {"kind": "thingList", "archetype": "{{{WindRoseCell}}}",
            "computed": [{"key": "bearing", "value": {"kind": "related", "via": [{"predicate": "{{{InSector}}}"}], "property": "centreDegrees"}}]}},
          {"type": "table", "rows": {"kind": "thingList", "archetype": "{{{DesignStrategyGroup}}}"}},
          {"type": "table", "rows": {"kind": "thingList", "archetype": "{{{WindRoseCell}}}"}}]}]}
        """;

    [Fact]
    public void The_kinds_a_page_lists_with_no_walk_are_read_off_its_specification_once_each_by_identifier()
    {
        FindingsReader.KindsListedWithNoWalk(CellsListedWithNoWalk).Should().Equal(DesignStrategyGroup, WindRoseCell);
    }

    [Fact]
    public void A_kind_a_page_lists_by_name_is_not_listed()
    {
        const string specification = """
            {"sections": [{"widgets": [{"type": "table", "rows": {"kind": "thingList", "archetype": "WindRoseCell"}}]}]}
            """;

        FindingsReader.KindsListedWithNoWalk(specification).Should().BeEmpty();
    }

    [Fact]
    public void The_findings_read_does_not_walk_from_the_site_what_a_list_of_no_walk_walks_from_its_members()
    {
        var selector = FindingsReader.FindingsSelector(ThisSite, CellsListedWithNoWalk);

        selector.Traverse!.Select(rule => rule.Predicate).Should().NotContain(InSector.ToString());
        selector.Relationships!.Select(rule => rule.Predicate).Should().NotContain(InSector.ToString());
        selector.Ids.Should().NotContain(InSector);
    }

    [Fact]
    public void The_members_read_asks_for_the_listed_kinds_and_walks_only_what_their_own_lists_walk()
    {
        var selector = FindingsReader.MembersSelector(CellsListedWithNoWalk);

        selector.Ids.Should().Equal(InSector);
        selector.Types.Should().BeNull();
        selector.TypeIds.Should().Equal(DesignStrategyGroup, WindRoseCell);
        selector.Names.Should().Equal("is");
        selector.Traverse!.Should().BeEquivalentTo(
            [new { Predicate = InSector.ToString(), Direction = "outgoing" }], options => options.ExcludingMissingMembers());
        selector.Relationships.Should().BeEquivalentTo(
        [
            new { Predicate = InSector.ToString(), Direction = "outgoing" },
            new { Predicate = "is", Direction = "outgoing" },
        ], options => options.ExcludingMissingMembers());
    }

    [Fact]
    public void A_list_held_in_a_column_of_another_is_walked_from_its_row_and_is_no_kind_listed_with_no_walk()
    {
        var (answersCheck, givesState) = (Guid.NewGuid(), Guid.NewGuid());
        var specification = $$$"""
            {"sections": [{"widgets": [{"type": "criteriaList", "rows": {"kind": "thingList", "archetype": "{{{DesignStrategyGroup}}}",
              "computed": [{"key": "answers", "value": {"kind": "thingList", "archetype": "{{{WindRoseCell}}}",
                "via": [{"predicate": "{{{answersCheck}}}", "direction": "in"}],
                "computed": [{"key": "result", "value": {"kind": "related", "via": [{"predicate": "{{{givesState}}}"}], "property": "wording"}}]}}]}}]}]}
            """;

        FindingsReader.KindsListedWithNoWalk(specification).Should().Equal(DesignStrategyGroup);
        FindingsReader.MembersSelector(specification).Traverse!.Select(rule => (rule.Predicate, rule.Direction))
            .Should().Equal((answersCheck.ToString(), "incoming"), (givesState.ToString(), "outgoing"));
    }

    [Fact]
    public void The_kinds_read_asks_for_the_kinds_what_they_are_and_what_the_role_of_sharing_between_groups_binds()
    {
        var selector = FindingsReader.KindsSelector([WindRoseCell]);

        selector.Ids.Should().Equal(PlatformRoles.SharedBetweenGroups.Id, WindRoseCell);
        selector.Names.Should().BeEquivalentTo(["is", RoleBindings.BindsPredicateName]);
        selector.Types.Should().BeNull();
        selector.IncludeIsAncestors.Should().BeTrue();
        selector.Traverse.Should().Equal(RoleBindings.FollowBindings);
        selector.Relationships.Should().BeEquivalentTo(
        [
            new { Predicate = "is", Direction = "outgoing" },
            new { Predicate = RoleBindings.BindsPredicateName, Direction = "outgoing" },
        ], options => options.ExcludingMissingMembers());
    }

    [Fact]
    public void Every_read_that_finds_what_a_role_binds_carries_the_shared_rule_for_binds()
    {
        SubscriptionSelector[] reads =
        [
            FindingsReader.DeclarationSelector(ThisContact, LandIntakeRoles.SubmitterLiteDataPage),
            FindingsReader.CallRecordSelector(ThisSite),
            FindingsReader.FindingsSelector(ThisSite, WithSources(BrokerSnapshot.PageSpecification)),
            FindingsReader.KindsSelector([WindRoseCell]),
        ];

        reads.Should().AllSatisfy(read => read.Relationships.Should().Contain(RoleBindings.CarryBindings));
    }

    private static readonly Guid SharedKind = Guid.NewGuid();
    private static readonly Guid WindCell = Guid.NewGuid();

    private static BrokerSnapshot KindsModel() => new BrokerSnapshot()
        .Thing(BrokerSnapshot.IsPredicate, PlatformPredicates.Is)
        .Thing(SharedKind, "SharedBetweenGroups", isArchetype: true)
        .Thing(WindCell, "WindCell", isArchetype: true)
        .Thing(WindRoseCell, "WindRoseCell", isArchetype: true)
        .Thing(BrokerSnapshot.ParcelArchetype, "Parcel", isArchetype: true)
        .Relate(WindCell, BrokerSnapshot.IsPredicate, SharedKind)
        .Relate(WindRoseCell, BrokerSnapshot.IsPredicate, WindCell)
        .Bound(PlatformRoles.SharedBetweenGroups, SharedKind);

    public static TheoryData<Guid> KindsSharedBetweenGroups() => new() { WindCell, WindRoseCell };

    [Theory]
    [MemberData(nameof(KindsSharedBetweenGroups))]
    public void A_kind_that_is_or_whose_kind_is_shared_between_groups_is_not_refused(Guid kind)
    {
        using var model = KindsModel().Parsed();

        var refusing = () => FindingsReader.RefuseKindsNotShared(model.RootElement, [kind]);

        refusing.Should().NotThrow();
    }

    [Fact]
    public void A_kind_not_shared_between_groups_is_refused_by_name()
    {
        using var model = KindsModel().Parsed();

        var refusing = () => FindingsReader.RefuseKindsNotShared(model.RootElement, [WindRoseCell, BrokerSnapshot.ParcelArchetype]);

        refusing.Should().Throw<ModelNotSeededError>().Which.Message.Should().Contain("Parcel").And.NotContain("WindRoseCell");
    }

    [Fact]
    public void A_kind_the_model_does_not_hold_is_refused_by_its_identifier()
    {
        using var model = KindsModel().Parsed();
        var notHeld = Guid.NewGuid();

        var refusing = () => FindingsReader.RefuseKindsNotShared(model.RootElement, [notHeld]);

        refusing.Should().Throw<ModelNotSeededError>().Which.Message.Should().Contain(notHeld.ToString());
    }

    [Fact]
    public void A_kind_sharing_its_name_with_another_is_told_apart_by_its_identifier()
    {
        using var model = KindsModel().Thing(Guid.NewGuid(), "WindRoseCell", isArchetype: true).Parsed();

        var refusing = () => FindingsReader.RefuseKindsNotShared(model.RootElement, [WindRoseCell]);

        refusing.Should().NotThrow();
    }

    [Fact]
    public void A_kind_is_refused_where_the_role_of_sharing_between_groups_binds_two_things()
    {
        var anotherSharedKind = Guid.NewGuid();
        using var model = KindsModel()
            .Thing(anotherSharedKind, "SharedWithEveryone", isArchetype: true)
            .Bound(PlatformRoles.SharedBetweenGroups, anotherSharedKind)
            .Parsed();

        var refusing = () => FindingsReader.RefuseKindsNotShared(model.RootElement, [WindCell]);

        refusing.Should().Throw<ModelNotSeededError>();
    }

    [Fact]
    public void The_joined_reading_carries_each_thing_and_relationship_of_both_readings_once()
    {
        var cell = Guid.NewGuid();
        using var findings = BrokerSnapshot.WithTwoSubmissions().Parsed();
        using var members = new BrokerSnapshot()
            .Thing(BrokerSnapshot.IsPredicate, PlatformPredicates.Is)
            .Thing(WindRoseCell, "WindRoseCell", isArchetype: true)
            .Thing(cell, "Calm north")
            .Relate(cell, BrokerSnapshot.IsPredicate, WindRoseCell)
            .Parsed();

        using var joined = FindingsReader.Joined(findings.RootElement, members.RootElement);

        var things = joined.RootElement.GetProperty("things").EnumerateArray().Select(FindingsReader.Identifier).ToList();
        things.Should().OnlyHaveUniqueItems().And.Contain([ThisSite, cell, WindRoseCell, BrokerSnapshot.IsPredicate]);
        var relationships = joined.RootElement.GetProperty("relationships").EnumerateArray().Select(FindingsReader.Identifier).ToList();
        relationships.Should().OnlyHaveUniqueItems()
            .And.HaveCount(findings.RootElement.GetProperty("relationships").GetArrayLength() + 1);
    }

    [Fact]
    public void It_answers_with_neither_the_archetype_carrying_personal_details_nor_its_members()
    {
        using var model = BrokerSnapshot.WithTwoSubmissions().Parsed();

        var answered = FindingsReader.ThingsToAnswerWith(model.RootElement, BrokerSnapshot.ContactArchetype);

        Identifiers(answered).Should().NotContain(ThisContact);
        Identifiers(answered).Should().NotContain(BrokerSnapshot.ContactArchetype);
        Identifiers(answered).Should().Contain(ThisSite);
    }

    // A relationship to a Thing that was withheld names an identifier the answer does not carry, and says the
    // site relates to something the reader is not shown.
    [Fact]
    public void It_answers_with_no_edge_naming_a_withheld_thing()
    {
        using var model = BrokerSnapshot.WithTwoSubmissions().Parsed();
        var things = FindingsReader.ThingsToAnswerWith(model.RootElement, BrokerSnapshot.ContactArchetype);

        var edges = FindingsReader.RelationshipsToAnswerWith(model.RootElement, things);

        var answered = Identifiers(things).ToHashSet();
        edges.Should().OnlyContain(edge =>
            answered.Contains(Guid.Parse(edge.GetProperty("SubjectId").GetString()!))
            && answered.Contains(Guid.Parse(edge.GetProperty("TargetId").GetString()!)));
    }

    // A verdict row is drawn only for a Thing in one of the states its specification names, and the target it reads
    // comes off the range that judged it — so this is exactly the set the page will ask about, and no more.
    [Fact]
    public void Only_a_thing_holding_a_state_has_its_ranges_asked_for()
    {
        using var whole = BrokerSnapshot.WithTwoSubmissions().Parsed();
        using var model = OnlyReaching(whole.RootElement, ThisSite);
        var things = FindingsReader.ThingsToAnswerWith(model.RootElement, BrokerSnapshot.ContactArchetype);

        FindingsReader.JudgedThings(things).Should()
            .Equal(BrokerSnapshot.StudyOf(WillowBend.SubmissionId));
    }

    // What says whether a figure was stated or measured is the write kind the broker wrote beside it. A
    // service that read a snapshot into a shape of its own would drop it, and every provenance line on the
    // page would read as unrecorded.
    [Fact]
    public void A_value_travels_in_the_envelope_the_broker_wrote_it_in()
    {
        using var model = BrokerSnapshot.WithTwoSubmissions().Parsed();

        var site = FindingsReader.ThingsToAnswerWith(model.RootElement, BrokerSnapshot.ContactArchetype)
            .Single(thing => FindingsReader.Identifier(thing) == ThisSite);

        var stated = site.GetProperty("Properties").GetProperty("statedAreaHectares");
        stated.GetProperty("value").GetDouble().Should().Be(24.0);
        stated.GetProperty("writeKind").GetString().Should().Be("FactOnly");
    }

    // The reading is rooted at one site, so the walk never reaches another submitter's — but the walk is
    // the platform's and this test is over a snapshot that holds both. What it pins is that nothing here
    // puts the other one back in.
    [Fact]
    public void Nothing_here_adds_a_thing_the_walk_did_not_reach()
    {
        using var model = BrokerSnapshot.WithTwoSubmissions().Parsed();
        var narrowed = OnlyReaching(model.RootElement, ThisSite);

        var answered = FindingsReader.ThingsToAnswerWith(narrowed.RootElement, BrokerSnapshot.ContactArchetype);

        Identifiers(answered).Should().NotContain(OtherSite);
    }

    [Fact]
    public void A_sites_call_records_are_its_own_relationships_along_a_predicate_the_call_record_role_binds()
    {
        var discoveredBy = Guid.NewGuid();
        var surveys = Guid.NewGuid();
        var connection = Guid.NewGuid();
        var thisSitesCall = Guid.NewGuid();
        using var model = BrokerSnapshot.WithTwoSubmissions()
            .Thing(discoveredBy, "discoveredBy")
            .Bound(PlatformRoles.CallRecord, discoveredBy)
            .Thing(surveys, "surveys")
            .Thing(connection, "discoversSite")
            .CallRecord(thisSitesCall, ThisSite, discoveredBy, connection, "FirstReadOutstanding", "Blocked")
            .CallRecord(Guid.NewGuid(), OtherSite, discoveredBy, connection, "FirstReadOutstanding", "Blocked")
            .Relate(ThisSite, surveys, connection)
            .Parsed();

        FindingsReader.CallRecordsOf(model.RootElement, ThisSite).Should().Equal(thisSitesCall);
    }

    [Theory]
    [InlineData("""{"Properties":{"__CallRecordState":"FirstReadOutstanding","__CallState":"Blocked"}}""", true)]
    [InlineData("""{"Properties":{"__CallRecordState":{"value":"FirstReadOutstanding"},"__CallState":{"value":"Blocked"}}}""", true)]
    [InlineData("""{"Properties":{"__CallRecordState":"FirstReadOutstanding"}}""", false)]
    [InlineData("""{"Properties":{"__CallRecordState":"FirstReadOutstanding","__CallState":3}}""", false)]
    [InlineData("""{"Properties":"FirstReadOutstanding"}""", false)]
    [InlineData("""{}""", false)]
    public void A_call_records_state_is_read_whether_held_plain_or_in_a_value_envelope(string record, bool blocked)
    {
        using var read = JsonDocument.Parse(record);

        FindingsReader.IsBlockedCallEnteredFor(read.RootElement, "FirstReadOutstanding").Should().Be(blocked);
    }

    private static IEnumerable<Guid> Identifiers(IEnumerable<JsonElement> things) =>
        things.Select(FindingsReader.Identifier);

    // The snapshot as the platform would have answered a walk rooted at one site: that site,
    // what it reaches, and the declarations. Another submitter's Things are simply absent.
    private static JsonDocument OnlyReaching(JsonElement snapshot, Guid site)
    {
        var reached = new HashSet<Guid>
        {
            site, BrokerSnapshot.StudyOf(WillowBend.SubmissionId), BrokerSnapshot.ParcelOf(WillowBend.SubmissionId),
            BrokerSnapshot.ContactOf(WillowBend.SubmissionId), BrokerSnapshot.ContactArchetype, BrokerSnapshot.ProPage,
            BrokerSnapshot.SiteArchetype, BrokerSnapshot.StudyArchetype, BrokerSnapshot.ParcelArchetype,
            BrokerSnapshot.IsPredicate, BrokerSnapshot.HasPredicate, BrokerSnapshot.StudiesPredicate,
        };
        return Filtered(snapshot, thing => reached.Contains(FindingsReader.Identifier(thing)));
    }

    private static JsonDocument Filtered(JsonElement snapshot, Func<JsonElement, bool> keep)
    {
        var things = snapshot.GetProperty("things").EnumerateArray().Where(keep).ToArray();
        var kept = things.Select(FindingsReader.Identifier).ToHashSet();
        var relationships = snapshot.GetProperty("relationships").EnumerateArray()
            .Where(edge => kept.Contains(Guid.Parse(edge.GetProperty("SubjectId").GetString()!))
                           && kept.Contains(Guid.Parse(edge.GetProperty("TargetId").GetString()!)))
            .ToArray();

        return JsonDocument.Parse(JsonSerializer.Serialize(
            new { watermark = 0, things, relationships },
            new JsonSerializerOptions { PropertyNamingPolicy = null }));
    }
}
