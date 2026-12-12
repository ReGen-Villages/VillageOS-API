using System.Net;
using FluentAssertions;
using vos.PlatformClient;
using vos.Tests.Shared;
using Xunit;

namespace vos.Taproot.Tests;

public class APersonsTokenIsExchangedTests
{
    private const string MyceliumUrl = "https://localhost:7243";
    private const string KeyPrefix = "vos_sk_0123456789";
    private const string ExchangeKey = KeyPrefix + "abcdefghijklmnopqrstuv";
    private const string PersonsAccessToken = "persons-access-token-addressed-to-the-server";
    private const string ExchangedToken = "five-minute-token-for-the-person";
    private static readonly Guid Model = Guid.Parse("5b0f6f0e-2d8c-4d6a-9a43-1f7a3c9e8b21");

    private static (MyceliumClient client, MockHttpMessageHandler handler) NewClient(
        Func<HttpRequestMessage, HttpResponseMessage> respond, Func<DateTime>? clock = null,
        Func<string>? personsAccessToken = null)
    {
        var handler = new MockHttpMessageHandler(respond);
        var client = MyceliumClient.ForPerson(
            MyceliumUrl, ExchangeKey, personsAccessToken ?? (() => PersonsAccessToken), handler, clock);
        return (client.ForModel(Model), handler);
    }

    [Fact]
    public async Task The_exchange_names_the_person_as_its_subject_and_the_server_as_its_client()
    {
        TokenRequest? sent = null;
        var (client, handler) = NewClient(request =>
        {
            sent = TokenRoute.Read(request);
            return TokenRoute.Granted(ExchangedToken);
        });

        var token = await client.GetTokenAsync();

        token.Should().Be(ExchangedToken);
        handler.Requests.Should().ContainSingle();
        sent!.Method.Should().Be(HttpMethod.Post);
        sent.Path.Should().Be(TokenRoute.Path);
        sent.MediaType.Should().Be("application/x-www-form-urlencoded");
        sent.ClientId.Should().Be(KeyPrefix);
        sent.Secret.Should().Be(ExchangeKey);
        sent.Fields.Should().Equal(new Dictionary<string, string>
        {
            ["grant_type"] = TokenRoute.TokenExchangeGrant,
            ["subject_token"] = PersonsAccessToken,
            ["subject_token_type"] = TokenRoute.AccessTokenType,
            ["model"] = Model.ToString(),
        });
    }

    [Fact]
    public async Task Each_exchange_sends_the_persons_newest_access_token()
    {
        var presented = PersonsAccessToken;
        var now = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
        var subjects = new List<string>();
        var (client, _) = NewClient(request =>
        {
            subjects.Add(TokenRoute.Read(request).Fields.GetValueOrDefault("subject_token") ?? "");
            return TokenRoute.Granted(ExchangedToken);
        }, clock: () => now, personsAccessToken: () => presented);

        await client.GetTokenAsync();
        presented = "the-persons-refreshed-access-token";
        now = now.AddMinutes(5);
        await client.GetTokenAsync();

        subjects.Should().Equal(PersonsAccessToken, "the-persons-refreshed-access-token");
    }

    [Fact]
    public async Task A_held_token_is_reused_until_a_minute_before_its_lifetime_then_exchanged_again()
    {
        var start = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
        var now = start;
        var (client, handler) = NewClient(_ => TokenRoute.Granted(ExchangedToken, 300), clock: () => now);

        await client.GetTokenAsync();
        now = start.AddSeconds(239);
        await client.GetTokenAsync();
        handler.Requests.Should().ContainSingle("the token is held until a minute before the five minutes it lasts");

        now = start.AddSeconds(240);
        await client.GetTokenAsync();
        handler.Requests.Should().HaveCount(2);
        TokenRoute.Read(handler.Requests[1]).Fields["grant_type"].Should().Be(TokenRoute.TokenExchangeGrant);
    }

    [Fact]
    public async Task A_refused_exchange_carries_the_platforms_own_words_and_never_the_persons_token()
    {
        var (client, _) = NewClient(_ => TokenRoute.Refused(
            HttpStatusCode.BadRequest, "invalid_request", "The connection the subject token names has ended"));

        var refusal = await client.Invoking(c => c.GetTokenAsync()).Should().ThrowAsync<KeyRefusedException>();

        refusal.Which.Message.Should().Be(
            "The exchange of a person's token failed (BadRequest): The connection the subject token names has ended");
        refusal.Which.Message.Should().NotContain(PersonsAccessToken);
    }

    [Fact]
    public async Task Calls_made_at_the_same_time_through_one_client_send_one_exchange()
    {
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var route = MockHttpMessageHandler.AnsweringAsynchronously(async _ =>
        {
            await answered.Task;
            return TokenRoute.Granted(ExchangedToken);
        });
        var client = MyceliumClient.ForPerson(MyceliumUrl, ExchangeKey, () => PersonsAccessToken, route).ForModel(Model);

        var first = client.GetTokenAsync();
        var second = client.GetTokenAsync();
        answered.SetResult();
        var tokens = await Task.WhenAll(first, second);

        route.Requests.Should().ContainSingle("a second exchange waits for the first and takes the token it was answered");
        tokens.Should().Equal(ExchangedToken, ExchangedToken);
    }
}
