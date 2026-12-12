using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

// Only the engine resolves the selector, and each traverse rule widens from everything read before it.
public class WatershedReadsItsHeightsSourcesBudgetsTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public WatershedReadsItsHeightsSourcesBudgetsTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task A_registration_read_carries_the_budgets_its_templates_licence_holds_and_nothing_another_registration_holds()
    {
        var isPredicate = await _engine.DeclareOnceAsync(PlatformPredicates.Is);
        var needs = await _engine.DeclareOnceAsync("needs");
        var has = await _engine.DeclareOnceAsync("has");
        await _engine.BindOnceAsync(PlatformRoles.Licence, needs);
        await _engine.BindOnceAsync(PlatformRoles.Holding, has);

        var template = await _engine.DeclareAsync("PositionLookupEndpoint", isArchetype: true);
        var heights = await _engine.DeclareAsync("open topo data elevation");
        await _engine.RelateAsync(heights, isPredicate, template);
        var terms = await _engine.DeclareAsync("heights source terms");
        await _engine.RelateAsync(template, needs, terms);
        var perSecond = await _engine.DeclareAsync("heights budget per second", properties: new Dictionary<string, object?>
        {
            [ProviderBudgets.RequestCountProperty] = 1L, [ProviderBudgets.WindowSecondsProperty] = 1L,
            [ProviderBudgets.ArrivalMarginSecondsProperty] = 0.8,
        });
        var perDay = await _engine.DeclareAsync("heights budget per day", properties: new Dictionary<string, object?>
        {
            [ProviderBudgets.RequestCountProperty] = 1000L, [ProviderBudgets.WindowSecondsProperty] = 86400L,
            [ProviderBudgets.ArrivalMarginSecondsProperty] = 0.8,
        });
        await _engine.RelateAsync(terms, has, perSecond);
        await _engine.RelateAsync(terms, has, perDay);

        var elsewhere = await _engine.DeclareAsync("another provider's source");
        await _engine.RelateAsync(elsewhere, needs, terms);
        var elsewhereTerms = await _engine.DeclareAsync("another provider's terms");
        await _engine.RelateAsync(elsewhere, needs, elsewhereTerms);
        var site = await _engine.DeclareAsync("Willow Bend");
        var parcel = await _engine.DeclareAsync("Willow Bend parcel");
        await _engine.RelateAsync(site, has, parcel);

        var subscriptions = new SubscriptionClient(
            _engine.ClientFactory, NullLogger<SubscriptionClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken));
        var snapshot = (await subscriptions.ReadSnapshotAsync(ProviderBudgets.Selector(heights))).Snapshot;

        ProviderBudgets.Resolve(snapshot, heights).Budgets.Should().BeEquivalentTo(new[]
        {
            new ProviderBudget(perSecond, "heights budget per second", 1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(0.8)),
            new ProviderBudget(perDay, "heights budget per day", 1000, TimeSpan.FromDays(1), TimeSpan.FromSeconds(0.8)),
        });
        snapshot.Things.Select(thing => thing.Id).Should().NotContain(new[] { elsewhere, elsewhereTerms, site, parcel },
            "the read follows the registration's own relationships out, never another Thing's in");
    }
}
