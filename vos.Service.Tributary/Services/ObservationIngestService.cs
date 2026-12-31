using System.Globalization;
using System.Net;
using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Tributary.Helpers;

namespace vos.Service.Tributary.Services;

// Written is what a subject-supplied call put onto its subject, property by property, and null on the
// bulk path: the caller that names a subject is a discovery run needing to resolve what was
// written, and the response is the one place it can learn that without racing the observation
// drainer — while the bulk path ingests whole fetched pages, and echoing those back would put every
// page into every response.
public record ObservationIngestResult(
    bool Success,
    int EntitiesTouched,
    int ObservationsSubmitted,
    string? Error,
    string? Detail,
    IReadOnlyDictionary<string, object?>? Written = null,
    bool CanBeTriedAgain = false)
{
    public IReadOnlyList<string> LeftOut { get; init; } = [];
    public IReadOnlyList<string> UnboundRoles { get; init; } = [];
}

// Ingests fetched-and-reshaped readings as time-series observations.
// Each reading names an entity and carries a bag of property values at an observed time. Entities
// become structural Things — created once, and related to the endpoint that wrote onto them once —
// so the graph scales with the number of entities, not readings; the readings themselves are written
// as observations on each entity's property series (from Canopy into Sapwood), bounded by PropertyMode.
//
// The `observed` relationship is what a value can be walked back along to the registration that produced it,
// and from there to the source through `DataSource resolvedBy Endpoint`. It is written on every ingest
// that puts values on a Thing, not only on the one that created it — a Thing that already existed is
// the ordinary case, and a relationship written only by whichever fetch happened to be first leaves every
// later value with no source at all.
public class ObservationIngestService
{
    // Retention applied to newly-declared observed properties: the newest reading in each minute.
    // Sampling bounds storage growth at the source — the right default for high-volume sediment series.
    public const string DefaultObservationMode = "SampledByTime";
    public const int DefaultObservationSampleSeconds = 60;

    private readonly IEndpointMyceliumClient _myceliumClient;
    private readonly ISubscriptionClient _subscriptionClient;
    private readonly ModelClock _clock;

    public ObservationIngestService(IEndpointMyceliumClient myceliumClient, ISubscriptionClient subscriptionClient, ModelClock clock)
    {
        _myceliumClient = myceliumClient;
        _subscriptionClient = subscriptionClient;
        _clock = clock;
    }

    public bool TryTransform(string body, JsonataTransform query, out string transformed, out string error)
    {
        transformed = string.Empty;
        error = string.Empty;

        try
        {
            try
            {
                using var _ = JsonDocument.Parse(body);
            }
            catch (JsonException)
            {
                error = "Endpoint response is not valid JSON.";
                return false;
            }

            var rawResult = query.Eval(body, _clock);
            if (string.IsNullOrWhiteSpace(rawResult))
            {
                transformed = "null";
                return true;
            }

            if (TryNormalizeJson(rawResult, out var normalized))
            {
                transformed = normalized;
                return true;
            }

            transformed = JsonSerializer.Serialize(rawResult);
            return true;
        }
        catch (Exception ex) when (!RanOutOfMemory(ex))
        {
            error = ex.Message;
            return false;
        }
    }

    // The JSONata engine wraps what a function it calls throws, so the cause can lie inside.
    private static bool RanOutOfMemory(Exception error)
    {
        for (var inside = error; inside is not null; inside = inside.InnerException)
            if (inside is OutOfMemoryException) return true;
        return false;
    }

