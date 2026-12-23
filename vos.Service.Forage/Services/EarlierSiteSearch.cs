using vos.Service.Forage.Helpers;
using vos.Service.Forage.Steps;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Forage.Services;

// Finds the sites of the model that were asked what a new site is about to ask, by the values the two share.
public sealed class EarlierSiteSearch
{
    // A site found is read whole, with everything it has, so no more are read than the calls need.
    public const int SitesReadTogether = 20;

    private readonly ISubscriptionClient _subscriptions;
    private readonly MyceliumRelationshipClient _mycelium;
    private readonly ModelClock _clock;

    public EarlierSiteSearch(ISubscriptionClient subscriptions, MyceliumRelationshipClient mycelium, ModelClock clock)
    {
        _subscriptions = subscriptions;
        _mycelium = mycelium;
        _clock = clock;
    }

    public async Task<PlannedCopies> CopiesForAsync(
        Guid siteId, SiteCoverage coverage, IReadOnlyList<OutstandingCall> outstanding,
        IReadOnlyList<(PlannedCall Call, CoveringSource Source)> calls, IReadOnlyDictionary<string, string> siteValues,
        CancellationToken cancellationToken)
    {
        try
        {
            var sites = await SitesAsync(
                siteId, coverage, [.. calls.Where(call => call.Source.Provided.Count > 0)], siteValues, cancellationToken);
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
        Guid siteId, SiteCoverage coverage, IReadOnlyList<(PlannedCall Call, CoveringSource Source)> calls,
        IReadOnlyDictionary<string, string> siteValues, CancellationToken cancellationToken)
    {
        var read = new List<EarlierSite>();
        var candidates = await CandidatesAsync(siteId, coverage, StillLookedForBy(), siteValues, cancellationToken);
        while (true)
        {
            var stillLookedForBy = StillLookedForBy().Select(KeyOf).ToHashSet(StringComparer.Ordinal);
            var group = candidates.Where(candidate => candidate.FoundBy.Overlaps(stillLookedForBy)).Take(SitesReadTogether).ToList();
            if (group.Count == 0) return read;

            read.AddRange(await ReadWholeAsync([.. group.Select(candidate => candidate.Id)], cancellationToken));
            candidates.RemoveAll(group.Contains);
        }

        List<List<string>> StillLookedForBy()
        {
            var fromThoseRead = new PlannedCopies(siteId, beganAt: null, siteValues, read, _clock.GetUtcNow().UtcDateTime);
            return
            [
                .. calls.SelectMany(call => fromThoseRead.StillLookedForBy(call.Call, call.Source))
                    .Select(names => names.Where(siteValues.ContainsKey).Order(StringComparer.Ordinal).ToList())
                    .Where(names => names.Count > 0)
                    .DistinctBy(KeyOf),
            ];
        }
    }

    // FoundBy names each set of values the site shares with the new one. DiscoveredAt is null while its discovery runs.
    private sealed record Candidate(Guid Id, DateTime? DiscoveredAt, HashSet<string> FoundBy);

    private static string KeyOf(IReadOnlyList<string> names) => string.Join(',', names);

    // The most recently discovered first, and those not yet discovered last, because an answer is taken before a wait.
    private async Task<List<Candidate>> CandidatesAsync(
        Guid siteId, SiteCoverage coverage, List<List<string>> lookedForBy, IReadOnlyDictionary<string, string> siteValues,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, Candidate>();
        foreach (var names in lookedForBy)
            foreach (var site in await SitesSharingAsync(coverage, names, siteValues, cancellationToken))
            {
                if (site.Id == siteId || site.IsArchetype) continue;
                if (!found.TryGetValue(site.Id, out var candidate))
                    found[site.Id] = candidate = new Candidate(site.Id, site.StatedInstant(CoverageLedger.CoverageMatchedAtProperty), []);
                candidate.FoundBy.Add(KeyOf(names));
            }
        return [.. found.Values.OrderByDescending(candidate => candidate.DiscoveredAt).ThenBy(candidate => candidate.Id)];
    }

    private async Task<IReadOnlyList<SnapshotThing>> SitesSharingAsync(
        SiteCoverage coverage, List<string> names, IReadOnlyDictionary<string, string> siteValues, CancellationToken cancellationToken)
    {
        var sites = new List<SnapshotThing>();
        foreach (var archetype in coverage.SiteArchetypes)
            sites.AddRange(await MembersAsync(archetype, new KeyValuePair<string, string>(names[0], siteValues[names[0]])));

        var places = coverage.ValuesByPlace
            .Where(place => names.All(name => place.Value.GetValueOrDefault(name) == siteValues[name])).Select(place => place.Key).ToList();
        if (places.Count > 0)
        {
            var standingThere = await SitesStandingInAsync(places, cancellationToken);
            standingThere.ExceptWith(sites.Select(site => site.Id));
            if (standingThere.Count > 0)
                foreach (var archetype in coverage.SiteArchetypes)
                    sites.AddRange((await MembersAsync(archetype, holding: null)).Where(site => standingThere.Contains(site.Id)));
        }
        return [.. sites.Where(StatesNoOtherValue)];

        Task<IReadOnlyList<SnapshotThing>> MembersAsync(Guid archetype, KeyValuePair<string, string>? holding) =>
            _mycelium.MembersAsync(archetype, [.. names, CoverageLedger.CoverageMatchedAtProperty], holding, cancellationToken);

        bool StatesNoOtherValue(SnapshotThing site)
        {
            var stated = StatedValues.Of(site);
            return names.All(name => !stated.TryGetValue(name, out var value) || value == siteValues[name]);
        }
    }

    // The relationships alone, because each site read as a Thing brings its terrain grids.
    private async Task<HashSet<Guid>> SitesStandingInAsync(List<Guid> places, CancellationToken cancellationToken)
    {
        var selector = new SubscriptionSelector
        {
            Ids = places,
            IncludeIsAncestors = false,
            Relationships =
            [
                new RelationshipRule
                {
                    PredicateRole = CoveringSourceResolver.PlaceNestingRole.Id, Direction = "incoming",
                    FarEndRole = CoveringSourceResolver.SiteRole.Id,
                },
            ],
        };
        return [.. (await _subscriptions.ReadSnapshotAsync(selector, cancellationToken)).Snapshot.Relationships.Select(standing => standing.SubjectId)];
    }

    private async Task<IReadOnlyList<EarlierSite>> ReadWholeAsync(Guid[] sites, CancellationToken cancellationToken)
    {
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
