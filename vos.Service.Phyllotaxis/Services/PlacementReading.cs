using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Phyllotaxis.Services;

// KindName is what the model calls the kind of home or service, such as the townhome.
public sealed record HeldElement(Guid Id, string Name, string KindName);

public sealed record HeldEntrance(Guid Id, long Number, Position At, bool HasAHub);

public sealed class PlacementReading
{
    private const string GridCodeProperty = "gridCode";
    private const string HubsProperty = "mobilityHubs";

    private static readonly IReadOnlyList<Role> RolesNeeded =
    [
        LandIntakeRoles.SiteStudy, LandIntakeRoles.StudiedSite, LandIntakeRoles.Parcel, LandIntakeRoles.SiteLayerFeature,
        LandIntakeRoles.OfLayerKind, LandIntakeRoles.Reservoir, LandIntakeRoles.VillageEntrance, PlatformRoles.Holding, .. PhyllotaxisRoles.Places,
        .. PhyllotaxisRoles.Drawn, .. PhyllotaxisRoles.Elements, .. PhyllotaxisRoles.Zones, .. PhyllotaxisRoles.BasesInEachNeighbourhood, .. PhyllotaxisRoles.StreetLayouts,
        .. PhyllotaxisRoles.PlacingOrders, .. PhyllotaxisRoles.PlacingOrdersBesideTheVillage, .. PhyllotaxisRoles.Relationships, .. PhyllotaxisRoles.Reasons,
        .. PhyllotaxisRoles.GroundNotLookedAt,
    ];

    private readonly IReadOnlyDictionary<Guid, SnapshotThing> _things;
    private readonly IReadOnlyDictionary<Role, Guid> _bound;
    private readonly ILookup<(Guid Subject, Guid Predicate), Guid> _targets;

    private PlacementReading(SnapshotDocument snapshot, Guid studyId)
    {
        _things = snapshot.Things.DistinctBy(thing => thing.Id).ToDictionary(thing => thing.Id);
        Study = _things.GetValueOrDefault(studyId)
            ?? throw new NodeFailedException($"The model holds no study {studyId}, so there are no places to work out.");

        var bound = RolesNeeded.ToDictionary(role => role, role => snapshot.Bound(role) is [var thing] ? thing.Id : (Guid?)null);
        var isPredicate = snapshot.Things.FirstOrDefault(thing => thing.Name == PlatformPredicates.Is)?.Id;
        var missing = bound.Where(role => role.Value is null).Select(role => role.Key.Word).Concat(isPredicate is null ? [PlatformPredicates.Is] : []).ToList();
        if (missing.Count > 0)
            throw new NodeFailedException($"The model declares no {string.Join(", ", missing)}, so no places can be worked out.");
        _bound = bound.ToDictionary(role => role.Key, role => role.Value!.Value);
        Is = isPredicate!.Value;

        Relationships = RelationshipEnds.HeldIn(snapshot);
        _targets = Relationships.ToLookup(edge => (edge.Subject, edge.Predicate), edge => edge.Target);

        var site = Things(Along(studyId, LandIntakeRoles.StudiedSite)).FirstOrDefault();
        Site = site;
        Border = HeldBy(site, LandIntakeRoles.Parcel).Select(ParcelBorder.Read).FirstOrDefault(border => border is not null);

        var keptOff = KindsOf(studyId).Append(studyId).SelectMany(thing => Along(thing, PhyllotaxisRoles.KeepsOffGroundOf)).ToHashSet();
        RunoffCodesKeptOff = Things(keptOff).Select(kind => kind.StatedNumber(GridCodeProperty)).OfType<double>().ToHashSet();
        var layerFeatures = HeldBy(site, LandIntakeRoles.SiteLayerFeature).ToList();
        var kindsShared = layerFeatures.SelectMany(feature => Along(feature.Id, LandIntakeRoles.OfLayerKind)).ToHashSet();
        IEnumerable<Guid> UnknownUntilShared(IEnumerable<Guid> kinds) => kinds.SelectMany(kind => Along(kind, PhyllotaxisRoles.LeavesUnknownUntilShared));
        GroundNotShared = [.. UnknownUntilShared(keptOff).Except(UnknownUntilShared(kindsShared))];
        LayerFeaturesKeptOff = [.. layerFeatures.Where(feature => Along(feature.Id, LandIntakeRoles.OfLayerKind).Any(keptOff.Contains))];

        Reservoirs = [.. HeldBy(Study, LandIntakeRoles.Reservoir).OrderBy(thing => thing.Name, StringComparer.Ordinal).ThenBy(thing => thing.Id)];
        var hubsUnlessStated = _things.GetValueOrDefault(Bound(LandIntakeRoles.VillageEntrance))?.StatedNumber(HubsProperty);
        Entrances =
        [
            .. HeldBy(Study, LandIntakeRoles.VillageEntrance)
                .Select(thing => thing.StatedWholeNumber("number") is { } number
                    && thing.StatedNumber("latitude") is { } latitude && thing.StatedNumber("longitude") is { } longitude
                    ? new HeldEntrance(thing.Id, number, new Position(latitude, longitude), (thing.StatedNumber(HubsProperty) ?? hubsUnlessStated) > 0) : null)
                .OfType<HeldEntrance>().OrderBy(entrance => entrance.Number).ThenBy(entrance => entrance.Id),
        ];
        HomeElements = ElementsUnder(PhyllotaxisRoles.HomeElement);
        ServiceElements = ElementsUnder(PhyllotaxisRoles.ServiceElement);
        TechnicalElements = ElementsUnder(PhyllotaxisRoles.TechnicalElement);
        FoodBuildingElements = ElementsUnder(PhyllotaxisRoles.FoodBuildingElement);
        GreenhouseElements = ElementsUnder(PhyllotaxisRoles.CooledGreenhouseFarmingType);
    }

