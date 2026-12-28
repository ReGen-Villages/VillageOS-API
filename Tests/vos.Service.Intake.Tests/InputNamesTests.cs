using System.Text.Json;
using FluentAssertions;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using vos.Service.Shared.Roles;
using Xunit;

namespace vos.Service.Intake.Tests;

public class InputNamesTests
{
    private const string Words = """{"en":"share of the food land","nl":"aandeel van het voedselland"}""";

    private static readonly Guid Names = Guid.NewGuid();
    private static readonly Guid AdjustableBy = Guid.NewGuid();
    private static readonly Guid HighestHeldBy = Guid.NewGuid();
    private static readonly Guid RestsOn = Guid.NewGuid();
    private static readonly Guid SourceStatus = Guid.NewGuid();
    private static readonly Guid Submitter = Guid.NewGuid();
    private static readonly Guid Unsourced = Guid.NewGuid();
    private static readonly Guid FoodShare = Guid.NewGuid();
    private static readonly Guid LandLeft = Guid.NewGuid();
    private static readonly Guid RoofTilt = Guid.NewGuid();
    private static readonly Guid FoodReport = Guid.NewGuid();
    private static readonly Guid RoofReport = Guid.NewGuid();
    private static readonly Guid Element = Guid.NewGuid();

    private static Dictionary<string, object> Naming(string property, string? wording = null)
    {
        var stated = BrokerSnapshot.Stating(("namedProperty", property, null));
        if (wording is not null) stated["wording"] = new { typeInfo = "vos.String", value = wording };
        return stated;
    }

    private static BrokerSnapshot Model() => new BrokerSnapshot()
        .Thing(BrokerSnapshot.IsPredicate, "is")
        .Thing(Names, "PropertyName", isArchetype: true)
        .Thing(AdjustableBy, "adjustableBy")
        .Thing(HighestHeldBy, "highestHeldBy")
        .Thing(RestsOn, "restsOn")
        .Thing(SourceStatus, "sourceStatus")
        .Thing(Submitter, "Submitter")
        .Thing(Unsourced, "Unsourced")
        .Thing(FoodShare, "SiteStudy foodSharePercent", properties: Naming("foodSharePercent", Words))
        .Thing(LandLeft, "SiteStudy landLeftPercent", properties: Naming("landLeftPercent"))
        .Thing(RoofTilt, "SiteStudy roofTiltDegrees", properties: Naming("roofTiltDegrees"))
        .Thing(FoodReport, "Food report")
        .Thing(RoofReport, "Roof report")
        .Thing(Element, "Greenhouse", isArchetype: true, derivedProperties: new()
        {
            ["landSharePercent"] = new
            {
                Expression = "[<-has.SiteStudy].foodSharePercent",
                ReadsAlong = new[] { new { Path = new[] { new { Predicate = "has", Direction = "Incoming" } }, Term = "foodSharePercent" } },
            },
        })
        .Bound(LandIntakeRoles.PropertyName, Names)
        .Bound(LandIntakeRoles.AdjustableBy, AdjustableBy)
        .Bound(LandIntakeRoles.HighestHeldBy, HighestHeldBy)
        .Bound(LandIntakeRoles.RestsOn, RestsOn)
        .Bound(LandIntakeRoles.SourceStatus, SourceStatus)
        .Bound(LandIntakeRoles.Submitter, Submitter)
        .Bound(LandIntakeRoles.Unsourced, Unsourced)
        .Relate(FoodShare, BrokerSnapshot.IsPredicate, Names)
        .Relate(LandLeft, BrokerSnapshot.IsPredicate, Names)
        .Relate(RoofTilt, BrokerSnapshot.IsPredicate, Names)
        .Relate(FoodShare, AdjustableBy, Submitter)
        .Relate(RoofTilt, AdjustableBy, Submitter)
        .Relate(FoodShare, HighestHeldBy, LandLeft)
        .Relate(FoodShare, RestsOn, FoodReport)
        .Relate(FoodShare, SourceStatus, Unsourced)
        .Relate(RoofTilt, RestsOn, RoofReport)
        .Relate(RoofTilt, SourceStatus, Unsourced);

    private static string PageHolding(string widget) => $$"""{"title": "Village", "sections": [{"widgets": [{{widget}}]}]}""";

    private const string AField = """{"type": "inputs", "fields": [{"property": "foodSharePercent"}]}""";

    private static ReadingBesideItsNames SetApart(string widget, BrokerSnapshot? model = null)
    {
        using var snapshot = (model ?? Model()).Parsed();
        var things = FindingsReader.ThingsToAnswerWith(snapshot.RootElement, BrokerSnapshot.ContactArchetype);
        var relationships = FindingsReader.RelationshipsToAnswerWith(snapshot.RootElement, things);
        var read = InputNames.SetApart(snapshot.RootElement, PageHolding(widget), things, relationships);
        return new ReadingBesideItsNames(Cloned(read.Things), Cloned(read.Relationships), new AnsweredNames(Cloned(read.Names.Things), Cloned(read.Names.Relationships)));
    }

