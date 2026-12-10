using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using Xunit;

namespace vos.Tests.Shared;

public abstract class AuthWiringTests<TFactory, TProgram>
    where TFactory : ServiceWebApplicationFactory<TProgram>, new()
    where TProgram : class
{
    protected const string Issuer = "VillageOS";

    protected static readonly MyceliumSigner Mycelium = new();

    protected abstract string Audience { get; }

    protected abstract IReadOnlyList<(string Route, object? Body)> GuardedRoutes { get; }

    protected TFactory Keyed() => new() { VerificationKey = Mycelium.VerificationKey, Issuer = Issuer, Audience = Audience };

    private static HttpClient ClientWithNoToken(TFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;
        return client;
    }

    [Fact]
    public async Task A_service_started_without_a_verification_key_does_not_start()
    {
        await using var factory = new TFactory { VerificationKey = null };
        await factory.InitializeAsync();

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());
    }

    [Fact]
    public async Task Health_answers_a_call_with_no_token()
    {
        await using var factory = Keyed();
        await factory.InitializeAsync();
        using var client = ClientWithNoToken(factory);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Each_guarded_route_refuses_a_call_with_no_token()
    {
        await using var factory = Keyed();
        await factory.InitializeAsync();
        using var client = ClientWithNoToken(factory);

        foreach (var (route, body) in GuardedRoutes)
        {
            var response = body is null ? await client.PostAsync(route, null) : await client.PostAsJsonAsync(route, body);
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{route} answered {(int)response.StatusCode}");
        }
    }

    private const string StopRoute = "/shutdown";

    private string TokenOfType(string tokenType) =>
        Mycelium.Token(Issuer, Audience, new Claim("vos:token_type", tokenType));

    private static Task<HttpResponseMessage> Post(HttpClient client, string route, object? body, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, route)
        {
            Content = body is null ? null : JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    [Fact]
    public async Task The_stop_route_refuses_a_call_token()
    {
        await using var factory = Keyed();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();

        var response = await Post(client, StopRoute, null, TokenOfType("service"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Each_other_guarded_route_refuses_a_stop_token()
    {
        await using var factory = Keyed();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();

        foreach (var (route, body) in GuardedRoutes.Where(guarded => guarded.Route != StopRoute))
        {
            var response = await Post(client, route, body, TokenOfType("service_stop"));
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{route} answered {(int)response.StatusCode}");
        }
    }

    [Fact]
    public async Task The_stop_route_accepts_a_stop_token()
    {
        await using var factory = Keyed();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();

        var response = await Post(client, StopRoute, null, TokenOfType("service_stop"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
