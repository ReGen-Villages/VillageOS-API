using vos.Service.Ecotone.Checks;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Ecotone.Services;

public sealed record DrawnPlot(Guid Id, PlaneRectangle Ground, Guid? Element, long Homes);

// The most homes a building may hold and still count as a home are the table's own figure.
public sealed record FireFlowFigures(
    long MostHomesOfAHome, FireFlowStep SmallHome, IReadOnlyList<FireFlowStep> OtherBuildings, double ShareOfTheFlowWithSprinklers,
    double LeastFlowWithSprinklersLitresPerSecond);

// The drawn village on the plane of its site, and the tables that apply where the site lies.
public sealed class InfrastructureReading
{
    private readonly LocalFrame? _frame;

    private InfrastructureReading(SnapshotDocument snapshot, StudyReading model, StudyInputs study)
    {
        Model = model;
        var codesOfWater = model.Things(model.KindsOf(model.Study.Id).Prepend(model.Study.Id).SelectMany(thing => model.TargetsOf(thing, EcotoneRoles.KeepsOffGroundOf)))
            .Select(kind => kind.StatedNumber("gridCode")).OfType<double>().ToHashSet();
        Surface = SiteSurface.Of(model.Site, codesOfWater, study.Number("floodHazardDepthMetres"));
        var border = model.HeldBy(model.Site, LandIntakeRoles.Parcel).Select(ParcelBorder.Read).FirstOrDefault(corners => corners is not null);
        _frame = Surface?.Frame ?? (border is null ? null : LocalFrame.Around(border));
        Border = border is null ? null : new PlanePolygon([.. border.Select(_frame!.At)], []);

        IsDrawn = _frame is not null && model.Study.StatedInstant("layoutWorkedOutAt") is not null;
        if (!IsDrawn) return;

        Streets = [.. InOrder(EcotoneRoles.VillageStreet).Select(StreetOf).OfType<Street>()];
        Entrances = PointsOf(InOrder(LandIntakeRoles.VillageEntrance));
        VillageMiddle = PointsOf(InOrder(EcotoneRoles.VillageCore)).Select(point => (PlanePoint?)point).FirstOrDefault();
        ReservoirPlaces = PointsOf(InOrder(LandIntakeRoles.Reservoir).SelectMany(reservoir => model.Along(reservoir, EcotoneRoles.StandsOn)));
        WindTurbinePlaces = PointsOf(InOrder(EcotoneRoles.WindTurbinePlace));

        Homes = PlotsOf(EcotoneRoles.HomePlot);
        AllPlots = [.. EcotoneRoles.Plots.SelectMany(PlotsOf)];
        BuildingsBesideHomes =
        [
            .. PlotsOf(EcotoneRoles.ServicePlot).Where(plot => plot.Element is { } service
                && !model.IsOfKind(service, EcotoneRoles.Park) && !model.IsOfKind(service, EcotoneRoles.Playground)),
            .. PlotsOf(EcotoneRoles.MobilityHubPlot),
            .. PlotsOf(EcotoneRoles.TechnicalPlot).Where(plot => !model.IsOfKind(plot.Id, EcotoneRoles.StormWaterBasinPlot)),
            .. PlotsOf(EcotoneRoles.FoodBuildingPlot),
        ];

        var fireFlow = TableOfThePlace(snapshot, EcotoneRoles.FireFlowTable);
        FireFlow = fireFlow is null ? null : FireFlowOf(fireFlow);
        var spacing = TableOfThePlace(snapshot, EcotoneRoles.HydrantSpacingTable);
        HydrantSpacing = spacing is null ? []
            :
            [
                .. model.HeldBy(spacing, EcotoneRoles.HydrantSpacingStep).Select(step =>
                    step.StatedNumber("flowUpToLitresPerSecond") is { } flow && step.StatedWholeNumber("leastHydrants") is { } least
                    && step.StatedNumber("spacingMetres") is { } metres && step.StatedNumber("longestDistanceMetres") is { } longest
                        ? new HydrantSpacingStep(flow, (int)least, metres, longest) : (HydrantSpacingStep?)null).OfType<HydrantSpacingStep>(),
            ];
        var sizes = TableOfThePlace(snapshot, EcotoneRoles.SewerPipeSizeTable);
        SewerPipeSizes = sizes is null ? []
            :
            [
                .. model.HeldBy(sizes, EcotoneRoles.SewerPipeSize).Select(size =>
                    size.StatedNumber("diameterMillimetres") is { } diameter && size.StatedNumber("leastGradientPercent") is { } gradient
                        ? new PipeSize(diameter, gradient) : (PipeSize?)null).OfType<PipeSize>(),
            ];
        TablesRead =
        [
            .. new[] { FireFlow is null ? null : fireFlow, HydrantSpacing.Count > 0 ? spacing : null, SewerPipeSizes.Count > 0 ? sizes : null }
                .OfType<SnapshotThing>().Select(table => table.Id),
        ];
    }

