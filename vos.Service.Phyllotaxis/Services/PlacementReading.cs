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
    public IReadOnlyList<SnapshotThing> Reservoirs { get; }
    public IReadOnlyList<HeldEntrance> Entrances { get; }
    public IReadOnlyList<HeldElement> HomeElements { get; }
    public IReadOnlyList<HeldElement> ServiceElements { get; }
    public IReadOnlyList<HeldElement> TechnicalElements { get; }
    public IReadOnlyList<HeldElement> FoodBuildingElements { get; }
    public IReadOnlyList<HeldElement> GreenhouseElements { get; }
    public IEnumerable<HeldElement> Elements => [.. HomeElements, .. ServiceElements, .. TechnicalElements, .. FoodBuildingElements, .. GreenhouseElements];

    public static PlacementReading Of(SnapshotDocument snapshot, Guid studyId) => new(StudyReading.Of(snapshot, studyId, RolesNeeded, "the places"));

    // What the Thing itself states comes before what its kinds state.
    public Role? NearestAmong(Guid thing, Role predicate, IReadOnlyList<Role> among) =>
        Model.KindsOf(thing).Prepend(thing).SelectMany(holder => Model.TargetsOf(holder, predicate))
            .Select(target => among.FirstOrDefault(role => Model.Bound(role) == target)).FirstOrDefault(role => role is not null);

    public static SubscriptionSelector Selector(Guid studyId) => StudyReading.Selector(
        studyId, RolesNeeded, relationships: [LandIntakeRoles.OfLayerKind, .. PhyllotaxisRoles.Relationships],
        standsForAHeldThing: [PhyllotaxisRoles.PlotFor], followedFromTheKinds: [PhyllotaxisRoles.KeepsOffGroundOf], tablesOfThePlace: []);

    private IReadOnlyList<HeldElement> ElementsUnder(Role kind) =>
    [
        .. Model.HeldBy(Model.Study, kind)
            .Select(thing => new HeldElement(thing.Id, thing.Name ?? thing.Id.ToString(), Model.Things(Model.KindsOf(thing.Id)).First().Name ?? kind.Word))
            .OrderBy(element => element.Name, StringComparer.Ordinal).ThenBy(element => element.Id),
    ];
}
