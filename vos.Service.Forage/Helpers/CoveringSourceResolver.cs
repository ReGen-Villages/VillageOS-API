using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Forage.Helpers;

// One fetch a covering source is called through: the Thing the reading is about, and the values the
// registration's address may name. A source is usually called once with the site as the subject; a
// source that resolves onto an archetype is called once per Thing the site has of it.
public sealed record SourceCall(
    Guid SubjectId, string SubjectName, IReadOnlyDictionary<string, string> Values);

// A source that covers the site, the endpoint registration a call to it goes through, and the calls
// a run makes to it. A source with no calls declared what it resolves onto and the site holds
// nothing of it — nothing to fetch, and not a failure.
public sealed record CoveringSource(
    Guid SourceId, string Name, string EndpointName, IReadOnlyList<SourceCall> Calls)
{
    // The names its address is filled from, without the dates and the list of variables, which say how much is
    // asked for rather than what about.
    public IReadOnlyList<string> AskedWith { get; init; } = [];
    public IReadOnlyList<ProvidedFigure> Provided { get; init; } = [];
    public SharedYears? SharedYears { get; init; }
}

// AskedForByDate is false for a figure the source answers once beside its dated series.
public sealed record ProvidedFigure(string Property, bool AskedForByDate);

// How a source's years are proven equal between two sites: both hold the same values in EqualFirst, and the same
// readings of ComparedBy, from the first year on.
public sealed record SharedYears(string ComparedBy, IReadOnlyList<string> EqualFirst, int FirstYear);

// A `SourceCoverage` the model already holds: what one source came to for one subject. Named apart from
// CoveringSource because the two sit side by side here and mean different things — one is a source that
// covers the site, the other is the Thing recording what came of asking it.
//
// The subject, not the site: a source that resolves onto an archetype is called once per Thing the site
// has of it, and a portal answering for five of a site's assessments and not the sixth has to leave five
// resolved and one outstanding. Recording per source would lose that and re-call all six.
public sealed record RecordedCoverage(
    Guid CoverageId, Guid SubjectId, Guid SourceId, bool Resolved, long Attempts, DateTime? ResolvedAt = null, bool Failed = false);

// The Things minting one coverage relates through: the archetype it `is`, the subject it applies to and
// the source it is sourced from.
public sealed record CoverageVocabulary(Guid Archetype, Guid Is, Guid AppliesTo, Guid SourcedFrom);

// The two calls a run makes to work out which administrative division a site stands in.
//
// Every field is read from the model rather than named here. A registration named in this repository
// would be renamed in the platform and the run would call nothing; a property named here would be
// renamed there and the run would write onto nothing, with a resolved division dropped and every
// grading still refused.
public sealed record DivisionLookup(
    string AreaNameEndpoint,
    string SearchEndpoint,
    string SearchAreaNameParameter,
    string CodeProperty,
    string NameProperty,
    string? PlaceCodeProperty = null,
    string? LocalAreaNameEndpoint = null);

// A Place stating the standard's code for the country or region it is, with every value it states, and
// whether the site already stands in it — relating it again would be refused as a second copy.
public sealed record CodedPlace(
    Guid Id, string Name, string Code, bool SiteIsIn, IReadOnlyDictionary<string, string> Values);

// Every such Place the model holds, and the predicate a site is related to one through.
public sealed record CodedPlaces(Guid NestingPredicateId, IReadOnlyList<CodedPlace> Places);

public sealed record Study(Guid Id, string Name);

// Reads which sources cover a site, and which sites a source reaches, each from one scoped snapshot.
//
// Coverage is relationships, never a string: a source `covers` a Place, a site `isIn` a Place, and
// Places nest through `isIn` so a source covering a continent — or the root every Place sits under —
// covers every site within it. Nothing here compares a place name or a predicate's name, so a source cannot be
// silently skipped because a country was spelled two ways or a predicate was renamed.
public static class CoveringSourceResolver
{
    // Every relationship a walk follows is found through the role binding its predicate, so a model may call each what it likes.
    private static readonly Role CoversRole = LandIntakeRoles.Covers;
    private static readonly Role ResolvedByRole = LandIntakeRoles.ResolvedBy;
    private static readonly Role ResolvesOntoRole = LandIntakeRoles.ResolvesOnto;
    private static readonly Role StudiedSiteRole = LandIntakeRoles.StudiedSite;
    private static readonly Role HoldingRole = PlatformRoles.Holding;
    private static readonly Role AssessesRole = LandIntakeRoles.Assesses;
    private static readonly Role AppliesToRole = LandIntakeRoles.AppliesTo;
    private static readonly Role SourcedFromRole = LandIntakeRoles.SourcedFrom;

    // The archetype every site `is`, bound by the platform's site role so that a walk reaching Places
    // and sites alike can tell the two apart — and so that a service call naming a source is told from one
    // naming a site by the model, never by the name of the connection that called it.
    public static readonly Role SiteRole = LandIntakeRoles.Site;

    // Nothing offered to a site is fetched here, so the calls a source reaches carry no address; the run
    // that fetches is the site's own, which addresses each call from the site outward.
    private static readonly IReadOnlyDictionary<string, string> NoAddress = new Dictionary<string, string>();

