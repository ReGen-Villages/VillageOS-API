using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using vos.Service.Shared;

namespace vos.Service.Tributary.Services;

public class MyceliumClient : MyceliumClientBase, IEndpointMyceliumClient
{
    // One batch's waits fit inside the 90 seconds the broker gives the call it forwards. A call writing
    // several batches can still outlast that, so the call's cancellation also ends a wait.
    public const int MostAttemptsAtOneBatch = 5;
    public static readonly TimeSpan LongestWaitForARefusedBatch = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _clock;

    public MyceliumClient(
        IHttpClientFactory httpClientFactory, ILogger<MyceliumClient> logger, string myceliumUrl, TimeProvider clock,
        LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
    {
        _clock = clock;
    }

    public readonly record struct MyceliumThing(Guid Id, string Name);

    public Task<ThingLookup> FindThingByNameAsync(string name, CancellationToken cancellationToken = default) =>
        LookUpAsync(() => AskForThingNamedAsync(name, BrokerPatience, cancellationToken), $"named {name}", cancellationToken);

    public Task<ThingLookup> ReadThingAsync(Guid thingId, CancellationToken cancellationToken = default) =>
        LookUpAsync(() => AskForThingAsync(thingId, BrokerPatience, cancellationToken), thingId.ToString(), cancellationToken);

    private async Task<ThingLookup> LookUpAsync(Func<Task<PlatformAnswer>> ask, string sought, CancellationToken cancellationToken)
    {
        try
        {
            var answer = await ask();
            if (answer.Outcome == PlatformOutcome.NotFound)
                return ThingLookup.Absent;

            if (!answer.IsDone)
            {
                Logger.LogWarning("The broker refused the lookup of the Thing {Sought} with {Status}: {Answer}",
                    sought, (int)answer.Status, answer.Body);
                return ThingLookup.Failed(PlatformAnswer.RefusalOf(answer.Status, answer.Body), RegistrationAnswer.MaySucceedLater(answer.Status));
            }

            return ThingIn(answer) is { } thing
                ? ThingLookup.Found(thing)
                : ThingLookup.Failed($"The broker's answer for the Thing {sought} names no Thing.", canBeTriedAgain: false);
        }
        catch (Exception ex)
        {
            LogFailure(ex, cancellationToken, "Error looking up the Thing {Sought}", sought);
            return ThingLookup.Failed($"The broker could not be reached: {ex.Message}", canBeTriedAgain: true);
        }
    }

    public async Task ApplyFragmentAsync(object fragment, CancellationToken cancellationToken = default)
    {
        try
        {
            var answer = await AskToApplyFragmentAsync(
                new StringContent(JsonSerializer.Serialize(fragment), System.Text.Encoding.UTF8, "application/json"),
                BrokerPatience, cancellationToken);
            if (!answer.IsDone)
            {
                Logger.LogWarning("The model refused a fragment. Status: {Status}. Error: {Error}", answer.Status, answer.Body);
                throw new HttpRequestException(
                    $"The model refused a fragment: {PlatformAnswer.RefusalOf(answer.Status, answer.Body)}", null, answer.Status);
            }
        }
        catch (Exception exception) when (GotNoAnswer(exception))
        {
            LogFailure(exception, cancellationToken, "Error applying a fragment");
            throw;
        }
    }

    // Through a fragment, because the relationship route refuses a relationship already held and the fragment route leaves it alone.
    public Task RelateUnlessHeldAsync(
        Guid subjectId, Guid predicateId, Guid targetId, CancellationToken cancellationToken = default) =>
        ApplyFragmentAsync(
            new { Name = "Relationship", Relationships = new[] { new { Subject = subjectId, Predicate = predicateId, Target = targetId } } },
            cancellationToken);

    public async Task<BrokerAnswer> SubmitObservationsAsync(
        Guid thingId, IReadOnlyList<ObservationSample> samples, CancellationToken cancellationToken = default)
    {
        if (samples.Count == 0) return BrokerAnswer.Done;
        var waitingAfterAQueueFullRefusal = false;
        try
        {
            var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(30));
            // A sample with no time of its own leaves observedAt out entirely, so Mycelium stamps
            // the whole batch once from the model clock rather than this process's wall clock.
            var payload = samples.Select(s =>
            {
                var value = ResolveObservationValue(s.Value);
                return s.ObservedAt is { } at
                    ? (object)new { property = s.Property, value, observedAt = at }
                    : new { property = s.Property, value };
            });

            // A full readings queue refuses the batch whole, so sending it again queues nothing twice.
            for (var attempt = 1; ; attempt++)
            {
                using var batch = JsonContent.Create(payload);
                // Buffered so the request states its length: the broker answers a batch it knows to be small without waiting behind deposits.
                await batch.LoadIntoBufferAsync(cancellationToken);
                var response = await client.PostAsync($"{MyceliumUrl}/api/things/{thingId}/observations", batch, cancellationToken);
                if (response.IsSuccessStatusCode)
                    return BrokerAnswer.Done;

                var error = await response.Content.ReadAsStringAsync(cancellationToken);
                var refusal = PlatformAnswer.RefusalOf(response.StatusCode, error);
                var waitForRoom = response.StatusCode == HttpStatusCode.ServiceUnavailable ? response.Headers.RetryAfter?.Delta : null;
                if (waitForRoom is not { } wait || wait > LongestWaitForARefusedBatch)
                {
                    Logger.LogWarning("Failed to submit {Count} observations to thing {ThingId}. Status: {StatusCode}. Error: {Error}",
                        samples.Count, thingId, response.StatusCode, error);
                    return new BrokerAnswer(false, refusal, CanBeTriedAgain: RegistrationAnswer.MaySucceedLater(response.StatusCode),
                        HadNoRoom: waitForRoom is not null);
                }

                if (attempt == MostAttemptsAtOneBatch)
                {
                    Logger.LogWarning("Dropped {Count} observations to thing {ThingId}: the broker's readings queue was still full after {Attempts} attempts. Error: {Error}",
                        samples.Count, thingId, attempt, error);
                    return new BrokerAnswer(false, $"The broker's readings queue was still full after {attempt} attempts: {refusal}",
                        CanBeTriedAgain: true, HadNoRoom: true);
                }

                Logger.LogInformation("The broker's readings queue is full; sending {Count} observations to thing {ThingId} again in {Seconds} seconds",
                    samples.Count, thingId, wait.TotalSeconds);
                waitingAfterAQueueFullRefusal = true;
                await Task.Delay(wait, _clock, cancellationToken);
                waitingAfterAQueueFullRefusal = false;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (waitingAfterAQueueFullRefusal)
            {
                Logger.LogWarning("Dropped {Count} observations to thing {ThingId}: the call they were part of was given up while the broker's readings queue was full",
                    samples.Count, thingId);
                return new BrokerAnswer(false, "The call was given up while the broker's readings queue was full.");
            }

            Logger.LogWarning("Dropped {Count} observations to thing {ThingId}: the broker had not answered the write when the call they were part of was given up",
                samples.Count, thingId);
            return new BrokerAnswer(false, "The broker had not answered the write when the call was given up.");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error submitting observations to thing {ThingId}", thingId);
            return new BrokerAnswer(false, $"The broker could not be reached: {ex.Message}", CanBeTriedAgain: true);
        }
    }

    // The store owns the hashing: a ticket is whatever the store answered, never computed here, so the
    // two can never disagree about a name. The content type goes with the bytes because the store
    // serves them back under the same type.
    public async Task<string> DepositAssetAsync(
        byte[] bytes, string contentType, CancellationToken cancellationToken = default)
    {
        try
        {
            var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(30));
            using var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);

            using var response = await client.PostAsync($"{MyceliumUrl}/api/assets", content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var answerBody = await response.Content.ReadAsStringAsync(cancellationToken);
                Logger.LogWarning("Failed to deposit {ByteLength} bytes to the asset store. Status: {StatusCode}. Error: {Error}",
                    bytes.Length, response.StatusCode, answerBody);
                throw new HttpRequestException(
                    $"The asset store refused {bytes.Length} bytes: {PlatformAnswer.RefusalOf(response.StatusCode, answerBody)}",
                    null, response.StatusCode);
            }

            var root = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            if (root.ValueKind == JsonValueKind.Object
                && TryGetPropertyCaseInsensitive(root, "hash", out var hash)
                && hash.ValueKind == JsonValueKind.String
                && hash.GetString() is { } ticket
                && !string.IsNullOrWhiteSpace(ticket))
                return ticket;

            Logger.LogWarning("The asset store accepted {ByteLength} bytes but answered no hash.", bytes.Length);
            throw new HttpRequestException(
                $"The asset store accepted {bytes.Length} bytes but answered no hash.", null, response.StatusCode);
        }
        catch (Exception exception) when (GotNoAnswer(exception))
        {
            LogFailure(exception, cancellationToken, "Error depositing {ByteLength} bytes to the asset store", bytes.Length);
            throw;
        }
    }

    public async Task SetPropertyModeAsync(
        Guid thingId, string property, string mode, int? sampleSeconds = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var client = await CreateAuthenticatedClientAsync(BrokerPatience);
            var encoded = Uri.EscapeDataString(property);
            var request = new Dictionary<string, object> { ["Mode"] = mode };
            if (sampleSeconds is { } seconds) request["SampleSeconds"] = seconds;
            using var response = await client.PutAsJsonAsync(
                $"{MyceliumUrl}/api/things/{thingId}/properties/{encoded}/mode", request, cancellationToken);
            if (response.IsSuccessStatusCode)
                return;

            var answerBody = await response.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogWarning("Failed to set mode {Mode} on {ThingId}.{Property}. Status: {StatusCode}. Error: {Error}",
                mode, thingId, property, response.StatusCode, answerBody);
            throw new HttpRequestException(
                $"Setting the mode of '{property}' on {thingId} to {mode} was refused: {PlatformAnswer.RefusalOf(response.StatusCode, answerBody)}",
                null, response.StatusCode);
        }
        catch (Exception exception) when (GotNoAnswer(exception))
        {
            LogFailure(exception, cancellationToken, "Error setting mode on {ThingId}.{Property}", thingId, property);
            throw;
        }
    }

    public async Task<Dictionary<string, JsonElement>?> GetEffectivePropertiesAsync(
        Guid thingId, CancellationToken cancellationToken = default)
    {
        try
        {
            var client = await CreateAuthenticatedClientAsync(BrokerPatience);
            var response = await client.GetAsync($"{MyceliumUrl}{MyceliumRoutes.ThingProperties(thingId)}", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                Logger.LogWarning("Failed to get effective properties for thing {ThingId}. Status: {StatusCode}",
                    thingId, response.StatusCode);
                return null;
            }

            var root = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            if (root.ValueKind != JsonValueKind.Object)
                return null;

            var result = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in root.EnumerateObject())
            {
                if (TryGetPropertyCaseInsensitive(property.Value, "Value", out var valueElement))
                    result[property.Name] = valueElement;
            }

            return result;
        }
        catch (Exception ex)
        {
            LogFailure(ex, cancellationToken, "Error getting effective properties for thing {ThingId}", thingId);
            return null;
        }
    }

    // A call its caller gave up on is recorded once, by the caller that knows why, so it is not an error here.
    private void LogFailure(
        Exception exception, CancellationToken cancellationToken, string message, params object?[] arguments)
    {
        if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
            return;
        Logger.LogError(exception, message, arguments);
    }

    // A refusal is thrown here with the broker's status and is already logged as a warning.
    private static bool GotNoAnswer(Exception exception) => exception is not HttpRequestException { StatusCode: not null };

    private static MyceliumThing? ThingIn(PlatformAnswer answer)
    {
        try
        {
            return TryReadThing(answer.Json(), out var id, out var name) ? new MyceliumThing(id, name) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
