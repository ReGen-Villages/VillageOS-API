using System.Net;
using vos.Service.Forage.Helpers;
using vos.Service.Forage.Steps;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Forage.Services;

// Finds the sites of the model that were asked what a new site is about to ask, by the values the two share.
public sealed class EarlierSiteSearch
{
    // Each site found is read whole, so a division that many sites stand in would otherwise make every submission
    // read all of them.
    private const int MostDiscoveredSitesRead = 20;

    private readonly ISubscriptionClient _subscriptions;
    private readonly MyceliumRelationshipClient _mycelium;
    private readonly ModelClock _clock;
    private readonly ILogger<EarlierSiteSearch> _logger;

    public EarlierSiteSearch(
        ISubscriptionClient subscriptions, MyceliumRelationshipClient mycelium, ModelClock clock, ILogger<EarlierSiteSearch> logger)
    {
        _subscriptions = subscriptions;
        _mycelium = mycelium;
        _clock = clock;
        _logger = logger;
    }

    public async Task<PlannedCopies> CopiesForAsync(
        Guid siteId, SiteCoverage coverage, IReadOnlyList<OutstandingCall> outstanding, IReadOnlyDictionary<string, string> siteValues,
        CancellationToken cancellationToken)
    {
        try
        {
            var sites = await SitesAsync(siteId, coverage, outstanding, siteValues, cancellationToken);
            var ownRecords = outstanding.Select(call => call.CoverageId).OfType<Guid>()
                .Concat(RecordsOfCalls(coverage.Covering, coverage.Recorded).Select(record => record.CoverageId)).ToHashSet();
            var began = await WhenRecordsWereMadeAsync(sites, ownRecords, coverage.Vocabulary, cancellationToken);
            return new PlannedCopies(
                siteId, FirstOf(ownRecords, began), siteValues,
                [.. sites.Select(site => site with { BeganAt = FirstOf(site.Recorded.Select(record => record.CoverageId), began) })],
                _clock.GetUtcNow().UtcDateTime);
        }
        catch (Exception exception) when (exception is HttpRequestException || exception is TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new FailureCanBeTriedAgainException($"Could not read which sites were asked what site {siteId} asks: {exception.Message}");
        }
    }

    private async Task<IReadOnlyList<EarlierSite>> SitesAsync(
        Guid siteId, SiteCoverage coverage, IReadOnlyList<OutstandingCall> outstanding, IReadOnlyDictionary<string, string> siteValues,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, SnapshotThing>();
        foreach (var shared in ValuesSitesShare(outstanding, siteValues))
        {
            foreach (var site in await SitesHoldingAsync(shared, cancellationToken)) found[site.Id] = site;

            var places = coverage.ValuesByPlace
                .Where(place => shared.All(value => place.Value.GetValueOrDefault(value.Key) == value.Value))
                .Select(place => place.Key).ToList();
            if (places.Count == 0) continue;
            foreach (var thing in await ReadAsync(SitesStandingIn(places), cancellationToken))
                if (!coverage.ValuesByPlace.ContainsKey(thing.Id)) found[thing.Id] = thing;
        }
        found.Remove(siteId);

        var discovered = found.Values.ToLookup(site => site.StatedInstant(CoverageLedger.CoverageMatchedAtProperty) is not null);
        Guid[] sites =
        [
            .. discovered[false].Where(site => !site.IsArchetype).Select(site => site.Id),
            .. discovered[true].OrderByDescending(site => site.StatedInstant(CoverageLedger.CoverageMatchedAtProperty))
                .Take(MostDiscoveredSitesRead).Select(site => site.Id),
        ];
        if (sites.Length == 0) return [];

        var snapshot = (await _subscriptions.ReadSnapshotAsync(CoveringSourceResolver.SelectorFor(sites), cancellationToken)).Snapshot;
        var recorded = CoveringSourceResolver.RecordedCoverageIn(snapshot);
        return
        [
            .. sites.Select(id =>
            {
                var covering = CoveringSourceResolver.Resolve(snapshot, id);
                return new EarlierSite(id, covering, RecordsOfCalls(covering, recorded), CoveringSourceResolver.AddressOf(snapshot, id));
            }),
        ];
    }

