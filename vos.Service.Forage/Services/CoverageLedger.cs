using vos.Service.Forage.Helpers;
using vos.Service.Shared;

namespace vos.Service.Forage.Services;

// A call a run still has to make, and the coverage it records the answer on. Null where the model
// declares no coverage vocabulary, or where minting one failed: the call is still made, because a model
// that never read the template still has sources worth fetching — it just keeps no record, and so asks
// again next time.
public sealed record OutstandingCall(CoveringSource Source, SourceCall Call, Guid? CoverageId, long Attempts);

// What the model already records about a run's calls, and what each call came to.
//
// Counting `observed` relationships to decide whether a site needs a run would discover a site exactly
// once ever: nothing removes one, so the first source to answer would end the occupancy for every source.
// The coverage Things are counted instead, and this is what fills them — so a partial failure leaves
// exactly the calls that failed outstanding, and a source added to the catalogue later reaches a site
// already discovered.
public sealed class CoverageLedger
{
    // Fields a run writes onto a coverage. They are the run's report, per call and durable, rather than
    // a response body the broker discards and a log line.
    public const string LastAttemptAtProperty = "lastAttemptAt";
    private const string AttemptsProperty = "attempts";

    // On the Site and on the catalogue source alike: when the coverage between it and its counterparts
    // was last matched. One name from both sides, because one run matches either — a site's coverage is
    // the sources that cover it, a source's is the sites it covers.
    public const string CoverageMatchedAtProperty = "coverageMatchedAt";

    private readonly ICoverageWriter _writer;
    private readonly ModelClock _clock;
    private readonly ILogger<CoverageLedger> _logger;

    public CoverageLedger(ICoverageWriter writer, ModelClock clock, ILogger<CoverageLedger> logger)
    {
        _writer = writer;
        _clock = clock;
        _logger = logger;
    }

    // Every call whose answer is not already in, with the coverage to record it on — minting one for
    // any call the model has none for. A call whose coverage resolved is left out, which is the whole of
    // "a source that already answered is not called again while its answer stands".
    public async Task<IReadOnlyList<OutstandingCall>> OutstandingAsync(
        Coverage coverage, CancellationToken cancellationToken)
    {
        var held = coverage.Recorded.Select(entry => entry.CoverageId).ToHashSet();
        var unanswered = Unanswered(coverage);
        var unrecorded = unanswered.Where(call => call.CoverageId is { } record && !held.Contains(record)).ToList();

        // Fetched either way. A mint that could not happen leaves the call unrecorded rather
        // than undone: dropping it would make a model missing the vocabulary discover nothing
        // at all, which is worse than the once-ever discovery this replaces.
        return await WriteRecordsAsync(unrecorded, coverage.Vocabulary, cancellationToken)
            ? unanswered
            : [.. unanswered.Select(call => unrecorded.Contains(call) ? call with { CoverageId = null } : call)];
    }

    // Nothing is written: a call the model has no record for names the one OutstandingAsync will write.
    public static IReadOnlyList<OutstandingCall> Unanswered(Coverage coverage)
    {
        var recorded = coverage.Recorded.ToDictionary(entry => (entry.SubjectId, entry.SourceId));
        return
        [
            .. coverage.Covering
                .SelectMany(source => source.Calls.Select(call =>
                    (Source: source, Call: call, Already: recorded.GetValueOrDefault((call.SubjectId, source.SourceId)))))
                .Where(call => call.Already is not { Resolved: true })
                .Select(call => call.Already is { } already
                    ? new OutstandingCall(call.Source, call.Call, already.CoverageId, already.Attempts)
                    : new OutstandingCall(call.Source, call.Call,
                        coverage.Vocabulary is null ? null : RecordIdentifierFor(call.Call.SubjectId, call.Source.SourceId), 0)),
        ];
    }

