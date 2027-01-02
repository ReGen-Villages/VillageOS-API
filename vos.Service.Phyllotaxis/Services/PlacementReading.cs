using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Phyllotaxis.Services;

// KindName is what the model calls the kind of home or service, such as the townhome.
public sealed record HeldElement(Guid Id, string Name, string KindName);

public sealed record HeldEntrance(Guid Id, long Number, Position At, bool HasAHub);

// A distance that the zone holds no limit for is 0.
public sealed record HeldZone(SnapshotThing Feature, IReadOnlySet<LandUse> UsesNotAllowed, double LeastToTheBorderMetres, double LeastToAStreetMetres);

public sealed class PlacementReading
{
    private const string GridCodeProperty = "gridCode";
    private const string HubsProperty = "mobilityHubs";
    private const string LimitFigureProperty = "limitFigure";

    // The study's site holds its zones, and each zone holds its limits.
    private const int HoldingDepth = 2;

    private static readonly IReadOnlyList<Role> RelationshipsOfAZone = [LandIntakeRoles.DoesNotAllow, LandIntakeRoles.Limits];

    public static readonly IReadOnlyList<Role> RolesOfZones =
    [
        LandIntakeRoles.PlanningZone, LandIntakeRoles.ZoneLimit, .. RelationshipsOfAZone, .. PhyllotaxisRoles.UsesOfTheLand.Keys,
        PhyllotaxisRoles.LeastDistanceToTheBorder, PhyllotaxisRoles.LeastDistanceToAStreet, PhyllotaxisRoles.ZoneLeavesNoRoom,
    ];

    private static readonly IReadOnlyList<Role> RolesNeeded =
    [
        LandIntakeRoles.Parcel, LandIntakeRoles.SiteLayerFeature, LandIntakeRoles.OfLayerKind, LandIntakeRoles.Reservoir, LandIntakeRoles.VillageEntrance,
        .. PhyllotaxisRoles.Places, .. PhyllotaxisRoles.Drawn, .. PhyllotaxisRoles.Elements, .. PhyllotaxisRoles.Zones,
        .. PhyllotaxisRoles.BasesInEachNeighbourhood, .. PhyllotaxisRoles.StreetLayouts, .. PhyllotaxisRoles.PlacingOrders,
        .. PhyllotaxisRoles.PlacingOrdersBesideTheVillage, .. PhyllotaxisRoles.Relationships, .. PhyllotaxisRoles.Reasons, .. PhyllotaxisRoles.GroundNotLookedAt,
    ];

