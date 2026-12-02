using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

// The reader's unit tests hand it a snapshot holding every Thing, so only the real engine shows that the
// intake's selector asks for the lookups, and that their values arrive as a seeded model holds them.
public class IntakeReadsTheBorderElevationLookupsTests : IClassFixture<TheEngine>
{
    private const string FineHeights = "Fine heights";
    private const string CoarseHeights = "Coarse heights";
    private const string FineReshape = "{ \"heights\": results.elevation }";
    private const string CoarseReshape = "{ \"heights\": elevation }";
    private const string FineAttribution = "Heights from the fine survey";
    private const string CoarseAttribution = "Heights from the coarse survey";

    private readonly TheEngine _engine;

    public IntakeReadsTheBorderElevationLookupsTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task The_intakes_read_reaches_the_bound_border_elevation_lookup_and_its_fallback_with_what_each_states_under_its_kind()
    {
        var isPredicate = await _engine.DeclareOnceAsync(PlatformPredicates.Is);
        var fallsBackTo = await _engine.DeclareOnceAsync("fallsBackTo");
        var kind = await _engine.DeclareAsync("Heights lookup", isArchetype: true, new Dictionary<string, object?>
        {
            [PositionLookupReader.TransformProperty] = "",
            [PositionLookupReader.AttributionProperty] = "",
        });
        var fine = await MemberStatingAsync(FineHeights, kind, isPredicate, FineReshape, FineAttribution);
        var coarse = await MemberStatingAsync(CoarseHeights, kind, isPredicate, CoarseReshape, CoarseAttribution);
        await _engine.BindAsync(PositionLookupReader.FallsBackToRole, fallsBackTo);
        await _engine.BindAsync(PositionLookupReader.BorderElevationRole, fine);
        await _engine.RelateAsync(fine, fallsBackTo, coarse);

        var subscriptions = new SubscriptionClient(
            _engine.ClientFactory, NullLogger<SubscriptionClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken));
        var read = await subscriptions.ReadSnapshotAsync(PositionLookupReader.Selector());

        foreach (var member in new[] { fine, coarse })
        {
            var held = read.Snapshot.Things.Should().Contain(thing => thing.Id == member).Which;
            held.Properties.Should().NotContainKey(PositionLookupReader.TransformProperty,
                "the member states its reshape under its kind, as a seeded model holds it");
            held.InheritedOverrides.Should().ContainKey(kind.ToString())
                .WhoseValue.Properties.Should().ContainKey(PositionLookupReader.TransformProperty);
        }
        PositionLookupReader.BorderElevations(read.Snapshot)
            .Select(lookup => (lookup.Name, lookup.Transform, lookup.Attribution))
            .Should().Equal(
                (FineHeights, FineReshape, FineAttribution),
                (CoarseHeights, CoarseReshape, CoarseAttribution));
    }

    private async Task<Guid> MemberStatingAsync(string name, Guid kind, Guid isPredicate, string reshape, string attribution)
    {
        var member = await _engine.DeclareAsync(name);
        await _engine.RelateAsync(member, isPredicate, kind);
        await StateAsync(member, PositionLookupReader.TransformProperty, reshape);
        await StateAsync(member, PositionLookupReader.AttributionProperty, attribution);
        return member;
    }

    private async Task StateAsync(Guid member, string property, string value)
    {
        var stated = await _engine.Admin.PutAsJsonAsync(
            $"/api/things/{member}/properties", new { Name = property, Type = "vos.String", Value = value });
        stated.IsSuccessStatusCode.Should().BeTrue(
            "the engine takes the value, but it answered {0}: {1}", (int)stated.StatusCode, await stated.Content.ReadAsStringAsync());
    }
}