    // What one call came to. A resolved call is stamped and stops being asked; a failed one keeps the
    // provider's own words and the count of how often it has been tried, and stays outstanding.
    public async Task RecordAsync(OutstandingCall outstanding, SourceOutcome outcome, CancellationToken cancellationToken)
    {
        if (outstanding.CoverageId is not { } coverageId) return;

        var now = _clock.GetUtcNow().UtcDateTime;
        await WriteOntoCoverageAsync(outstanding, coverageId, LastAttemptAtProperty, now, cancellationToken);
        await WriteOntoCoverageAsync(outstanding, coverageId, AttemptsProperty, outstanding.Attempts + 1, cancellationToken);

        // Before the stamp, so whoever sees the call answered finds why it found nothing.
        if (!outcome.Resolved || outcome.Reason is not null)
            await WriteOntoCoverageAsync(
                outstanding, coverageId, CoveringSourceResolver.FailureReasonProperty, outcome.Reason ?? string.Empty, cancellationToken);
        if (outcome.Resolved)
            await WriteOntoCoverageAsync(outstanding, coverageId, CoveringSourceResolver.ResolvedAtProperty, outcome.AnsweredAt ?? now, cancellationToken);
    }

    // Sent once more when refused, because a coverage missing a stamp reads as a source never asked until
    // the reconciler sends the whole run again.
    private async Task WriteOntoCoverageAsync(
        OutstandingCall outstanding, Guid coverageId, string property, object? value, CancellationToken cancellationToken)
    {
        if (await _writer.WriteFactAsync(coverageId, property, value, cancellationToken)) return;
        if (await _writer.WriteFactAsync(coverageId, property, value, cancellationToken)) return;

        _logger.LogError(
            "Could not write {Property} onto the coverage of {Subject} by {Source} in two attempts; the coverage " +
            "carries what earlier runs wrote", property, outstanding.Call.SubjectName, outstanding.Source.Name);
    }

    // Stamped whatever the run found, including nothing: a Thing no source covers was looked at, and
    // saying so is what tells it apart from one still waiting to be.
    public Task<bool> StampWorkedOutAsync(Guid thingId, CancellationToken cancellationToken)
        => _writer.WriteFactAsync(
            thingId, CoverageMatchedAtProperty, _clock.GetUtcNow().UtcDateTime, cancellationToken);

    // Worked out from the subject and the source, so a call planned twice before its answer lands, by a retried step
    // or by two runs at once, writes one record rather than two.
    public static Guid RecordIdentifierFor(Guid subjectId, Guid sourceId)
    {
        Span<byte> buffer = stackalloc byte[48];
        subjectId.TryWriteBytes(buffer[..16]);
        sourceId.TryWriteBytes(buffer[16..32]);
        RecordIdentifierSeed.TryWriteBytes(buffer[32..]);
        return new Guid(System.Security.Cryptography.MD5.HashData(buffer));
    }

    // Keeps a record's identifier apart from any other identifier worked out from the same two Things.
    private static readonly Guid RecordIdentifierSeed = new("0c5e7a9b-3f1d-4e62-9a8b-75790c0e0000");

    // All of them in one write, so two sites discovered at the same moment are in one order for every call they share.
    private async Task<bool> WriteRecordsAsync(
        IReadOnlyList<OutstandingCall> calls, CoverageVocabulary? vocabulary, CancellationToken cancellationToken)
    {
        if (vocabulary == null || calls.Count == 0) return false;

        List<CoverageRecord> records =
        [
            .. calls.Select(call => new CoverageRecord(
                RecordIdentifierFor(call.Call.SubjectId, call.Source.SourceId), $"{call.Call.SubjectName} × {call.Source.Name}",
                [(vocabulary.Is, vocabulary.Archetype), (vocabulary.AppliesTo, call.Call.SubjectId), (vocabulary.SourcedFrom, call.Source.SourceId)])),
        ];
        if (await _writer.WriteCoverageAsync(records, cancellationToken)) return true;

        _logger.LogError("Could not write the coverages {Records}; the calls stay outstanding", string.Join(", ", records.Select(record => record.Name)));
        return false;
    }
}
