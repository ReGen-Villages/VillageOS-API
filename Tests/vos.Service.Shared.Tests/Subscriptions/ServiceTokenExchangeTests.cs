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

        var extended = (await exchange.ExchangeAsync("the-caller-bearer")).Issued;

        extended.Should().NotBeNull();
        extended!.ModelId.Should().Be(Model);
        extended.ExpiresAt.Should().BeCloseTo(expires, TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task A_refusal_is_answered_as_refused_rather_than_thrown(HttpStatusCode refusal)
    {
        var (exchange, _) = Build(_ => new HttpResponseMessage(refusal));

        (await exchange.ExchangeAsync("the-caller-bearer")).Should().Be(ServiceTokenExchangeAnswer.RefusedByTheBroker);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Any_other_error_is_answered_as_no_answer_so_the_service_asks_again(HttpStatusCode error)
    {
        var (exchange, _) = Build(_ => new HttpResponseMessage(error));

        (await exchange.ExchangeAsync("the-caller-bearer")).Should().Be(ServiceTokenExchangeAnswer.NotAnswered);
    }

    [Fact]
    public async Task A_token_that_cannot_be_read_is_no_answer()
    {
        var (exchange, _) = Build(_ => Issuing("not-a-token"));

        (await exchange.ExchangeAsync("the-caller-bearer")).Should().Be(ServiceTokenExchangeAnswer.NotAnswered);
    }

    [Fact]
    public async Task Mycelium_being_unreachable_is_no_answer()
    {
        var (exchange, _) = Build(_ => throw new HttpRequestException("no route to host"));

        (await exchange.ExchangeAsync("the-caller-bearer")).Should().Be(ServiceTokenExchangeAnswer.NotAnswered);
    }

    [Fact]
    public async Task Mycelium_not_answering_in_time_is_no_answer()
    {
        var (exchange, _) = Build(_ => throw new TaskCanceledException("the broker did not answer in time"));

        (await exchange.ExchangeAsync("the-caller-bearer")).Should().Be(ServiceTokenExchangeAnswer.NotAnswered);
    }
}