    // What a source supplies to its own address beneath everything the subject supplies: its own values
    // by name; the latest `historyYears` complete calendar years where it declares one; and, where it reaches Things
    // through the predicate the provided-variable role binds, their provider names joined — so a deployment
    // tunes a source's reach and its variables by editing the model, and the call follows.
    public const string ReachProperty = "historyYears";
    public static readonly Role ProvidedVariableRole = LandIntakeRoles.ProvidedVariable;
    public const string ProviderNameProperty = "providerName";
    private const string FigurePropertyName = "propertyName";
    private const string FirstSharedYearProperty = "firstSharedYear";
    public const string WindowStartPlaceholder = "startDate";
    public const string WindowEndPlaceholder = "endDate";
    public const string UtcOffsetProperty = "utcOffsetSeconds";
    public const string VariablesPlaceholder = "variables";

    // Place nesting is a handful of levels — a country inside a region inside the root is the deepest
    // shape anyone has needed. Far beyond that, and costing one unused set expansion per level, which
    // is cheaper than a second round trip to learn the true depth. Same reasoning as the endpoint
    // template chain in Tributary.
    private const int PlaceNestingDepth = 16;

    // A traversal never brings the predicate Thing it follows, so the platform's own predicates are asked for by name
    // and every other arrives through its role's binding.
    private static readonly List<string> PlatformPredicatesAskedForByName = [PlatformPredicates.Is, RoleBindings.BindsPredicateName];

    // The archetype a minted coverage `is`. Found through its role rather than its name: an archetype named
    // here would be renamed in the platform and mint Things related to nothing, and the only sign of it
    // would be every subject's coverage reading as empty.
    public static readonly Role SourceCoverageRole = LandIntakeRoles.SourceCoverage;

    // The two registrations a run works a site's division out through. Neither is a source: nothing they
    // answer is a reading about the site, and a run makes them only to address the hazard grading that
    // follows — so no coverage walk reaches either, and a role is what finds them.
    public static readonly Role AreaNameLookupRole = LandIntakeRoles.AreaNameLookup;
    public static readonly Role HazardDivisionLookupRole = LandIntakeRoles.HazardDivisionLookup;

    // The same geocoder call with no language, answering each name as the place itself writes it — the
    // name the portal holds a division under. Optional: a model binding none searches by the English names alone.
    public static readonly Role LocalAreaNameLookupRole = LandIntakeRoles.LocalAreaNameLookup;

    // What the search names as the properties a run writes what it settled on into.
    private const string DivisionCodeProperty = "divisionCodeProperty";
    private const string DivisionNameProperty = "divisionNameProperty";

    // What the area-name lookup names as the property a Place states its own code in. The Place archetype
    // is found through its role because a run asks for every Place: the one a site is about to be related
    // to is one no walk from the site reaches. The nesting predicate is the one the submission producer
    // writes the site's first Place through, found through the role the land-intake template binds it with.
    public static readonly Role PlaceArchetypeRole = LandIntakeRoles.PlaceArchetype;
    public static readonly Role PlaceNestingRole = LandIntakeRoles.PlaceNesting;

    // Every role a site's read asks for, each with what it binds, so the read can tell which bound Thing
    // plays which part whatever the model calls it.
    private static readonly Role[] SiteReadRoles =
    [
        SiteRole, PlaceNestingRole, PlaceArchetypeRole, SourceCoverageRole,
        AreaNameLookupRole, LocalAreaNameLookupRole, HazardDivisionLookupRole, ProvidedVariableRole,
        CoversRole, ResolvedByRole, ResolvesOntoRole, StudiedSiteRole, HoldingRole, AssessesRole,
        AppliesToRole, SourcedFromRole, LandIntakeRoles.YearsComparedBy, LandIntakeRoles.SharedWhereEqual,
    ];

    private static readonly Role[] SourceReadRoles =
    [
        SiteRole, SourceCoverageRole, CoversRole, ResolvedByRole, ResolvesOntoRole, PlaceNestingRole, HoldingRole,
        AppliesToRole, SourcedFromRole,
    ];
    private const string PlaceCodePropertyName = "placeCodeProperty";

    // The address the search is called at. Its one placeholder is the area name a run fills, read from the
    // address itself rather than declared beside it, so the two cannot disagree.
    private const string AddressProperty = "url";

    // The instant a source's answer landed. Its presence is the whole of "already answered": a run asks
    // only the coverages without one.
    public const string ResolvedAtProperty = "resolvedAt";
    public const string FailureReasonProperty = "failureReason";

    // How many times this source has been called for this subject, carried so a run adds to it rather
    // than overwriting what earlier runs recorded.
    private const string AttemptsProperty = "attempts";