    private static List<JsonElement> Cloned(IEnumerable<JsonElement> entities) => [.. entities.Select(entity => entity.Clone())];

    private static IEnumerable<Guid> Identifiers(IEnumerable<JsonElement> entities) => entities.Select(FindingsReader.Identifier);

    private static Guid End(JsonElement edge, string name) => edge.GetProperty(name).GetGuid();

    [Theory]
    [InlineData(AField)]
    [InlineData("""{"type": "shareBoxes", "property": "foodSharePercent"}""")]
    [InlineData("""{"type": "checkList", "property": "foodSharePercent"}""")]
    [InlineData("""{"type": "table", "columns": [{"key": "foodSharePercent", "editable": true}]}""")]
    [InlineData("""{"type": "table", "columns": [{"key": "landSharePercent", "editable": true}]}""")]
    public void A_name_the_page_does_not_use_is_not_sent(string widget)
    {
        var read = SetApart(widget);

        Identifiers(read.Names.Things).Should().BeEquivalentTo([FoodShare, LandLeft, FoodReport]);
        Identifiers(read.Things).Should().NotContain([FoodShare, LandLeft, RoofTilt, FoodReport, RoofReport]);
    }

    [Fact]
    public void A_figure_no_person_sets_adds_no_name()
    {
        var read = SetApart(AField + """, {"type": "table", "columns": [{"key": "roofTiltDegrees"}]}""");

        Identifiers(read.Names.Things).Should().NotContain(RoofTilt);
    }

    [Fact]
    public void A_name_travels_with_its_words_in_every_language()
    {
        var name = SetApart(AField).Names.Things.Single(thing => FindingsReader.Identifier(thing) == FoodShare);

        name.GetProperty("Properties").GetProperty("wording").GetProperty("value").GetString().Should().Be(Words);
    }

    [Fact]
    public void Who_may_set_an_input_is_answered_beside_the_names_because_it_is_read_again()
    {
        var read = SetApart(AField);

        read.Names.Relationships.Should().NotContain(edge => End(edge, "PredicateId") == AdjustableBy);
        read.Relationships.Where(edge => End(edge, "PredicateId") == AdjustableBy)
            .Select(edge => End(edge, "SubjectId")).Should().Equal(FoodShare);
    }

    [Fact]
    public void The_names_keep_what_limits_them_and_where_they_come_from()
    {
        var read = SetApart(AField);

        read.Names.Relationships.Select(edge => (End(edge, "SubjectId"), End(edge, "TargetId")))
            .Should().BeEquivalentTo([(FoodShare, Names), (LandLeft, Names), (FoodShare, LandLeft), (FoodShare, FoodReport), (FoodShare, Unsourced)]);
    }

    [Fact]
    public void What_a_role_binds_or_the_page_reaches_itself_stays_in_the_reading()
    {
        var site = Guid.NewGuid();
        var read = SetApart(AField, Model().Thing(site, "Willow Bend").Relate(site, RestsOn, RoofReport));

        Identifiers(read.Things).Should().Contain([Unsourced, Submitter, Names, site, RoofReport]);
    }

    [Fact]
    public void A_name_that_a_used_one_relates_to_is_sent_whatever_relates_them()
    {
        var fallsBackTo = Guid.NewGuid();
        var read = SetApart(AField, Model().Thing(fallsBackTo, "fallsBackTo").Relate(FoodShare, fallsBackTo, RoofTilt));

        Identifiers(read.Names.Things).Should().Contain(RoofTilt);
        read.Names.Relationships.Select(edge => (End(edge, "SubjectId"), End(edge, "TargetId"))).Should().Contain((FoodShare, RoofTilt));
    }

    [Fact]
    public void What_only_the_names_lead_to_goes_with_them_however_many_steps_away()
    {
        var (report, document) = (Guid.NewGuid(), Guid.NewGuid());
        var read = SetApart(AField, Model()
            .Thing(report, "Report", isArchetype: true).Thing(document, "Document", isArchetype: true)
            .Relate(FoodReport, BrokerSnapshot.IsPredicate, report).Relate(RoofReport, BrokerSnapshot.IsPredicate, report)
            .Relate(report, BrokerSnapshot.IsPredicate, document));

        Identifiers(read.Names.Things).Should().BeEquivalentTo([FoodShare, LandLeft, FoodReport, report, document]);
        Identifiers(read.Things).Should().NotContain([report, document]);
    }

    [Fact]
    public void A_page_that_also_offers_levers_is_sent_every_name()
    {
        var read = SetApart(AField + """, {"type": "verdict", "levers": {"raise": "Raise"}}""");

        Identifiers(read.Names.Things).Should().Contain([FoodShare, LandLeft, RoofTilt]);
    }
}