    public SnapshotThing Study { get; }
    public SnapshotThing? Site { get; }
    public IReadOnlyList<Position>? Border { get; }
    public IReadOnlySet<double> RunoffCodesKeptOff { get; }
    public IReadOnlyList<Guid> GroundNotShared { get; }
    public IReadOnlyList<SnapshotThing> LayerFeaturesKeptOff { get; }
    public IReadOnlyList<SnapshotThing> Reservoirs { get; }
    public IReadOnlyList<HeldEntrance> Entrances { get; }
    public IReadOnlyList<HeldElement> HomeElements { get; }
    public IReadOnlyList<HeldElement> ServiceElements { get; }
    public IReadOnlyList<HeldElement> TechnicalElements { get; }
    public IReadOnlyList<HeldElement> FoodBuildingElements { get; }
    public IReadOnlyList<HeldElement> GreenhouseElements { get; }
    public IEnumerable<HeldElement> Elements => [.. HomeElements, .. ServiceElements, .. TechnicalElements, .. FoodBuildingElements, .. GreenhouseElements];
    public IReadOnlySet<RelationshipEnds> Relationships { get; }
    public Guid Is { get; }

    public static PlacementReading Of(SnapshotDocument snapshot, Guid studyId) => new(snapshot, studyId);

    public Guid Bound(Role role) => _bound[role];

    public IEnumerable<Guid> Along(Guid subject, Role predicate) => _targets[(subject, _bound[predicate])];

    public IEnumerable<SnapshotThing> HeldBy(SnapshotThing? holder, Role kind) =>
        holder is null ? [] : Things(Along(holder.Id, PlatformRoles.Holding)).Where(thing => _targets[(thing.Id, Is)].Contains(_bound[kind]));

    // The study's own and those a project released, which are read through the element they are still a plot for.
    public IEnumerable<SnapshotThing> OfKind(Role kind) => _things.Values.Where(thing => _targets[(thing.Id, Is)].Contains(_bound[kind]));

    public bool IsOfKind(Guid thing, Role kind) => KindsOf(thing).Contains(_bound[kind]);

    // What the Thing itself states comes before what its kinds state.
    public Role? NearestAmong(Guid thing, Role predicate, IReadOnlyList<Role> among) =>
        KindsOf(thing).Prepend(thing).SelectMany(holder => Along(holder, predicate))
            .Select(target => among.FirstOrDefault(role => _bound[role] == target)).FirstOrDefault(role => role is not null);

    // The bindings are followed after `has`, so that walk does not spread from the kinds the roles bind. What a study
    // keeps off is followed last, because it stands on the study's kind.
    public static SubscriptionSelector Selector(Guid studyId) => new()
    {
        Ids = [studyId, .. RoleBindings.Identifiers(RolesNeeded)],
        Names = [RoleBindings.BindsPredicateName, PlatformPredicates.Is],
        Traverse =
        [
            new TraverseRule { PredicateRole = LandIntakeRoles.StudiedSite.Id },
            new TraverseRule { PredicateRole = PlatformRoles.Holding.Id },
            new TraverseRule { PredicateRole = PhyllotaxisRoles.PlotFor.Id, Direction = "incoming" },
            RoleBindings.FollowBindings,
            new TraverseRule { PredicateRole = PhyllotaxisRoles.KeepsOffGroundOf.Id },
        ],
        Relationships =
        [
            RoleBindings.CarryBindings,
            new RelationshipRule { Predicate = PlatformPredicates.Is },
            .. new[] { LandIntakeRoles.StudiedSite, PlatformRoles.Holding, LandIntakeRoles.OfLayerKind }
                .Concat(PhyllotaxisRoles.Relationships).Select(role => new RelationshipRule { PredicateRole = role.Id }),
        ],
    };

    private IEnumerable<SnapshotThing> Things(IEnumerable<Guid> identifiers) =>
        identifiers.Select(id => _things.GetValueOrDefault(id)).OfType<SnapshotThing>();

    private IReadOnlyList<HeldElement> ElementsUnder(Role kind) =>
    [
        .. Things(Along(Study.Id, PlatformRoles.Holding)).Where(thing => IsOfKind(thing.Id, kind))
            .Select(thing => new HeldElement(thing.Id, thing.Name ?? thing.Id.ToString(), Things(KindsOf(thing.Id)).First().Name ?? kind.Word))
            .OrderBy(element => element.Name, StringComparer.Ordinal).ThenBy(element => element.Id),
    ];

    // The nearest kinds first.
    private IReadOnlyList<Guid> KindsOf(Guid thing)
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