    // One read, so the coverage and the study come from the same snapshot.
    // Traverse rules compose over the set built so far, so the nesting must come first — as with the endpoint
    // kinds, rules applied before the set is closed find nothing.
    public static SubscriptionSelector SelectorFor(params Guid[] siteIds) => new()
    {
        Ids = [.. siteIds, .. RoleBindings.Identifiers(SiteReadRoles)],
        Names = [.. PlatformPredicatesAskedForByName],
        BoundTypes = RoleBindings.Identifiers(PlaceArchetypeRole),
        // The coverage archetype is asked for model-wide for a different reason: a run mints against it,
        // so it has to arrive before any coverage exists to traverse from. Alone, though — with its
        // members, every coverage in the model would arrive on every site's read; the ones about
        // this site come through the `appliesTo` traversal below. The two division lookups are asked for
        // the same way and for the same reason: no relationship reaches either, because neither covers a Place.
        // The predicate a source provides its variables through is asked for here because the traversal
        // over it below brings the variables and never the Thing it was followed through — and without
        // that Thing no relationship reads as providing anything.
        BoundArchetypes = RoleBindings.Identifiers(
            SourceCoverageRole, AreaNameLookupRole, LocalAreaNameLookupRole, HazardDivisionLookupRole,
            ProvidedVariableRole),
        Traverse =
        [
            RoleBindings.FollowBindings,
            new TraverseRule { PredicateRole = PlaceNestingRole.Id, Depth = PlaceNestingDepth },
            // Incoming: the relationship runs source -> place, and the set so far holds the places.
            new TraverseRule { PredicateRole = CoversRole.Id, Direction = "incoming" },
            new TraverseRule { PredicateRole = ResolvedByRole.Id },
            // After covers: the sources are in the set, and what each declares it resolves onto joins it,
            // as do the variables each provides.
            new TraverseRule { PredicateRole = ResolvesOntoRole.Id },
            new TraverseRule { PredicateRole = ProvidedVariableRole.Id },
            new TraverseRule { PredicateRole = LandIntakeRoles.YearsComparedBy.Id },
            new TraverseRule { PredicateRole = LandIntakeRoles.SharedWhereEqual.Id },
            // Incoming: the relationship runs study -> site.
            new TraverseRule { PredicateRole = StudiedSiteRole.Id, Direction = "incoming" },
            // Reaches each connection's service, and everything the site has — a per-subject call below
            // is addressed with what its subject reaches, so the subjects must be in the set first.
            new TraverseRule { PredicateRole = HoldingRole.Id },
            // After what the site has: what each of its assessments is about carries a portal's code for it.
            new TraverseRule { PredicateRole = AssessesRole.Id },
            // Incoming, and last of the subject rules: a coverage applies to whichever Thing its call
            // was about, which is the site for most sources and one of its assessments for a source
            // that resolves onto one. Both have to be in the set before this, or the coverages hanging
            // off an assessment are the ones a run never sees and calls again.
            new TraverseRule { PredicateRole = AppliesToRole.Id, Direction = "incoming" },
            new TraverseRule { PredicateRole = SourcedFromRole.Id },
        ],
        IncludeRelationships = true,
        // The one rule names no predicate, so every relationship out of what the read reached arrives. Outgoing
        // alone still leaves out the isIn every other site writes into a shared Place.
        Relationships = [new RelationshipRule { Direction = "outgoing" }],
    };

    // Outgoing only: a subject that is a Place would otherwise bring the nesting of every site standing in it.
    private static List<RelationshipRule> OutgoingThrough(IEnumerable<Role> roles) =>
        [.. roles.Select(role => new RelationshipRule { PredicateRole = role.Id, Direction = "outgoing" })];

    // Everything in one read, from the other end: the Places the source covers, everything nested in
    // them to the depth a site's own walk climbs, what each site there has of what the source resolves
    // onto, and the coverages already recorded for those subjects. The sites are told from the Places by
    // the archetype the site role binds, which needs no asking for — every site the nesting reaches brings
    // its own `is` chain with the ancestors the broker closes over.
    public static SubscriptionSelector SelectorForSource(Guid sourceId) => new()
    {
        Ids = [sourceId, .. RoleBindings.Identifiers(SourceReadRoles)],
        Names = [.. PlatformPredicatesAskedForByName],
        BoundArchetypes = [SourceCoverageRole.Id],
        Traverse =
        [
            RoleBindings.FollowBindings,
            new TraverseRule { PredicateRole = CoversRole.Id },
            new TraverseRule { PredicateRole = ResolvedByRole.Id },
            new TraverseRule { PredicateRole = ResolvesOntoRole.Id },
            // Incoming and downwards: the relationship runs site -> place, and the set so far holds the places.
            new TraverseRule { PredicateRole = PlaceNestingRole.Id, Direction = "incoming", Depth = PlaceNestingDepth },
            // After the nesting: what each site there has, which is what a per-subject source is called about.
            new TraverseRule { PredicateRole = HoldingRole.Id },
            new TraverseRule { PredicateRole = AppliesToRole.Id, Direction = "incoming" },
            new TraverseRule { PredicateRole = SourcedFromRole.Id },
        ],
        IncludeRelationships = true,
        // Named one by one, unlike the site's read: nothing open-ended is read here, and every site under a
        // covered Place holds relationships this read never follows.
        Relationships =
        [
            new RelationshipRule { Predicate = PlatformPredicates.Is, Direction = "outgoing" },
            RoleBindings.CarryBindings,
            .. OutgoingThrough(
                [CoversRole, ResolvedByRole, ResolvesOntoRole, PlaceNestingRole, HoldingRole, AppliesToRole, SourcedFromRole]),
        ],
    };

