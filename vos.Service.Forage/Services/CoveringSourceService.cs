using vos.Service.Forage.Helpers;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Forage.Services;

// What one model read answers about the calls a run is concerned with: the sources, each with the calls
// to it and the values addressing each; what the model already records of those calls; and the
// vocabulary a coverage is minted in. All of it comes from the same snapshot, so a run reads the model
// once for it.
public record Coverage(
    IReadOnlyList<CoveringSource> Covering,
    IReadOnlyList<RecordedCoverage> Recorded,
    CoverageVocabulary? Vocabulary);

public sealed record SiteCoverage(
    IReadOnlyList<CoveringSource> Covering,
    IReadOnlyList<Study> Studies,
    IReadOnlyList<RecordedCoverage> Recorded,
    CoverageVocabulary? Vocabulary,
    DivisionLookup? Lookup,
    IReadOnlyDictionary<string, string> Address,
    CodedPlaces? CodedPlaces = null) : Coverage(Covering, Recorded, Vocabulary)
{
    public IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, string>> ValuesByPlace { get; init; } =
        new Dictionary<Guid, IReadOnlyDictionary<string, string>>();
    public IReadOnlyList<Guid> SiteArchetypes { get; init; } = [];
}

// Reads the model in one scoped snapshot per question: what a service call named, a site's coverage, or the
// sites a source reaches.
//
// Null means the read failed, never that the answer is empty. Collapsing the two would report a gateway
// outage as "no source covers this site", which is the silently-short list this whole path exists to
// prevent — or as a source that reaches no site, which would then be stamped as offered to all of them.
public sealed class CoveringSourceService
{
    private readonly ISubscriptionClient _subscriptions;
    private readonly ILogger<CoveringSourceService> _logger;

    public CoveringSourceService(ISubscriptionClient subscriptions, ILogger<CoveringSourceService> logger)
    {
        _subscriptions = subscriptions;
        _logger = logger;
    }

    public Task<SiteCoverage?> ForSiteAsync(Guid siteId, CancellationToken cancellationToken) =>
        ReadAsync(
            CoveringSourceResolver.SelectorFor(siteId),
            snapshot =>
            {
                var lookup = CoveringSourceResolver.DivisionLookupIn(snapshot);
                return new SiteCoverage(
                    CoveringSourceResolver.Resolve(snapshot, siteId),
                    CoveringSourceResolver.StudiesOf(snapshot, siteId),
                    CoveringSourceResolver.RecordedCoverageIn(snapshot),
                    CoveringSourceResolver.CoverageVocabularyIn(snapshot),
                    lookup,
                    CoveringSourceResolver.AddressOf(snapshot, siteId),
                    CoveringSourceResolver.CodedPlacesIn(snapshot, siteId, lookup))
                {
                    ValuesByPlace = CoveringSourceResolver.ValuesByPlace(snapshot),
                    SiteArchetypes = CoveringSourceResolver.SiteArchetypes(snapshot),
                };
            },
            $"which sources cover site {siteId}",
            cancellationToken);

    public Task<Coverage?> ForSourceAsync(Guid sourceId, CancellationToken cancellationToken) =>
        ReadAsync(
            CoveringSourceResolver.SelectorForSource(sourceId),
            snapshot => new Coverage(
                CoveringSourceResolver.Reach(snapshot, sourceId),
                CoveringSourceResolver.RecordedCoverageIn(snapshot),
                CoveringSourceResolver.CoverageVocabularyIn(snapshot)),
            $"which sites source {sourceId} reaches",
            cancellationToken);

    private async Task<T?> ReadAsync<T>(
        SubscriptionSelector selector,
        Func<SnapshotDocument, T> resolve,
        string question,
        CancellationToken cancellationToken)
    {
        SnapshotReadResult read;
        try
        {
            read = await _subscriptions.ReadSnapshotAsync(selector, cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to read {Question}", question);
            return default;
        }

        return resolve(read.Snapshot);
    }
}
