using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;

namespace vos.Hypha.Tools.Intake;

public sealed record IntakeAnswer(int Status, JsonElement Body, TimeSpan? RetryAfter)
{
    public bool IsAccepted => Status is >= 200 and < 300;

    public string Refusal =>
        Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String
            ? error.GetString()!
            : $"The intake service refused with status {Status}.";
}

// The handle is the only credential sent to the intake service: never the server's key and never a person's token.
public sealed class IntakeClient(string intakeUrl, HttpMessageHandler? transport = null, TimeProvider? time = null)
{
    public const string NoAnswer = "The intake service did not answer. Try again shortly.";

    private const string HandleHeader = "X-Submission-Handle";

    // Everybody using this server shares one budget at the intake service until they hold a handle.
    private static readonly TimeSpan FormIsKeptFor = TimeSpan.FromMinutes(5);

    private static readonly string[] OptionsAFormNeeds =
        ["allocationCategories", "hazardTypes", "hazardLevels", "boundarySources", "defaultProgramme", "areaMethod", "mostSitesStudiedTogether"];

    private readonly HttpClient _http = new(transport ?? new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
    private readonly string _address = intakeUrl.TrimEnd('/');
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private volatile KeptForm? _kept;

    private sealed record KeptForm(JsonElement Form, DateTimeOffset Until);

    public string? PublicFormUrl { get; init; }

    public string PageAt(string path) => _address + path;

    public async Task<JsonElement> ReadFormAsync(CancellationToken cancellation)
    {
        if (_kept is { } kept && _time.GetUtcNow() < kept.Until) return kept.Form;

        var fields = await AcceptedAsync(new HttpRequestMessage(HttpMethod.Get, PageAt("/submissions/form-description")), cancellation);
        var options = await AcceptedAsync(new HttpRequestMessage(HttpMethod.Get, PageAt("/submissions/form")), cancellation);

        var form = new JsonObject { ["fields"] = JsonNode.Parse(fields.GetProperty("fields").GetRawText()) };
        foreach (var option in OptionsAFormNeeds)
            if (options.TryGetProperty(option, out var offered)) form[option] = JsonNode.Parse(offered.GetRawText());

        var read = JsonSerializer.SerializeToElement(form);
        _kept = new KeptForm(read, _time.GetUtcNow() + FormIsKeptFor);
        return read;
    }

    public Task<IntakeAnswer> AskForACodeAsync(string emailAddress, CancellationToken cancellation) =>
        PostAsync("/submissions/assisted", handle: null, new { emailAddress }, cancellation);

    public Task<IntakeAnswer> ReadStateAsync(string handle, CancellationToken cancellation) =>
        PostAsync("/submissions/assisted/state", handle, new { }, cancellation);

    public Task<IntakeAnswer> SendAsync(string handle, object form, CancellationToken cancellation) =>
        PostAsync("/submissions", handle, form, cancellation);

    public Task<IntakeAnswer> ReadFindingsAsync(
        string handle, string reference, string emailAddress, Guid page, CancellationToken cancellation) =>
        PostAsync("/submissions/findings", handle, new { submissionId = reference, emailAddress, page }, cancellation);

    private Task<IntakeAnswer> PostAsync(string path, string? handle, object body, CancellationToken cancellation)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, PageAt(path)) { Content = JsonContent.Create(body) };
        if (handle is not null) request.Headers.TryAddWithoutValidation(HandleHeader, handle);
        return AskAsync(request, cancellation);
    }

    private async Task<JsonElement> AcceptedAsync(HttpRequestMessage request, CancellationToken cancellation) =>
        await AskAsync(request, cancellation) is { IsAccepted: true } accepted and { Body.ValueKind: JsonValueKind.Object }
            ? accepted.Body
            : throw new McpException(NoAnswer);

    private async Task<IntakeAnswer> AskAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        using (request)
        {
            try
            {
                using var answer = await _http.SendAsync(request, cancellation);
                return new IntakeAnswer(
                    (int)answer.StatusCode, Read(await answer.Content.ReadAsStringAsync(cancellation)), answer.Headers.RetryAfter?.Delta);
            }
            catch (Exception error) when (error is HttpRequestException
                                          || (error is TaskCanceledException && !cancellation.IsCancellationRequested))
            {
                throw new McpException(NoAnswer);
            }
        }
    }

    private static JsonElement Read(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<JsonElement>(body);
        }
        catch (JsonException)
        {
            return default;
        }
    }
}
