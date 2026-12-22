using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Stomata.Services;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class StomataReadsOnlyItsOwnStudysMonthsTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public StomataReadsOnlyItsOwnStudysMonthsTests(TheEngine engine) => _engine = engine;

    private async Task<Guid> StudyHoldingAMonthAsync(string name, Guid has, Guid monthKind)
    {
        var study = await _engine.DeclareAsync(name);
        var month = await _engine.DeclareAsync($"{name} January prevailing wind");
        await _engine.RelateAsync(month, await _engine.TheOnlyThingNamedAsync(PlatformPredicates.Is), monthKind);
        await _engine.RelateAsync(study, has, month);
        return month;
    }

    [FactAgainstTheEngine]
    public async Task One_studys_read_holds_its_own_months_and_the_kind_and_no_other_studys_months()
    {
        await _engine.DeclareOnceAsync(PlatformPredicates.Is);
        var has = await _engine.PlayingAsync(PlatformRoles.Holding, "keeps");
        var monthKind = await _engine.PlayingAsync(StomataRoles.MonthlyPrevailingWind, "MonthlyPrevailingWind", isArchetype: true);
        var ownMonth = await StudyHoldingAMonthAsync("one study", has, monthKind);
        var othersMonth = await StudyHoldingAMonthAsync("another study", has, monthKind);
        var study = await _engine.TheOnlyThingNamedAsync("one study");

        var read = await new SubscriptionClient(
                _engine.ClientFactory, NullLogger<SubscriptionClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken))
            .ReadSnapshotAsync(StomataNode.Selector(study));

        var held = read.Snapshot.Things.Select(thing => thing.Id).ToList();
        held.Should().Contain([ownMonth, monthKind]).And.NotContain(othersMonth);
        read.Snapshot.Bound(StomataRoles.MonthlyPrevailingWind).Should().ContainSingle();
    }
}
