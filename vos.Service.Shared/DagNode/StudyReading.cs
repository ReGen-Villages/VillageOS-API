using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Shared.DagNode;

// What a snapshot holds about one study, asked for by role.
public sealed class StudyReading
{
    private const int PlacesDeep = 8;

    private static readonly IReadOnlyList<Role> RolesOfEveryReading = [LandIntakeRoles.SiteStudy, LandIntakeRoles.StudiedSite, PlatformRoles.Holding];

    private readonly IReadOnlyDictionary<Guid, SnapshotThing> _things;
    private readonly IReadOnlyDictionary<Role, Guid> _bound;
    private readonly ILookup<(Guid Subject, Guid Predicate), Guid> _targets;

    private StudyReading(SnapshotDocument snapshot, Guid studyId, IReadOnlyList<Role> alwaysNeeded, string whatIsWorkedOut, IReadOnlyList<Role> neededWithTheFirst)
    {
        var roles = neededWithTheFirst.Count > 0 && snapshot.Bound(neededWithTheFirst[0]).Count > 0 ? alwaysNeeded.Concat(neededWithTheFirst) : alwaysNeeded;
        _things = snapshot.Things.DistinctBy(thing => thing.Id).ToDictionary(thing => thing.Id);
        Study = _things.GetValueOrDefault(studyId)
            ?? throw new NodeFailedException($"The model holds no study {studyId}, so {whatIsWorkedOut} cannot be worked out.");

        var bound = RolesOfEveryReading.Concat(roles).Distinct()
            .ToDictionary(role => role, role => snapshot.Bound(role) is [var thing] ? thing.Id : (Guid?)null);
        var isPredicate = snapshot.Things.FirstOrDefault(thing => thing.Name == PlatformPredicates.Is)?.Id;
        var missing = bound.Where(role => role.Value is null).Select(role => role.Key.Word)
            .Concat(isPredicate is null ? [PlatformPredicates.Is] : []).ToList();
        if (missing.Count > 0)
            throw new NodeFailedException($"The model declares no {string.Join(", ", missing)}, so {whatIsWorkedOut} cannot be worked out.");
        _bound = bound.ToDictionary(role => role.Key, role => role.Value!.Value);
        Is = isPredicate!.Value;

        Relationships = RelationshipEnds.HeldIn(snapshot);
        _targets = Relationships.ToLookup(edge => (edge.Subject, edge.Predicate), edge => edge.Target);
        Site = Along(Study, LandIntakeRoles.StudiedSite).FirstOrDefault();
    }

    public SnapshotThing Study { get; }

    public SnapshotThing? Site { get; }

    public IReadOnlySet<RelationshipEnds> Relationships { get; }

    public Guid Is { get; }

    // A model that declares the first of neededWithTheFirst has to declare the others too. One without it is read without them.
    public static StudyReading Of(
        SnapshotDocument snapshot, Guid studyId, IReadOnlyList<Role> roles, string whatIsWorkedOut, IReadOnlyList<Role>? neededWithTheFirst = null) =>
        new(snapshot, studyId, roles, whatIsWorkedOut, neededWithTheFirst ?? []);

    // The bindings are followed after what the study and its site hold, so that walk does not spread from the kinds the roles bind.
    // A predicate that stands on a kind is followed after the bindings. Tables apply in a place round the site, and the places are
    // walked after what the study and its site hold, so that what a town or a country holds is not read. What the study let go is
    // found from the held Thing it stands for.
    public static SubscriptionSelector Selector(
        Guid studyId, IReadOnlyList<Role> roles, IReadOnlyList<Role> relationships, IReadOnlyList<Role> standsForAHeldThing,
        IReadOnlyList<Role> followedFromTheKinds, IReadOnlyList<Role> tablesOfThePlace, int holdingDepth = 1) => new()
    {
        Ids = [studyId, .. RoleBindings.Identifiers(RolesOfEveryReading.Concat(roles).Distinct())],
        Names = [RoleBindings.BindsPredicateName, PlatformPredicates.Is],
        BoundTypes = RoleBindings.Identifiers(tablesOfThePlace),
        Traverse =
        [
            new TraverseRule { PredicateRole = LandIntakeRoles.StudiedSite.Id },
            new TraverseRule { PredicateRole = PlatformRoles.Holding.Id, Depth = holdingDepth },
            .. standsForAHeldThing.Select(role => new TraverseRule { PredicateRole = role.Id, Direction = "incoming" }),
            .. tablesOfThePlace.Count > 0 ? [new TraverseRule { PredicateRole = LandIntakeRoles.PlaceNesting.Id, Depth = PlacesDeep }] : Array.Empty<TraverseRule>(),
            RoleBindings.FollowBindings,
            .. followedFromTheKinds.Select(role => new TraverseRule { PredicateRole = role.Id }),
        ],
        Relationships =
        [
            RoleBindings.CarryBindings,
            new RelationshipRule { Predicate = PlatformPredicates.Is },
            .. new[] { LandIntakeRoles.StudiedSite, PlatformRoles.Holding }.Concat(relationships).Distinct()
                .Select(role => new RelationshipRule { PredicateRole = role.Id }),
        ],
    };

    public bool Declares(Role role) => _bound.ContainsKey(role);

    public Guid Bound(Role role) => _bound[role];

    public IEnumerable<Guid> TargetsOf(Guid subject, Role predicate) => _targets[(subject, _bound[predicate])];

    public IEnumerable<SnapshotThing> Things(IEnumerable<Guid> identifiers) =>
        identifiers.Select(id => _things.GetValueOrDefault(id)).OfType<SnapshotThing>();

    public IEnumerable<SnapshotThing> Along(SnapshotThing subject, Role predicate) => Things(TargetsOf(subject.Id, predicate));

    // Of the kind itself and of no kind under it, whether the study holds it or has let it go.
    public IEnumerable<SnapshotThing> OfNearestKind(Role kind) => _things.Values.Where(thing => _targets[(thing.Id, Is)].Contains(_bound[kind]));

    // Of the kind itself or of any kind under it.
    public IEnumerable<SnapshotThing> HeldBy(SnapshotThing? holder, Role kind) =>
        holder is null ? [] : Along(holder, PlatformRoles.Holding).Where(thing => IsOfKind(thing.Id, kind));

    public bool IsOfKind(Guid thing, Role kind) => KindsOf(thing).Contains(_bound[kind]);

    // The nearest kinds first.
    public IReadOnlyList<Guid> KindsOf(Guid thing)
    {
        List<Guid> kinds = [];
        var waiting = new Queue<Guid>([thing]);
        while (waiting.TryDequeue(out var below))
            foreach (var above in _targets[(below, Is)].Where(above => !kinds.Contains(above)))
            {
                kinds.Add(above);
                waiting.Enqueue(above);
            }

        return kinds;
    }
}
