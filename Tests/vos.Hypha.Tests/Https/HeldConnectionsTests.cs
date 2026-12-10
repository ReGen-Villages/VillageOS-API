using FluentAssertions;
using vos.Hypha.Https;
using vos.PlatformClient;
using vos.Tests.Shared;
using Xunit;

namespace vos.Hypha.Tests.Https;

public class HeldConnectionsTests
{
    private static readonly Guid Model = new("00000000-0000-4000-9000-0000000000b1");

    private DateTime _now = new(2026, 12, 9, 9, 0, 0, DateTimeKind.Utc);

    private HeldConnection AHeldConnection() =>
        new(MyceliumClient.ForPerson(
            HttpsServerUnderTest.MyceliumUrl, HttpsServerUnderTest.ApiKey, () => "a person's access token",
            new MockHttpMessageHandler(_ => TokenRoute.Granted(ServerUnderTest.TokenFor("editor"), expiresInSeconds: 300)),
            () => _now, ServerProgram.Name));

    private static Func<HeldConnection> NotHeldAgain(string connection) =>
        () => throw new InvalidOperationException($"{connection} is held already and must not be held again");

    [Fact]
    public void Holding_one_more_than_the_cap_drops_the_least_recently_used()
    {
        var held = new HeldConnections(cap: 2, () => _now);
        var a = held.For("a", AHeldConnection);
        var b = held.For("b", AHeldConnection);

        held.For("a", NotHeldAgain("a")).Should().BeSameAs(a);
        held.For("c", AHeldConnection);

        held.Count.Should().Be(2);
        held.For("a", NotHeldAgain("a")).Should().BeSameAs(a);
        held.For("b", AHeldConnection).Should().NotBeSameAs(b);
    }

    [Fact]
    public async Task A_connection_is_held_no_longer_than_its_exchanged_token()
    {
        var held = new HeldConnections(cap: 2, () => _now);
        var first = held.For("a", AHeldConnection);
        await first.Client.GetTokenAsync();

        _now = _now.AddMinutes(3);
        held.For("a", NotHeldAgain("a")).Should().BeSameAs(first);

        _now = _now.AddMinutes(2);
        held.For("a", AHeldConnection).Should().NotBeSameAs(first);
    }

    [Fact]
    public async Task A_connection_is_held_while_a_token_exchanged_for_one_of_its_models_lives()
    {
        var held = new HeldConnections(cap: 2, () => _now);
        var first = held.For("a", AHeldConnection);
        await first.Client.GetTokenAsync();
        _now = _now.AddMinutes(3);
        await first.Models.For(Model).GetTokenAsync();

        _now = _now.AddMinutes(3);
        held.For("a", NotHeldAgain("a")).Should().BeSameAs(first);

        _now = _now.AddMinutes(2);
        held.For("a", AHeldConnection).Should().NotBeSameAs(first);
    }
}