    // A supplied subjectId takes the reading's own name out of play entirely: nothing is resolved
    // or created from it, whether or not the expression produced one.
    public async Task<ObservationIngestResult> CreateObservationsAsync(
        Guid endpointThingId, JsonataTransform query, string body, Guid? subjectId = null,
        ObservedEdges? alreadyObserved = null, CancellationToken cancellationToken = default, Action? onReshaped = null,
        bool depositsTimedReadings = false, EntityKind? entityKind = null)
    {
        if (!TryTransform(body, query, out var transformed, out var transformError))
            return new ObservationIngestResult(false, 0, 0, "Endpoint response transform failed", transformError);
        onReshaped?.Invoke();

        if (!TryParseReadings(transformed, subjectId != null, out var readings, out var parseError))
            return new ObservationIngestResult(false, 0, 0, "Transformed output is not a valid reading array.", parseError);

        var provenance = new ProvenanceWriter(
            _myceliumClient, endpointThingId, alreadyObserved ?? ObservedEdges.None);

        if (subjectId != null)
            return await ObserveOntoSubjectAsync(
                endpointThingId, subjectId.Value, readings, provenance, depositsTimedReadings, cancellationToken);

        if (entityKind is null)
            return new ObservationIngestResult(true, 0, 0, null, null) { UnboundRoles = [LandIntakeRoles.EntityKind.Word] };

        if (entityKind.FoundByProperty is not null)
            return await ObserveOntoHeldThingsAsync(entityKind, readings, provenance, cancellationToken);

        // Things scale with entities, observations with readings — so group by entity name and
        // touch each entity's structure once.
        var entitiesTouched = 0;
        var observationsSubmitted = 0;

        foreach (var group in readings.GroupBy(r => r.Name, StringComparer.Ordinal))
        {
            var name = group.Key;
            var entityReadings = group.ToList();

            var entityId = entityKind.IdentifierOf(name);
            var held = await _myceliumClient.ReadThingAsync(entityId, cancellationToken);
            if (held.Failure is { } unread)
                return new ObservationIngestResult(false, entitiesTouched, observationsSubmitted,
                    $"Failed to read the entity: {unread}", name, CanBeTriedAgain: held.CanBeTriedAgain);

            var created = false;
            if (held.Thing is null)
            {
                // First sighting: declare the entity and its observable properties (the first
                // reading seeds the shape) and bound their retention.
                try
                {
                    await _myceliumClient.ApplyFragmentAsync(
                        entityKind.Fragment(name, entityReadings[0].Properties), cancellationToken);
                }
                catch (HttpRequestException failure)
                {
                    return new ObservationIngestResult(false, entitiesTouched, observationsSubmitted,
                        $"Failed to create entity thing: {failure.Message}", name, CanBeTriedAgain: MayBeTriedAgain(failure));
                }
                created = true;

                foreach (var prop in entityReadings[0].Properties.Keys)
                {
                    try
                    {
                        await _myceliumClient.SetPropertyModeAsync(
                            entityId, prop, DefaultObservationMode, DefaultObservationSampleSeconds, cancellationToken);
                    }
                    catch (HttpRequestException failure)
                    {
                        return new ObservationIngestResult(false, entitiesTouched, observationsSubmitted,
                            $"Failed to set the retention of '{prop}': {failure.Message}", name, CanBeTriedAgain: MayBeTriedAgain(failure));
                    }
                }
            }

            entitiesTouched++;

            // The reading consumed by creation is captured as each property's seed Fact; every
            // remaining reading becomes an observation on the entity's series.
            var toObserve = created ? entityReadings.Skip(1) : entityReadings;
            var samples = SamplesOf(toObserve);

            // Related before the values are written, so a refused relationship leaves nothing behind that
            // cannot be walked back to what produced it. A run that writes neither a seed nor a
            // sample relates nothing: a relationship there would claim a reading that was never taken.
            if (created || samples.Count > 0)
            {
                if (await provenance.EnsureObservedAsync(entityId, cancellationToken) is { } failure)
                    return new ObservationIngestResult(false, entitiesTouched, observationsSubmitted,
                        failure.Error, name, CanBeTriedAgain: failure.CanBeTriedAgain);
            }

            if (samples.Count > 0)
            {
                var answer = await _myceliumClient.SubmitObservationsAsync(entityId, samples, cancellationToken);
                if (RefusalOf(answer) is { } refused)
                    return new ObservationIngestResult(false, entitiesTouched, observationsSubmitted, refused, name, CanBeTriedAgain: answer.HadNoRoom);
                observationsSubmitted += samples.Count;
            }
        }

        return new ObservationIngestResult(true, entitiesTouched, observationsSubmitted, null, null);
    }

    private async Task<ObservationIngestResult> ObserveOntoHeldThingsAsync(
        EntityKind entityKind, List<Reading> readings, ProvenanceWriter provenance, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, Guid> heldByName;
        try
        {
            heldByName = entityKind.HeldThingsByName(
                (await _subscriptionClient.ReadSnapshotAsync(entityKind.HeldThingsSelector(), cancellationToken)).Snapshot);
        }
        catch (HttpRequestException unread)
        {
            return new ObservationIngestResult(false, 0, 0, "The broker could not read the Things the readings are about.",
                unread.Message, CanBeTriedAgain: MayBeTriedAgain(unread));
        }

        var touched = 0;
        var submitted = 0;
        var leftOut = new List<string>();
        foreach (var named in readings.GroupBy(reading => reading.Name, StringComparer.Ordinal))
        {
            var samples = SamplesOf(named);
            if (samples.Count == 0) continue;
            if (!heldByName.TryGetValue(named.Key, out var thingId))
            {
                leftOut.Add(named.Key);
                continue;
            }

            if (await provenance.EnsureObservedAsync(thingId, cancellationToken) is { } failure)
                return new ObservationIngestResult(false, touched, submitted, failure.Error, named.Key, CanBeTriedAgain: failure.CanBeTriedAgain);

            var answer = await _myceliumClient.SubmitObservationsAsync(thingId, samples, cancellationToken);
            if (RefusalOf(answer) is { } refused)
                return new ObservationIngestResult(false, touched, submitted, refused, named.Key, CanBeTriedAgain: answer.CanBeTriedAgain);
            touched++;
            submitted += samples.Count;
        }

        return new ObservationIngestResult(true, touched, submitted, null, null) { LeftOut = leftOut };
    }

