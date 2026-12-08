using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Shared.Tests;

public class ApiKeyTokenSourceTests
{
    private const string MyceliumUrl = "http://localhost:7243";
    private const string KeyPrefix = "vos_sk_0123456789";
    private const string Key = KeyPrefix + "abcdefghijklmnopqrstuv";

    private static readonly DateTimeOffset Start = new(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);

    private static (ApiKeyTokenSource source, MockHttpMessageHandler handler) Build(
        Func<HttpRequestMessage, HttpResponseMessage> respond, Func<DateTimeOffset>? now = null)
    {
        var handler = new MockHttpMessageHandler(respond);
        var factory = new TestHttpClientFactory(new HttpClient(handler));
        return (new ApiKeyTokenSource(factory, NullLogger.Instance, MyceliumUrl, Key, now ?? (() => Start)), handler);
    }

    private static HttpResponseMessage JsonAnswer(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Minted(string token) => TokenRoute.Granted(token);

    [Fact]
    public async Task TheKeyIsTheClientOfTheClientCredentialsGrant_AndTheAccessTokenComesBack()
    {
        var minted = TestTokens.For(Guid.NewGuid(), Start.AddMinutes(5));
        TokenRequest? sent = null;
        var (source, handler) = Build(request =>
        {
            sent = TokenRoute.Read(request);
            return Minted(minted);
        });

        (await source.GetTokenAsync()).Should().Be(minted);

        handler.Requests.Should().ContainSingle();
        sent!.Method.Should().Be(HttpMethod.Post);
        sent.Path.Should().Be(TokenRoute.Path);
        sent.MediaType.Should().Be("application/x-www-form-urlencoded");
        sent.ClientId.Should().Be(KeyPrefix);
        sent.Secret.Should().Be(Key);
        sent.Fields.Should().Equal(new Dictionary<string, string> { ["grant_type"] = TokenRoute.ClientCredentialsGrant });
    }

    [Fact]
    public async Task ASecondAskWithinTheTokensLife_DoesNotExchangeAgain()
    {
        var minted = TestTokens.For(Guid.NewGuid(), Start.AddMinutes(5));
        var (source, handler) = Build(_ => Minted(minted));

        await source.GetTokenAsync();
        (await source.GetTokenAsync()).Should().Be(minted);

        handler.Requests.Should().ContainSingle("the held token is still usable, so no second exchange happens");
    }

    [Fact]
    public async Task AnAskCloseToExpiry_ExchangesAgain()
    {
        var now = Start;
        var first = TestTokens.For(Guid.NewGuid(), Start.AddMinutes(5));
        var second = TestTokens.For(Guid.NewGuid(), Start.AddMinutes(10));
        var answers = new Queue<string>([first, second]);
        var (source, handler) = Build(_ => Minted(answers.Dequeue()), () => now);

        await source.GetTokenAsync();
        now = Start.AddMinutes(5) - TimeSpan.FromSeconds(10);

        (await source.GetTokenAsync()).Should().Be(second);
        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task ARefusedExchange_AnswersNull()
    {
        var (source, _) = Build(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));

        (await source.GetTokenAsync()).Should().BeNull();
    }

    [Theory]
    [InlineData(120)]
    [InlineData(600)]
    public async Task TheTokenIsHeldForTheLifetimeTheAnswerStates_NotTheOneItCarries(int expiresInSeconds)
    {
        var now = Start;
        var minted = TestTokens.For(Guid.NewGuid(), Start.AddMinutes(5));
        var (source, handler) = Build(_ => TokenRoute.Granted(minted, expiresInSeconds), () => now);

        await source.GetTokenAsync();
        now = Start.AddSeconds(expiresInSeconds - 31);
        await source.GetTokenAsync();
        handler.Requests.Should().ContainSingle("the token is held until shortly before the lifetime the answer states");

        now = Start.AddSeconds(expiresInSeconds - 30);
        await source.GetTokenAsync();
        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task AnAnswerStatingNoLifetime_IsNotHeld()
    {
        var now = Start;
        var minted = TestTokens.For(Guid.NewGuid(), Start.AddMinutes(5));
        var (source, handler) = Build(_ => TokenRoute.GrantedStatingNoLifetime(minted), () => now);

        (await source.GetTokenAsync()).Should().BeNull();
        now = Start.AddMinutes(1);
        (await source.GetTokenAsync()).Should().BeNull();

        handler.Requests.Should().HaveCount(2, "an answer with no stated lifetime is never held, so a later ask exchanges anew");
    }

    // Asking runs on the caller's thread as far as the wait for the exchange, so the second ask below is
    // queued behind the first by the time it hands a task back — no delay is needed to arrange the race.
    [Fact]
    public async Task ACallerThatWaitedForAnExchange_IsServedByItRatherThanExchangingAgain()
    {
        var minted = TestTokens.For(Guid.NewGuid(), Start.AddMinutes(5));
        var exchangeStarted = new TaskCompletionSource();
        var finishExchange = new TaskCompletionSource();
        var handler = MockHttpMessageHandler.AnsweringAsynchronously(async _ =>
        {
            exchangeStarted.TrySetResult();
            await finishExchange.Task;
            return Minted(minted);
        });
        var source = new ApiKeyTokenSource(
            new TestHttpClientFactory(new HttpClient(handler)), NullLogger.Instance, MyceliumUrl, Key, () => Start);

        var first = source.GetTokenAsync();
        await exchangeStarted.Task;
        var second = source.GetTokenAsync();
        finishExchange.SetResult();

        (await first).Should().Be(minted);
        (await second).Should().Be(minted);
        handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task AnAnswerCarryingNoToken_IsNotHeld()
    {
        var (source, _) = Build(_ => JsonAnswer("{\"issued\":true}"));

        (await source.GetTokenAsync()).Should().BeNull();
    }

    [Fact]
    public async Task ATokenThatIsNotAJwt_IsHeldForTheStatedLifetime()
    {
        var (source, handler) = Build(_ => Minted("not-a-jwt"));

        (await source.GetTokenAsync()).Should().Be("not-a-jwt");
        (await source.GetTokenAsync()).Should().Be("not-a-jwt");
        handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task AnAskCancelledMidExchange_SaysSoRatherThanAnsweringNull()
    {
        using var cancellation = new CancellationTokenSource();
        var exchangeStarted = new TaskCompletionSource();
        var handler = MockHttpMessageHandler.ObservingCancellation(async (_, cancellationToken) =>
        {
            exchangeStarted.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var source = new ApiKeyTokenSource(
            new TestHttpClientFactory(new HttpClient(handler)), NullLogger.Instance, MyceliumUrl, Key, () => Start);

        var ask = source.GetTokenAsync(cancellation.Token);
        await exchangeStarted.Task;
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ask);
    }

    [Fact]
    public async Task AFruitlessExchange_IsNotRepeatedStraightAway()
    {
        var (source, handler) = Build(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));

        await source.GetTokenAsync();
        (await source.GetTokenAsync()).Should().BeNull();

        handler.Requests.Should().ContainSingle(
            "the refusal is remembered, so callers do not each take a turn at the full exchange timeout");
    }

    [Fact]
    public async Task OnceTheRetryDelayHasPassed_TheKeyIsOfferedAgain()
    {
        var now = Start;
        var (source, handler) = Build(_ => new HttpResponseMessage(HttpStatusCode.Forbidden), () => now);

        await source.GetTokenAsync();
        now = Start.AddSeconds(30);
        await source.GetTokenAsync();

        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task AnExchangeThatSucceedsAfterARefusal_IsHeldLikeAnyOther()
    {
        var now = Start;
        var minted = TestTokens.For(Guid.NewGuid(), Start.AddMinutes(5));
        var refusing = true;
        var (source, handler) = Build(
            _ => refusing ? new HttpResponseMessage(HttpStatusCode.Forbidden) : Minted(minted), () => now);

        await source.GetTokenAsync();
        now = Start.AddSeconds(30);
        refusing = false;

        (await source.GetTokenAsync()).Should().Be(minted);
        (await source.GetTokenAsync()).Should().Be(minted);
        handler.Requests.Should().HaveCount(2, "the held token serves the third ask");
    }

    [Fact]
    public async Task AnUnreachableBroker_AnswersNull()
    {
        var (source, _) = Build(_ => throw new HttpRequestException("mycelium unreachable"));

        (await source.GetTokenAsync()).Should().BeNull();
    }
}
