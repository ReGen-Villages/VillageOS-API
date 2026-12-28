using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace vos.Service.Auth;

// Adds checking of Mycelium-signed tokens to a handler's web app. The key arrives as the VerificationKey
// setting from Mycelium at startup; it is the public half of Mycelium's signing pair.
public static class HandlerAuthExtensions
{
    public static WebApplicationBuilder AddMyceliumTokenAuth(
        this WebApplicationBuilder builder,
        string base64VerificationKey,
        string? issuer,
        string? audience)
    {
        // Mycelium passes both. Each handler is addressed by its own name, so no shared default could be
        // correct for anyone, and one that fell back would silently 401 every /handle call.
        if (string.IsNullOrEmpty(issuer))
            throw new ArgumentException("JWT issuer is required — Mycelium passes it via --issuer.", nameof(issuer));
        if (string.IsNullOrEmpty(audience))
            throw new ArgumentException("JWT audience is required — Mycelium passes it via --audience.", nameof(audience));

        // Read here rather than inside the options callback, which runs on the first request: a key
        // that cannot be read should stop the service starting, not answer one call with a 500.
        var parameters = ServiceTokenValidator.CreateParameters(base64VerificationKey, issuer, audience);

        builder.Services.AddAuthentication("Bearer")
            .AddJwtBearer("Bearer", options => options.TokenValidationParameters = parameters);

        builder.Services.AddAuthorization(options =>
        {
            options.DefaultPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireAssertion(context => !context.User.HasClaim(VosClaims.TokenType, ServiceTokenTypes.Stop))
                .Build();
            options.AddPolicy(StopPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(VosClaims.TokenType, ServiceTokenTypes.Stop));
        });

        return builder;
    }

    public const string StopPolicy = "ServiceStop";

    public static RouteHandlerBuilder RequireStopToken(this RouteHandlerBuilder route) =>
        route.RequireAuthorization(StopPolicy);
}