    // One value onto one already-resolved subject, through the same steps every ingest takes: the
    // `observed` relationship first, then the sample. A caller with a single value to place — an asset
    // ticket, say — rides this rather than composing readings, so its writes carry provenance and
    // model-clock discipline identically to the reshape lane. Null when the value landed; otherwise
    // the words saying which half was refused.
    public async Task<string?> ObserveValueAsync(
        Guid endpointThingId, Guid subjectId, string property, object? value, DateTime? observedAt,
        ObservedEdges? alreadyObserved = null, CancellationToken cancellationToken = default)
    {
        var provenance = new ProvenanceWriter(
            _myceliumClient, endpointThingId, alreadyObserved ?? ObservedEdges.None);

        if (await provenance.EnsureObservedAsync(subjectId, cancellationToken) is { } failure)
            return failure.Error;

        return RefusalOf(await _myceliumClient.SubmitObservationsAsync(
            subjectId, [new ObservationSample(property, value, observedAt)], cancellationToken));
    }

    private static string? RefusalOf(BrokerAnswer submitted) =>
        submitted.Accepted ? null : $"Failed to submit observations for entity: {submitted.Refusal}";

    private async Task<ObservationIngestResult> ObserveOntoSubjectAsync(
        Guid endpointThingId, Guid subjectId, List<Reading> readings, ProvenanceWriter provenance, bool depositsTimedReadings,
        CancellationToken cancellationToken)
    {
        var samples = SamplesOf(readings);

        // Nothing resolved, nothing created, nothing written — so nothing to report, and no relationship
        // claiming a source produced a value it did not. This is deliberately not what the name path
        // answers: that one counts the entity it resolved even when the reading gave it no values,
        // because resolving is work this path never does. The empty set is still reported: a call that
        // succeeded and wrote nothing must not read like a call whose path never reports writes.
        if (samples.Count == 0)
            return new ObservationIngestResult(true, 0, 0, null, null, EmptyWritten);

        var related = readings.SelectMany(reading => reading.Related).ToList();
        SnapshotDocument? model = null;
        SnapshotDocument? held = null;
        var plan = new RelatedPlan([], [], []);
        if (related.Count > 0)
        {
            var roles = related.Select(entry => entry.Role).ToList();
            try
            {
                model = (await _subscriptionClient.ReadSnapshotAsync(RelatedThings.SelectorFor(subjectId, roles), cancellationToken)).Snapshot;
                plan = RelatedThings.Plan(related, RelatedThings.Resolve(model, subjectId, roles));
                if (plan.Writes.Count > 0)
                    held = (await _subscriptionClient.ReadSnapshotAsync(RelatedThings.HeldSelectorFor(plan.Writes), cancellationToken)).Snapshot;
            }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                return new ObservationIngestResult(false, 0, 0, "The broker could not read the related Things now.",
                    exception.Message, CanBeTriedAgain: true);
            }
        }

        if (await provenance.EnsureObservedAsync(subjectId, cancellationToken) is { } failure)
            return new ObservationIngestResult(false, 1, 0, failure.Error, null, CanBeTriedAgain: failure.CanBeTriedAgain);

        var deposited = depositsTimedReadings ? samples.Where(sample => sample.ObservedAt is not null).ToList() : [];
        var current = deposited.Count == 0 ? samples : samples.Where(sample => sample.ObservedAt is null).ToList();

        if (deposited.Count > 0
            && await _myceliumClient.DepositReadingsAsync(subjectId, deposited, cancellationToken) is { Accepted: false } refused)
            return new ObservationIngestResult(false, 1, 0, $"The broker did not store the history: {refused.Refusal}", null,
                CanBeTriedAgain: refused.CanBeTriedAgain);

        if (current.Count > 0)
        {
            // Only a refusal for lack of room is certain to have written nothing; after any other, a second try could write a value twice.
            var answer = await _myceliumClient.SubmitObservationsAsync(subjectId, current, cancellationToken);
            if (RefusalOf(answer) is { } refusedNow)
                return new ObservationIngestResult(false, 1, 0, refusedNow, null, CanBeTriedAgain: answer.HadNoRoom);
        }

