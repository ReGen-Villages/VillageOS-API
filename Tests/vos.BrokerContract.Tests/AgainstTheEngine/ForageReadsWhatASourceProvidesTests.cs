using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Forage.Helpers;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;
using vos.Service.Shared;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

// Forage's read of a site, resolved by the real engine from the selector the service sends, rather
// than a snapshot a test built holding every Thing.
//
// The resolver composes a source's variables from the Things it reaches through the predicate the
// provided-variable role binds, reading the predicate and the variables out of the snapshot it was handed.
// Its unit tests hand it one holding all of them, so a selector that asked for none would pass every
// case while every live discovery run called the climate history with the placeholder unfilled and was
// answered 400. Only the real engine shows the selector asks for them.
public class ForageReadsWhatASourceProvidesTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public ForageReadsWhatASourceProvidesTests(TheEngine engine) => _engine = engine;

    private SubscriptionClient Subscriptions() => new(
        _engine.ClientFactory, NullLogger<SubscriptionClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken));

    [FactAgainstTheEngine]
    public async Task A_site_read_reaches_the_variables_a_source_provides_and_the_predicate_it_provides_them_through()
    {
        var isIn = await _engine.DeclareOnceAsync("isIn");
        var covers = await _engine.DeclareOnceAsync("covers");
        var resolvedBy = await _engine.DeclareOnceAsync("resolvedBy");
        var provides = await _engine.DeclareOnceAsync("provides");
        await _engine.BindAsync(CoveringSourceResolver.ProvidedVariableRole, provides);
        await _engine.BindAsync(LandIntakeRoles.PlaceNesting, isIn);
        await _engine.BindAsync(LandIntakeRoles.Covers, covers);
        await _engine.BindAsync(LandIntakeRoles.ResolvedBy, resolvedBy);

        var place = await _engine.DeclareAsync("Portugal");
        var site = await _engine.DeclareAsync("Willow Bend");
        var source = await _engine.DeclareAsync("Climate history");
        var registration = await _engine.DeclareAsync("climate-history");
        var temperature = await _engine.DeclareAsync("temperatureCelsius",
            properties: new Dictionary<string, object?> { [CoveringSourceResolver.ProviderNameProperty] = "temperature_2m" });
        var rain = await _engine.DeclareAsync("rainMillimetres",
            properties: new Dictionary<string, object?> { [CoveringSourceResolver.ProviderNameProperty] = "rain" });

        await _engine.RelateAsync(site, isIn, place);
        await _engine.RelateAsync(source, covers, place);
        await _engine.RelateAsync(source, resolvedBy, registration);
        await _engine.RelateAsync(source, provides, temperature);
        await _engine.RelateAsync(source, provides, rain);

        var read = await Subscriptions().ReadSnapshotAsync(CoveringSourceResolver.SelectorFor(site));
        var covering = CoveringSourceResolver.Resolve(read.Snapshot, site);

        covering.Should().ContainSingle().Which.Calls.Should().ContainSingle()
            .Which.Values.Should().Contain(CoveringSourceResolver.VariablesPlaceholder, "rain,temperature_2m");
    }
}