    // The source, with a call for every subject the sites under the Places it covers would be called
    // about — so the coverages minted from these are exactly the ones those sites' own runs look for.
    // Empty when the source has no registration, for the reason the site's walk leaves such a source
    // out: nothing can call it, and a coverage minted for it would hold every site outstanding for ever.
    public static IReadOnlyList<CoveringSource> Reach(SnapshotDocument snapshot, Guid sourceId)
    {
        var thingsById = snapshot.Things.ToDictionary(thing => thing.Id);
        var namesById = thingsById.ToDictionary(entry => entry.Key, entry => entry.Value.Name ?? string.Empty);

        var walked = WalkedPredicates.In(snapshot);

        if (!thingsById.TryGetValue(sourceId, out var source)) return [];
        if (EndpointOf(snapshot, walked, thingsById, sourceId) is not { } endpoint) return [];

        var covered = snapshot.Relationships
            .Where(edge => edge.SubjectId == sourceId && walked.Covers.Contains(edge.PredicateId))
            .Select(edge => edge.TargetId);
        var within = NestedWithin(snapshot, walked, covered);

        // Ordered by name so two runs offer a source the same way twice, which is what makes their logs
        // comparable.
        var sites = MembersReachedFrom(snapshot, thingsById, namesById, SiteArchetypes(snapshot))
            .Where(within.Contains)
            .OrderBy(siteId => namesById.GetValueOrDefault(siteId, string.Empty), StringComparer.Ordinal)
            .ThenBy(siteId => siteId);

        var calls = sites
            .SelectMany(siteId => SubjectsCalledAbout(snapshot, walked, thingsById, namesById, sourceId, siteId))
            .Select(subjectId => new SourceCall(
                subjectId, namesById.GetValueOrDefault(subjectId, string.Empty), NoAddress))
            .ToList();

        return [new CoveringSource(sourceId, source.Name ?? string.Empty, endpoint.Name ?? string.Empty, calls)];
    }

    // The covered Places and everything nested in them, walking the nesting against its direction to any
    // depth. The Places themselves are among them, so a source relating straight to a site covers it.
    private static HashSet<Guid> NestedWithin(SnapshotDocument snapshot, WalkedPredicates walked, IEnumerable<Guid> places)
    {
        var within = new HashSet<Guid>(places);
        var frontier = new Queue<Guid>(within);

        while (frontier.Count > 0)
        {
            var current = frontier.Dequeue();
            foreach (var edge in snapshot.Relationships)
            {
                if (edge.TargetId != current) continue;
                if (!walked.IsIn.Contains(edge.PredicateId)) continue;
                if (within.Add(edge.SubjectId)) frontier.Enqueue(edge.SubjectId);
            }
        }

        return within;
    }

    public static IReadOnlyList<Guid> SiteArchetypes(SnapshotDocument snapshot) => BoundIds(snapshot, SiteRole);

    private static List<Guid> BoundIds(SnapshotDocument snapshot, Role role) =>
        [.. snapshot.Bound(role).Select(bound => bound.Id)];

    // Read once per snapshot, because finding what a role binds walks every relationship and a walk asks per source.
    private sealed record WalkedPredicates(
        List<Guid> Covers, List<Guid> IsIn, List<Guid> ResolvedBy, List<Guid> ResolvesOnto, List<Guid> Has)
    {
        public static WalkedPredicates In(SnapshotDocument snapshot) => new(
            BoundIds(snapshot, CoversRole), BoundIds(snapshot, PlaceNestingRole), BoundIds(snapshot, ResolvedByRole),
            BoundIds(snapshot, ResolvesOntoRole), BoundIds(snapshot, HoldingRole));
    }

    private static Guid? BoundId(SnapshotDocument snapshot, Role role) => snapshot.Bound(role).FirstOrDefault()?.Id;

    // Every coverage the snapshot holds. Not filtered by site: the read is already scoped to one site's
    // reachable set, and a coverage hangs off whichever Thing its call was about — the site itself, or
    // one of its assessments. A run matches them to its calls by subject and source.
    //
    // A coverage reaching no source is left out for the reason a source reaching no registration is:
    // nothing a run could act on, and counting it would hold a call outstanding that no fetch resolves.
    public static IReadOnlyList<RecordedCoverage> RecordedCoverageIn(SnapshotDocument snapshot)
    {
        if (BoundId(snapshot, AppliesToRole) is not { } appliesTo) return [];
        if (BoundId(snapshot, SourcedFromRole) is not { } sourcedFrom) return [];
        var thingsById = snapshot.Things.ToDictionary(thing => thing.Id);

        var recorded = new List<RecordedCoverage>();
        foreach (var edge in snapshot.Relationships)
        {
            if (edge.PredicateId != appliesTo) continue;
            if (SourceOf(snapshot, sourcedFrom, edge.SubjectId) is not { } sourceId) continue;

            thingsById.TryGetValue(edge.SubjectId, out var coverage);
            recorded.Add(new RecordedCoverage(
                edge.SubjectId, edge.TargetId, sourceId,
                coverage != null && HasResolvedAt(coverage),
                coverage == null ? 0 : AttemptsOn(coverage),
                coverage?.StatedInstant(ResolvedAtProperty),
                coverage?.StatedText(FailureReasonProperty) is not null));
        }

        return recorded;
    }