        IReadOnlyList<string> valuesLeftOut = [];
        if (plan.Writes.Count > 0)
        {
            var (observedPredicateId, predicateRefused) = await provenance.PredicateAsync(cancellationToken);
            if (predicateRefused is not null)
                return new ObservationIngestResult(false, 1, samples.Count, predicateRefused.Error, null,
                    CanBeTriedAgain: predicateRefused.CanBeTriedAgain);

            var fragment = RelatedThings.Fragment(model!, held!, subjectId, endpointThingId, observedPredicateId, plan.Writes);
            try
            {
                await _myceliumClient.ApplyFragmentAsync(fragment.Fragment, cancellationToken);
            }
            catch (HttpRequestException unwritten)
            {
                return new ObservationIngestResult(false, 1, samples.Count, $"The broker refused the related Things: {unwritten.Message}", null,
                    CanBeTriedAgain: MayBeTriedAgain(unwritten));
            }
            valuesLeftOut = fragment.LeftOut;
        }

        return new ObservationIngestResult(true, 1, samples.Count, null, null, WrittenOf(samples))
        {
            LeftOut = [.. plan.LeftOut, .. valuesLeftOut],
            UnboundRoles = plan.UnboundRoles,
        };
    }

    private static readonly IReadOnlyDictionary<string, object?> EmptyWritten =
        new Dictionary<string, object?>();

    // A property sampled more than once in one call keeps the last reading, matching the value the
    // series will answer with as its latest.
    private static Dictionary<string, object?> WrittenOf(IEnumerable<ObservationSample> samples)
    {
        var written = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var sample in samples)
            written[sample.Property] = sample.Value;
        return written;
    }

    private sealed record WriteFailure(string Error, bool CanBeTriedAgain);

    // A failure with no status never reached the broker, so it may succeed later.
    private static bool MayBeTriedAgain(HttpRequestException failure) =>
        failure.StatusCode is not { } status || RegistrationAnswer.MaySucceedLater(status);

    // Writes the relationship saying this endpoint observed a Thing, once per Thing. The relationships the endpoint
    // already carries come from the snapshot the call has already taken, so a second run over the same
    // site adds no relationship and costs no read of its own.
    private sealed class ProvenanceWriter
    {
        private readonly IEndpointMyceliumClient _myceliumClient;
        private readonly Guid _endpointThingId;
        private readonly IReadOnlySet<Guid> _alreadyObserved;
        private readonly Guid? _predicateRootId;

        // Created on the first Thing that needs it and kept for the rest of the call, so a fetch
        // declaring several new entities creates the predicate once.
        private Guid? _predicateId;

        public ProvenanceWriter(
            IEndpointMyceliumClient myceliumClient, Guid endpointThingId, ObservedEdges alreadyObserved)
        {
            _myceliumClient = myceliumClient;
            _endpointThingId = endpointThingId;
            _alreadyObserved = alreadyObserved.ObservedThingIds;
            _predicateId = alreadyObserved.PredicateId;
            _predicateRootId = alreadyObserved.PredicateRootId;
        }

        private static WriteFailure PredicateRefused(string reason, bool canBeTriedAgain) =>
            new($"Failed to create the '{ObservedEdges.PredicateName}' predicate and bind its role: {reason}", canBeTriedAgain);

        // Null when the relationship is in place. The two failures are named apart because one is a model that
        // refused the predicate and its role and the other is a relationship the model refused.
        public async Task<WriteFailure?> EnsureObservedAsync(Guid thingId, CancellationToken cancellationToken)
        {
            if (_alreadyObserved.Contains(thingId)) return null;

            var (predicateId, refused) = await PredicateAsync(cancellationToken);
            if (refused is not null)
                return refused;

            try
            {
                await _myceliumClient.RelateUnlessHeldAsync(_endpointThingId, predicateId, thingId, cancellationToken);
            }
            catch (HttpRequestException failure)
            {
                return new WriteFailure($"Failed to relate entity to endpoint: {failure.Message}", MayBeTriedAgain(failure));
            }

            return null;
        }

        public async Task<(Guid PredicateId, WriteFailure? Refused)> PredicateAsync(CancellationToken cancellationToken)
        {
            if (_predicateId == null)
            {
                var isPredicate = await _myceliumClient.FindThingByNameAsync(PlatformPredicates.Is, cancellationToken);
                if (isPredicate.Failure is { } isUnread) return (Guid.Empty, PredicateRefused(isUnread, isPredicate.CanBeTriedAgain));
                var binds = await _myceliumClient.FindThingByNameAsync(RoleBindings.BindsPredicateName, cancellationToken);
                if (binds.Failure is { } bindsUnread) return (Guid.Empty, PredicateRefused(bindsUnread, binds.CanBeTriedAgain));
                try
                {
                    await _myceliumClient.ApplyFragmentAsync(
                        ObservedEdges.CreationFragment(isPredicate.Thing?.Id, binds.Thing?.Id, _predicateRootId), cancellationToken);
                }
                catch (HttpRequestException failure)
                {
                    return (Guid.Empty, PredicateRefused(failure.Message, MayBeTriedAgain(failure)));
                }
                _predicateId = ObservedEdges.CreatedPredicateId;
            }

            return (_predicateId.Value, null);
        }
    }

    private static List<ObservationSample> SamplesOf(IEnumerable<Reading> readings) =>
        readings
            .SelectMany(reading => reading.Properties.Select(
                value => new ObservationSample(value.Key, value.Value, reading.ObservedAt)))
            .ToList();

    private static bool TryNormalizeJson(string input, out string normalized)
    {
        try
        {
            using var doc = JsonDocument.Parse(input);
            normalized = JsonSerializer.Serialize(doc.RootElement);
            return true;
        }
        catch (JsonException)
        {
            normalized = string.Empty;
            return false;
        }
    }

    private static bool TryParseReadings(
        string json, bool subjectSupplied, out List<Reading> readings, out string error)
    {
        readings = new List<Reading>();
        error = string.Empty;

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            return false;
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                return TryParseReading(doc.RootElement, subjectSupplied, readings, out error);

            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                error = "Transformed output must be a JSON object or array.";
                return false;
            }

            foreach (var element in doc.RootElement.EnumerateArray())
            {
                if (!TryParseReading(element, subjectSupplied, readings, out error))
                    return false;
            }
        }

        return true;
    }

    private static bool TryParseReading(
        JsonElement element, bool subjectSupplied, List<Reading> readings, out string error)
    {
        error = string.Empty;

        if (element.ValueKind != JsonValueKind.Object)
        {
            error = "Each reading must be a JSON object.";
            return false;
        }

        // A call that names its subject has already said what the reading is about, so the
        // expression need not repeat it — and when it does, the caller's subject is the one used.
        var named = element.TryGetProperty("name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String;
        if (!named && !subjectSupplied)
        {
            error = "Reading is missing a string 'name' property.";
            return false;
        }

        if (!element.TryGetProperty("properties", out var propsProp) || propsProp.ValueKind != JsonValueKind.Object)
        {
            error = "Reading is missing an object 'properties' property.";
            return false;
        }

        var props = JsonSerializer.Deserialize<Dictionary<string, object?>>(propsProp.GetRawText())
                    ?? new Dictionary<string, object?>();

        // Left null when the source names no time: Mycelium then stamps the batch from the model
        // clock, which a run can anchor away from real time. Stamping here would read this
        // process's wall clock instead, putting the sample on a timeline the model never writes to.
        DateTime? observedAt = null;
        if (element.TryGetProperty("observedAt", out var atProp) && atProp.ValueKind == JsonValueKind.String
            && DateTime.TryParse(atProp.GetString(), CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
        {
            observedAt = parsed;
        }

        var related = new List<RelatedEntry>();
        if (element.TryGetProperty("related", out var relatedProp) && !TryParseRelated(relatedProp, related))
        {
            error = "Each entry of 'related' needs a string 'role' and an object 'properties'.";
            return false;
        }

        var name = named ? nameProp.GetString() ?? string.Empty : string.Empty;
        readings.Add(new Reading(name, props, observedAt, related));
        return true;
    }

    private static bool TryParseRelated(JsonElement element, List<RelatedEntry> related)
    {
        if (element.ValueKind != JsonValueKind.Array) return false;

        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object
                || !entry.TryGetProperty("role", out var role) || role.ValueKind != JsonValueKind.String
                || !entry.TryGetProperty("properties", out var values) || values.ValueKind != JsonValueKind.Object)
                return false;

            related.Add(new RelatedEntry(
                role.GetString()!, StringOrNull(entry, "key"), StringOrNull(entry, "name"),
                JsonSerializer.Deserialize<Dictionary<string, object?>>(values.GetRawText())!));
        }

        return true;
    }

    private static string? StringOrNull(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private record Reading(string Name, Dictionary<string, object?> Properties, DateTime? ObservedAt, IReadOnlyList<RelatedEntry> Related);
}
