using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class IntakeReadsAPagesCheckListsTests(TheEngine engine) : IClassFixture<TheEngine>
{
    private const string Recommended = "Recommended";
    private const string SewageTreated = "SewageTreated";
    private const string SewageNotTreated = "SewageNotTreated";

    private static string PageListing(Guid studies, Guid has, Guid element, Guid inGroup, Guid group, Guid check, Guid range, Guid answers, Guid gives) => $$$"""
        {"title": "Village", "sections": [
          {"title": "Water", "widgets": [
            {"type": "checkList", "property": "includedByPerson", "inForceKey": "included", "labelKey": "name", "groupKey": "group",
             "groups": ["{{{group}}}"], "reasons": ["{{{Recommended}}}"],
             "rows": {"kind": "thingList", "archetype": "{{{element}}}",
                      "via": [{"predicate": "{{{studies}}}", "direction": "in"}, {"predicate": "{{{has}}}"}],
                      "computed": [{"key": "group", "value": {"kind": "related", "via": [{"predicate": "{{{inGroup}}}"}], "identifier": true}}]}}]},
          {"title": "Checks", "drawer": true, "widgets": [
            {"type": "criteriaList", "labelKey": "name", "answersKey": "answers", "resultKey": "result",
             "judged": {"kind": "related", "via": [{"predicate": "{{{studies}}}", "direction": "in"}], "identifier": true},
             "rows": {"kind": "thingList", "archetype": "{{{check}}}",
                      "computed": [{"key": "answers", "value": {"kind": "thingList", "archetype": "{{{range}}}",
                        "via": [{"predicate": "{{{answers}}}", "direction": "in"}],
                        "computed": [{"key": "result", "value": {"kind": "related", "via": [{"predicate": "{{{gives}}}"}], "property": "wording"}}]}}]}}]}]}
        """;

    [FactAgainstTheEngine]
    public async Task The_read_carries_each_element_of_this_study_that_a_person_may_tick_and_each_check_with_what_answers_it()
    {
        var isPredicate = await engine.DeclareOnceAsync(PlatformPredicates.Is);
        async Task<Guid> MemberAsync(string name, Guid kind, IReadOnlyDictionary<string, object?>? properties = null)
        {
            var member = await engine.DeclareAsync(name, properties: properties);
            await engine.RelateAsync(member, isPredicate, kind);
            return member;
        }
        async Task JudgeAsync(Guid thing, string state, string criteria) =>
            (await engine.Admin.PostAsJsonAsync($"/api/things/{thing}/ranges", new { Name = state, Criteria = criteria })).EnsureSuccessStatusCode();

        foreach (var role in (Role[])[LandIntakeRoles.HighestHeldBy, LandIntakeRoles.FallsBackTo, LandIntakeRoles.SourceStatus,
                     LandIntakeRoles.RestsOn, LandIntakeRoles.MeasuredIn])
            await engine.PlayingAsync(role, role.Word);
        var adjustableBy = await engine.PlayingAsync(LandIntakeRoles.AdjustableBy, LandIntakeRoles.AdjustableBy.Word);
        var submitter = await engine.PlayingAsync(LandIntakeRoles.Submitter, "Submitter");
        var propertyName = await engine.PlayingAsync(LandIntakeRoles.PropertyName, "PropertyName", isArchetype: true);
        var shared = await engine.PlayingAsync(PlatformRoles.SharedBetweenGroups, "SharedBetweenGroups", isArchetype: true);

        var (studies, has, inGroup) = (await engine.DeclareAsync("studies"), await engine.DeclareOnceAsync("has"), await engine.DeclareAsync("inGroup"));
        var elementKind = await engine.DeclareAsync("VillageElement", isArchetype: true);
        var choice = await MemberAsync("VillageElement includedByPerson", propertyName);
        await engine.RelateAsync(choice, adjustableBy, submitter);
        await engine.RelateAsync(choice, await engine.DeclareOnceAsync(FindingsReader.NamesPropertyOfPredicate), elementKind);
        var waterSupply = await engine.DeclareAsync("WaterSupply");

        async Task<(Guid Site, Guid Study, Guid Well)> StudiedAsync(string name)
        {
            var site = await engine.DeclareAsync($"{name} Site");
            var study = await engine.DeclareAsync($"{name} Site Study", properties: Stating("sewageTreatmentsIncluded", 1.0));
            var well = await MemberAsync($"{name} Well", elementKind, Stating("depthMetres", 12.0));
            await engine.RelateAsync(study, studies, site);
            await engine.RelateAsync(study, has, well);
            await engine.RelateAsync(well, inGroup, waterSupply);
            await JudgeAsync(well, Recommended, "depthMetres < 40");
            await JudgeAsync(study, SewageTreated, "sewageTreatmentsIncluded >= 1");
            await JudgeAsync(study, SewageNotTreated, "sewageTreatmentsIncluded < 1");
            return (site, study, well);
        }
        var willowBend = await StudiedAsync("Willow Bend");
        var alderRise = await StudiedAsync("Alder Rise");

        var (answersCheck, givesCheckState) = (await engine.DeclareAsync("answersCheck"), await engine.DeclareAsync("givesCheckState"));
        var checkKind = await engine.DeclareAsync("CrossCheck", isArchetype: true);
        await engine.RelateAsync(checkKind, isPredicate, shared);
        var sewageCheck = await MemberAsync("SewageHasAWayToBeTreated", checkKind);
        var rangeKind = await engine.DeclareOnceAsync("Range", isArchetype: true);
        async Task<(Guid Answer, Guid Result)> AnsweringAsync(string state, string result)
        {
            var answer = await MemberAsync(state, rangeKind);
            var given = await engine.DeclareAsync(result, properties: Stating("wording", $$"""{"en": "{{result}}"}"""));
            await engine.RelateAsync(answer, answersCheck, sewageCheck);
            await engine.RelateAsync(answer, givesCheckState, given);
            return (answer, given);
        }
        var treated = await AnsweringAsync(SewageTreated, "CheckOk");
        var notTreated = await AnsweringAsync(SewageNotTreated, "CheckWrong");

        using var reading = await ReadAsync(willowBend.Site,
            PageListing(studies, has, elementKind, inGroup, waterSupply, checkKind, rangeKind, answersCheck, givesCheckState));

        var things = reading.RootElement.GetProperty("things").EnumerateArray().ToDictionary(FindingsReader.Identifier);
        var relationships = reading.RootElement.GetProperty("relationships").EnumerateArray()
            .Select(edge => (End(edge, "SubjectId"), End(edge, "PredicateId"), End(edge, "TargetId"))).ToList();

        things.Keys.Should().Contain([willowBend.Well, waterSupply, elementKind], "a tick is drawn for each element under its group");
        relationships.Should().Contain([(willowBend.Well, isPredicate, elementKind), (willowBend.Well, inGroup, waterSupply)]);
        things.Keys.Should().Contain([choice, submitter], "only a named property that a submitter may set can be ticked");
        relationships.Should().Contain((choice, adjustableBy, submitter));
        FindingsReader.HoldsState(things.Values, willowBend.Well, Recommended).Should().BeTrue("the reason stands beside the element");

        things.Keys.Should().Contain([sewageCheck, treated.Answer, notTreated.Answer, treated.Result, notTreated.Result, rangeKind]);
        relationships.Should().Contain(
            [(treated.Answer, isPredicate, rangeKind), (notTreated.Answer, isPredicate, rangeKind)],
            "the page lists the answers to a check by their kind");
        relationships.Should().Contain(
            [(treated.Answer, answersCheck, sewageCheck), (treated.Answer, givesCheckState, treated.Result),
             (notTreated.Answer, answersCheck, sewageCheck), (notTreated.Answer, givesCheckState, notTreated.Result)]);
        FindingsReader.HoldsState(things.Values, willowBend.Study, SewageTreated).Should().BeTrue("the answer in force is the one the study holds");
        FindingsReader.HoldsState(things.Values, willowBend.Study, SewageNotTreated).Should().BeFalse();

        things.Keys.Should().NotContain([alderRise.Site, alderRise.Study, alderRise.Well]);
    }

    private async Task<JsonDocument> ReadAsync(Guid site, string specification)
    {
        var mycelium = new IntakeMyceliumClient(
            engine.ClientFactory, NullLogger<IntakeMyceliumClient>.Instance, TheEngine.Url, new LaunchToken(engine.AdminToken),
            TimeSpan.FromSeconds(35));
        return await new SubmissionFindingsService(mycelium, NullLogger<SubmissionFindingsService>.Instance)
            .ReadSiteAsync(site, specification, namesHeld: false, CancellationToken.None);
    }

    private static Guid End(JsonElement edge, string name) => edge.GetProperty(name).GetGuid();

    private static Dictionary<string, object?> Stating(string property, object value) => new() { [property] = value };
}
