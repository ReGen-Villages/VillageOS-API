using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using vos.Hypha.Registry;
using vos.Hypha.Tools.Pages;
using vos.PlatformClient;
using vos.Service.Auth;

namespace vos.Hypha.Https;

public sealed record HttpsSettings(
    string HyphaUrl, string MyceliumUrl, string SignInServerUrl, string? ApiKey, int HeldCallers, string? PublicFormUrl);

public sealed record ConnectionScope(bool MayWrite);

public static class HttpsServer
{
    public const string Path = "/mcp";
    public const string Read = "read";
    public const string Write = "write";

    private const string ResourceMetadataPath = "/.well-known/oauth-protected-resource";
    private const string SignInServerMetadataPath = "/.well-known/oauth-authorization-server";
    private const string ConnectionTokenType = "connection";

    // RFC 9728 section 3.1: a chat application given no header looks for the metadata here.
    internal static Uri ResourceMetadataAddress(string hyphaUrl)
    {
        var address = new Uri(hyphaUrl);
        return new Uri(address.GetLeftPart(UriPartial.Authority) + ResourceMetadataPath + address.AbsolutePath.TrimEnd('/'));
    }

    public static IMcpServerBuilder AddHttpsServer(
        this WebApplicationBuilder builder, HttpsSettings settings, HttpMessageHandler? toMycelium = null)
    {
        var sharedHandler = toMycelium ?? MyceliumClient.CreateHandler();
        Func<DateTime> now = () => DateTime.UtcNow;
        var hyphaUrl = settings.HyphaUrl.TrimEnd('/');
        var myceliumUrl = settings.MyceliumUrl.TrimEnd('/');

        builder.Services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = McpAuthenticationDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.MetadataAddress = myceliumUrl + SignInServerMetadataPath;
                options.BackchannelHttpHandler = sharedHandler;
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters { ValidAudience = hyphaUrl };
                options.Events = new JwtBearerEvents { OnTokenValidated = RefuseAllButAConnectionsToken };
            })
            .AddMcp(options =>
            {
                options.ResourceMetadataUri = ResourceMetadataAddress(hyphaUrl);
                options.ResourceMetadata = new ProtectedResourceMetadata
                {
                    Resource = hyphaUrl,
                    AuthorizationServers = [settings.SignInServerUrl],
                    ScopesSupported = [Read, Write],
                    ResourceDocumentation = settings.PublicFormUrl,
                };
            });

        // The tunnel connector on this machine forwards plain http, and the SDK answers the metadata only at its https address.
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
            options.KnownProxies.Clear();
            options.KnownProxies.Add(IPAddress.Loopback);
            options.KnownProxies.Add(IPAddress.IPv6Loopback);
        });

        return builder.Services
            .AddAuthorization()
            .AddHttpContextAccessor()
            .AddSingleton(new HeldConnections(settings.HeldCallers, now))
            .AddTransient(services => HeldFor(services, settings, sharedHandler, now))
            .AddTransient(services => services.GetRequiredService<HeldConnection>().Client)
            .AddTransient(services => services.GetRequiredService<HeldConnection>().Models)
            .AddTransient(services => services.GetRequiredService<HeldConnection>().Callers)
            .AddTransient(services => new ConnectionScope(MayWrite(RequestOf(services).User)))
            .AddSingleton(new ConnectionsThatDrawViews())
            .AddTransient(services => new DeclaredInTheFirstRequest(
                services.GetRequiredService<ConnectionsThatDrawViews>().Draws(ConnectionOf(RequestOf(services).User))))
            .AddTransient<PromptRegistry>()
            .AddPlatformTools()
            .WithMessageFilters(messages => messages.AddIncomingFilter(RememberingWhetherItDrawsViews))
            .WithHttpTransport(transport => transport.Stateless = true);
    }

    private static McpMessageHandler RememberingWhetherItDrawsViews(McpMessageHandler next) => (context, cancellation) =>
    {
        if (context.JsonRpcMessage is JsonRpcRequest { Method: RequestMethods.Initialize } first)
            context.Services!.GetRequiredService<ConnectionsThatDrawViews>()
                .Remember(ConnectionOf(context.User!), PageView.IsDeclaredIn(first.Params));
        return next(context, cancellation);
    };

    public static WebApplication MapHttpsServer(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.UseAuthentication();
        app.UseAuthorization();
        app.Use(RefuseAWritingToolToAReadOnlyConnectionAsync);
        app.MapMcp(Path).RequireAuthorization();
        return app;
    }

    internal static bool Reads(McpServerTool tool) => tool.ProtocolTool.Annotations?.ReadOnlyHint == true;

    private static bool MayWrite(ClaimsPrincipal person) =>
        person.FindFirst("scope")?.Value.Split(' ').Contains(Write) == true;

    private static string ConnectionOf(ClaimsPrincipal person) => person.FindFirst(VosClaims.Connection)!.Value;

    private static Task RefuseAllButAConnectionsToken(TokenValidatedContext context)
    {
        if (context.Principal?.FindFirst(VosClaims.TokenType)?.Value != ConnectionTokenType
            || string.IsNullOrEmpty(context.Principal.FindFirst(VosClaims.Connection)?.Value))
            context.Fail("Only a chat application's access token for a connection is taken here.");
        return Task.CompletedTask;
    }

    private static HttpContext RequestOf(IServiceProvider services) =>
        services.GetRequiredService<IHttpContextAccessor>().HttpContext
        ?? throw new InvalidOperationException("A person's client is read only while their request is answered.");

    private static HeldConnection HeldFor(
        IServiceProvider services, HttpsSettings settings, HttpMessageHandler sharedHandler, Func<DateTime> clock)
    {
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        var person = RequestOf(services).User;
        // A connection allowed again keeps its identifier, so a client held under that alone would keep the earlier choice's role.
        var connectionAsAllowed = $"{ConnectionOf(person)} {(MayWrite(person) ? Write : Read)}";
        return services.GetRequiredService<HeldConnections>().For(connectionAsAllowed, () => new HeldConnection(MyceliumClient.ForPerson(
            settings.MyceliumUrl, settings.ApiKey ?? "", () => AccessTokenOn(accessor.HttpContext), sharedHandler, clock,
            ServerProgram.Name)));
    }

    private static string AccessTokenOn(HttpContext? request) =>
        request?.Request.Headers.Authorization.ToString() is { } header && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header["Bearer ".Length..].Trim()
            : throw new InvalidOperationException("A person's token is exchanged only while their request is answered.");

    private static async Task RefuseAWritingToolToAReadOnlyConnectionAsync(HttpContext context, RequestDelegate next)
    {
        if (HttpMethods.IsPost(context.Request.Method) && context.Request.Path == Path
            && context.User.Identity?.IsAuthenticated == true && !MayWrite(context.User)
            && await CalledToolAsync(context.Request) is { } called
            && context.RequestServices.GetServices<McpServerTool>().FirstOrDefault(tool => tool.ProtocolTool.Name == called) is { } tool
            && !Reads(tool))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.Headers.WWWAuthenticate = $"Bearer error=\"insufficient_scope\", scope=\"{Write}\"";
            return;
        }

        await next(context);
    }

    private static async Task<string?> CalledToolAsync(HttpRequest request)
    {
        request.EnableBuffering();
        try
        {
            using var message = await JsonDocument.ParseAsync(request.Body);
            return message.RootElement.ValueKind == JsonValueKind.Object
                && message.RootElement.TryGetProperty("method", out var method) && method.ValueEquals("tools/call")
                && message.RootElement.TryGetProperty("params", out var asked) && asked.ValueKind == JsonValueKind.Object
                && asked.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                    ? name.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
        finally
        {
            request.Body.Position = 0;
        }
    }
}