    // Everything minting one coverage needs. Null unless the model holds all of it: a run that minted a
    // Thing it could not then relate would leave a coverage reaching neither its subject nor its source,
    // which no later run can tell from one that was never minted. A model without the vocabulary is one
    // that never read the template declaring it, and refusing says so.
    public static CoverageVocabulary? CoverageVocabularyIn(SnapshotDocument snapshot)
    {
        if (BoundId(snapshot, SourceCoverageRole) is not { } archetype) return null;
        if (BoundId(snapshot, AppliesToRole) is not { } appliesTo) return null;
        if (BoundId(snapshot, SourcedFromRole) is not { } sourcedFrom) return null;

        if (snapshot.Things.FirstOrDefault(thing => string.Equals(thing.Name, PlatformPredicates.Is, StringComparison.Ordinal))
            is not { } isPredicate) return null;

        return new CoverageVocabulary(archetype, isPredicate.Id, appliesTo, sourcedFrom);
    }

    // Everything the two division calls need, or null unless the model holds all of it. A run that made
    // the first call and could not make the second would have asked a provider for nothing, and one that
    // resolved a division it could not write would ask again on every run for ever — so a model that
    // declares half of this declares none of it.
    public static DivisionLookup? DivisionLookupIn(SnapshotDocument snapshot)
    {
        var areaName = snapshot.Bound(AreaNameLookupRole).FirstOrDefault();
        var search = snapshot.Bound(HazardDivisionLookupRole).FirstOrDefault();
        if (areaName?.Name is not { Length: > 0 } areaNameEndpoint) return null;
        if (search?.Name is not { Length: > 0 } searchEndpoint) return null;

        if (NonEmptyText(search, DivisionCodeProperty) is not { } codeProperty) return null;
        if (NonEmptyText(search, DivisionNameProperty) is not { } nameProperty) return null;
        if (NonEmptyText(search, AddressProperty) is not { } address) return null;

        // Exactly one, because the run has one name to fill and no way to tell which of two a second
        // placeholder wanted — and a call left with an unfilled one is refused before the provider is
        // contacted.
        var placeholders = PlaceholdersIn(address).ToList();
        if (placeholders.Count != 1) return null;

        var localAreaName = snapshot.Bound(LocalAreaNameLookupRole).FirstOrDefault();

        return new DivisionLookup(
            areaNameEndpoint, searchEndpoint, placeholders[0], codeProperty, nameProperty,
            NonEmptyText(areaName, PlaceCodePropertyName),
            localAreaName?.Name is { Length: > 0 } localEndpoint ? localEndpoint : null);
    }

    // Every Place stating a code, or null where the model declares no code property or binds no nesting
    // predicate: a site related through any other predicate would stand in a Place no coverage walk follows.
    public static CodedPlaces? CodedPlacesIn(SnapshotDocument snapshot, Guid siteId, DivisionLookup? lookup)
    {
        if (lookup?.PlaceCodeProperty is not { } codeProperty) return null;
        if (snapshot.Bound(PlaceNestingRole).FirstOrDefault() is not { } nesting)
            return null;
        if (snapshot.Bound(PlaceArchetypeRole).FirstOrDefault() is not { } archetype)
            return null;

        var namesById = snapshot.Things.ToDictionary(thing => thing.Id, thing => thing.Name ?? string.Empty);
        var reached = PlacesByDepth(snapshot, siteId, [nesting.Id]).SelectMany(level => level).ToHashSet();

        var places = new List<CodedPlace>();
        foreach (var edge in snapshot.Relationships)
        {
            if (edge.TargetId != archetype.Id || !SnapshotWalk.IsPredicate(namesById, edge.PredicateId, PlatformPredicates.Is)) continue;

            var values = StatedValues.Of(snapshot, edge.SubjectId);
            if (!values.TryGetValue(codeProperty, out var code)) continue;

            places.Add(new CodedPlace(
                edge.SubjectId, namesById[edge.SubjectId], code, reached.Contains(edge.SubjectId), values));
        }

        return new CodedPlaces(nesting.Id, places);
    }

    // The address a call about the site itself is made with. Read on its own by the step that resolves a
    // division, which asks it both for the site's coordinates and for whether anything already supplies
    // the division code — the same answer the run's own calls are addressed from, so the two cannot
    // disagree about whether a division is already there.
    public static IReadOnlyDictionary<string, string> AddressOf(SnapshotDocument snapshot, Guid siteId) =>
        AddressOf(snapshot, siteId, PlacesByDepth(snapshot, siteId, BoundIds(snapshot, PlaceNestingRole)));

    // The site's own values first, then each Place's, nearest first: a value the site carries is about the
    // site, and a division's value is about somewhere smaller than its country's.
    private static Dictionary<string, string> AddressOf(
        SnapshotDocument snapshot, Guid siteId, List<List<Guid>> placesByDepth) =>
        Layered(
        [
            StatedValues.Of(snapshot, siteId),
            .. placesByDepth.Select(level => AgreedValues(snapshot, level)),
        ]);

