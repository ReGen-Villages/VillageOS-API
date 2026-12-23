using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

// The study-steps read walks an edition's chain from the role that binds it and reads the study's states. Its unit
// tests answer any selector with the whole model, so only the engine can say the walk reaches every step in order and
// that the study carries the range the engine judged it into.
public class IntakeReadsAnEditionsStudyStepsTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public IntakeReadsAnEditionsStudyStepsTests(TheEngine engine) => _engine = engine;

    private const string BorderKnown = "SiteBorderKnown";
    private const string BorderKnownCriteria = "ANY [studies.has.Parcel].boundary IS KNOWN";

    private static Dictionary<string, object?> Worded(string english) => new()
    {
        ["wording"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["en"] = english }),
    };

    private sealed record Chain(Guid StartsWith, Guid FollowedBy, Guid Shows, Guid OpensWhen, Guid LocationPage, Guid Gate);

    private async Task<Chain> VocabularyAsync()
    {
        var chain = new Chain(
            await _engine.DeclareOnceAsync("startsWith"),
            await _engine.DeclareOnceAsync("followedBy"),
            await _engine.DeclareOnceAsync("shows"),
            await _engine.DeclareOnceAsync("opensWhen"),
            await _engine.DeclareAsync($"Location page {Guid.NewGuid():N}"),
            await _engine.DeclareOnceAsync(BorderKnown));
        await _engine.BindAsync(LandIntakeRoles.SubmitterLocationPage, chain.LocationPage);
        return chain;
    }

    // The links are written last step first, so an answer in order can only come from following them.
    private async Task EditionAsync(Chain chain, Role editionRole, Role dataPageRole, string edition, params string[] steps)
    {
        var editionThing = await _engine.DeclareAsync($"{edition} study edition {Guid.NewGuid():N}", properties: Worded(edition));
        await _engine.BindAsync(editionRole, editionThing);
        var dataPage = await _engine.DeclareAsync($"{edition} Data page {Guid.NewGuid():N}");
        await _engine.BindAsync(dataPageRole, dataPage);

        var stepThings = new List<Guid>();
        foreach (var step in steps)
            stepThings.Add(await _engine.DeclareAsync($"{edition} {step} step {Guid.NewGuid():N}", properties: Worded(step)));
        for (var later = stepThings.Count - 1; later > 0; later--)
            await _engine.RelateAsync(stepThings[later - 1], chain.FollowedBy, stepThings[later]);
        await _engine.RelateAsync(editionThing, chain.StartsWith, stepThings[0]);
        await _engine.RelateAsync(stepThings[0], chain.Shows, chain.LocationPage);
        await _engine.RelateAsync(stepThings[1], chain.Shows, dataPage);
        await _engine.RelateAsync(stepThings[1], chain.OpensWhen, chain.Gate);
    }

    private sealed record Submitted(Guid Contact, Guid Study, Guid Parcel);

    private async Task<Submitted> SubmittedAsync(string submissionId)
    {
        var isPredicate = await _engine.DeclareOnceAsync("is");
        var has = await _engine.DeclareOnceAsync("has");
        var studies = await _engine.DeclareOnceAsync("studies");
        var parcelArchetype = await _engine.DeclareOnceAsync("Parcel", isArchetype: true);
        var studyArchetype = await _engine.DeclareOnceAsync("SiteStudy", isArchetype: true);

        var contact = await _engine.DeclareAsync($"Willow Bend Contact {submissionId}",
            properties: new Dictionary<string, object?> { [FindingsReader.EmailAddressProperty] = $"willowbend{submissionId}@example.test" },
            identifier: StableIdentity.Derive(submissionId, "contact"));
        var site = await _engine.DeclareAsync($"Willow Bend {submissionId}");
        var parcel = await _engine.DeclareAsync($"Willow Bend {submissionId} Parcel-01");
        var study = await _engine.DeclareAsync($"Willow Bend {submissionId} Site Study",
            identifier: StableIdentity.Derive(submissionId, "study"));
        await _engine.RelateAsync(parcel, isPredicate, parcelArchetype);
        await _engine.RelateAsync(study, isPredicate, studyArchetype);
        await _engine.RelateAsync(site, has, parcel);
        await _engine.RelateAsync(study, studies, site);
        (await _engine.Admin.PostAsJsonAsync($"/api/things/{study}/ranges", new { Name = BorderKnown, Criteria = BorderKnownCriteria }))
            .EnsureSuccessStatusCode();
        return new Submitted(contact, study, parcel);
    }

    private IntakeMyceliumClient Mycelium() => new(
        _engine.ClientFactory, NullLogger<IntakeMyceliumClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken),
        TimeSpan.FromSeconds(35));

    private async Task<StudySteps> StepsAsync(Role edition, Submitted submitted)
    {
        using var reading = await Mycelium().ReadAsync(
            StudyStepsReader.Selector(edition, submitted.Contact, submitted.Study), CancellationToken.None);
        return StudyStepsReader.Read(reading.RootElement, edition, submitted.Study);
    }

    private async Task<bool> StudyHoldsTheBorderAsync(Guid study)
    {
        using var reading = await Mycelium().ReadAsync(FindingsReader.ContactSelector(study), CancellationToken.None);
        return FindingsReader.HoldsState(reading.RootElement.GetProperty("things").EnumerateArray(), study, BorderKnown);
    }

    [FactAgainstTheEngine]
    public async Task Each_edition_reads_its_chain_in_order_and_the_data_step_opens_once_the_studys_site_has_its_border()
    {
        var chain = await VocabularyAsync();
        await EditionAsync(chain, LandIntakeRoles.SubmitterProStudyEdition, LandIntakeRoles.SubmitterProDataPage,
            "Pro", "Location", "Data", "Village", "Layout", "Timeline");
        await EditionAsync(chain, LandIntakeRoles.SubmitterLiteStudyEdition, LandIntakeRoles.SubmitterLiteDataPage,
            "Lite", "Location", "Data", "Village and layout", "Timeline");
        var submitted = await SubmittedAsync(Guid.NewGuid().ToString("N"));

        var pro = await StepsAsync(LandIntakeRoles.SubmitterProStudyEdition, submitted);
        var lite = await StepsAsync(LandIntakeRoles.SubmitterLiteStudyEdition, submitted);

        pro.Wording["en"].Should().Be("Pro");
        pro.Steps.Select(step => step.Wording["en"]).Should().Equal("Location", "Data", "Village", "Layout", "Timeline");
        lite.Steps.Select(step => step.Wording["en"]).Should().Equal("Location", "Data", "Village and layout", "Timeline");
        pro.Steps.Select(step => step.PageRole).Should().Equal(
            LandIntakeRoles.SubmitterLocationPage.Id, LandIntakeRoles.SubmitterProDataPage.Id, null, null, null);
        lite.Steps[1].PageRole.Should().Be(LandIntakeRoles.SubmitterLiteDataPage.Id);
        pro.Steps.Select(step => step.Opens).Should().Equal(true, false, false, false, false);

        (await _engine.Admin.PostAsJsonAsync($"/api/things/{submitted.Parcel}/properties",
                new { Name = "boundary", Type = "vos.String", Value = "POLYGON((0 0, 0 1, 1 1, 0 0))" }))
            .EnsureSuccessStatusCode();
        await Settle.UntilAsync(() => StudyHoldsTheBorderAsync(submitted.Study), "the engine judges the study into the range once its parcel has a border");

        (await StepsAsync(LandIntakeRoles.SubmitterProStudyEdition, submitted)).Steps.Select(step => step.Opens)
            .Should().Equal(true, true, true, true, true);
    }
}
