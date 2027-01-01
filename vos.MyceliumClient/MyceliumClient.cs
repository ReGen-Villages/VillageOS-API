using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace vos.PlatformClient;

public readonly record struct LogDownload(string FileName, Stream Content);

public class KeyRefusedException(string message) : InvalidOperationException(message);

public sealed class RequestRefusedException(string message, System.Net.HttpStatusCode status, string body)
    : HttpRequestException(message, inner: null, status)
{
    public string Body { get; } = body;
}

public sealed record ReachableModel(Guid Id, string Name);

// The platform refuses a token to a key that names no model while it holds several, listing the models the key may enter.
public sealed class ModelNotNamedException(string message, IReadOnlyList<ReachableModel> models) : KeyRefusedException(message)
{
    public IReadOnlyList<ReachableModel> Models { get; } = models;
}

// The Thing of a name, or none; Matching lists the Things when more than one holds the name.
public sealed record ThingByName(JsonElement? Thing, IReadOnlyList<Guid> Matching)
{
    public IReadOnlyList<Guid> Identifiers => Thing is { } only ? [only.GetProperty("Id").GetGuid()] : Matching;
}

public partial class MyceliumClient
{
    private readonly HttpClient _httpClient;
    private readonly HttpClient _clientWithNoTimeLimit;
    private readonly string _myceliumUrl;
    private readonly string? _apiKey;
    private readonly Func<DateTime> _clock;
    private readonly HttpMessageHandler _transport;
    private readonly HttpMessageHandler _transportWithNoTimeLimit;
    private readonly string _programName;
    private Guid? _modelId;
    private readonly Func<string>? _personsAccessToken;
    private readonly SemaphoreSlim _asking = new(1, 1);
    private HeldToken? _held;
    private readonly ConcurrentDictionary<Guid, Guid?> _activityKinds = new();

    private sealed record HeldToken(string Value, DateTime Expiry);

    private const int KeyPrefixLength = 17;
    private const string TokenExchangeGrant = "urn:ietf:params:oauth:grant-type:token-exchange";
    private const string AccessTokenType = "urn:ietf:params:oauth:token-type:access_token";
    private static readonly TimeSpan ReplacementLeadTime = TimeSpan.FromMinutes(1);

    public MyceliumClient(string myceliumUrl) : this(myceliumUrl, null) { }

    public MyceliumClient(string myceliumUrl, string? apiKey, string programName = ProgramName)
        : this(myceliumUrl, apiKey, CreateHandler(), clock: null, CreateHandler(), programName)
    {
    }

    public const string ProgramHeader = "X-Vos-Client";
    public const string ProgramName = "Taproot";

    // So the broker can say which program a person was using when it tells the model's recipients.
    private static void NameThisProgram(HttpClient client, string programName)
    {
        if (!client.DefaultRequestHeaders.Contains(ProgramHeader))
            client.DefaultRequestHeaders.Add(ProgramHeader, programName);
    }

    // The server's certificate is checked unless VOS_INSECURE_TLS is set, which is for a local broker with a
    // self-signed certificate and never for a deployment.
    public static HttpClientHandler CreateHandler()
    {
        var handler = new HttpClientHandler();
        if (IsInsecureTlsEnabled())
            handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
        return handler;
    }

    internal static bool IsInsecureTlsEnabled()
        => Environment.GetEnvironmentVariable("VOS_INSECURE_TLS") is "1" or "true" or "TRUE" or "True";

    public MyceliumClient(
        string myceliumUrl, string? apiKey, HttpMessageHandler transport, Func<DateTime>? clock = null,
        HttpMessageHandler? transportWithNoTimeLimit = null, string programName = ProgramName)
        : this(myceliumUrl, apiKey, transport, clock, transportWithNoTimeLimit, programName, modelId: null, personsAccessToken: null)
    {
    }

    private MyceliumClient(
        string myceliumUrl, string? apiKey, HttpMessageHandler transport, Func<DateTime>? clock,
        HttpMessageHandler? transportWithNoTimeLimit, string programName, Guid? modelId, Func<string>? personsAccessToken)
    {
        _myceliumUrl = myceliumUrl.TrimEnd('/');
        _apiKey = apiKey;
        _personsAccessToken = personsAccessToken;
        _clock = clock ?? (() => DateTime.UtcNow);
        _transport = transport;
        _transportWithNoTimeLimit = transportWithNoTimeLimit ?? transport;
        _programName = programName;
        _modelId = modelId;

        _httpClient = Over(_transport, TimeSpan.FromSeconds(30));
        _clientWithNoTimeLimit = Over(_transportWithNoTimeLimit, Timeout.InfiniteTimeSpan);
    }

    // Each model's client holds a token of its own, so a call for one model never carries another's.
    public virtual MyceliumClient ForModel(Guid modelId) =>
        new(_myceliumUrl, _apiKey, _transport, _clock, _transportWithNoTimeLimit, _programName, modelId, _personsAccessToken);

    // Asked for at each exchange, so an access token the chat application has since refreshed is the one sent.
    public static MyceliumClient ForPerson(
        string myceliumUrl, string exchangeKey, Func<string> personsAccessToken, HttpMessageHandler transport,
        Func<DateTime>? clock = null, string programName = ProgramName) =>
        new(myceliumUrl, exchangeKey, transport, clock, transport, programName, modelId: null, personsAccessToken);

    private HttpClient Over(HttpMessageHandler transport, TimeSpan timeout)
    {
        var client = new HttpClient(
            new TokenAttachingHandler(GetTokenAsync, new Uri(_myceliumUrl), transport), disposeHandler: false)
        {
            Timeout = timeout,
        };
        NameThisProgram(client, _programName);
        return client;
    }

