using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace vos.Hypha.Https;

public sealed record HttpsSettings(string HyphaUrl, string MyceliumUrl, string? ApiKey, int HeldCallers);

public static class HttpsServer
{
    public const string Path = "/mcp";

    public static IMcpServerBuilder AddHttpsServer(
        this WebApplicationBuilder builder, HttpsSettings settings, HttpMessageHandler? toMycelium = null,
        Func<DateTime>? clock = null) =>
        builder.Services
            .AddPlatformServer(ServerProgram.ClientFor(settings.MyceliumUrl, settings.ApiKey, toMycelium, clock))
            .WithHttpTransport(transport => transport.Stateless = true);

    public static WebApplication MapHttpsServer(this WebApplication app)
    {
        app.MapMcp(Path);
        return app;
    }
}
