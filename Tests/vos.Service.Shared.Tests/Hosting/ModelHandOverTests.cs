using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using vos.Service.Auth;
using vos.Service.Shared.Hosting;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Shared.Tests.Hosting;

public class ModelHandOverTests
{
    private const string Issuer = "VillageOS";
    private const string Audience = "Phloem";

    private readonly MyceliumSigner _signer = new();
    private readonly ModelTokens _tokens = new();

    [Fact]
    public async Task A_service_token_for_a_second_model_is_held_as_that_models_token()
    {
        var model = Guid.NewGuid();
        var token = ServiceToken(_signer, Audience, model);

        (await HandOverAsync(token)).Should().Be(HttpStatusCode.NoContent);

        _tokens.For(model).Should().Be(token);
    }

    [Fact]
    public async Task Handing_a_model_over_again_replaces_its_token()
    {
        var model = Guid.NewGuid();
        await HandOverAsync(ServiceToken(_signer, Audience, model));
        var again = ServiceToken(_signer, Audience, model, "a later hand-over");

        (await HandOverAsync(again)).Should().Be(HttpStatusCode.NoContent);

        _tokens.For(model).Should().Be(again);
    }

    [Fact]
    public async Task A_token_signed_by_another_key_is_refused_and_nothing_is_held()
    {
        var model = Guid.NewGuid();

        (await HandOverAsync(ServiceToken(new MyceliumSigner(), Audience, model))).Should().Be(HttpStatusCode.Unauthorized);

        _tokens.For(model).Should().BeNull();
    }

    [Fact]
    public async Task A_token_addressed_to_another_service_is_refused_and_nothing_is_held()
    {
        var model = Guid.NewGuid();

        (await HandOverAsync(ServiceToken(_signer, "Delta", model))).Should().Be(HttpStatusCode.Unauthorized);

        _tokens.For(model).Should().BeNull();
    }

    [Fact]
    public async Task A_persons_token_is_refused_and_nothing_is_held()
    {
        var model = Guid.NewGuid();
        var persons = _signer.Token(Issuer, Audience, new Claim(VosClaims.ModelId, model.ToString()));

        (await HandOverAsync(persons)).Should().Be(HttpStatusCode.Forbidden);

        _tokens.For(model).Should().BeNull();
    }

    private static string ServiceToken(MyceliumSigner signer, string audience, Guid model, string tokenId = "the first hand-over") =>
        signer.Token(Issuer, audience,
            new Claim(VosClaims.ModelId, model.ToString()),
            new Claim(VosClaims.TokenType, "service"),
            new Claim("jti", tokenId));

    private async Task<HttpStatusCode> HandOverAsync(string token)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.AddMyceliumTokenAuth(_signer.VerificationKey, Issuer, Audience);
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapModelHandOver(_tokens);
        await app.StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Post, ModelHandOver.Route);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await app.GetTestClient().SendAsync(request);
        return response.StatusCode;
    }
}