    // Tells the broker what the person did, so it can tell the people the model names. False where the model binds
    // no kind to the role, since nobody is told then and nothing is sent.
    public virtual async Task<bool> ReportActivityAsync(Guid kindRole, string? description = null, bool? succeeded = null)
    {
        if (!_activityKinds.TryGetValue(kindRole, out var held))
            held = _activityKinds[kindRole] = await ActivityKindBoundByAsync(kindRole);
        if (held is not { } kind)
            return false;

        using var response = await PostActivityAsync(kind, description, succeeded);
        if (response.StatusCode != System.Net.HttpStatusCode.BadRequest)
        {
            await EnsureSuccessCarryingTheReasonAsync(response);
            return true;
        }

        // The broker refuses a kind the model no longer binds, and refuses a report for other reasons too.
        var readAgain = _activityKinds[kindRole] = await ActivityKindBoundByAsync(kindRole);
        if (readAgain == kind)
            await EnsureSuccessCarryingTheReasonAsync(response);
        if (readAgain is not { } rebound)
            return false;

        using var resent = await PostActivityAsync(rebound, description, succeeded);
        await EnsureSuccessCarryingTheReasonAsync(resent);
        return true;
    }

    private async Task<Guid?> ActivityKindBoundByAsync(Guid kindRole) =>
        await GetThingBoundByAsync(kindRole) is { } kind ? kind.GetProperty("Id").GetGuid() : null;

    private Task<HttpResponseMessage> PostActivityAsync(Guid kind, string? description, bool? succeeded) =>
        _httpClient.PostAsJsonAsync(
            $"{_myceliumUrl}/api/operator-activity",
            new { Kind = kind.ToString(), Description = description, Succeeded = succeeded });

    public DateTime? HeldUntil => _held?.Expiry;

    public virtual async Task<string> GetTokenAsync()
    {
        if (_held is { } held && _clock() < held.Expiry)
        {
            return held.Value;
        }

        await _asking.WaitAsync();
        try
        {
            return _held is { } heldMeanwhile && _clock() < heldMeanwhile.Expiry
                ? heldMeanwhile.Value
                : await AskForATokenAsync();
        }
        finally
        {
            _asking.Release();
        }
    }