    private static List<RecordedCoverage> RecordsOfCalls(IReadOnlyList<CoveringSource> covering, IReadOnlyList<RecordedCoverage> recorded)
    {
        var subjects = covering.SelectMany(source => source.Calls).Select(call => call.SubjectId).ToHashSet();
        return [.. recorded.Where(record => subjects.Contains(record.SubjectId))];
    }

    private static List<Dictionary<string, string>> ValuesSitesShare(
        IReadOnlyList<OutstandingCall> outstanding, IReadOnlyDictionary<string, string> siteValues)
    {
        var sources = outstanding.Select(call => call.Source).Where(source => source.Provided.Count > 0).DistinctBy(source => source.SourceId).ToList();
        return
        [
            .. sources.Select(source => source.AskedWith.Where(siteValues.ContainsKey))
                .Concat(sources.Select(source => source.SharedYears?.EqualFirst ?? []).Where(names => names.All(siteValues.ContainsKey)))
                .Select(names => names.Order(StringComparer.Ordinal).ToList())
                .Where(names => names.Count > 0)
                .DistinctBy(names => string.Join(',', names))
                .Select(names => names.ToDictionary(name => name, name => siteValues[name], StringComparer.Ordinal)),
        ];
    }

    // The platform refuses to look by a value its sites do not declare, which no later try gets past.
    private async Task<IReadOnlyList<SnapshotThing>> SitesHoldingAsync(Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadAsync(
                new SubscriptionSelector
                {
                    BoundTypes = [CoveringSourceResolver.SiteRole.Id], PropertyValues = values,
                    IncludeIsAncestors = false, IncludeRelationships = false,
                },
                cancellationToken);
        }
        catch (SubscriptionRefusedException refused) when (refused.StatusCode == HttpStatusCode.BadRequest)
        {
            _logger.LogWarning("No earlier site is looked for by {Values}: {Reason}", string.Join(", ", values.Keys), refused.Message);
            return [];
        }
    }

    private static SubscriptionSelector SitesStandingIn(List<Guid> places) => new()
    {
        Ids = places,
        Traverse =
        [
            new TraverseRule
            {
                PredicateRole = CoveringSourceResolver.PlaceNestingRole.Id, Direction = "incoming", Depth = CoveringSourceResolver.PlaceNestingDepth,
            },
        ],
        IncludeIsAncestors = false,
        IncludeRelationships = false,
    };

    private async Task<IReadOnlyList<SnapshotThing>> ReadAsync(SubscriptionSelector selector, CancellationToken cancellationToken) =>
        (await _subscriptions.ReadSnapshotAsync(selector, cancellationToken)).Snapshot.Things;

    // Asked only where a site found has a call under way, because an answered one is copied from whenever it began.
    private async Task<IReadOnlyDictionary<Guid, DateTime>> WhenRecordsWereMadeAsync(
        IReadOnlyList<EarlierSite> sites, IReadOnlySet<Guid> ownRecords, CoverageVocabulary? vocabulary, CancellationToken cancellationToken)
    {
        var underWay = sites.Where(site => site.Recorded.Any(record => record is { Resolved: false, Failed: false })).ToList();
        if (vocabulary is null || ownRecords.Count == 0 || underWay.Count == 0) return new Dictionary<Guid, DateTime>();

        var records = underWay.SelectMany(site => site.Recorded).Select(record => record.CoverageId).Concat(ownRecords).Distinct();
        return await _mycelium.WhenFirstRelatedAsync([.. records], vocabulary.AppliesTo, cancellationToken);
    }

    private static DateTime? FirstOf(IEnumerable<Guid> records, IReadOnlyDictionary<Guid, DateTime> made) =>
        records.Where(made.ContainsKey).Select(record => (DateTime?)made[record]).Min();
}
