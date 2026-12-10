using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared.Subscriptions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Shared.Tests.Subscriptions;

// The bearer forwarded with a /handle call names the caller's model but expires in minutes, so a
// subscription that has to outlast it trades up. These check the call that does the trading, and that a
// refusal is survivable rather than fatal — a daemon that cannot extend one model's token must keep
// serving the others.
public class ServiceTokenExchangeTests
{
    private const string Url = "http://mycelium";
    private static readonly Guid Model = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private sealed class FreshClientFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public FreshClientFactory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
    }

    private static (ServiceTokenExchange Exchange, MockHttpMessageHandler Handler) Build(
        Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new MockHttpMessageHandler(respond);
        return (new ServiceTokenExchange(new FreshClientFactory(handler), NullLogger.Instance, Url), handler);
    }

    private static HttpResponseMessage Issuing(string token) => TokenRoute.Granted(token);

    // The token route takes any Authorization header for a client presenting itself, and would refuse the renewal.
    [Fact]
    public async Task Presents_the_bearer_it_was_given_as_the_subject_of_a_token_exchange_with_no_authorization_header()
    {
        TokenRequest? sent = null;
        var (exchange, handler) = Build(request =>
        {
            sent = TokenRoute.Read(request);
            return Issuing(TestTokens.For(Model));
        });

        await exchange.ExchangeAsync("the-caller-bearer");

        handler.Requests.Should().ContainSingle();
        sent!.Method.Should().Be(HttpMethod.Post);
        sent.Path.Should().Be(TokenRoute.Path);
        sent.MediaType.Should().Be("application/x-www-form-urlencoded");
        sent.Authorization.Should().BeNull();
        sent.Fields.Should().Equal(new Dictionary<string, string>
        {
            ["grant_type"] = TokenRoute.TokenExchangeGrant,
            ["subject_token"] = "the-caller-bearer",
            ["subject_token_type"] = TokenRoute.AccessTokenType,
        });
    }

    [Fact]
    public async Task Returns_the_model_and_expiry_of_the_token_mycelium_issued()
    {
        var expires = DateTimeOffset.UtcNow.AddHours(24);
        var (exchange, _) = Build(_ => Issuing(TestTokens.For(Model, expires)));

        var extended = await exchange.ExchangeAsync("the-caller-bearer");

        extended.Should().NotBeNull();
        extended!.ModelId.Should().Be(Model);
        extended.ExpiresAt.Should().BeCloseTo(expires, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task A_refusal_yields_nothing_rather_than_throwing()
    {
        var (exchange, _) = Build(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));

        (await exchange.ExchangeAsync("the-caller-bearer")).Should().BeNull();
    }

    [Fact]
    public async Task A_token_that_cannot_be_read_yields_nothing()
    {
        var (exchange, _) = Build(_ => Issuing("not-a-token"));

        (await exchange.ExchangeAsync("the-caller-bearer")).Should().BeNull();
    }

    [Fact]
    public async Task Mycelium_being_unreachable_yields_nothing()
    {
        var (exchange, _) = Build(_ => throw new HttpRequestException("no route to host"));

        (await exchange.ExchangeAsync("the-caller-bearer")).Should().BeNull();
    }
}