    private PlacementReading(StudyReading model)
    {
        Model = model;
        Border = model.HeldBy(model.Site, LandIntakeRoles.Parcel).Select(ParcelBorder.Read).FirstOrDefault(border => border is not null);

        var keptOff = model.KindsOf(model.Study.Id).Append(model.Study.Id).SelectMany(thing => model.TargetsOf(thing, PhyllotaxisRoles.KeepsOffGroundOf)).ToHashSet();
        RunoffCodesKeptOff = model.Things(keptOff).Select(kind => kind.StatedNumber(GridCodeProperty)).OfType<double>().ToHashSet();
        var layerFeatures = model.HeldBy(model.Site, LandIntakeRoles.SiteLayerFeature).ToList();
        var kindsShared = layerFeatures.SelectMany(feature => model.TargetsOf(feature.Id, LandIntakeRoles.OfLayerKind)).ToHashSet();
        IEnumerable<Guid> UnknownUntilShared(IEnumerable<Guid> kinds) => kinds.SelectMany(kind => model.TargetsOf(kind, PhyllotaxisRoles.LeavesUnknownUntilShared));
        GroundNotShared = [.. UnknownUntilShared(keptOff).Except(UnknownUntilShared(kindsShared))];
        LayerFeaturesKeptOff = [.. layerFeatures.Where(feature => model.TargetsOf(feature.Id, LandIntakeRoles.OfLayerKind).Any(keptOff.Contains))];
        Zones = model.Declares(LandIntakeRoles.PlanningZone)
            ? [.. layerFeatures.Where(feature => model.TargetsOf(feature.Id, LandIntakeRoles.OfLayerKind).Contains(model.Bound(LandIntakeRoles.PlanningZone))).Select(ZoneOf)]
            : [];

        Reservoirs = [.. model.HeldBy(model.Study, LandIntakeRoles.Reservoir).OrderBy(thing => thing.Name, StringComparer.Ordinal).ThenBy(thing => thing.Id)];
        var hubsUnlessStated = model.Things([model.Bound(LandIntakeRoles.VillageEntrance)]).FirstOrDefault()?.StatedNumber(HubsProperty);
        Entrances =
        [
            .. model.HeldBy(model.Study, LandIntakeRoles.VillageEntrance)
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

    public StudyReading Model { get; }
    public IReadOnlyList<Position>? Border { get; }
    public IReadOnlySet<double> RunoffCodesKeptOff { get; }
    public IReadOnlyList<Guid> GroundNotShared { get; }
    public IReadOnlyList<SnapshotThing> LayerFeaturesKeptOff { get; }
    public IReadOnlyList<HeldZone> Zones { get; }
    public IReadOnlyList<SnapshotThing> Reservoirs { get; }
    public IReadOnlyList<HeldEntrance> Entrances { get; }
    public IReadOnlyList<HeldElement> HomeElements { get; }
    public IReadOnlyList<HeldElement> ServiceElements { get; }
    public IReadOnlyList<HeldElement> TechnicalElements { get; }
    public IReadOnlyList<HeldElement> FoodBuildingElements { get; }
    public IReadOnlyList<HeldElement> GreenhouseElements { get; }
    public IEnumerable<HeldElement> Elements => [.. HomeElements, .. ServiceElements, .. TechnicalElements, .. FoodBuildingElements, .. GreenhouseElements];

    public static PlacementReading Of(SnapshotDocument snapshot, Guid studyId) => new(StudyReading.Of(snapshot, studyId, RolesNeeded, "the places", RolesOfZones));

    // What the Thing itself states comes before what its kinds state.
    public Role? NearestAmong(Guid thing, Role predicate, IReadOnlyList<Role> among) =>
        Model.KindsOf(thing).Prepend(thing).SelectMany(holder => Model.TargetsOf(holder, predicate))
            .Select(target => among.FirstOrDefault(role => Model.Bound(role) == target)).FirstOrDefault(role => role is not null);

    public static SubscriptionSelector Selector(Guid studyId) => StudyReading.Selector(
        studyId, [.. RolesNeeded, .. RolesOfZones], relationships: [LandIntakeRoles.OfLayerKind, .. RelationshipsOfAZone, .. PhyllotaxisRoles.Relationships],
        standsForAHeldThing: [PhyllotaxisRoles.PlotFor], followedFromTheKinds: [PhyllotaxisRoles.KeepsOffGroundOf], tablesOfThePlace: [],
        holdingDepth: HoldingDepth);

    private HeldZone ZoneOf(SnapshotThing feature)
    {
        var notAllowed = Model.TargetsOf(feature.Id, LandIntakeRoles.DoesNotAllow).ToHashSet();
        var limits = Model.HeldBy(feature, LandIntakeRoles.ZoneLimit).ToList();
        double Least(Role distance) =>
            limits.Where(limit => Model.TargetsOf(limit.Id, LandIntakeRoles.Limits).Contains(Model.Bound(distance)))
                .Select(limit => limit.StatedNumber(LimitFigureProperty)).OfType<double>().DefaultIfEmpty(0).Max();

        return new HeldZone(
            feature, PhyllotaxisRoles.UsesOfTheLand.Where(use => notAllowed.Contains(Model.Bound(use.Key))).Select(use => use.Value).ToHashSet(),
            Least(PhyllotaxisRoles.LeastDistanceToTheBorder), Least(PhyllotaxisRoles.LeastDistanceToAStreet));
    }

    private IReadOnlyList<HeldElement> ElementsUnder(Role kind) =>
    [
        .. Model.HeldBy(Model.Study, kind)
            .Select(thing => new HeldElement(thing.Id, thing.Name ?? thing.Id.ToString(), Model.Things(Model.KindsOf(thing.Id)).First().Name ?? kind.Word))
            .OrderBy(element => element.Name, StringComparer.Ordinal).ThenBy(element => element.Id),
    ];
}
