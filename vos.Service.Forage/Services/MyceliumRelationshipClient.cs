using System.Net;
using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Forage.Services;

// The writes this service makes to the model: relating a subject to the vocabulary member a fetched word names — with the stale relationship
// removed — is how a discovered word becomes a relationship; relating a site to the Place its code names; and the
// coverage Things a run records what each call came to on.
//
// Every relationship is written as a fragment because the engine skips a relationship it already holds and passes over a removal
// already made, so a repeated write succeeds and leaves one copy.
public sealed class MyceliumRelationshipClient : MyceliumClientBase, ICoverageWriter
{
    public MyceliumRelationshipClient(
        IHttpClientFactory httpClientFactory, ILogger<MyceliumRelationshipClient> logger,
        string myceliumUrl, LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey) { }

    public async Task<bool> WriteCoverageAsync(IReadOnlyList<CoverageRecord> records, CancellationToken cancellationToken)
    {
        var name = string.Join(", ", records.Select(record => record.Name));
        return (await PostFragmentAsync(name, new
        {
            name,
            things = records.Select(record => new { id = record.Id, name = record.Name }),
            relationships = records.SelectMany(record => record.Relationships.Select(relationship => new
            {
                subject = record.Id,
                predicate = relationship.Predicate,
                target = relationship.Target,
            })),
        }, cancellationToken)).Answer == WriteAnswer.Written;
    }

    // Each replaced relationship is removed in the same write, so the subject never ends with both or with neither.
    public Task<WriteOutcome> WriteRelationshipAsync(
        string name, Guid subjectId, Guid predicateId, Guid targetId, IReadOnlyList<Guid> replacedTargetIds,
        CancellationToken cancellationToken) =>
        WriteTargetsAsync(name, subjectId, predicateId, [targetId], replacedTargetIds, cancellationToken);

    public Task<WriteOutcome> WriteTargetsAsync(
        string name, Guid subjectId, Guid predicateId, IReadOnlyList<Guid> addedTargetIds, IReadOnlyList<Guid> removedTargetIds,
        CancellationToken cancellationToken) =>
        PostFragmentAsync(name, new
        {
            name,
            relationships = addedTargetIds.Select(added => new { subject = subjectId, predicate = predicateId, target = added }),
            retractions = removedTargetIds.Select(removed => new { subject = subjectId, predicate = predicateId, target = removed }),
        }, cancellationToken);

    public Task<WriteOutcome> WriteRelationshipsAsync(
        string name, IReadOnlyList<(Guid Subject, Guid Predicate, Guid Target)> relationships, CancellationToken cancellationToken) =>
        PostFragmentAsync(name, new
        {
            name,
            relationships = relationships.Select(edge => new { subject = edge.Subject, predicate = edge.Predicate, target = edge.Target }),
        }, cancellationToken);

    private const int MostThingsAskedAbout = 1000;
    private const int MostChangesAnswered = 10_000;

    private sealed record ChangesAnswered(IReadOnlyList<Change> Changes);
    private sealed record Change(DateTimeOffset At, Guid ThingId);

    // A start before any model is named, because without one the platform leaves out the relationships a Thing was made with.
    public async Task<IReadOnlyDictionary<Guid, DateTime>> WhenFirstRelatedAsync(
        IReadOnlyList<Guid> things, Guid predicateId, CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(30));
        var changes = new List<Change>();
        foreach (var asked in things.Chunk(MostThingsAskedAbout))
        {
            using var response = await client.PostAsJsonAsync(
                $"{MyceliumUrl}/api/temporal/changes",
                new { things = asked, predicates = new[] { predicateId }, since = DateTime.UnixEpoch, limit = MostChangesAnswered }, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"Reading when the records were made failed ({(int)response.StatusCode} {response.StatusCode}).", null, response.StatusCode);
            changes.AddRange((await response.Content.ReadFromJsonAsync<ChangesAnswered>(cancellationToken))?.Changes ?? []);
        }
        return changes.GroupBy(change => change.ThingId)
            .ToDictionary(thing => thing.Key, thing => thing.Min(change => change.At).UtcDateTime);
    }

    public async Task<IReadOnlyList<SnapshotThing>> MembersAsync(
        Guid archetypeId, IEnumerable<string> properties, KeyValuePair<string, string>? holding, CancellationToken cancellationToken)
    {
        var answer = await AskForMembersAsync(archetypeId, properties, holding, TimeSpan.FromSeconds(30), cancellationToken);
        return answer.IsDone
            ? JsonSerializer.Deserialize<List<SnapshotThing>>(answer.Body, JsonSerializerOptions.Web) ?? []
            : throw new HttpRequestException(
                $"Reading the members of {archetypeId} was refused: {PlatformAnswer.RefusalOf(answer.Status, answer.Body)}", null, answer.Status);
    }

    public async Task<bool> RelateAsync(
        Guid subjectId, Guid predicateId, Guid targetId, CancellationToken cancellationToken) =>
        (await WriteRelationshipAsync($"{subjectId} -{predicateId}-> {targetId}", subjectId, predicateId, targetId, [], cancellationToken))
        .Answer == WriteAnswer.Written;

    // A Fact rather than an Observation: a run asserts what its own call came to, and nothing samples it
    // from a provider. The properties are declared FactOnly, so an observation would be refused.
    public async Task<bool> WriteFactAsync(
        Guid thingId, string property, object? value, CancellationToken cancellationToken)
    {
        try
        {
            await SetFactAsync(thingId, property, value);
            return true;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Error writing {Property} onto {Thing}", property, thingId);
            return false;
        }
    }

    private async Task<WriteOutcome> PostFragmentAsync(string name, object fragment, CancellationToken cancellationToken)
    {
        try
        {
            var answer = await AskToApplyFragmentAsync(JsonContent.Create(fragment), TimeSpan.FromSeconds(30), cancellationToken);
            if (answer.IsDone) return new WriteOutcome(WriteAnswer.Written);

            Logger.LogWarning("Refused writing {Name}: {Status} {Reason}", name, answer.Status, answer.Body);
            var reason = answer.ErrorWords() ?? $"{(int)answer.Status}: {answer.Body}";
            return answer.Status switch
            {
                HttpStatusCode.Forbidden => new WriteOutcome(WriteAnswer.Refused, reason),
                HttpStatusCode.BadRequest => new WriteOutcome(WriteAnswer.Rejected, reason),
                _ => new WriteOutcome(WriteAnswer.Unanswered, reason),
            };
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Error writing {Name}", name);
            return new WriteOutcome(WriteAnswer.Unanswered, exception.Message);
        }
    }
}

// Refused is a 403, which no retry passes; Rejected is a 400, whose cause only the model can tell; Unanswered is
// anything a later try may pass.
public enum WriteAnswer { Written, Refused, Rejected, Unanswered }

public sealed record WriteOutcome(WriteAnswer Answer, string? Reason = null);
