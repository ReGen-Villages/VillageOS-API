using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;
using vos.Hypha.Https;
using vos.Tests.Shared;

namespace vos.Hypha.Tests.Https;

public sealed class HttpsServerUnderTest : IAsyncDisposable
{
    public const string HyphaUrl = "https://hypha.test";
    public const string MyceliumUrl = ServerUnderTest.MyceliumUrl;
    public const string SignInServerUrl = "https://sign-in.test";
    public const string PublicFormUrl = "https://www.example.test/submit";
    public const string ApiKey = "vos_sk_hyphaexchangekey_a-key-that-must-never-be-shown";
    public const string ResourceMetadataUrl = HyphaUrl + "/.well-known/oauth-protected-resource";
    public const string ConnectionClaimAsMyceliumSpellsIt = "vos:connection";
    public const string TokenTypeClaimAsMyceliumSpellsIt = "vos:token_type";

    public static readonly Guid Thing = new("00000000-0000-4000-9000-0000000000a1");
    public static readonly Guid Model = new("00000000-0000-4000-9000-0000000000b1");

    private readonly WebApplication _app;
    private readonly MyceliumSigner _signer;
    private readonly Func<string, string> _roleOf;
    private readonly CapturedLines _logged;
    private readonly List<McpClient> _clients = [];

    private HttpsServerUnderTest(
        WebApplication app, MockHttpMessageHandler mycelium, MyceliumSigner signer, Func<string, string> roleOf,
        CapturedLines logged)
    {
        _app = app;
        _signer = signer;
        _roleOf = roleOf;
        _logged = logged;
        Mycelium = mycelium;
        Http = app.GetTestClient();
    }

    public MockHttpMessageHandler Mycelium { get; }

    public HttpClient Http { get; }

    public IServiceProvider Services => _app.Services;

    public Task<HttpContext> AskOverPlainHttpAsync(string path, IPAddress from, string forwardedScheme) =>
        _app.GetTestServer().SendAsync(context =>
        {
            context.Request.Method = HttpMethods.Get;
            context.Request.Scheme = "http";
            context.Request.Host = new HostString(new Uri(HyphaUrl).Host);
            context.Request.Path = path;
            context.Request.Headers["X-Forwarded-Proto"] = forwardedScheme;
            context.Connection.RemoteIpAddress = from;
        });

    public IReadOnlyList<string> Logged => _logged.Lines;

    public static Task<HttpsServerUnderTest> StartAsync(
        Func<string, string> roleOf, Action<IServiceCollection>? configure = null, params Type[] toolTypes) =>
        StartAtAsync(HyphaUrl, roleOf, configure, toolTypes);

    public static Task<HttpsServerUnderTest> StartAtAsync(
        string hyphaUrl, Func<string, string> roleOf, Action<IServiceCollection>? configure = null, params Type[] toolTypes) =>
        StartAsync(hyphaUrl, roleOf, ASpring, configure, toolTypes);

    public static Task<HttpsServerUnderTest> StartOnAsync(Func<HttpRequestMessage, HttpResponseMessage> model) =>
        StartAsync(HyphaUrl, _ => "viewer", model, configure: null, toolTypes: []);

    private static async Task<HttpsServerUnderTest> StartAsync(
        string hyphaUrl, Func<string, string> roleOf, Func<HttpRequestMessage, HttpResponseMessage> model,
        Action<IServiceCollection>? configure, Type[] toolTypes)
    {
        var signer = new MyceliumSigner();
        var mycelium = new MockHttpMessageHandler(request => Answer(request, signer, roleOf, model));
        var logged = new CapturedLines();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().SetMinimumLevel(LogLevel.Trace).AddProvider(logged);
        builder.AddHttpsServer(
                new HttpsSettings(hyphaUrl, MyceliumUrl, SignInServerUrl, ApiKey, HyphaSettings.DefaultHeldCallers, PublicFormUrl),
                mycelium)
            .WithTools(toolTypes.AsEnumerable());
        configure?.Invoke(builder.Services);

        var app = builder.Build();
        app.MapHttpsServer();
        await app.StartAsync();
        return new HttpsServerUnderTest(app, mycelium, signer, roleOf, logged);
    }

    public string AccessTokenFor(string connection, string scope = "read write", string audience = HyphaUrl) =>
        AccessTokenSignedBy(_signer, connection, scope, audience);

    public static string AccessTokenSignedBy(MyceliumSigner signer, string connection, string scope = "read write", string audience = HyphaUrl) =>
        signer.Token(
            MyceliumUrl, audience,
            new Claim(JwtRegisteredClaimNames.Sub, $"person of {connection}"),
            new Claim("client_id", "a chat application"),
            new Claim("scope", scope),
            new Claim(TokenTypeClaimAsMyceliumSpellsIt, "connection"),
            new Claim(ConnectionClaimAsMyceliumSpellsIt, connection));

