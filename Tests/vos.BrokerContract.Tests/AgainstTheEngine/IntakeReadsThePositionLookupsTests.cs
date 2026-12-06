using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

// The reader's unit tests hand it a snapshot holding every Thing, so only the real engine shows that the
// intake's selectors ask for the lookups, and that their values arrive as a seeded model holds them.
public class IntakeReadsThePositionLookupsTests : IClassFixture<TheEngine>
{
    private const string Transform = PositionLookupReader.TransformProperty;
    private const string Attribution = PositionLookupReader.AttributionProperty;

    private readonly TheEngine _engine;

    public IntakeReadsThePositionLookupsTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task The_intakes_read_reaches_the_bound_border_elevation_lookup_and_its_fallback_with_what_each_states_under_its_kind()
    {
        var kind = await LookupKindAsync("Heights lookup");
        var fine = await MemberStatingAsync("Fine heights", kind,
            (Transform, "{ \"heights\": results.elevation }"), (Attribution, "Heights from the fine survey"));
        var coarse = await MemberStatingAsync("Coarse heights", kind,
            (Transform, "{ \"heights\": elevation }"), (Attribution, "Heights from the coarse survey"));
        await _engine.BindAsync(PositionLookupReader.BorderElevationRole, fine);
        await _engine.RelateAsync(fine, await FallsBackToAsync(), coarse);

        var snapshot = await ReadAsync(PositionLookupReader.Selector());

        foreach (var member in new[] { fine, coarse })
        {
            var held = snapshot.Things.Should().Contain(thing => thing.Id == member).Which;
            held.Properties.Should().NotContainKey(Transform, "the member states its reshape under its kind, as a seeded model holds it");
            held.InheritedOverrides.Should().ContainKey(kind.ToString()).WhoseValue.Properties.Should().ContainKey(Transform);
        }
        PositionLookupReader.BorderElevations(snapshot)
            .Select(lookup => (lookup.Name, lookup.Transform, lookup.Attribution))
            .Should().Equal(
                ("Fine heights", "{ \"heights\": results.elevation }", "Heights from the fine survey"),
                ("Coarse heights", "{ \"heights\": elevation }", "Heights from the coarse survey"));
    }

    [FactAgainstTheEngine]
    public async Task The_intakes_read_reaches_the_parcel_lookup_the_role_binds()
    {
        var kind = await LookupKindAsync("Parcel register");
        var register = await MemberStatingAsync("Parcel at a position", kind,
            (Transform, "{ \"boundary\": features[0].geometry }"), (Attribution, "Parcels from the register"));
        await _engine.BindAsync(PositionLookupReader.ParcelLookupRole, register);

        var snapshot = await ReadAsync(PositionLookupReader.Selector());

        snapshot.Things.Should().Contain(thing => thing.Id == register);
        PositionLookupReader.ParcelLookups(snapshot)
            .Select(lookup => (lookup.Name, lookup.Transform, lookup.Attribution))
            .Should().Equal(("Parcel at a position", "{ \"boundary\": features[0].geometry }", "Parcels from the register"));
    }

    [FactAgainstTheEngine]
    public async Task The_intakes_read_reaches_the_place_searches_in_the_order_the_bound_search_falls_back_through()
    {
        var kind = await LookupKindAsync("Place search");
        var first = await MemberStatingAsync("Search asked first", kind, (Transform, "{ \"places\": features }"));
        var second = await MemberStatingAsync("Search asked second", kind, (Transform, "{ \"places\": results }"));
        await _engine.BindAsync(PositionLookupReader.PlaceSearchRole, first);
        await _engine.RelateAsync(first, await FallsBackToAsync(), second);

        var snapshot = await ReadAsync(PositionLookupReader.Selector());

        snapshot.Things.Should().Contain(thing => thing.Id == first);
        snapshot.Things.Should().Contain(thing => thing.Id == second);
        PositionLookupReader.PlaceSearches(snapshot).Select(lookup => lookup.Name)
            .Should().Equal("Search asked first", "Search asked second");
    }

    [FactAgainstTheEngine]
    public async Task The_intakes_plots_read_reaches_each_register_of_the_kind_the_role_binds()
    {
        var kind = await _engine.DeclareAsync("Plots register", isArchetype: true, new Dictionary<string, object?>
        {
            [Transform] = "",
            [PositionLookupReader.SouthLatitudeProperty] = 0.0,
            [PositionLookupReader.NorthLatitudeProperty] = 0.0,
            [PositionLookupReader.WestLongitudeProperty] = 0.0,
            [PositionLookupReader.EastLongitudeProperty] = 0.0,
            [PositionLookupReader.MinimumZoomProperty] = 0.0,
        });
        var register = await MemberStatingAsync("Plots of one register", kind,
            (Transform, "{ \"plots\": features }"),
            (PositionLookupReader.SouthLatitudeProperty, 10.0),
            (PositionLookupReader.NorthLatitudeProperty, 11.0),
            (PositionLookupReader.WestLongitudeProperty, 20.0),
            (PositionLookupReader.EastLongitudeProperty, 21.0),
            (PositionLookupReader.MinimumZoomProperty, 14.0));
        await _engine.BindAsync(PositionLookupReader.PlotsInViewLookupRole, kind);

        var snapshot = await ReadAsync(PositionLookupReader.PlotsSelector());

        snapshot.Things.Should().Contain(thing => thing.Id == register);
        PositionLookupReader.PlotsInViewLookups(snapshot)
            .Select(plots => (plots.Lookup.Name, plots.Lookup.Bounds!.SouthLatitude, plots.Lookup.Bounds.EastLongitude, plots.MinimumZoom))
            .Should().Equal(("Plots of one register", 10.0, 21.0, 14));
    }

    private async Task<SnapshotDocument> ReadAsync(SubscriptionSelector selector)
    {
        var subscriptions = new SubscriptionClient(
            _engine.ClientFactory, NullLogger<SubscriptionClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken));
        return (await subscriptions.ReadSnapshotAsync(selector)).Snapshot;
    }

    private Task<Guid> LookupKindAsync(string name) =>
        _engine.DeclareAsync(name, isArchetype: true, new Dictionary<string, object?> { [Transform] = "", [Attribution] = "" });

    private async Task<Guid> FallsBackToAsync()
    {
        var fallsBackTo = await _engine.DeclareOnceAsync("fallsBackTo");
        await _engine.BindOnceAsync(PositionLookupReader.FallsBackToRole, fallsBackTo);
        return fallsBackTo;
    }

    private async Task<Guid> MemberStatingAsync(string name, Guid kind, params (string Property, object Value)[] stated)
    {
        var member = await _engine.DeclareAsync(name);
        await _engine.RelateAsync(member, await _engine.DeclareOnceAsync(PlatformPredicates.Is), kind);
        foreach (var (property, value) in stated)
        {
            var written = await _engine.Admin.PutAsJsonAsync($"/api/things/{member}/properties",
                new { Name = property, Type = value is double ? "vos.Double" : "vos.String", Value = value });
            written.IsSuccessStatusCode.Should().BeTrue(
                "the engine takes the value, but it answered {0}: {1}", (int)written.StatusCode, await written.Content.ReadAsStringAsync());
        }
        return member;
    }
}
