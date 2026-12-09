using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace vos.Service.Shared.Hosting;

public static class ModelHandOver
{
    public const string Route = "/models";

    public static RouteHandlerBuilder MapModelHandOver(this IEndpointRouteBuilder app, ModelTokens tokens) =>
        app.MapPost(Route, () => Results.NoContent());
}
