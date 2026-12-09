using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using vos.Service.Auth;

namespace vos.Service.Shared.Hosting;

// The sign-in has already checked the key and the audience, so only the token's kind is checked here.
public static class ModelHandOver
{
    public const string Route = "/models";

    private const string ServiceTokenType = "service";

    public static RouteHandlerBuilder MapModelHandOver(this IEndpointRouteBuilder app, ModelTokens tokens) =>
        app.MapPost(Route, (HttpContext context) =>
        {
            if (context.User.FindFirst(VosClaims.TokenType)?.Value != ServiceTokenType
                || ModelScopedBearer.Read(MyceliumModelTokenExtensions.Bearer(context.Request.Headers.Authorization.ToString()))
                    is not { } handedOver)
                return Results.Forbid();

            tokens.Hold(handedOver);
            return Results.NoContent();
        }).RequireAuthorization();
}
