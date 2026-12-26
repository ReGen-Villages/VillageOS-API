using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class IntakeReadsTheSourcesOfAStudyTests(TheEngine engine) : IClassFixture<TheEngine>
{
    private const string Submission = "3b0f6f0e-6f0b-4d1c-9a0e-2a8a5d3f8647";
    private const string AnotherSubmission = "9c1d7a52-0b7e-4c57-8a3f-5e4f6b7a8647";

    [FactAgainstTheEngine]
    public async Task The_two_reads_answer_every_assumption_and_open_data_request_and_nothing_of_another_study()
    {
        var predicates = new Dictionary<Role, Guid>();
        foreach (var role in (Role[])[LandIntakeRoles.GroupedUnder, LandIntakeRoles.MeasuredIn, LandIntakeRoles.SourceStatus,
                     LandIntakeRoles.RestsOn, LandIntakeRoles.InState])
            predicates[role] = await engine.PlayingAsync(role, role.Word);
        var isPredicate = await engine.DeclareOnceAsync(PlatformPredicates.Is);
        var describes = await engine.DeclareOnceAsync(FindingsReader.NamesPropertyOfPredicate);

        async Task<Guid> KindAsync(Role role, string name, string? property = null, double value = 0)
        {
            var kind = await engine.DeclareAsync(name, isArchetype: true, properties: property is null ? null : Stating(property, value));
            await engine.BindAsync(role, kind);
            return kind;
        }
        async Task<Guid> MemberAsync(string name, Guid kind, IReadOnlyDictionary<string, object?>? properties = null, Guid? identifier = null)
        {
            var member = await engine.DeclareAsync(name, properties: properties, identifier: identifier);
            await engine.RelateAsync(member, isPredicate, kind);
            return member;
        }
        async Task<Guid> AssumedAsync(string property, Guid kind, Guid group, Guid unit, Guid status)
        {
            var assumption = await engine.DeclareAsync($"assumption {property}", properties: Stating("namedProperty", property));
            await engine.RelateAsync(assumption, describes, kind);
            await engine.RelateAsync(assumption, predicates[LandIntakeRoles.GroupedUnder], group);
            await engine.RelateAsync(assumption, predicates[LandIntakeRoles.MeasuredIn], unit);
            await engine.RelateAsync(assumption, predicates[LandIntakeRoles.SourceStatus], status);
            return assumption;
        }

        var site = await KindAsync(LandIntakeRoles.Site, "Site");
        var study = await KindAsync(LandIntakeRoles.SiteStudy, "SiteStudy", "wellDepthMetres", 12);
        var runoff = await KindAsync(LandIntakeRoles.RunoffClass, "RunoffClass");
        await KindAsync(LandIntakeRoles.RunoffClassAlternative, "RunoffClassAlternative");
        await KindAsync(LandIntakeRoles.RainfallTable, "RainfallTable");
        await MemberAsync("StandingWater", runoff, Stating("hollowAtLeastMetres", 0.5));
        foreach (var (submission, name) in ((string, string)[])[(Submission, "Willow Bend"), (AnotherSubmission, "Alder Rise")])
        {
            await MemberAsync($"{name} Site", site, identifier: StableIdentity.Derive(submission, SubmissionFragmentComposer.SiteRole));
            await MemberAsync($"{name} Site Study", study, identifier: StableIdentity.Derive(submission, SubmissionFragmentComposer.StudyRole));
        }

        var water = await MemberAsync("Water", await KindAsync(LandIntakeRoles.AssumptionGroup, "AssumptionGroup"));
        var metres = await engine.DeclareAsync("Metres");
        var sourced = await engine.DeclareAsync("Sourced");
        var unsourced = await engine.PlayingAsync(LandIntakeRoles.Unsourced, "Unsourced");
        await engine.PlayingAsync(LandIntakeRoles.NumberWithoutUnit, "NumberWithoutUnit");
        await engine.PlayingAsync(LandIntakeRoles.YesOrNo, "YesOrNo");
        var wellDepth = await AssumedAsync("wellDepthMetres", study, water, metres, sourced);
        await AssumedAsync("hollowAtLeastMetres", runoff, water, metres, unsourced);
        await engine.RelateAsync(wellDepth, predicates[LandIntakeRoles.RestsOn],
            await engine.DeclareAsync("Well survey", properties: Stating("address", "https://survey.example/wells")));

        var state = await KindAsync(LandIntakeRoles.LicenceState, "LicenceState");
        var held = await MemberAsync("Held", state);
        await engine.BindAsync(LandIntakeRoles.LicenceHeld, held);
        await engine.RelateAsync(await engine.DeclareAsync("Street terms"), predicates[LandIntakeRoles.InState], held);
        await engine.RelateAsync(
            await engine.DeclareAsync("Soil terms"), predicates[LandIntakeRoles.InState], await MemberAsync("ToRequest", state));

        var mycelium = new IntakeMyceliumClient(
            engine.ClientFactory, NullLogger<IntakeMyceliumClient>.Instance, TheEngine.Url, new LaunchToken(engine.AdminToken),
            TimeSpan.FromSeconds(35));
        var assumptions = await mycelium.ReadSnapshotAsync(StudySourcesReader.AssumptionsSelector(), CancellationToken.None);
        var own = await mycelium.ReadSnapshotAsync(StudySourcesReader.StudySelector(Submission), CancellationToken.None);
        var sources = StudySourcesReader.Read(assumptions, StudyChangeReader.ReadStudy(own, Submission)!, "en");

        var listed = sources.Groups.Should().ContainSingle(group => group.Title == "Water").Subject.Assumptions;
        listed.Select(assumption => (assumption.Name, assumption.Values.Single().Value?.GetDouble(), assumption.Unit, assumption.IsUnsourced))
            .Should().Equal(("assumption hollowAtLeastMetres", 0.5, "Metres", true), ("assumption wellDepthMetres", 12, "Metres", false));
        listed[1].RestsOn.Should().Equal(new ListedReference("Well survey", "https://survey.example/wells"));
        sources.DataRequests.Should().Equal(new ListedDataRequest("Soil terms", "ToRequest", null));
        assumptions.Things.Concat(own.Things).Select(thing => thing.Name).Should().NotContain(name => name!.StartsWith("Alder Rise"));
    }

    private static Dictionary<string, object?> Stating(string property, object value) => new() { [property] = value };
}
