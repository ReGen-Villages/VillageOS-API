using System.Net;
using System.Text;
using System.Text.Json;
using vos.Service.Intake.Models;
using vos.Service.Shared;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

public sealed class IntakeMyceliumClient(
    IHttpClientFactory httpClientFactory,
    ILogger<IntakeMyceliumClient> logger,
    string myceliumUrl,
    LaunchToken? launchToken,
    TimeSpan waitForAPassedOnRequest,
    string? apiKey = null)
    : MyceliumClientBase(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
{
    private static readonly JsonSerializerOptions AsTheBrokerReadsIt = new(JsonSerializerDefaults.Web);

    public TimeSpan WaitForAPassedOnRequest { get; } = waitForAPassedOnRequest;

    // A read of the model kept exactly as the broker wrote it. What a submitter is answered with is the
    // broker's own envelope, so that it carries what draws each figure now and whatever the model starts
    // declaring later; a typed read would silently drop the difference.
    public async Task<JsonDocument> ReadAsync(SubscriptionSelector selector, CancellationToken cancellation)
    {
        var response = await ReadOnceAsync(selector, cancellation);
        using var answered = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
        return JsonDocument.Parse(answered.RootElement.GetProperty("snapshot").GetRawText());
    }

    public async Task<SnapshotDocument> ReadSnapshotAsync(SubscriptionSelector selector, CancellationToken cancellation)
    {
        var response = await ReadOnceAsync(selector, cancellation);
        var answered = await response.Content.ReadFromJsonAsync<SnapshotReadResult>(AsTheBrokerReadsIt, cancellation);
        return answered?.Snapshot ?? throw new HttpRequestException("Reading the model answered no snapshot.");
    }

    // Through the route that registers nothing, so a read made once leaves nothing for the broker to check
    // on every later write.
    private async Task<HttpResponseMessage> ReadOnceAsync(SubscriptionSelector selector, CancellationToken cancellation)
    {
        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(30));
        var response = await client.PostAsJsonAsync(
            $"{MyceliumUrl}/api/snapshots", selector, AsTheBrokerReadsIt, cancellation);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"Reading the model failed ({(int)response.StatusCode} {response.StatusCode}).",
                null, response.StatusCode);
        return response;
    }

    public async Task<JsonDocument?> ReadRelationshipAsync(Guid relationshipId, CancellationToken cancellation)
    {
        var client = await CreateAuthenticatedClientAsync();
        var response = await client.GetAsync($"{MyceliumUrl}/api/relationships/{relationshipId}", cancellation);
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogWarning(
                "Intake could not read the relationship {RelationshipId}: {Status}", relationshipId, (int)response.StatusCode);
            return null;
        }
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
    }

    // One Thing's ranges, own and inherited, as the broker answers them. A verdict reads its
    // target off the comparison a range makes, and a study's ranges sit on its archetype, so a reading
    // of the Things alone cannot answer one.
    public async Task<JsonDocument?> ReadRangesAsync(Guid thingId, CancellationToken cancellation)
    {
        var client = await CreateAuthenticatedClientAsync();
        var response = await client.GetAsync($"{MyceliumUrl}/api/things/{thingId}/ranges", cancellation);

        // A verdict the model holds still reads without the target it names, so a Thing the broker will
        // not answer about leaves that row without its figure rather than refusing the whole page.
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogWarning(
                "Intake could not read the ranges of {ThingId}: {Status}", thingId, (int)response.StatusCode);
            return null;
        }

        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
    }

    // The history reduction, forwarded as asked and answered as the broker answered it — its
    // status and its words — so a question the broker refuses reaches the page with the reason.
    public async Task<(int Status, string Body)> ReduceAsync(object question, CancellationToken cancellation)
    {
        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(30));
        var response = await client.PostAsJsonAsync($"{MyceliumUrl}/api/temporal/reduce", question, cancellation);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellation));
    }

    // No start is named, so the engine lists each Thing's changes from after the instant it was made.
    public async Task<ModelChanges> ReadChangesAsync(
        IReadOnlyList<Guid> things, IReadOnlyList<string> properties, IReadOnlyList<Guid> predicates, CancellationToken cancellation)
    {
        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(30));
        var response = await client.PostAsJsonAsync(
            $"{MyceliumUrl}/api/temporal/changes", new { things, properties, predicates }, cancellation);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"Reading what changed failed ({(int)response.StatusCode} {response.StatusCode}).", null, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<ModelChanges>(AsTheBrokerReadsIt, cancellation)
            ?? throw new HttpRequestException("Reading what changed answered nothing.");
    }

    // One call through the broker's endpoint-forward route, answered with the body the
    // forwarded service returned. Null is a call that was not answered — refused, failed, or out of
    // time — logged by its status and never by its body, and the caller decides what standing that
    // leaves the lookup in.
    public async Task<string?> CallEndpointAsync(
        string subdomain, object request, CancellationToken cancellation)
    {
        // The broker's limit ends a slow answer; this longer wait ends only a call the broker never answers.
        try
        {
            var client = await CreateAuthenticatedClientAsync(WaitForAPassedOnRequest);
            var response = await client.PostAsJsonAsync(
                $"{MyceliumUrl}/api/endpoints/{Uri.EscapeDataString(subdomain)}", request, cancellation);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadAsStringAsync(cancellation);

            Logger.LogWarning("Intake's call through endpoint '{Subdomain}' was answered {Status}",
                subdomain, (int)response.StatusCode);
            return null;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            Logger.LogWarning("Intake's call through endpoint '{Subdomain}' ran out of time", subdomain);
            return null;
        }
        catch (HttpRequestException error)
        {
            Logger.LogWarning(error, "Intake's call through endpoint '{Subdomain}' failed", subdomain);
            return null;
        }
    }

    public async Task<Guid?> FindThingIdByNameAsync(string name, CancellationToken cancellation)
    {
        var answer = await AskForThingNamedAsync(name, timeout: null, cancellation);
        return answer.Outcome switch
        {
            PlatformOutcome.NotFound => null,
            PlatformOutcome.Refused => throw new HttpRequestException(
                $"Looking up '{name}' failed ({(int)answer.Status} {answer.Status}).", null, answer.Status),
            _ => IdentifierOf(answer.Json()),
        };
    }

    // Whether the model already holds the Thing under this identifier. Asked by identifier rather
    // than by name because a name can answer with more than one Thing, and the caller derived this one.
    public async Task<bool> HoldsThingAsync(Guid identifier, CancellationToken cancellation)
    {
        var client = await CreateAuthenticatedClientAsync();
        var response = await client.GetAsync($"{MyceliumUrl}/api/things/{identifier}", cancellation);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return false;
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"Looking up '{identifier}' failed ({(int)response.StatusCode} {response.StatusCode}).",
                null, response.StatusCode);

        return true;
    }

    // A property the Thing no longer states is answered 404, which leaves it as asked.
    public async Task RetractPropertyAsync(Guid thingId, string property, CancellationToken cancellation)
    {
        var client = await CreateAuthenticatedClientAsync();
        var response = await client.DeleteAsync(
            $"{MyceliumUrl}/api/things/{thingId}/properties/{Uri.EscapeDataString(property)}", cancellation);

        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
            return;
        throw new HttpRequestException(
            $"Removing '{property}' from '{thingId}' failed ({(int)response.StatusCode} {response.StatusCode}).",
            null, response.StatusCode);
    }

    // A Thing the model no longer holds is answered 404, which leaves it as asked, so a removal that failed part
    // way can be asked again.
    public async Task DeleteThingAsync(Guid thingId, CancellationToken cancellation)
    {
        var answer = await AskToDeleteThingAsync(thingId, timeout: null, cancellation);
        if (answer.Outcome == PlatformOutcome.Refused)
            throw new HttpRequestException(
                $"Removing '{thingId}' failed ({(int)answer.Status} {answer.Status}).", null, answer.Status);
    }

    public async Task ApplyFragmentAsync(ModelFragment fragment, CancellationToken cancellation)
    {
        var answer = await AskToApplyFragmentAsync(
            new StringContent(JsonSerializer.Serialize(fragment), Encoding.UTF8, "application/json"),
            TimeSpan.FromSeconds(30), cancellation);
        if (answer.IsDone)
            return;

        // The model's refusal names the Thing and the property it could not accept; a bare status code
        // throws that away and leaves the planner with nothing to correct.
        throw new SubmissionError(RefusalCode.ModelRefused, $"The model refused the submission: {answer.Body}",
            Refusal.With(("refusal", answer.Body)));
    }
}
