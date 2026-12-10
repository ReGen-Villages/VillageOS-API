using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Web;

namespace vos.Tests.Shared;

public static class TokenRoute
{
    public const string Path = "/oauth/token";
    public const string ClientCredentialsGrant = "client_credentials";
    public const string TokenExchangeGrant = "urn:ietf:params:oauth:grant-type:token-exchange";
    public const string AccessTokenType = "urn:ietf:params:oauth:token-type:access_token";
    public const int KeyPrefixLength = 17;

    public static HttpResponseMessage Granted(string accessToken, int expiresInSeconds = 300) =>
        Answer(HttpStatusCode.OK, new Dictionary<string, object>
        {
            ["access_token"] = accessToken,
            ["token_type"] = "Bearer",
            ["expires_in"] = expiresInSeconds,
        });

    public static HttpResponseMessage GrantedStatingNoLifetime(string accessToken) =>
        Answer(HttpStatusCode.OK, new Dictionary<string, object> { ["access_token"] = accessToken, ["token_type"] = "Bearer" });

    public static HttpResponseMessage Refused(HttpStatusCode status, string error, string description) =>
        Answer(status, new Dictionary<string, object> { ["error"] = error, ["error_description"] = description });

    public static HttpResponseMessage RefusedListing(params (Guid Id, string Name)[] models) =>
        Answer(HttpStatusCode.BadRequest, new Dictionary<string, object>
        {
            ["error"] = "invalid_request",
            ["error_description"] = "Several models are loaded. Name one in the field model.",
            ["models"] = models.Select(model => new Dictionary<string, object> { ["id"] = model.Id, ["name"] = model.Name }),
        });

    public static TokenRequest Read(HttpRequestMessage request)
    {
        var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "";
        var fields = HttpUtility.ParseQueryString(body);
        var (clientId, secret) = request.Headers.Authorization is { Scheme: "Basic", Parameter: { } encoded }
            ? Split(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)))
            : (null, null);
        return new TokenRequest(
            request.Method, request.RequestUri!.AbsolutePath, request.Content?.Headers.ContentType?.MediaType,
            request.Headers.Authorization, clientId, secret,
            fields.AllKeys.Where(key => key is not null).ToDictionary(key => key!, key => fields[key]!));
    }

    private static (string?, string?) Split(string credentials) =>
        credentials.IndexOf(':') is var colon and >= 0
            ? (Uri.UnescapeDataString(credentials[..colon]), Uri.UnescapeDataString(credentials[(colon + 1)..]))
            : (credentials, null);

    private static HttpResponseMessage Answer(HttpStatusCode status, object body) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
    };
}

public sealed record TokenRequest(
    HttpMethod Method, string Path, string? MediaType, AuthenticationHeaderValue? Authorization, string? ClientId,
    string? Secret, IReadOnlyDictionary<string, string> Fields);
