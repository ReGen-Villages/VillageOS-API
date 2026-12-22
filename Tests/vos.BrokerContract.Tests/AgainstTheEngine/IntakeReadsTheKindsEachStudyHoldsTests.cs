using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class IntakeReadsTheKindsEachStudyHoldsTests(TheEngine engine) : IClassFixture<TheEngine>
{
    [FactAgainstTheEngine]
    public async Task The_intakes_read_holds_every_kind_beneath_the_bound_one_and_nothing_a_study_holds_of_them()
    {
        var isPredicate = await engine.DeclareOnceAsync(PlatformPredicates.Is);
        var element = await engine.DeclareAsync("Element", isArchetype: true);
        var homes = await engine.DeclareAsync("Homes", isArchetype: true);
        var townhome = await engine.DeclareAsync("Townhome", isArchetype: true);
        var heldByAStudy = await engine.DeclareAsync("Willow Bend Townhome");
        await engine.RelateAsync(homes, isPredicate, element);
        await engine.RelateAsync(townhome, isPredicate, homes);
        await engine.RelateAsync(heldByAStudy, isPredicate, townhome);
        await engine.BindAsync(LandIntakeRoles.VillageElement, element);

        var subscriptions = new SubscriptionClient(
            engine.ClientFactory, NullLogger<SubscriptionClient>.Instance, TheEngine.Url, new LaunchToken(engine.AdminToken));
        var snapshot = (await subscriptions.ReadSnapshotAsync(DeclaredVocabularyReader.Selector())).Snapshot;

        snapshot.Things.Select(thing => thing.Id).Should().Contain([element, homes, townhome]).And.NotContain(heldByAStudy);
        snapshot.Relationships.Should().NotContain(edge => edge.SubjectId == heldByAStudy);
        DeclaredVocabularyReader.KindsEachStudyHolds(snapshot)
            .Should().Equal(new KindEachStudyHolds("Townhome", townhome, "element"));
    }
}