    // The same sources, with values a run worked out for itself under each call's own address. Under,
    // because a value the call's subject states is about that subject, and these are about the site.
    public static IReadOnlyList<CoveringSource> AlsoAddressedWith(
        IReadOnlyList<CoveringSource> covering, IReadOnlyDictionary<string, string> values) =>
    [
        .. covering.Select(source => source with
        {
            Calls = [.. source.Calls.Select(call => call with { Values = Layered([call.Values, values]) })],
        })
    ];

    private static string? NonEmptyText(SnapshotThing thing, string property) =>
        thing.StatedText(property) is { Length: > 0 } text ? text : null;

    // Nought where the coverage carries no count, which is a coverage nothing has tried yet — the same
    // answer as a count of nought, and the run's next write makes it one either way.
    private static long AttemptsOn(SnapshotThing coverage) => coverage.StatedWholeNumber(AttemptsProperty) ?? 0;

    private static bool HasResolvedAt(SnapshotThing coverage)
        => coverage.StatedValue(ResolvedAtProperty) is { } property
           && property.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);

    private static Guid? SourceOf(SnapshotDocument snapshot, Guid sourcedFrom, Guid coverageId)
    {
        foreach (var edge in snapshot.Relationships)
            if (edge.SubjectId == coverageId && edge.PredicateId == sourcedFrom)
                return edge.TargetId;

        return null;
    }

    // The years a source reaching back is addressed with are judged by the wall clock, not the model's
    // clock: the archive holds real dates, and a run anchored in simulated time still wants the years
    // that actually happened.
    public static IReadOnlyList<CoveringSource> Resolve(SnapshotDocument snapshot, Guid siteId, DateTimeOffset? now = null)
    {
        var thingsById = snapshot.Things.ToDictionary(thing => thing.Id);
        var namesById = thingsById.ToDictionary(entry => entry.Key, entry => entry.Value.Name ?? string.Empty);
        var siteOffsetSeconds = StatedValues.Of(snapshot, siteId).TryGetValue(UtcOffsetProperty, out var stated)
                                && int.TryParse(stated, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            ? seconds
            : (int?)null;
        var moment = now ?? DateTimeOffset.UtcNow;
        Func<int, (DateOnly Start, DateOnly End)> windowOfYears =
            years => LatestCompleteYears.Of(years, moment, siteOffsetSeconds);
        var walked = WalkedPredicates.In(snapshot);

        var placesByDepth = PlacesByDepth(snapshot, siteId, walked.IsIn);
        var places = placesByDepth.SelectMany(level => level).ToHashSet();

        var siteValues = AddressOf(snapshot, siteId, placesByDepth);

        var covering = new List<CoveringSource>();
        var alreadyTaken = new HashSet<Guid>();

        foreach (var edge in snapshot.Relationships)
        {
            if (!walked.Covers.Contains(edge.PredicateId)) continue;
            if (!places.Contains(edge.TargetId)) continue;
            if (!alreadyTaken.Add(edge.SubjectId)) continue;
            if (!thingsById.TryGetValue(edge.SubjectId, out var source)) continue;

            // A source with no registration to call is not a discovery that failed — it is a source
            // that was never callable, and leaving it out here would report it as an outage later.
            if (EndpointOf(snapshot, walked, thingsById, edge.SubjectId) is not { } endpoint) continue;

            var calls = CallsFor(snapshot, walked, thingsById, namesById, edge.SubjectId, siteId, siteValues, windowOfYears);
            covering.Add(new CoveringSource(
                edge.SubjectId, source.Name ?? string.Empty, endpoint.Name ?? string.Empty, calls)
            {
                AskedWith = AskedWith(endpoint),
                Provided =
                [
                    .. FiguresReached(snapshot, thingsById, source.Id, ProvidedVariableRole)
                        .Select(figure => new ProvidedFigure(figure.StatedText(FigurePropertyName)!, NonEmptyText(figure, ProviderNameProperty) is not null)),
                ],
                SharedYears = SharedYearsOf(snapshot, thingsById, source),
            });
        }

        return covering;
    }

    private static IReadOnlyList<string> AskedWith(SnapshotThing endpoint) =>
    [
        .. PlaceholdersIn(endpoint.StatedText(AddressProperty) ?? string.Empty)
            .Except([WindowStartPlaceholder, WindowEndPlaceholder, VariablesPlaceholder], StringComparer.OrdinalIgnoreCase),
    ];

    private static IEnumerable<string> PlaceholdersIn(string address) =>
        Regex.Matches(address, @"\{(\w+)\}").Select(match => match.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase);

    private static SharedYears? SharedYearsOf(
        SnapshotDocument snapshot, IReadOnlyDictionary<Guid, SnapshotThing> thingsById, SnapshotThing source)
    {
        var equalFirst = FiguresReached(snapshot, thingsById, source.Id, LandIntakeRoles.SharedWhereEqual);
        return FiguresReached(snapshot, thingsById, source.Id, LandIntakeRoles.YearsComparedBy) is [var comparedBy]
            && equalFirst.Count > 0
            && source.StatedWholeNumber(FirstSharedYearProperty) is { } firstYear
            ? new SharedYears(
                comparedBy.StatedText(FigurePropertyName)!, [.. equalFirst.Select(figure => figure.StatedText(FigurePropertyName)!)], (int)firstYear)
            : null;
    }

    private static List<SnapshotThing> FiguresReached(
        SnapshotDocument snapshot, IReadOnlyDictionary<Guid, SnapshotThing> thingsById, Guid sourceId, Role through)
    {
        var predicates = BoundIds(snapshot, through);
        return
        [
            .. snapshot.Relationships
                .Where(edge => edge.SubjectId == sourceId && predicates.Contains(edge.PredicateId))
                .Select(edge => thingsById.GetValueOrDefault(edge.TargetId))
                .OfType<SnapshotThing>()
                .Where(figure => NonEmptyText(figure, FigurePropertyName) is not null)
                .OrderBy(figure => figure.Name, StringComparer.Ordinal),
        ];
    }

    // What each Place gives a site standing in it: its own values, then those of the Places it lies within.
    public static IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, string>> ValuesByPlace(SnapshotDocument snapshot)
    {
        var namesById = snapshot.Things.ToDictionary(thing => thing.Id, thing => thing.Name ?? string.Empty);
        var isIn = BoundIds(snapshot, PlaceNestingRole);
        return SnapshotWalk.ThingsUnder(snapshot, namesById, BoundIds(snapshot, PlaceArchetypeRole))
            .ToDictionary(
                placeId => placeId,
                placeId => (IReadOnlyDictionary<string, string>)AddressOf(snapshot, placeId, PlacesByDepth(snapshot, placeId, isIn)));
    }

    // The calls one covering source is fetched through, each addressed from its subject outward: a call
    // about the site takes the site's values; one about a Thing the site has takes the subject's own
    // values, then the values of what it reaches, then the site's, so the most specific holder of a name
    // decides it.
    private static IReadOnlyList<SourceCall> CallsFor(
        SnapshotDocument snapshot,
        WalkedPredicates walked,
        IReadOnlyDictionary<Guid, SnapshotThing> thingsById,
        IReadOnlyDictionary<Guid, string> namesById,
        Guid sourceId,
        Guid siteId,
        IReadOnlyDictionary<string, string> siteValues,
        Func<int, (DateOnly Start, DateOnly End)> windowOfYears)
    {
        var sourceValues = SourceValues(snapshot, thingsById, sourceId, windowOfYears);
        return SubjectsCalledAbout(snapshot, walked, thingsById, namesById, sourceId, siteId)
            .Select(subjectId => new SourceCall(
                subjectId,
                namesById.GetValueOrDefault(subjectId, string.Empty),
                subjectId == siteId
                    ? Layered([siteValues, sourceValues])
                    : Layered(
                    [
                        StatedValues.Of(snapshot, subjectId),
                        AgreedValues(snapshot, VocabularyOf(snapshot, namesById, subjectId)),
                        siteValues,
                        sourceValues,
                    ])))
            .ToList();
    }

    private static Dictionary<string, string> SourceValues(
        SnapshotDocument snapshot,
        IReadOnlyDictionary<Guid, SnapshotThing> thingsById,
        Guid sourceId,
        Func<int, (DateOnly Start, DateOnly End)> windowOfYears)
    {
        var values = new Dictionary<string, string>(StatedValues.Of(snapshot, sourceId), StringComparer.OrdinalIgnoreCase);

        if (values.TryGetValue(ReachProperty, out var reach) && int.TryParse(reach, out var years) && years > 0)
        {
            var (start, end) = windowOfYears(years);
            values[WindowStartPlaceholder] = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            values[WindowEndPlaceholder] = end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        var provides = BoundIds(snapshot, ProvidedVariableRole);
        var provided = snapshot.Relationships
            .Where(edge => edge.SubjectId == sourceId && provides.Contains(edge.PredicateId))
            .Select(edge => thingsById.GetValueOrDefault(edge.TargetId))
            .Where(variable => variable is not null)
            .OrderBy(variable => variable!.Name, StringComparer.Ordinal)
            .Select(variable => StatedValues.Of(snapshot, variable!.Id).GetValueOrDefault(ProviderNameProperty))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToList();
        if (provided.Count > 0)
            values[VariablesPlaceholder] = string.Join(",", provided);

        return values;
    }

    // The Things one source is called about for one site. A source that declares nothing it resolves
    // onto is called once, about the site; one that does is called once per Thing the site has of the
    // declared archetype, by name then identity so a run calls them the same way twice.
    private static List<Guid> SubjectsCalledAbout(
        SnapshotDocument snapshot,
        WalkedPredicates walked,
        IReadOnlyDictionary<Guid, SnapshotThing> thingsById,
        IReadOnlyDictionary<Guid, string> namesById,
        Guid sourceId,
        Guid siteId)
    {
        var declared = snapshot.Relationships
            .Where(edge => edge.SubjectId == sourceId && walked.ResolvesOnto.Contains(edge.PredicateId))
            .Select(edge => edge.TargetId)
            .ToList();

        if (declared.Count == 0) return [siteId];

        // A declaration pointing at anything but an archetype resolves onto nothing. Falling back to
        // a per-site call would be refused for its unfilled placeholders, and the run would report
        // the provider for an outage it had no part in.
        var resolutionArchetypes = declared
            .Where(targetId => thingsById.TryGetValue(targetId, out var target) && target.IsArchetype)
            .ToList();

        var owned = snapshot.Relationships
            .Where(edge => edge.SubjectId == siteId && walked.Has.Contains(edge.PredicateId))
            .Select(edge => edge.TargetId)
            .ToHashSet();

        return MembersReachedFrom(snapshot, thingsById, namesById, resolutionArchetypes)
            .Where(owned.Contains)
            .OrderBy(subjectId => namesById.GetValueOrDefault(subjectId, string.Empty), StringComparer.Ordinal)
            .ThenBy(subjectId => subjectId)
            .ToList();
    }

    // The Things a subject reaches by its own outgoing relationships — for an assessment, the type it assesses
    // and the source it hangs off. `is` is not among them: a type's values are defaults for a kind, the
    // same reason inherited values never address a call.
    private static List<Guid> VocabularyOf(
        SnapshotDocument snapshot, IReadOnlyDictionary<Guid, string> namesById, Guid subjectId) =>
        snapshot.Relationships
            .Where(edge => edge.SubjectId == subjectId
                && !SnapshotWalk.IsPredicate(namesById, edge.PredicateId, PlatformPredicates.Is))
            .Select(edge => edge.TargetId)
            .ToList();

    // One set of values from several Things standing at the same distance. A name they agree on is a
    // value; one they disagree on is dropped, because relationship order is not defined and taking
    // either would address different calls on different runs.
    private static Dictionary<string, string> AgreedValues(SnapshotDocument snapshot, IEnumerable<Guid> ids)
    {
        var agreed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var contested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            foreach (var (name, value) in StatedValues.Of(snapshot, id))
            {
                if (contested.Contains(name)) continue;
                if (!agreed.TryGetValue(name, out var existing))
                {
                    agreed[name] = value;
                }
                else if (!string.Equals(existing, value, StringComparison.Ordinal))
                {
                    agreed.Remove(name);
                    contested.Add(name);
                }
            }
        }

        return agreed;
    }

    // Most specific first: a layer fills only the names no earlier layer decided.
    private static Dictionary<string, string> Layered(
        IReadOnlyList<IReadOnlyDictionary<string, string>> layers)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var layer in layers)
            foreach (var (name, value) in layer)
                if (!values.ContainsKey(name))
                    values[name] = value;

        return values;
    }

    // Every study that studies the site, ordered by identifier because relationship order is not defined. The
    // caller refuses any count but one rather than picking a study that would change from run to run.
    public static IReadOnlyList<Study> StudiesOf(SnapshotDocument snapshot, Guid siteId)
    {
        var namesById = snapshot.Things.ToDictionary(thing => thing.Id, thing => thing.Name ?? string.Empty);
        var studies = BoundIds(snapshot, StudiedSiteRole);
        return snapshot.Relationships
            .Where(edge => edge.TargetId == siteId && studies.Contains(edge.PredicateId))
            .Select(edge => edge.SubjectId)
            .Distinct()
            .Order()
            .Select(studyId => new Study(studyId, namesById.GetValueOrDefault(studyId, string.Empty)))
            .ToList();
    }

    // An archetype does not play its own role, so an archetype is not among its own members, and an
    // intermediate type between a member and the top is a type rather than a member.
    private static List<Guid> MembersReachedFrom(
        SnapshotDocument snapshot, IReadOnlyDictionary<Guid, SnapshotThing> thingsById,
        IReadOnlyDictionary<Guid, string> namesById, IEnumerable<Guid> archetypeIds) =>
        [.. SnapshotWalk.ThingsUnder(snapshot, namesById, archetypeIds)
            .Where(id => thingsById.TryGetValue(id, out var member) && !member.IsArchetype)];

    // The site's own Place and every Place containing it, grouped by how many nesting relationships away each
    // stands. The nesting is what makes a source covering the root cover every site under it without
    // naming any of them; the grouping is what lets the nearest Place's value win an address name.
    private static List<List<Guid>> PlacesByDepth(SnapshotDocument snapshot, Guid siteId, IReadOnlyCollection<Guid> isIn)
    {
        var levels = new List<List<Guid>>();
        var seen = new HashSet<Guid> { siteId };
        var frontier = new List<Guid> { siteId };

        while (frontier.Count > 0)
        {
            var next = new List<Guid>();
            foreach (var current in frontier)
                foreach (var edge in snapshot.Relationships)
                {
                    if (edge.SubjectId != current) continue;
                    if (!isIn.Contains(edge.PredicateId)) continue;
                    if (seen.Add(edge.TargetId))
                        next.Add(edge.TargetId);
                }

            if (next.Count > 0) levels.Add(next);
            frontier = next;
        }

        return levels;
    }

    private static SnapshotThing? EndpointOf(
        SnapshotDocument snapshot,
        WalkedPredicates walked,
        IReadOnlyDictionary<Guid, SnapshotThing> thingsById,
        Guid dataSourceId)
    {
        foreach (var edge in snapshot.Relationships)
            if (edge.SubjectId == dataSourceId
                && walked.ResolvedBy.Contains(edge.PredicateId)
                && thingsById.TryGetValue(edge.TargetId, out var endpoint))
                return endpoint;

        return null;
    }
}