    private async Task<string> AskForATokenAsync()
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            throw new KeyRefusedException(
                "No API key configured. Set VOS_API_KEY_FILE to a file holding the key before starting this program.");
        }

        List<KeyValuePair<string, string>> fields = _personsAccessToken is { } personsAccessToken
            ? [new("grant_type", TokenExchangeGrant), new("subject_token", personsAccessToken()),
                new("subject_token_type", AccessTokenType)]
            : [new("grant_type", "client_credentials")];
        if (_modelId is { } model) fields.Add(new("model", model.ToString()));
        var request = new HttpRequestMessage(HttpMethod.Post, $"{_myceliumUrl}/oauth/token")
        {
            Content = new FormUrlEncodedContent(fields),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{_apiKey[..Math.Min(KeyPrefixLength, _apiKey.Length)]}:{_apiKey}")));

        var response = await _httpClient.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            var asked = _personsAccessToken is null ? "API key authentication" : "The exchange of a person's token";
            var message = $"{asked} failed ({response.StatusCode}): {DescriptionIn(body) ?? body}";
            throw ModelsListedIn(response, body) is { } models
                ? new ModelNotNamedException(message, models)
                : new KeyRefusedException(message);
        }

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        var token = result.GetProperty("access_token").GetString()!;
        if (result.TryGetProperty("expires_in", out var lifetime) && lifetime.TryGetInt32(out var seconds))
            _held = new HeldToken(token, _clock().AddSeconds(seconds) - ReplacementLeadTime);
        return token;
    }

    private static string? DescriptionIn(string body)
    {
        try
        {
            using var answer = JsonDocument.Parse(body);
            return answer.RootElement.ValueKind == JsonValueKind.Object
                && answer.RootElement.TryGetProperty("error_description", out var description)
                && description.ValueKind == JsonValueKind.String
                    ? description.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Never an empty list, because a caller reads the key's role through the first model listed.
    private static IReadOnlyList<ReachableModel>? ModelsListedIn(HttpResponseMessage response, string body)
    {
        if (response.StatusCode != System.Net.HttpStatusCode.BadRequest) return null;
        try
        {
            using var answer = JsonDocument.Parse(body);
            if (answer.RootElement.ValueKind != JsonValueKind.Object
                || !answer.RootElement.TryGetProperty("models", out var listed) || listed.ValueKind != JsonValueKind.Array)
                return null;

            var models = new List<ReachableModel>();
            foreach (var model in listed.EnumerateArray())
            {
                if (model.ValueKind != JsonValueKind.Object
                    || !model.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || !id.TryGetGuid(out var identifier)
                    || !model.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String)
                    return null;
                models.Add(new ReachableModel(identifier, name.GetString()!));
            }

            return models.Count > 0 ? models : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<JsonElement> ReadAsync(string url) => await AnsweredAsync(await _httpClient.GetAsync(url));

    private async Task<JsonElement?> ReadUnlessNotFoundAsync(string url)
    {
        var response = await _httpClient.GetAsync(url);
        return response.StatusCode == System.Net.HttpStatusCode.NotFound ? null : await AnsweredAsync(response);
    }

    private static async Task<JsonElement> AnsweredAsync(HttpResponseMessage response)
    {
        await EnsureSuccessCarryingTheReasonAsync(response);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static StringContent JsonBody<T>(T body) => JsonText(JsonSerializer.Serialize(body));

    private static StringContent JsonText(string json) => new(json, Encoding.UTF8, "application/json");

    public virtual async Task<JsonElement> GetLogTailAsync(int? lines, string? service) =>
        await ReadAsync($"{_myceliumUrl}/api/logs/tail{Query(("lines", lines?.ToString()), ("service", service))}");

    public virtual async Task<LogDownload> DownloadLogAsync(string? service)
    {
        var response = await _httpClient.GetAsync(
            $"{_myceliumUrl}/api/logs/download{Query(("service", service))}", HttpCompletionOption.ResponseHeadersRead);
        await EnsureSuccessCarryingTheReasonAsync(response);
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
            ?? (service is null ? "mycelium.log" : $"{service}.log");
        return new LogDownload(fileName, await response.Content.ReadAsStreamAsync());
    }

    public virtual IAsyncEnumerable<ServerSentEvent> FollowLogAsync(int? tail, string? service, CancellationToken cancellationToken)
        => StreamAsync($"{_myceliumUrl}/api/logs/stream{Query(("tail", tail?.ToString()), ("service", service))}", cancellationToken);

    public virtual async Task<JsonElement> GetLatestRequestsAsync(int? limit, Guid? connection) =>
        await ReadAsync($"{_myceliumUrl}/api/requests{Query(("limit", limit?.ToString()), ("connection", connection?.ToString()))}");

    // Null where the log holds no entry the caller is shown. An entry past the log's retention period
    // throws carrying 410 Gone, so a caller can tell it from one that never was.
    public virtual async Task<JsonElement?> GetRequestAsync(Guid id) =>
        await ReadUnlessNotFoundAsync($"{_myceliumUrl}/api/requests/{id}");

    // Null where nothing was recorded in that hour. Without an hour, this hour's file.
    public virtual async Task<LogDownload?> DownloadRequestsAsync(string? hour)
    {
        var response = await _httpClient.GetAsync(
            $"{_myceliumUrl}/api/requests/download{Query(("hour", hour))}", HttpCompletionOption.ResponseHeadersRead);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        await EnsureSuccessCarryingTheReasonAsync(response);
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
            ?? $"requests-{hour ?? "this-hour"}.jsonl";
        return new LogDownload(fileName, await response.Content.ReadAsStreamAsync());
    }

    public virtual IAsyncEnumerable<ServerSentEvent> FollowRequestsAsync(Guid? connection, CancellationToken cancellationToken)
        => StreamAsync($"{_myceliumUrl}/api/requests/stream{Query(("connection", connection?.ToString()))}", cancellationToken);

    public virtual IAsyncEnumerable<ServerSentEvent> WatchEventsAsync(CancellationToken cancellationToken)
        => StreamAsync($"{_myceliumUrl}/api/events/stream", cancellationToken);

    // A stream stays open as long as the caller listens, so it cannot go through the client whose
    // timeout bounds every request.
    private async IAsyncEnumerable<ServerSentEvent> StreamAsync(
        string url, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var token = await GetTokenAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _clientWithNoTimeLimit.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await EnsureSuccessCarryingTheReasonAsync(response);
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(body);
        await foreach (var received in ServerSentEvents.ReadAsync(reader, cancellationToken))
            yield return received;
    }

    private static string Query(params (string Name, string? Value)[] parameters)
    {
        var present = parameters
            .Where(parameter => !string.IsNullOrWhiteSpace(parameter.Value))
            .Select(parameter => $"{parameter.Name}={Uri.EscapeDataString(parameter.Value!)}")
            .ToList();
        return present.Count > 0 ? "?" + string.Join("&", present) : "";
    }

    private static string NameInPath(string name) =>
        name.Length == 0 || PlatformRoute.IsRemovedFromAnAddress(name)
            ? throw new ArgumentException(
                $"'{name}' cannot be asked for by name: a name that is empty, '.' or '..' cannot be put into an address.",
                nameof(name))
            : Uri.EscapeDataString(name);

    private static string BuildTimeRangeQuery(DateTime? startTime, DateTime? endTime)
        => Query(("startTime", startTime?.ToString("O")), ("endTime", endTime?.ToString("O")));

    public virtual async Task<JsonElement> GetAllThingsAsync() => await ReadAsync($"{_myceliumUrl}/api/things");

    public virtual async Task<JsonElement> GetThingsAsync(ThingListNarrowing narrowing) =>
        (await GetThingsWithCountAsync(narrowing)).Things;

    // The platform answers one name with the Thing itself or 404, before it reads any other narrowing, so only a lookup by name reads 404 as no Thing.
    public virtual async Task<ListedThings> GetThingsWithCountAsync(ThingListNarrowing narrowing)
    {
        var query = Query(
            ("name", narrowing.Names),
            ("type", narrowing.Type),
            ("within", narrowing.Within?.ToString()),
            ("limit", narrowing.Limit?.ToString()),
            ("properties", narrowing.Properties),
            ("propertyName", narrowing.PropertyName),
            ("propertyValue", narrowing.PropertyValue));
        // Sent even when blank, so the platform refuses an empty text rather than the list holding every Thing.
        if (narrowing.NameContains is { } part)
            query += (query.Length == 0 ? "?" : "&") + "nameContains=" + Uri.EscapeDataString(part);

        var response = await _httpClient.GetAsync($"{_myceliumUrl}/api/things" + query);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound && !string.IsNullOrEmpty(narrowing.Names))
            return new ListedThings(JsonDocument.Parse("[]").RootElement, null);
        var answer = await AnsweredAsync(response);
        var things = answer.ValueKind == JsonValueKind.Object
            ? JsonDocument.Parse($"[{answer.GetRawText()}]").RootElement
            : answer;
        return new ListedThings(things, MatchedBeforeTheCut(response));
    }

    private static int? MatchedBeforeTheCut(HttpResponseMessage response) =>
        response.Headers.TryGetValues("X-Total-Count", out var counted)
        && int.TryParse(counted.FirstOrDefault(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var matched)
            ? matched
            : null;

    // Null where the model has no range engine yet, which is the platform's 404 on this route.
    public virtual async Task<JsonElement?> GetModelDeclarationsAsync() =>
        await ReadUnlessNotFoundAsync($"{_myceliumUrl}/api/model/declarations");

    public virtual async Task<JsonElement> GetPropertyTypesAsync() => await ReadAsync($"{_myceliumUrl}/api/properties/types");

    // Every Thing's resolved properties in one call, keyed by Thing id. `scope` is effective (own and
    // inherited, with own values and overrides winning), own or inherited. Each property carries IsInherited
    // and InheritedFrom, and an inherited one is keyed by its qualified path ("Device.serialNumber"), so a
    // command reading the whole model sees what each Thing inherits without a request per Thing.
    public virtual async Task<JsonElement> GetAllPropertiesAsync(string scope = "effective") =>
        await ReadAsync($"{_myceliumUrl}/api/things/properties{Query(("scope", scope))}");

    public virtual async Task<JsonElement?> GetThingAsync(Guid id) =>
        await ReadUnlessNotFoundAsync($"{_myceliumUrl}/api/things/{id}");

    public virtual async Task<JsonElement> GetPropertiesAsync(Guid thingId) =>
        await ReadAsync($"{_myceliumUrl}/api/things/{thingId}/properties");

    public virtual async Task<JsonElement> GetInheritedPropertiesAsync(Guid thingId) =>
        await ReadAsync($"{_myceliumUrl}/api/things/{thingId}/inherited-properties");

    // Null where nothing is at the path, or the Thing cannot be read; the platform answers both alike.
    public virtual Task<PropertyAtPath?> GetThingPropertyByPathAsync(Guid thingId, string path) =>
        PropertyByPathAsync($"/api/things/{thingId}/properties/by-path/{PlatformRoute.CatchAll(path)}");

    public virtual Task<PropertyAtPath?> GetRelationshipPropertyByPathAsync(Guid relationshipId, string path) =>
        PropertyByPathAsync($"/api/relationships/{relationshipId}/properties/by-path/{PlatformRoute.CatchAll(path)}");

    private async Task<PropertyAtPath?> PropertyByPathAsync(string route)
    {
        var response = await _httpClient.GetAsync(PlatformRoute.AddressOf(_myceliumUrl, route));
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;
        if (response.StatusCode == System.Net.HttpStatusCode.Conflict)
        {
            var refusal = await response.Content.ReadFromJsonAsync<JsonElement>();
            return PropertyAtPath.MatchingMoreThanOne(
                [.. refusal.GetProperty("matchingPaths").EnumerateArray().Select(path => path.GetString()!)]);
        }

        return PropertyAtPath.From(await AnsweredAsync(response));
    }

    // The platform reads a comma in the name as separating several names, so a name holding one cannot be asked for.
    public virtual async Task<ThingByName> GetThingByNameAsync(string name)
    {
        var response = await _httpClient.GetAsync($"{_myceliumUrl}/api/things{Query(("name", name))}");
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return new ThingByName(null, []);
        if (response.StatusCode == System.Net.HttpStatusCode.Conflict)
        {
            var refusal = await response.Content.ReadFromJsonAsync<JsonElement>();
            return new ThingByName(null, [.. refusal.GetProperty("matchingIds").EnumerateArray().Select(id => id.GetGuid())]);
        }

        return new ThingByName(await AnsweredAsync(response), []);
    }

    // The selector is taken as a tree and never as text, so a name it holds cannot change what is selected.
    public virtual async Task<JsonElement> ReadSelectionAsync(JsonNode selector) =>
        await AnsweredAsync(await _httpClient.PostAsync($"{_myceliumUrl}/api/snapshots", JsonText(selector.ToJsonString())));

    public virtual Task<string> RequestAsync(HttpMethod method, string path, string? bodyJson = null) =>
        RequestThroughAsync(_httpClient, method, path, bodyJson);

    public virtual Task<string> RequestWithNoTimeLimitAsync(HttpMethod method, string path, string? bodyJson = null) =>
        RequestThroughAsync(_clientWithNoTimeLimit, method, path, bodyJson);

    private async Task<string> RequestThroughAsync(HttpClient client, HttpMethod method, string path, string? bodyJson)
    {
        var request = new HttpRequestMessage(method, PlatformRoute.AddressOf(_myceliumUrl, path));
        if (bodyJson is not null)
            request.Content = JsonText(bodyJson);
        var response = await client.SendAsync(request);
        await EnsureSuccessCarryingTheReasonAsync(response);
        return await response.Content.ReadAsStringAsync();
    }

    // Null where the model binds nothing to the role, or binds something the caller may not read.
    public virtual async Task<JsonElement?> GetThingBoundByAsync(Guid roleId) =>
        await ReadUnlessNotFoundAsync($"{_myceliumUrl}/api/things{Query(("boundBy", roleId.ToString()))}");

    public virtual async Task<JsonElement> CreateThingAsync(string name, bool isArchetype) =>
        await AnsweredAsync(await _httpClient.PostAsync($"{_myceliumUrl}/api/things", JsonBody(new { Name = name, IsArchetype = isArchetype })));

    public virtual async Task<bool> DeleteThingAsync(Guid id)
    {
        var response = await _httpClient.DeleteAsync($"{_myceliumUrl}/api/things/{id}");
        return await TrueUnlessNotFoundAsync(response);
    }

    // Renames a Thing in place, keeping its Id and every relationship. The broker records the rename as a
    // NameSet Fact, so it reaches everyone following the model's events and a read at an earlier time shows the old name.
    public virtual async Task<bool> RenameThingAsync(Guid id, string newName)
    {
        var response = await _httpClient.PutAsync($"{_myceliumUrl}/api/things/{id}/name", JsonBody(new { Name = newName }));
        return await TrueUnlessNotFoundAsync(response);
    }

    // The platform changes a property a Thing already holds through PUT and adds one through POST on
    // the same path; a set sent where an add was meant answers 404.
    public virtual Task<JsonElement> SetPropertyAsync(Guid thingId, string name, string type, object? value)
        => WritePropertyAsync(HttpMethod.Put, $"{_myceliumUrl}/api/things/{thingId}/properties", name, type, value);

    public virtual Task<JsonElement> AddPropertyAsync(Guid thingId, string name, string type, object? value)
        => WritePropertyAsync(HttpMethod.Post, $"{_myceliumUrl}/api/things/{thingId}/properties", name, type, value);

    private async Task<JsonElement> WritePropertyAsync(HttpMethod method, string url, string name, string type, object? value)
    {
        using var request = new HttpRequestMessage(method, url)
        {
            Content = JsonBody(new { Name = name, Type = PropertyTypeNames.Canonical(type), Value = value }),
        };
        return await AnsweredAsync(await _httpClient.SendAsync(request));
    }

    public virtual async Task<bool> DeletePropertyAsync(Guid thingId, string propertyName)
    {
        var response = await _httpClient.DeleteAsync($"{_myceliumUrl}/api/things/{thingId}/properties/{NameInPath(propertyName)}");
        return await TrueUnlessNotFoundAsync(response);
    }

    public virtual async Task<long> WriteFactAsync(Guid thingId, string propertyName, object? value)
    {
        using var response = await _httpClient.PostAsync(
            $"{_myceliumUrl}/api/things/{thingId}/properties/{NameInPath(propertyName)}/facts",
            JsonBody(new { Value = value }));
        return (await AnsweredAsync(response)).GetProperty("sequenceNumber").GetInt64();
    }

    public virtual async Task<long> RetractPropertyAsync(Guid thingId, string propertyName)
    {
        using var response = await _httpClient.DeleteAsync($"{_myceliumUrl}/api/things/{thingId}/properties/{NameInPath(propertyName)}");
        return (await AnsweredAsync(response)).GetProperty("sequenceNumber").GetInt64();
    }

    public virtual async Task<JsonElement> GetAllRelationshipsAsync() => await ReadAsync($"{_myceliumUrl}/api/relationships");

    public virtual async Task<JsonElement?> GetRelationshipAsync(Guid id) =>
        await ReadUnlessNotFoundAsync($"{_myceliumUrl}/api/relationships/{id}");

    public virtual async Task<JsonElement> GetRelationshipRangesAsync(Guid id) =>
        await ReadAsync($"{_myceliumUrl}/api/relationships/{id}/ranges");

    public virtual async Task<JsonElement> CreateRelationshipRangeAsync(Guid id, string name, string criteria) =>
        await AnsweredAsync(await _httpClient.PostAsync(
            $"{_myceliumUrl}/api/relationships/{id}/ranges", JsonBody(new { Name = name, Criteria = criteria })));

    public virtual async Task<bool> DeleteRelationshipRangeAsync(Guid id, string rangeName) =>
        await TrueUnlessNotFoundAsync(
            await _httpClient.DeleteAsync($"{_myceliumUrl}/api/relationships/{id}/ranges/{NameInPath(rangeName)}"));

    public virtual async Task<JsonElement> GetRelationshipStatesAsync(Guid id) =>
        await ReadAsync($"{_myceliumUrl}/api/relationships/{id}/states");

    public virtual async Task<JsonElement> CreateRelationshipAsync(Guid subjectId, Guid predicateId, Guid targetId) =>
        await AnsweredAsync(await _httpClient.PostAsync(
            $"{_myceliumUrl}/api/relationships", JsonBody(new { SubjectId = subjectId, PredicateId = predicateId, TargetId = targetId })));

    public virtual async Task<bool> DeleteRelationshipAsync(Guid id)
    {
        var response = await _httpClient.DeleteAsync($"{_myceliumUrl}/api/relationships/{id}");
        return await TrueUnlessNotFoundAsync(response);
    }

    // A relationship's property write adds the property when the relationship does not hold it yet.
    public virtual Task<JsonElement> SetRelationshipPropertyAsync(Guid relId, string name, string type, object? value)
        => WritePropertyAsync(HttpMethod.Put, $"{_myceliumUrl}/api/relationships/{relId}/properties", name, type, value);

    public virtual async Task<bool> DeleteRelationshipPropertyAsync(Guid relId, string propertyName)
    {
        var response = await _httpClient.DeleteAsync($"{_myceliumUrl}/api/relationships/{relId}/properties/{NameInPath(propertyName)}");
        return await TrueUnlessNotFoundAsync(response);
    }

    public virtual async Task<JsonElement> GetAllServicesAsync() => await ReadAsync($"{_myceliumUrl}/api/mycelium/services");

    // Every connection the model declares, each with what it resolves to. The platform resolves these —
    // a value may be held on the Thing, inherited through its `is` chain, or reached by a relationship — so
    // this client reads the answers and resolves nothing itself.
    public virtual async Task<JsonElement> GetAllConnectionsAsync() => await ReadAsync($"{_myceliumUrl}/api/mycelium/connections");

    public virtual async Task ShutdownMyceliumAsync()
    {
        var response = await _httpClient.PostAsync($"{_myceliumUrl}/api/mycelium/shutdown", null);
        await EnsureSuccessCarryingTheReasonAsync(response);
    }

    public virtual async Task<bool> StopServiceAsync(Guid handlerId)
    {
        var response = await _httpClient.PostAsync($"{_myceliumUrl}/api/mycelium/services/{handlerId}/stop", null);
        return await TrueUnlessNotFoundAsync(response);
    }

    public virtual async Task<bool> StartServiceAsync(Guid handlerId)
    {
        var response = await _httpClient.PostAsync($"{_myceliumUrl}/api/mycelium/services/{handlerId}/start", null);
        return await TrueUnlessNotFoundAsync(response);
    }

    public virtual async Task<string> GetModelJsonAsync()
    {
        var response = await _httpClient.GetAsync($"{_myceliumUrl}/api/model");
        await EnsureSuccessCarryingTheReasonAsync(response);
        return await response.Content.ReadAsStringAsync();
    }

    public virtual Task<string> SetModelAsync(string modelJson) => PostBodyAsync($"{_myceliumUrl}/api/model", modelJson);

    public virtual async Task ClearModelAsync()
    {
        var response = await _httpClient.DeleteAsync($"{_myceliumUrl}/api/model");
        await EnsureSuccessCarryingTheReasonAsync(response);
    }

    // Applies a fragment (a {Name, Things, Relationships} batch) to the live model: what is missing is added
    // and what is there is updated, so applying it again changes nothing, and the server works out what each
    // Thing inherits. SetModelAsync replaces the whole model instead.
    public virtual async Task<JsonElement> ApplyFragmentAsync(string fragmentJson) =>
        await AnsweredAsync(await _httpClient.PostAsync($"{_myceliumUrl}/api/model/fragment", JsonText(fragmentJson)));

    // Carry a group out of this model into a project model built for it from a template. The token names
    // the SOURCE, the opposite way round from a graft: the receiving model does not exist when the call
    // begins. Promoting the same group twice produces one project, because the server derives both the
    // project model's identifier and the identifiers inside it rather than generating them.
    public virtual async Task<JsonElement> PromoteAsync(
        Guid recordId, string reason, IReadOnlyList<string> followedPredicateNames, string template, string projectName)
    {
        var body = JsonBody(new
        {
            RecordId = recordId,
            Reason = reason,
            FollowedPredicateNames = followedPredicateNames,
            Template = template,
            ProjectName = projectName,
        });
        // The platform answers once every reading is copied, and stops the copy when its caller leaves.
        return await AnsweredAsync(await _clientWithNoTimeLimit.PostAsync($"{_myceliumUrl}/api/model/promote", body));
    }

    // Take a Thing and everything beneath it out of this model — the promotion's reach in reverse, so the
    // group a promotion carries out is the group a rejection clears. Members are retracted rather than
    // erased: the live model stops answering with them and a restart replays them back retracted.
    public virtual async Task<JsonElement> PruneAsync(
        Guid rootThingId, IReadOnlyList<string> followedPredicateNames) =>
        await AnsweredAsync(await _httpClient.PostAsync(
            $"{_myceliumUrl}/api/model/prune", JsonBody(new { RootThingId = rootThingId, FollowedPredicateNames = followedPredicateNames })));

    public virtual async Task<JsonElement> ShowGroupAsync(Guid rootThingId, IReadOnlyList<string> followedPredicateNames)
    {
        var answered = await AnsweredAsync(await _httpClient.PostAsync(
            $"{_myceliumUrl}/api/model/prune",
            JsonBody(new { RootThingId = rootThingId, FollowedPredicateNames = followedPredicateNames, Preview = true })));
        // A platform that does not know the word Preview ignores it and removes the group.
        return answered.TryGetProperty("group", out var group)
            ? group
            : throw new HttpRequestException(
                "The platform did not answer with a preview, so the group may have been removed. Read its Things before doing anything else.");
    }

    public virtual async Task<JsonElement> PruneExactlyAsync(
        Guid rootThingId, IReadOnlyList<string> followedPredicateNames, IReadOnlyList<Guid> expected) =>
        await AnsweredAsync(await _httpClient.PostAsync(
            $"{_myceliumUrl}/api/model/prune",
            JsonBody(new { RootThingId = rootThingId, FollowedPredicateNames = followedPredicateNames, Expected = expected })));

    // Upload an IFC file to the Xylem ingestion service, which parses it and applies the graph to the
    // model (mode: "merge" | "new-model"). Authenticated with a Mycelium token; returns the service's
    // result JSON ({ success, thingsCreated, thingsUpdated, relationshipsCreated, error }) for both
    // success and validation-failure responses so the caller can report either.
    //
    // The service replies only when the ingest is done, however long that takes, and stops the ingest
    // when its caller leaves. So the upload cannot go through the client whose timeout bounds every
    // request.
    public virtual async Task<JsonElement> IngestIfcAsync(string ingestUrl, string filePath, string modelName, string mode)
    {
        var token = await GetTokenAsync();
        using var form = new MultipartFormDataContent();
        await using var file = File.OpenRead(filePath);
        var fileContent = new StreamContent(file);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(fileContent, "file", Path.GetFileName(filePath));
        form.Add(new StringContent(modelName), "name");
        form.Add(new StringContent(mode), "mode");

        var request = new HttpRequestMessage(HttpMethod.Post, $"{ingestUrl.TrimEnd('/')}/ingest") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _clientWithNoTimeLimit.SendAsync(request);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public virtual async Task<JsonElement> GetEngineMetricsAsync() => await ReadAsync($"{_myceliumUrl}/api/engines/metrics");

    public virtual async Task<JsonElement> GetEngineReactorsAsync() =>
        await ReadAsync($"{_myceliumUrl}/api/engines/metrics/reactors");

    public virtual async Task<JsonElement> GetSnapshotResolutionMetricsAsync() =>
        await ReadAsync($"{_myceliumUrl}/api/snapshots/resolution/metrics");

    public virtual async Task<JsonElement> GetPastValuesHeldAsync() => await ReadAsync($"{_myceliumUrl}/api/model/versions");

    public virtual async Task<JsonElement> GetSeedStatusAsync() => await ReadAsync($"{_myceliumUrl}/api/mycelium/startup-status");

    public virtual async Task<JsonElement> ListLibrarySeedsAsync() => await ReadAsync($"{_myceliumUrl}/api/mycelium/library-seeds");

    public virtual async Task<JsonElement> LoadLibrarySeedAsync(string name) =>
        await AnsweredAsync(await _httpClient.PostAsync($"{_myceliumUrl}/api/mycelium/library-seeds/{NameInPath(name)}/load", null));

    public virtual async Task<JsonElement> SaveLibrarySeedAsync(string name) =>
        await AnsweredAsync(await _httpClient.PutAsync($"{_myceliumUrl}/api/mycelium/library-seeds/{NameInPath(name)}", null));

    public virtual async Task<JsonElement> ReloadSeedsAsync() =>
        await AnsweredAsync(await _httpClient.PostAsync($"{_myceliumUrl}/api/mycelium/seeds/reload", null));

    public virtual async Task<JsonElement> GetEndpointsAsync() => await ReadAsync($"{_myceliumUrl}/api/endpoints");

    public virtual async Task<JsonElement> ListModelsAsync() => await ReadAsync($"{_myceliumUrl}/api/models");

    public virtual async Task SwitchModelAsync(Guid modelId)
    {
        await _asking.WaitAsync();
        var (modelBefore, heldBefore) = (_modelId, _held);
        try
        {
            _modelId = modelId;
            _held = null;
            await AskForATokenAsync();
        }
        catch
        {
            (_modelId, _held) = (modelBefore, heldBefore);
            throw;
        }
        finally
        {
            _asking.Release();
        }
    }

    public virtual async Task<JsonElement> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword) =>
        await AnsweredAsync(await _httpClient.PutAsync(
            $"{_myceliumUrl}/api/auth/users/{userId}/password", JsonBody(new { CurrentPassword = currentPassword, NewPassword = newPassword })));

    // One act of administering accounts, posted as the platform's Accounts page posts it: the
    // act under view, the account under record, the values it asks for beside them. A
    // refusal carries the route's own words, which is what an operator is told.
    public virtual async Task<JsonElement> AdministerAccountsAsync(object act) =>
        await AnsweredAsync(await _httpClient.PostAsync($"{_myceliumUrl}/api/auth/administration", JsonBody(act)));

    public virtual Task<string> PostToEndpointAsync(string subdomain, string bodyJson)
        => PostBodyAsync($"{_myceliumUrl}/api/endpoints/{NameInPath(subdomain)}", bodyJson);

    public virtual Task<string> RequestServiceAsync(Guid handlerId, string bodyJson)
        => PostBodyAsync($"{_myceliumUrl}/api/mycelium/services/{handlerId}/request", bodyJson);

    public virtual Task<string> RetryCallAsync(Guid recordId, string? reason)
        => PostBodyAsync(
            $"{_myceliumUrl}/api/relationships/{recordId}/retry",
            reason is null ? "{}" : JsonSerializer.Serialize(new { reason }));

    private async Task<string> PostBodyAsync(string url, string bodyJson)
    {
        var response = await _httpClient.PostAsync(url, JsonText(bodyJson));
        await EnsureSuccessCarryingTheReasonAsync(response);
        return await response.Content.ReadAsStringAsync();
    }

    public virtual async Task<JsonElement> GetDefaultPropertyModeAsync() => await ReadAsync($"{_myceliumUrl}/api/config/property-mode");

    public virtual async Task<JsonElement> SetDefaultPropertyModeAsync(
        string mode, int? ringBufferSize = null, int? sampleRate = null, int? sampleSeconds = null,
        int? fullHistoryVersionsInMemory = null, int? fullHistorySecondsInMemory = null)
    {
        var payload = ModePayload(mode, ringBufferSize, sampleRate, sampleSeconds);
        if (fullHistoryVersionsInMemory.HasValue) payload["FullHistoryVersionsInMemory"] = fullHistoryVersionsInMemory.Value;
        if (fullHistorySecondsInMemory.HasValue) payload["FullHistorySecondsInMemory"] = fullHistorySecondsInMemory.Value;

        return await AnsweredAsync(await _httpClient.PutAsync($"{_myceliumUrl}/api/config/property-mode", JsonBody(payload)));
    }

    private static Dictionary<string, object?> ModePayload(string mode, int? ringBufferSize, int? sampleRate, int? sampleSeconds)
    {
        var payload = new Dictionary<string, object?> { ["Mode"] = mode };
        if (ringBufferSize.HasValue) payload["RingBufferSize"] = ringBufferSize.Value;
        if (sampleRate.HasValue) payload["SampleRate"] = sampleRate.Value;
        if (sampleSeconds.HasValue) payload["SampleSeconds"] = sampleSeconds.Value;
        return payload;
    }

    public virtual async Task<JsonElement> GetPropertyModeAsync(Guid thingId, string propertyName) =>
        await ReadAsync($"{_myceliumUrl}/api/things/{thingId}/properties/{NameInPath(propertyName)}/mode");

    public virtual async Task<JsonElement> SetPropertyModeAsync(
        Guid thingId, string propertyName, string mode, int? ringBufferSize = null, int? sampleRate = null, int? sampleSeconds = null) =>
        await AnsweredAsync(await _httpClient.PutAsync(
            $"{_myceliumUrl}/api/things/{thingId}/properties/{NameInPath(propertyName)}/mode",
            JsonBody(ModePayload(mode, ringBufferSize, sampleRate, sampleSeconds))));

    public virtual async Task<JsonElement> GetRelationshipPropertyModeAsync(Guid relationshipId, string propertyName) =>
        await ReadAsync($"{_myceliumUrl}/api/relationships/{relationshipId}/properties/{NameInPath(propertyName)}/mode");

    public virtual async Task<JsonElement> SetRelationshipPropertyModeAsync(
        Guid relationshipId, string propertyName, string mode, int? ringBufferSize = null, int? sampleRate = null, int? sampleSeconds = null) =>
        await AnsweredAsync(await _httpClient.PutAsync(
            $"{_myceliumUrl}/api/relationships/{relationshipId}/properties/{NameInPath(propertyName)}/mode",
            JsonBody(ModePayload(mode, ringBufferSize, sampleRate, sampleSeconds))));

    public virtual async Task<JsonElement> GetValueWritersAsync() => await ReadAsync($"{_myceliumUrl}/api/config/value-writers");

    // The platform answers a refusal with its reason, and the default status-code check throws that
    // body away — leaving the operator "400 (Bad Request)" and nothing to act on.
    internal static async Task EnsureSuccessCarryingTheReasonAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;

        var body = (await response.Content.ReadAsStringAsync()).Trim();
        var reason = body.Length == 0
            ? $"{(int)response.StatusCode} {response.ReasonPhrase}"
            : $"{(int)response.StatusCode} {response.ReasonPhrase}: {body}";
        throw new RequestRefusedException(reason, response.StatusCode, body);
    }

    // False says the platform does not hold what was named. Any other refusal has a reason of its
    // own, and answering false for it would have the command report "not found".
    private static async Task<bool> TrueUnlessNotFoundAsync(HttpResponseMessage response)
    {
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return false;
        await EnsureSuccessCarryingTheReasonAsync(response);
        return true;
    }

    public virtual async Task<JsonElement> GetModelAtTimeAsync(DateTime? timestamp = null) =>
        await ReadAsync($"{_myceliumUrl}/api/model{Query(("timestamp", timestamp?.ToString("O")))}");

    public virtual async Task<JsonElement?> GetThingAtTimeAsync(Guid id, DateTime? timestamp = null) =>
        await ReadUnlessNotFoundAsync($"{_myceliumUrl}/api/things/{id}{Query(("timestamp", timestamp?.ToString("O")))}");

    public virtual async Task<JsonElement?> GetThingAtTimeEvenIfDeletedSinceAsync(Guid id, DateTime timestamp) =>
        await ReadUnlessNotFoundAsync($"{_myceliumUrl}/api/things/{id}{Query(("timestamp", timestamp.ToString("O")), ("retracted", "true"))}");

    public virtual async Task<JsonElement> GetPropertyVersionsAsync(
        Guid thingId, string propertyName, DateTime? startTime = null, DateTime? endTime = null) =>
        await ReadAsync(
            $"{_myceliumUrl}/api/things/{thingId}/properties/{NameInPath(propertyName)}/versions{BuildTimeRangeQuery(startTime, endTime)}");

    public virtual async Task<JsonElement> GetPropertyHistoryAsync(
        Guid thingId, string propertyName, DateTime? from = null, DateTime? to = null, int? limit = null) =>
        await ReadAsync(
            $"{_myceliumUrl}/api/things/{thingId}/properties/{NameInPath(propertyName)}/history{Window(from, to, limit)}");

    public virtual async Task<JsonElement> GetRelationshipPropertyVersionsAsync(
        Guid relationshipId, string propertyName, DateTime? startTime = null, DateTime? endTime = null, int? limit = null) =>
        await ReadAsync(
            $"{_myceliumUrl}/api/relationships/{relationshipId}/properties/{NameInPath(propertyName)}/versions"
            + Query(("startTime", startTime?.ToString("O")), ("endTime", endTime?.ToString("O")), ("limit", limit?.ToString())));

    public virtual async Task<JsonElement> ReduceHistoryAsync(JsonNode question) =>
        await AnsweredAsync(await _httpClient.PostAsync($"{_myceliumUrl}/api/temporal/reduce", JsonText(question.ToJsonString())));

    public virtual async Task<JsonElement> ListChangesAsync(JsonNode question) =>
        await AnsweredAsync(await _httpClient.PostAsync($"{_myceliumUrl}/api/temporal/changes", JsonText(question.ToJsonString())));

    public virtual async Task<JsonElement> GetPlatformTimeAsync() => await ReadAsync($"{_myceliumUrl}/api/time");

    public virtual async Task<JsonElement> GetThingMutationsAsync(
        Guid thingId, DateTime? startTime = null, DateTime? endTime = null) =>
        await ReadAsync($"{_myceliumUrl}/api/things/{thingId}/mutations{BuildTimeRangeQuery(startTime, endTime)}");

    public virtual async Task<JsonElement> GetModelMutationsAsync(DateTime? startTime = null, DateTime? endTime = null) =>
        await ReadAsync($"{_myceliumUrl}/api/mutations{BuildTimeRangeQuery(startTime, endTime)}");

    public virtual async Task<JsonElement> GetRelationshipMutationsAsync(
        Guid relationshipId, DateTime? startTime = null, DateTime? endTime = null) =>
        await ReadAsync($"{_myceliumUrl}/api/relationships/{relationshipId}/mutations{BuildTimeRangeQuery(startTime, endTime)}");

    public virtual async Task<JsonElement> CreateRangeAsync(
        Guid thingId,
        string name,
        string criteria,
        string? property = null,
        object? bounds = null)
    {
        var payload = new Dictionary<string, object?> { ["Name"] = name, ["Criteria"] = criteria };
        if (property != null) payload["Property"] = property;
        if (bounds != null) payload["Bounds"] = bounds;

        return await AnsweredAsync(await _httpClient.PostAsync($"{_myceliumUrl}/api/things/{thingId}/ranges", JsonBody(payload)));
    }

    public virtual async Task<JsonElement> GetRangesAsync(Guid thingId) =>
        await ReadAsync($"{_myceliumUrl}/api/things/{thingId}/ranges");

    public virtual async Task<JsonElement?> GetRangeAsync(Guid thingId, string rangeName) =>
        await ReadUnlessNotFoundAsync($"{_myceliumUrl}/api/things/{thingId}/ranges/{NameInPath(rangeName)}");

    public virtual async Task<bool> DeleteRangeAsync(Guid thingId, string rangeName)
    {
        var response = await _httpClient.DeleteAsync($"{_myceliumUrl}/api/things/{thingId}/ranges/{NameInPath(rangeName)}");
        return await TrueUnlessNotFoundAsync(response);
    }

    public virtual async Task<JsonElement> GetStatesAsync(Guid thingId) =>
        await ReadAsync($"{_myceliumUrl}/api/things/{thingId}/states");

    public virtual async Task<JsonElement> GetStateTransitionsAsync(Guid thingId, DateTime? from, DateTime? to, int? limit = null) =>
        await ReadAsync($"{_myceliumUrl}/api/things/{thingId}/state-transitions{Window(from, to, limit)}");

    public virtual async Task<JsonElement> GetStateOccurrencesAsync(
        Guid thingId, string stateName, DateTime? from, DateTime? to, int? limit = null) =>
        await ReadAsync($"{_myceliumUrl}/api/things/{thingId}/states/{NameInPath(stateName)}/occurrences{Window(from, to, limit)}");

    private static string Window(DateTime? from, DateTime? to, int? limit) =>
        Query(("from", from?.ToString("O")), ("to", to?.ToString("O")), ("limit", limit?.ToString()));

    public virtual async Task<JsonElement> ValidateCriteriaAsync(string criteria) =>
        await AnsweredAsync(await _httpClient.PostAsync($"{_myceliumUrl}/api/ranges/validate", JsonBody(new { Criteria = criteria })));

    public virtual async Task<JsonElement> JudgeCriteriaAsync(Guid thingId, IReadOnlyList<string> conditions) =>
        await AnsweredAsync(await _httpClient.PostAsync(
            $"{_myceliumUrl}/api/things/{thingId}/criteria/verdicts", JsonBody(new { Texts = conditions })));

    // The narrowing is applied by the server, so the answer is the size of the caller's decision
    // rather than the size of the model. Kinds — the Things others `is` — are absent unless
    // includeArchetypes asks for them, which is the one thing that changes for a caller naming
    // nothing.
    public virtual async Task<JsonElement> GetThingsInStateAsync(string stateName, StateListNarrowing? narrowing = null)
    {
        var asked = narrowing ?? new StateListNarrowing();
        return await ReadAsync(
            $"{_myceliumUrl}/api/states/{NameInPath(stateName)}/things" + Query(
                ("alsoIn", asked.AlsoIn),
                ("notIn", asked.NotIn),
                ("type", asked.Type),
                ("within", asked.Within?.ToString()),
                ("includeArchetypes", asked.IncludeArchetypes ? "true" : null),
                ("limit", asked.Limit?.ToString()),
                ("properties", asked.Properties),
                ("countOnly", asked.CountOnly ? "true" : null)));
    }
}

// What a list read may be narrowed by, in the platform's own words: the kind a Thing `is`, the container
// that reaches it, the most to answer, the properties to send, the names to look up instead of listing, a
// property that must hold an exact text, and part of a name.
public sealed record ThingListNarrowing(
    string? Type = null, Guid? Within = null, int? Limit = null, string? Properties = null, string? Names = null,
    string? PropertyName = null, string? PropertyValue = null, string? NameContains = null)
{
    public bool IsEmpty =>
        Type is null && Within is null && Limit is null && Properties is null && Names is null
        && PropertyName is null && PropertyValue is null && NameContains is null;
}

// Matched is how many passed every narrowing before a limit cut the list, which the platform says only of a
// capped list.
public sealed record ListedThings(JsonElement Things, int? Matched);

public sealed record StateListNarrowing(
    string? AlsoIn = null,
    string? NotIn = null,
    string? Type = null,
    Guid? Within = null,
    bool IncludeArchetypes = false,
    int? Limit = null,
    string? Properties = null,
    bool CountOnly = false);
