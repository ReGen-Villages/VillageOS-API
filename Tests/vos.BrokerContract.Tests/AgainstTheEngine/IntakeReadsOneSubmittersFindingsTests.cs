using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Intake;
using vos.Service.Intake.Services;
using vos.Service.Shared.Roles;
using Xunit;
using vos.Service.Shared;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

// The findings read is rooted at one submitter's site and reaches the archetypes through `is`. Its unit tests
// answer a selector with a walk they reproduce themselves, so only the engine can say which relationships the
// archetypes bring with them: without rules, every other submitter's `is` edge onto the shared archetype.
public class IntakeReadsOneSubmittersFindingsTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public IntakeReadsOneSubmittersFindingsTests(TheEngine engine) => _engine = engine;

    private static string PageSpecification(Guid has, Guid parcel, Guid studies) => $$$"""
        {"title": "Site submission",
         "sections": [{"title": "The land", "widgets": [
           {"type": "kpi", "title": "Stated area",
            "value": {"kind": "property", "thing": "$scope", "property": "statedAreaHectares"},
            "origin": {"kind": "origin", "property": "statedAreaHectares", "via": [{"predicate": "{{{has}}}", "archetype": "{{{parcel}}}"}]}},
           {"type": "verdict", "title": "What the analysis says",
            "value": {"kind": "verdict", "via": [{"predicate": "{{{studies}}}", "direction": "in"}],
                      "states": [{"state": "EnergyNetPositive", "reads": "the site makes what it uses"}]}}]}]}
        """;

    private sealed record Submission(Guid Site, Guid Parcel, Guid Study);

    [FactAgainstTheEngine]
    public async Task One_submitters_read_carries_no_relationship_of_another_submitter()
    {
        var isPredicate = await _engine.DeclareOnceAsync("is");
        var hasPredicate = await _engine.DeclareOnceAsync("has");
        var studiesPredicate = await _engine.DeclareOnceAsync("studies");
        var siteArchetype = await _engine.DeclareAsync("Site", isArchetype: true);
        var parcelArchetype = await _engine.DeclareAsync("Parcel", isArchetype: true);
        var studyArchetype = await _engine.DeclareAsync("SiteStudy", isArchetype: true);

        async Task<Submission> SubmittedAsync(string siteName)
        {
            var site = await _engine.DeclareAsync(siteName);
            var parcel = await _engine.DeclareAsync($"{siteName} Parcel-01");
            var study = await _engine.DeclareAsync($"{siteName} Site Study");
            await _engine.RelateAsync(site, isPredicate, siteArchetype);
            await _engine.RelateAsync(parcel, isPredicate, parcelArchetype);
            await _engine.RelateAsync(study, isPredicate, studyArchetype);
            await _engine.RelateAsync(site, hasPredicate, parcel);
            await _engine.RelateAsync(study, studiesPredicate, site);
            return new Submission(site, parcel, study);
        }

        var willowBend = await SubmittedAsync($"Willow Bend {Guid.NewGuid():N}");
        var alderRise = await SubmittedAsync($"Alder Rise {Guid.NewGuid():N}");

        var mycelium = new IntakeMyceliumClient(
            _engine.ClientFactory, NullLogger<IntakeMyceliumClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken),
            TimeSpan.FromSeconds(35));
        using var reading = await mycelium.ReadAsync(
            FindingsReader.FindingsSelector(willowBend.Site, PageSpecification(hasPredicate, parcelArchetype, studiesPredicate)),
            CancellationToken.None);

        var relationships = reading.RootElement.GetProperty("relationships").EnumerateArray()
            .Select(edge => (Subject: edge.GetProperty("SubjectId").GetGuid(), Target: edge.GetProperty("TargetId").GetGuid()))
            .ToList();
        var things = reading.RootElement.GetProperty("things").EnumerateArray()
            .Select(thing => thing.GetProperty("Id").GetGuid()).ToList();

        things.Should().Contain([willowBend.Site, willowBend.Parcel, willowBend.Study, studyArchetype]);
        things.Should().NotContain([alderRise.Site, alderRise.Parcel, alderRise.Study]);
        relationships.Should().Contain((willowBend.Study, studyArchetype), "the reader tells what a reached Thing is by its own `is` edge");
        relationships.Should().Contain((willowBend.Site, willowBend.Parcel));
        relationships.Should().Contain((willowBend.Study, willowBend.Site));
        relationships.Should().NotContain(edge =>
            edge.Subject == alderRise.Study || edge.Subject == alderRise.Site || edge.Subject == alderRise.Parcel
            || edge.Target == alderRise.Study || edge.Target == alderRise.Site || edge.Target == alderRise.Parcel);
    }

    [FactAgainstTheEngine]
    public async Task A_thing_a_binding_names_arrives_and_a_personal_one_is_withheld()
    {
        var isPredicate = await _engine.DeclareOnceAsync("is");
        var contactArchetype = await _engine.DeclareAsync($"Contact {Guid.NewGuid():N}", isArchetype: true);
        var site = await _engine.DeclareAsync($"Willow Bend {Guid.NewGuid():N}");
        var temperatureClass = await _engine.DeclareAsync($"Under10DegreesCelsius{Guid.NewGuid():N}",
            properties: new Dictionary<string, object?> { ["belowCelsius"] = 10.0 });
        var contact = await _engine.DeclareAsync($"Willow Bend Contact {Guid.NewGuid():N}");
        await _engine.RelateAsync(contact, isPredicate, contactArchetype);

        var page = $$"""
            {"title": "Site submission",
             "sections": [{"title": "Climate", "widgets": [
               {"type": "kpi", "title": "Coldest class", "value": {"kind": "property", "thing": "{{temperatureClass}}", "property": "belowCelsius"} },
               {"type": "kpi", "title": "Contact", "value": {"kind": "property", "thing": "{{contact}}", "property": "emailAddress"} }]}]}
            """;
        var mycelium = new IntakeMyceliumClient(
            _engine.ClientFactory, NullLogger<IntakeMyceliumClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken),
            TimeSpan.FromSeconds(35));
        using var reading = await mycelium.ReadAsync(FindingsReader.FindingsSelector(site, page), CancellationToken.None);

        var answered = FindingsReader.ThingsToAnswerWith(reading.RootElement, contactArchetype)
            .Select(thing => thing.GetProperty("Id").GetGuid()).ToList();

        answered.Should().Contain([site, temperatureClass]);
        answered.Should().NotContain(contact);
    }

    // No binding and no `thing` names the kinds the rows assess, so only the walks can bring them in.
    private async Task<string> SiteStudySpecificationAsync()
    {
        var has = await _engine.DeclareOnceAsync("has");
        var assesses = await _engine.DeclareOnceAsync("assesses");
        var hazardAssessment = await _engine.DeclareOnceAsync("HazardAssessment", isArchetype: true);
        var aspectShare = await _engine.DeclareOnceAsync("AspectShare", isArchetype: true);
        var landCoverShare = await _engine.DeclareOnceAsync("LandCoverShare", isArchetype: true);
        return $$$"""
            {"title": "Site study",
             "sections": [
               {"title": "Hazard", "widgets": [
                 {"type": "listDetail", "title": "Hazards assessed",
                  "rows": {"kind": "thingList", "archetype": "{{{hazardAssessment}}}", "scope": {"viaPredicate": "{{{has}}}"},
                           "computed": [{"key": "hazard", "value": {"kind": "related", "via": [{"predicate": "{{{assesses}}}"}]}},
                                        {"key": "hazardWording", "value": {"kind": "related", "via": [{"predicate": "{{{assesses}}}"}], "property": "wording"}}]},
                  "label": {"key": "hazard", "wordingKey": "hazardWording"}}]},
               {"title": "Terrain", "widgets": [
                 {"type": "table", "title": "Which way the land faces",
                  "rows": {"kind": "thingList", "archetype": "{{{aspectShare}}}", "scope": {"viaPredicate": "{{{has}}}"},
                           "computed": [{"key": "aspectWording", "value": {"kind": "related", "via": [{"predicate": "{{{assesses}}}"}], "property": "wording"}}]},
                  "columns": [{"key": "aspectWording", "label": "Facing", "wordingKey": "aspectWording"},
                              {"key": "sharePercent", "label": "Share (%)", "numeric": true}]}]},
               {"title": "Vegetation", "widgets": [
                 {"type": "table", "title": "Land cover",
                  "rows": {"kind": "thingList", "archetype": "{{{landCoverShare}}}", "scope": {"viaPredicate": "{{{has}}}"},
                           "computed": [{"key": "landCoverWording", "value": {"kind": "related", "via": [{"predicate": "{{{assesses}}}"}], "property": "wording"}}]},
                  "columns": [{"key": "landCoverWording", "label": "Land cover", "wordingKey": "landCoverWording"},
                              {"key": "sharePercent", "label": "Share (%)", "numeric": true}]}]}]}
            """;
    }

    private sealed record AssessedKind(Guid Row, Guid Kind, string Name, string Wording);

    private async Task<AssessedKind> AssessedAsync(Guid site, string rowArchetypeName, string kindName, string wording)
    {
        var isPredicate = await _engine.DeclareOnceAsync("is");
        var hasPredicate = await _engine.DeclareOnceAsync("has");
        var assessesPredicate = await _engine.DeclareOnceAsync("assesses");
        var rowArchetype = await _engine.DeclareOnceAsync(rowArchetypeName, isArchetype: true);
        var kind = await _engine.DeclareAsync(kindName, properties: new Dictionary<string, object?> { ["wording"] = wording });
        var row = await _engine.DeclareAsync($"{kindName} {rowArchetypeName}");
        await _engine.RelateAsync(row, isPredicate, rowArchetype);
        await _engine.RelateAsync(site, hasPredicate, row);
        await _engine.RelateAsync(row, assessesPredicate, kind);
        return new AssessedKind(row, kind, kindName, wording);
    }

    private async Task<JsonDocument> SiteStudyReadAsync(Guid site) => await ReadAsync(site, await SiteStudySpecificationAsync());

    private static void ShouldCarry(JsonDocument reading, AssessedKind assessed)
    {
        var kind = reading.RootElement.GetProperty("things").EnumerateArray()
            .SingleOrDefault(thing => thing.GetProperty("Id").GetGuid() == assessed.Kind);
        kind.ValueKind.Should().Be(JsonValueKind.Object, "the page names each row by the Thing the row assesses");
        kind.GetProperty("Name").GetString().Should().Be(assessed.Name);
        var wording = MyceliumClientBase.TryGetPropertyCaseInsensitive(kind, "Properties", out var properties)
            && MyceliumClientBase.TryGetPropertyCaseInsensitive(properties, "wording", out var held)
            && MyceliumClientBase.TryGetPropertyCaseInsensitive(held, "value", out var value)
                ? value.GetString()
                : null;
        wording.Should().Be(assessed.Wording);
        reading.RootElement.GetProperty("relationships").EnumerateArray()
            .Select(edge => (Subject: edge.GetProperty("SubjectId").GetGuid(), Target: edge.GetProperty("TargetId").GetGuid()))
            .Should().Contain((assessed.Row, assessed.Kind));
    }

    [FactAgainstTheEngine]
    public async Task The_site_study_read_carries_each_hazard_assessments_hazard_type_and_its_wording()
    {
        var site = await _engine.DeclareAsync($"Willow Bend {Guid.NewGuid():N}");
        var hazard = await AssessedAsync(site, "HazardAssessment", $"RiverFlood{Guid.NewGuid():N}", """{"en":"River flood"}""");

        using var reading = await SiteStudyReadAsync(site);

        ShouldCarry(reading, hazard);
    }

    [FactAgainstTheEngine]
    public async Task The_site_study_read_carries_each_aspect_shares_direction_and_its_wording()
    {
        var site = await _engine.DeclareAsync($"Willow Bend {Guid.NewGuid():N}");
        var direction = await AssessedAsync(site, "AspectShare", $"NorthWestFacing{Guid.NewGuid():N}", """{"en":"North-west"}""");

        using var reading = await SiteStudyReadAsync(site);

        ShouldCarry(reading, direction);
    }

    [FactAgainstTheEngine]
    public async Task The_site_study_read_carries_each_land_cover_shares_class_and_its_wording()
    {
        var site = await _engine.DeclareAsync($"Willow Bend {Guid.NewGuid():N}");
        var landCover = await AssessedAsync(site, "LandCoverShare", $"Grassland{Guid.NewGuid():N}", """{"en":"Grassland"}""");

        using var reading = await SiteStudyReadAsync(site);

        ShouldCarry(reading, landCover);
    }

    private static string ListedWithNoScope(Guid kind, Guid inSector) => $$$"""
        {"title": "Site study",
         "sections": [{"title": "Wind", "widgets": [
           {"type": "polarShares", "title": "Wind rose",
            "cells": {"kind": "thingList", "archetype": "{{{kind}}}",
                      "computed": [{"key": "bearing", "value": {"kind": "related", "via": [{"predicate": "{{{inSector}}}"}], "property": "centreDegrees"}}]}}]}]}
        """;

    private async Task<Guid> KindAsync(string name, bool shared)
    {
        var isPredicate = await _engine.DeclareOnceAsync("is");
        var kind = await _engine.DeclareAsync(name, isArchetype: true);
        if (!shared) return kind;
        var sharedKind = await _engine.FindAsync("SharedBetweenGroups");
        if (sharedKind is null)
        {
            sharedKind = await _engine.DeclareAsync("SharedBetweenGroups", isArchetype: true);
            await _engine.BindAsync(PlatformRoles.SharedBetweenGroups, sharedKind.Value);
        }
        await _engine.RelateAsync(kind, isPredicate, sharedKind.Value);
        return kind;
    }

    private async Task<Guid> MemberAsync(string name, Guid kind)
    {
        var member = await _engine.DeclareAsync(name);
        await _engine.RelateAsync(member, await _engine.DeclareOnceAsync("is"), kind);
        return member;
    }

    [FactAgainstTheEngine]
    public async Task A_read_for_a_page_that_holds_its_names_carries_who_may_set_each_input_and_no_name()
    {
        var predicates = new Dictionary<Role, Guid>();
        foreach (var role in (Role[])[LandIntakeRoles.AdjustableBy, LandIntakeRoles.HighestHeldBy, LandIntakeRoles.SourceStatus,
                     LandIntakeRoles.RestsOn, LandIntakeRoles.MeasuredIn])
        {
            predicates[role] = await _engine.DeclareAsync($"{role.Word}{Guid.NewGuid():N}");
            await _engine.BindAsync(role, predicates[role]);
        }
        await _engine.BindOnceAsync(LandIntakeRoles.FallsBackTo, await _engine.DeclareOnceAsync("fallsBackTo"));
        var submitter = await _engine.DeclareAsync($"Submitter{Guid.NewGuid():N}");
        await _engine.BindAsync(LandIntakeRoles.Submitter, submitter);
        var names = await _engine.DeclareAsync("PropertyName", isArchetype: true);
        await _engine.BindAsync(LandIntakeRoles.PropertyName, names);
        var name = await MemberAsync($"SiteStudy depthMetres {Guid.NewGuid():N}", names);
        await _engine.RelateAsync(name, predicates[LandIntakeRoles.AdjustableBy], submitter);
        await _engine.RelateAsync(
            name, await _engine.DeclareOnceAsync(FindingsReader.NamesPropertyOfPredicate), await _engine.DeclareAsync("SiteStudy", isArchetype: true));
        var site = await _engine.DeclareAsync($"Willow Bend {Guid.NewGuid():N}");
        const string settingAnInput = """
            {"title": "Village", "sections": [{"widgets": [{"type": "inputs", "fields": [{"property": "depthMetres"}]}]}]}
            """;

        using var opened = await ReadAsync(site, settingAnInput);
        using var later = await ReadAsync(site, settingAnInput, namesHeld: true);

        ThingsIn(opened).Should().Contain(name);
        ThingsIn(later).Should().Contain(submitter).And.NotContain(name);
        FindingsReader.WhoMaySetInputsNotAnswered(later.RootElement, FindingsReader.ThingsToAnswerWith(later.RootElement, Guid.Empty))
            .Select(edge => edge.GetProperty("SubjectId").GetGuid()).Should().Contain(name);
    }

    private async Task<JsonDocument> ReadAsync(Guid site, string specification, bool namesHeld = false)
    {
        var mycelium = new IntakeMyceliumClient(
            _engine.ClientFactory, NullLogger<IntakeMyceliumClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken),
            TimeSpan.FromSeconds(35));
        return await new SubmissionFindingsService(mycelium, NullLogger<SubmissionFindingsService>.Instance)
            .ReadSiteAsync(site, specification, namesHeld, CancellationToken.None);
    }

    private static List<Guid> ThingsIn(JsonDocument reading) =>
        reading.RootElement.GetProperty("things").EnumerateArray().Select(thing => thing.GetProperty("Id").GetGuid()).ToList();

    [FactAgainstTheEngine]
    public async Task The_read_carries_every_member_of_a_kind_shared_between_sites_that_the_page_lists_with_no_scope()
    {
        var cellKind = await KindAsync($"WindRoseCell{Guid.NewGuid():N}", shared: true);
        var sectorKind = await KindAsync($"WindSector{Guid.NewGuid():N}", shared: true);
        var inSector = await _engine.DeclareOnceAsync("inSector");
        var north = await MemberAsync($"North{Guid.NewGuid():N}", sectorKind);
        var calmNorth = await MemberAsync($"CalmNorth{Guid.NewGuid():N}", cellKind);
        var breezyNorth = await MemberAsync($"BreezyNorth{Guid.NewGuid():N}", cellKind);
        await _engine.RelateAsync(calmNorth, inSector, north);
        await _engine.RelateAsync(breezyNorth, inSector, north);
        var site = await _engine.DeclareAsync($"Willow Bend {Guid.NewGuid():N}");

        using var reading = await ReadAsync(site, ListedWithNoScope(cellKind, inSector));

        ThingsIn(reading).Should().Contain([calmNorth, breezyNorth, north], "the chart draws every cell of the shared kind it lists");
        reading.RootElement.GetProperty("relationships").EnumerateArray()
            .Select(edge => (Subject: edge.GetProperty("SubjectId").GetGuid(), Target: edge.GetProperty("TargetId").GetGuid()))
            .Should().Contain([(calmNorth, north), (breezyNorth, north)]);
    }

    [FactAgainstTheEngine]
    public async Task A_page_listing_with_no_scope_a_kind_not_shared_between_sites_is_refused()
    {
        var kindName = $"Parcel{Guid.NewGuid():N}";
        var kind = await KindAsync(kindName, shared: false);
        await MemberAsync($"Alder Rise Parcel-01 {Guid.NewGuid():N}", kind);
        var site = await _engine.DeclareAsync($"Willow Bend {Guid.NewGuid():N}");

        var inSector = await _engine.DeclareOnceAsync("inSector");

        var reading = () => ReadAsync(site, ListedWithNoScope(kind, inSector));

        (await reading.Should().ThrowAsync<ModelNotSeededError>("a kind not shared between sites holds other submitters' Things"))
            .Which.Message.Should().Contain(kindName);
    }

    // The address read names one identifier and walks nothing, so only the engine can say it is answered with that
    // Thing and its properties alone.
    [FactAgainstTheEngine]
    public async Task The_address_read_answers_the_one_contact_and_its_address()
    {
        var address = $"willowbend{Guid.NewGuid():N}@example.test";
        var contact = await _engine.DeclareAsync($"Willow Bend Contact {Guid.NewGuid():N}",
            properties: new Dictionary<string, object?> { [FindingsReader.EmailAddressProperty] = address });
        await _engine.DeclareAsync($"Alder Rise Contact {Guid.NewGuid():N}",
            properties: new Dictionary<string, object?> { [FindingsReader.EmailAddressProperty] = "alderrise@example.test" });

        var mycelium = new IntakeMyceliumClient(
            _engine.ClientFactory, NullLogger<IntakeMyceliumClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken),
            TimeSpan.FromSeconds(35));
        using var reading = await mycelium.ReadAsync(FindingsReader.ContactSelector(contact), CancellationToken.None);

        FindingsReader.ReadContactAddress(reading.RootElement, contact).Should().Be(address);
        reading.RootElement.GetProperty("things").EnumerateArray().Select(thing => thing.GetProperty("Id").GetGuid())
            .Should().Equal(contact);
    }
}