    public string TokenWith(params Claim[] claims) => _signer.Token(MyceliumUrl, HyphaUrl, claims);

    public string ExchangedTokenFor(string connection) => ExchangedToken(connection, _roleOf(connection));

    public static readonly string HyphasOwnToken =
        TestTokens.Jwt(new Dictionary<string, object> { [ClaimTypes.Role] = "admin", ["exchanged_for"] = "no one" });

    public async Task<McpClient> ConnectAsync(string accessToken, McpClientOptions? chatApplication = null)
    {
        var client = await McpClient.CreateAsync(new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(HyphaUrl + HttpsServer.Path),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {accessToken}" },
            },
            Http, NullLoggerFactory.Instance, ownsHttpClient: false), chatApplication);
        _clients.Add(client);
        return client;
    }

    public async Task<HttpResponseMessage> PostAsync(string? accessToken, string message)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, HyphaUrl + HttpsServer.Path)
        {
            Content = new StringContent(message, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (accessToken is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await Http.SendAsync(request);
    }

    public static string CallOf(string tool) =>
        JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0", id = 1, method = "tools/call",
            @params = new { name = tool, arguments = new { name = "Reservoir" } },
        });

    public IReadOnlyList<string?> BearersSentTo(string path) =>
        Mycelium.Requests
            .Where(request => request.RequestUri!.AbsolutePath == path)
            .Select(request => request.Headers.Authorization?.Parameter)
            .ToList();

    public IReadOnlyList<TokenRequest> TokenRequests =>
        Mycelium.Requests.Where(request => request.RequestUri!.AbsolutePath == TokenRoute.Path).Select(TokenRoute.Read).ToList();

    private static string ExchangedToken(string connection, string role) =>
        TestTokens.Jwt(new Dictionary<string, object> { [ClaimTypes.Role] = role, ["exchanged_for"] = connection });

    private static HttpResponseMessage ASpring(HttpRequestMessage request) =>
        ServerUnderTest.TheActionKindWhereAsked(request)
        ?? (request.RequestUri!.AbsolutePath == "/api/operator-activity"
            ? ServerUnderTest.Json("{}")
            : ServerUnderTest.Json($$"""{"Id":"{{Thing}}","Name":"Spring"}"""));

    private static HttpResponseMessage Answer(
        HttpRequestMessage request, MyceliumSigner signer, Func<string, string> roleOf, Func<HttpRequestMessage, HttpResponseMessage> model) =>
        request.RequestUri!.GetLeftPart(UriPartial.Authority) == MyceliumUrl
            ? AnsweredAtTheMyceliumAddress(request, signer, roleOf, model)
            : new HttpResponseMessage(HttpStatusCode.NotFound);

    private static HttpResponseMessage AnsweredAtTheMyceliumAddress(
        HttpRequestMessage request, MyceliumSigner signer, Func<string, string> roleOf, Func<HttpRequestMessage, HttpResponseMessage> model) =>
        request.RequestUri!.AbsolutePath switch
        {
            "/.well-known/oauth-authorization-server" => ServerUnderTest.Json(JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["issuer"] = MyceliumUrl,
                ["jwks_uri"] = MyceliumUrl + "/.well-known/jwks.json",
                ["token_endpoint"] = MyceliumUrl + TokenRoute.Path,
            })),
            "/.well-known/jwks.json" => ServerUnderTest.Json(signer.PublishedKeys),
            TokenRoute.Path => Exchanged(TokenRoute.Read(request), roleOf),
            "/api/models" => ServerUnderTest.Json($$"""[{"Id":"{{Model}}","Name":"Spring"}]"""),
            _ => model(request),
        };

    private static HttpResponseMessage Exchanged(TokenRequest asked, Func<string, string> roleOf)
    {
        if (asked.Fields.GetValueOrDefault("grant_type") != TokenRoute.TokenExchangeGrant)
            return TokenRoute.Granted(HyphasOwnToken);

        var claims = new JwtSecurityTokenHandler().ReadJwtToken(asked.Fields["subject_token"]).Claims.ToList();
        var connection = claims.Single(claim => claim.Type == ConnectionClaimAsMyceliumSpellsIt).Value;
        var mayWrite = claims.Single(claim => claim.Type == "scope").Value.Split(' ').Contains(HttpsServer.Write);
        return TokenRoute.Granted(ExchangedToken(connection, mayWrite ? roleOf(connection) : "viewer"));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients)
            await client.DisposeAsync();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private sealed class CapturedLines : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _lines = new();

        public IReadOnlyList<string> Lines => [.. _lines];

        public ILogger CreateLogger(string categoryName) => new Writer(categoryName, _lines);

        public void Dispose()
        {
        }

        private sealed class Writer(string category, ConcurrentQueue<string> lines) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                lines.Enqueue($"{category}: {formatter(state, exception)} {exception}");
        }
    }
}
