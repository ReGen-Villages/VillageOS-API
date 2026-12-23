using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Stomata.Services;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class StomataFindsTheSunsASiteHoldsTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public StomataFindsTheSunsASiteHoldsTests(TheEngine engine) => _engine = engine;

    private async Task<SnapshotDocument> ReadAsync(SubscriptionSelector selector) =>
        (await new SubscriptionClient(
                _engine.ClientFactory, NullLogger<SubscriptionClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken))
            .ReadSnapshotAsync(selector)).Snapshot;

    [FactAgainstTheEngine]
    public async Task Bug10628_A_sun_under_an_identifier_no_run_derived_is_found_and_the_sites_parcel_is_not_read()
    {
        var isPredicate = await _engine.DeclareOnceAsync(PlatformPredicates.Is);
        var has = await _engine.PlayingAsync(PlatformRoles.Holding, "keeps");
        var monthKind = await _engine.PlayingAsync(StomataRoles.MonthOfTheYear, "MonthOfTheYear", isArchetype: true);
        var sunKind = await _engine.PlayingAsync(StomataRoles.MonthlySun, "MonthlySun", isArchetype: true);
        var forMonth = await _engine.PlayingAsync(StomataRoles.ForMonth, "forMonth");
        var months = new List<Guid>();
        foreach (var order in Enumerable.Range(1, 12))
        {
            months.Add(await _engine.DeclareAsync(
                $"month {order}", properties: new Dictionary<string, object?> { [MonthsOfTheYear.OrderProperty] = (long)order }));
            await _engine.RelateAsync(months[^1], isPredicate, monthKind);
        }
        var site = await _engine.DeclareAsync("a site");
        var parcel = await _engine.DeclareAsync("a parcel");
        var copied = await _engine.DeclareAsync("a copied January");
        await _engine.RelateAsync(site, has, parcel);
        await _engine.RelateAsync(site, has, copied);
        await _engine.RelateAsync(copied, isPredicate, sunKind);
        await _engine.RelateAsync(copied, forMonth, months[0]);
        var vocabulary = await ReadAsync(StomataNode.Selector(site));
        var suns = MonthlySuns.From(vocabulary, site, out var lacking);
        suns.Should().NotBeNull(lacking);

        var read = await ReadAsync(suns!.WhatTheyState(await ReadAsync(suns.WhichTheSiteHolds)));

        read.Things.Select(thing => thing.Id).Should().Contain(copied).And.NotContain(parcel);
        var relationships = read.Relationships.Select(edge => (edge.SubjectId, edge.PredicateId, edge.TargetId));
        relationships.Should().Contain([(site, has, copied), (copied, isPredicate, sunKind), (copied, forMonth, months[0])]);
    }
}
