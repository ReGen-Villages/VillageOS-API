using System.Globalization;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Forage.Helpers;
using vos.Service.Forage.Services;
using vos.Service.Forage.Steps;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

// Only the engine decides which sites hold a value, which stand in a Place, and when a record was first related.
public class ForageFindsAnEarlierSiteTests : IClassFixture<TheEngine>
{
    private const string DivisionCode = "divisionCode";

    private readonly TheEngine _engine;

    public ForageFindsAnEarlierSiteTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task A_site_stating_the_same_division_is_copied_from()
    {
        var model = await ArrangeAsync();
        var earlier = await model.SiteAsync("24889");
        await model.RecordAsync(earlier, answered: true);
        var later = await model.SiteAsync("24889");

        (await CopiedFromAsync(model, later)).Should().Be(earlier);
    }

    [FactAgainstTheEngine]
    public async Task A_site_in_a_Place_within_the_one_stating_the_division_is_copied_from()
    {
        var model = await ArrangeAsync();
        var division = await model.PlaceAsync("36112");
        var earlier = await model.SiteAsync(division: null, await model.PlaceAsync(division: null, division));
        await model.RecordAsync(earlier, answered: true);
        var later = await model.SiteAsync("36112");

        (await CopiedFromAsync(model, later)).Should().Be(earlier);
    }

    [FactAgainstTheEngine]
    public async Task Of_two_sites_under_way_the_later_one_waits_and_the_first_one_asks()
    {
        var model = await ArrangeAsync();
        var (first, second) = (await model.SiteAsync("51007"), await model.SiteAsync("51007"));
        await model.RecordAsync(first, answered: false);
        await model.RecordAsync(second, answered: false);

        (await CopiedFromAsync(model, second)).Should().Be(first);
        (await CopiedFromAsync(model, first)).Should().BeNull();
    }

    private async Task<Guid?> CopiedFromAsync(Arranged model, Guid site)
    {
        var token = new LaunchToken(_engine.AdminToken);
        var subscriptions = new SubscriptionClient(_engine.ClientFactory, NullLogger<SubscriptionClient>.Instance, TheEngine.Url, token);
        var search = new EarlierSiteSearch(
            subscriptions,
            new MyceliumRelationshipClient(_engine.ClientFactory, NullLogger<MyceliumRelationshipClient>.Instance, TheEngine.Url, token),
            new ModelClock());
        var coverage = (await new CoveringSourceService(subscriptions, NullLogger<CoveringSourceService>.Instance)
            .ForSiteAsync(site, CancellationToken.None))!;
        var outstanding = CoverageLedger.Unanswered(coverage).Where(call => call.Source.SourceId == model.Portal).ToList();
        var call = PlannedCalls.From(outstanding, yearsPerSlice: 1).Should().ContainSingle().Subject;
        var source = outstanding.Single().Source;

        var copies = await search.CopiesForAsync(site, coverage, outstanding, [(call, source)], coverage.Address, CancellationToken.None);
        return copies.CopyFor(call, source)?.CopiedFrom;
    }

    private async Task<Arranged> ArrangeAsync()
    {
        var world = await _engine.PlayingAsync(LandIntakeRoles.PlaceArchetype, "Place", isArchetype: true);
        var earth = await _engine.DeclareAsync($"Earth {Guid.NewGuid():N}");
        var model = new Arranged(
            _engine,
            Is: await _engine.DeclareOnceAsync(PlatformPredicates.Is),
            IsIn: await _engine.PlayingAsync(LandIntakeRoles.PlaceNesting, "isIn"),
            AppliesTo: await _engine.PlayingAsync(LandIntakeRoles.AppliesTo, "appliesTo"),
            SourcedFrom: await _engine.PlayingAsync(LandIntakeRoles.SourcedFrom, "sourcedFrom"),
            SiteKind: await _engine.PlayingAsync(LandIntakeRoles.Site, "Site", isArchetype: true),
            PlaceKind: world,
            RecordKind: await _engine.PlayingAsync(LandIntakeRoles.SourceCoverage, "SourceCoverage", isArchetype: true),
            Earth: earth,
            Portal: await _engine.DeclareAsync($"Hazard portal {Guid.NewGuid():N}"));

        await _engine.RelateAsync(earth, model.Is, world);
        var endpoint = await _engine.DeclareAsync(
            $"HazardPortal{Guid.NewGuid():N}",
            properties: new Dictionary<string, object?> { ["url"] = $"https://hazard.example/{{{DivisionCode}}}.json" });
        var level = await _engine.DeclareAsync(
            $"Hazard level {Guid.NewGuid():N}", properties: new Dictionary<string, object?> { ["propertyName"] = "hazardLevel" });
        await _engine.RelateAsync(model.Portal, await _engine.PlayingAsync(LandIntakeRoles.Covers, "covers"), earth);
        await _engine.RelateAsync(model.Portal, await _engine.PlayingAsync(LandIntakeRoles.ResolvedBy, "resolvedBy"), endpoint);
        await _engine.RelateAsync(model.Portal, await _engine.PlayingAsync(LandIntakeRoles.ProvidedVariable, "provides"), level);
        return model;
    }

    private sealed record Arranged(
        TheEngine Engine, Guid Is, Guid IsIn, Guid AppliesTo, Guid SourcedFrom, Guid SiteKind, Guid PlaceKind, Guid RecordKind,
        Guid Earth, Guid Portal)
    {
        public Task<Guid> SiteAsync(string? division, Guid? standingIn = null) => StandingInAsync("Site", SiteKind, division, standingIn);

        public Task<Guid> PlaceAsync(string? division, Guid? within = null) => StandingInAsync("Place", PlaceKind, division, within);

        public async Task RecordAsync(Guid site, bool answered)
        {
            var record = await Engine.DeclareAsync(
                $"Record {Guid.NewGuid():N}",
                properties: answered
                    ? new Dictionary<string, object?>
                    {
                        [CoveringSourceResolver.ResolvedAtProperty] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    }
                    : null);
            await Engine.RelateAsync(record, Is, RecordKind);
            await Engine.RelateAsync(record, AppliesTo, site);
            await Engine.RelateAsync(record, SourcedFrom, Portal);
        }

        private async Task<Guid> StandingInAsync(string name, Guid kind, string? division, Guid? place)
        {
            var thing = await Engine.DeclareAsync(
                $"{name} {Guid.NewGuid():N}",
                properties: division is null ? null : new Dictionary<string, object?> { [DivisionCode] = division });
            await Engine.RelateAsync(thing, Is, kind);
            await Engine.RelateAsync(thing, IsIn, place ?? Earth);
            return thing;
        }
    }
}