    public StudyReading Model { get; }
    public SiteSurface? Surface { get; }
    public PlanePolygon? Border { get; }
    public bool IsDrawn { get; }
    public IReadOnlyList<Street> Streets { get; } = [];
    public IReadOnlyList<PlanePoint> Entrances { get; } = [];
    public PlanePoint? VillageMiddle { get; }
    public IReadOnlyList<PlanePoint> ReservoirPlaces { get; } = [];
    public IReadOnlyList<PlanePoint> WindTurbinePlaces { get; } = [];
    public IReadOnlyList<DrawnPlot> Homes { get; } = [];
    public IReadOnlyList<DrawnPlot> AllPlots { get; } = [];
    public IReadOnlyList<DrawnPlot> BuildingsBesideHomes { get; } = [];
    public FireFlowFigures? FireFlow { get; }
    public IReadOnlyList<HydrantSpacingStep> HydrantSpacing { get; } = [];
    public IReadOnlyList<PipeSize> SewerPipeSizes { get; } = [];
    public IReadOnlyList<Guid> TablesRead { get; } = [];

    public static InfrastructureReading Of(SnapshotDocument snapshot, Guid studyId, StudyInputs study) =>
        new(snapshot, StudyReading.Of(snapshot, studyId, EcotoneRoles.All, "the checks of the village"), study);

    public static SubscriptionSelector Selector(Guid studyId) =>
        StudyReading.Selector(studyId, EcotoneRoles.All, EcotoneRoles.Relationships, [], [EcotoneRoles.KeepsOffGroundOf], EcotoneRoles.Tables);

    // Whose figures the checks read: what the homes are plots for, and the parts of a village that a check depends on.
    public IReadOnlyList<Guid> ElementsRead =>
        [.. Homes.Select(plot => plot.Element).OfType<Guid>().Concat(EcotoneRoles.Elements.Select(ElementOf).OfType<Guid>()).Distinct()];

    public Guid? ElementOf(Role kind) => Model.HeldBy(Model.Study, kind).Select(element => (Guid?)element.Id).FirstOrDefault();

    public PlanePoint? PlotFor(Role kind) =>
        AllPlots.Where(plot => plot.Element is { } element && Model.IsOfKind(element, kind)).Select(plot => (PlanePoint?)plot.Ground.Middle).FirstOrDefault();

    public Position PositionOf(PlanePoint point) => _frame!.PositionOf(point);

    private IEnumerable<SnapshotThing> InOrder(Role kind) =>
        Model.HeldBy(Model.Study, kind).OrderBy(thing => thing.StatedWholeNumber("number")).ThenBy(thing => thing.Name, StringComparer.Ordinal).ThenBy(thing => thing.Id);

    private IReadOnlyList<PlanePoint> PointsOf(IEnumerable<SnapshotThing> things) => [.. things.Select(PointOf).OfType<PlanePoint>()];

    private PlanePoint? PointOf(SnapshotThing thing) =>
        thing.StatedNumber("latitude") is { } latitude && thing.StatedNumber("longitude") is { } longitude ? _frame!.At(new(latitude, longitude)) : null;

    private Street? StreetOf(SnapshotThing street) =>
        street.StatedNumber("widthMetres") is { } width && street.StatedValue("line") is { } line
        && LayerGeometry.Read(line.Value, _frame!) is { Lines: [var drawn, ..] }
            ? new(drawn.Points, width) : null;

    private IReadOnlyList<DrawnPlot> PlotsOf(Role kind) => [.. InOrder(kind).Select(PlotOf).OfType<DrawnPlot>()];

    private DrawnPlot? PlotOf(SnapshotThing plot) =>
        PointOf(plot) is { } middle && plot.StatedNumber("widthMetres") is { } width && plot.StatedNumber("depthMetres") is { } depth
        && plot.StatedNumber("bearingDegrees") is { } bearing
            ? new(
                plot.Id, new(middle, width, depth, bearing), Model.TargetsOf(plot.Id, EcotoneRoles.PlotFor).Select(element => (Guid?)element).FirstOrDefault(),
                plot.StatedWholeNumber("homes") ?? 0)
            : null;

    private SnapshotThing? TableOfThePlace(SnapshotDocument snapshot, Role kind)
    {
        if (Model.Site is not { } site) return null;
        var tables = RoleMembers.Of(snapshot, kind).OrderBy(table => table.Name, StringComparer.Ordinal).ThenBy(table => table.Id).ToList();
        return PlacesAround.NearestFirst(site.Id, place => Model.TargetsOf(place, LandIntakeRoles.PlaceNesting))
            .Select(places => tables.FirstOrDefault(table => Model.TargetsOf(table.Id, LandIntakeRoles.AppliesIn).Any(places.Contains)))
            .FirstOrDefault(table => table is not null);
    }

    // A table that leaves one of its figures out is not read, because a flow worked out without it would be too low.
    private FireFlowFigures? FireFlowOf(SnapshotThing table)
    {
        FireFlowStep? smallHome = null;
        long mostHomes = 0;
        List<FireFlowStep> others = [];
        foreach (var held in Model.HeldBy(table, EcotoneRoles.FireFlowStep))
        {
            if (held.StatedNumber("floorAreaUpToSquareMetres") is not { } area || held.StatedNumber("litresPerSecond") is not { } flow
                || held.StatedNumber("hours") is not { } hours) return null;
            if (held.StatedWholeNumber("homesUpTo") is { } homes) (smallHome, mostHomes) = (new(area, flow, hours), homes);
            else others.Add(new(area, flow, hours));
        }

        return smallHome is { } small && others.Count > 0 && table.StatedNumber("shareOfTheFlowWithSprinklers") is { } share
            && table.StatedNumber("leastFlowWithSprinklersLitresPerSecond") is { } least
                ? new(mostHomes, small, others, share, least) : null;
    }
}
