using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Shared.DagNode;

// A step that works out figures of the SiteStudy on its 'subject' input from its site's readings.
public abstract class StudyStepService : DagNodeService
{
    public const string SubjectPort = "subject";

    private static readonly JsonElement Empty = JsonDocument.Parse("{}").RootElement.Clone();

    private readonly SubscriptionClient _snapshots;

    protected StudyStepService(
        IHttpClientFactory httpClientFactory, ILogger logger, string myceliumUrl, LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey)
    {
        _snapshots = new SubscriptionClient(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey);
    }

    protected static Guid? StudyOf(JsonElement? subject)
    {
        var named = subject is { ValueKind: JsonValueKind.Object } thing && thing.TryGetProperty("id", out var id) ? id : subject;
        return named is { ValueKind: JsonValueKind.String } text && Guid.TryParse(text.GetString(), out var parsed) ? parsed : null;
    }

    protected static Guid? SiteOf(SnapshotDocument snapshot, Guid studyId)
    {
        if (snapshot.Bound(LandIntakeRoles.StudiedSite) is not [var studies]) return null;
        return snapshot.Relationships
            .Where(edge => edge.SubjectId == studyId && edge.PredicateId == studies.Id)
            .Select(edge => (Guid?)edge.TargetId)
            .FirstOrDefault();
    }

    protected async Task<StudyInputs> InputsOfAsync(Guid thingId, string serviceName, CancellationToken cancellationToken) =>
        new(await GetAsync(MyceliumRoutes.ThingProperties(thingId), cancellationToken) ?? Empty, serviceName);

    // One request for all, and a Thing the model no longer holds answers with nothing known.
    protected async Task<IReadOnlyDictionary<Guid, StudyInputs>> InputsOfEachAsync(
        IReadOnlyCollection<Guid> thingIds, string serviceName, CancellationToken cancellationToken)
    {
        if (thingIds.Count == 0) return new Dictionary<Guid, StudyInputs>();
        var answer = await GetAsync(MyceliumRoutes.PropertiesOfThings(thingIds), cancellationToken) ?? Empty;
        return thingIds.ToDictionary(
            id => id, id => new StudyInputs(answer.TryGetProperty(id.ToString(), out var properties) ? properties : Empty, serviceName));
    }

    protected Task<IReadOnlyList<Reading>> SeriesAsync(Guid siteId, string series, CancellationToken cancellationToken) =>
        SeriesAsync(siteId, series, since: null, cancellationToken);

    protected async Task<IReadOnlyList<Reading>> SeriesAsync(Guid siteId, string series, DateTime? since, CancellationToken cancellationToken)
    {
        var from = since is { } start ? $"?from={start:s}Z" : "";
        var answer = await GetAsync($"/api/things/{siteId}/properties/{Uri.EscapeDataString(series)}/observations{from}", cancellationToken);
        if (answer is not { } observations || !observations.TryGetProperty("samples", out var samples)) return [];
        return
        [
            .. samples.EnumerateArray()
                .Where(sample => sample.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Number)
                .Select(sample => new Reading(sample.GetProperty("observedAt").GetDateTime().ToUniversalTime(), sample.GetProperty("value").GetDouble())),
        ];
    }

    protected async Task<SnapshotDocument> ReadAsync(SubscriptionSelector selector, CancellationToken cancellationToken)
    {
        try
        {
            return (await _snapshots.ReadSnapshotAsync(selector, cancellationToken)).Snapshot;
        }
        catch (HttpRequestException unreachable) when (unreachable.StatusCode is null or >= HttpStatusCode.InternalServerError)
        {
            throw new FailureCanBeTriedAgainException($"The model could not be read: {unreachable.Message}");
        }
        catch (HttpRequestException refused)
        {
            throw new NodeFailedException($"The model refused the read: {refused.Message}");
        }
    }

    protected async Task ApplyAsync(object fragment, string what, CancellationToken cancellationToken)
    {
        var answer = await AskToApplyFragmentAsync(
            new StringContent(JsonSerializer.Serialize(fragment), Encoding.UTF8, "application/json"), BrokerPatience, cancellationToken);
        if (!answer.IsDone)
            throw (int)answer.Status >= 500
                ? new FailureCanBeTriedAgainException($"The model could not take {what}: {answer.Body}")
                : new NodeFailedException($"The model refused {what}: {answer.Body}");
    }

    // Null where the model holds no such Thing or property, which leaves a series or an input unknown rather than failing the run.
    private async Task<JsonElement?> GetAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var client = await CreateAuthenticatedClientAsync(BrokerPatience);
            using var response = await client.GetAsync($"{MyceliumUrl}{path}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            if ((int)response.StatusCode >= 500)
                throw new FailureCanBeTriedAgainException($"The model could not answer {path}: {(int)response.StatusCode}");
            if (!response.IsSuccessStatusCode)
                throw new NodeFailedException($"The model refused {path}: {(int)response.StatusCode}");
            return (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).Clone();
        }
        catch (HttpRequestException unreachable)
        {
            throw new FailureCanBeTriedAgainException($"The model could not be reached for {path}: {unreachable.Message}");
        }
    }
}
