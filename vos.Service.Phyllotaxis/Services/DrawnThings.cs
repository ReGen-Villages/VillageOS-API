using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

public sealed record VillageElement(Guid Id, string Name);

// Found again by its kind, the element it is a plot for and its number, so a second drawing uses the same Thing.
public sealed record DrawnThing(
    Role Kind, VillageElement? PlotFor, long Number, string Words, IReadOnlyDictionary<string, WrittenValue> Values, long? StandsInBlock)
{
    public Guid? BesideEntrance { get; init; }
}

public static class DrawnThings
{
    // The one plot that belongs to no element, because the study counts no land for it among the services.
    public const string VillageSquare = "village square";

    // The elements are found by the kind of home or the service that the village was asked for.
    public static IReadOnlyList<DrawnThing> Of(DrawnVillage village, LocalFrame frame, IReadOnlyDictionary<string, VillageElement> elements)
    {
        var numberOfBlock = village.Blocks.Select((block, index) => (block.Slot, Number: index + 1L)).ToDictionary(block => block.Slot, block => block.Number);
        long? BlockOf(BlockSlot slot) => numberOfBlock.TryGetValue(slot, out var number) ? number : null;

        return
        [
            .. village.Blocks.Select((block, index) => new DrawnThing(PhyllotaxisRoles.VillageBlock, null, index + 1, $"block {index + 1}", ValuesOf(block, frame), null)),
            .. village.Streets.Select((street, index) => new DrawnThing(PhyllotaxisRoles.VillageStreet, null, index + 1, $"street {index + 1}", ValuesOf(street, frame), null)),
            .. Numbered(village.Homes, home => home.Wanted.Kind, (home, kind, number) => new DrawnThing(
                PhyllotaxisRoles.HomePlot, elements[kind], number, $"{elements[kind].Name} plot {number}",
                new Dictionary<string, WrittenValue>(ValuesOf(home.OnTheGround, frame)) { ["homes"] = WrittenValue.Whole(home.Homes) }, BlockOf(home.Block))),
            .. Numbered(village.Services, service => service.Wanted.Service, (service, name, number) => new DrawnThing(
                PhyllotaxisRoles.ServicePlot, name == VillageSquare ? null : elements[name], number,
                name == VillageSquare ? VillageSquare : $"{elements[name].Name} plot {number}", ValuesOf(service.OnTheGround, frame), BlockOf(service.Block))),
        ];
    }

    public static IReadOnlyList<DrawnThing> RoundTheVillage(DrawnFacilities drawn, LocalFrame frame, FacilityRequest request, Point villageCore)
    {
        IEnumerable<DrawnThing> PlotsOf<T>(IEnumerable<T> plots, Func<T, string> facilityOf, Func<T, GroundRectangle> onTheGroundOf) =>
            Numbered(plots, facilityOf, (plot, facility, number) => new DrawnThing(
                request.Plots[facility].Kind, request.Plots[facility].PlotFor, number, $"{request.Plots[facility].Words} {number}", ValuesOf(onTheGroundOf(plot), frame), null));

        return
        [
            .. drawn.Hubs.Placed.Select(hub => HubThing(hub, request.Entrances[(int)hub.Entrance])),
            .. PlotsOf(drawn.Technical.Placed, plot => plot.Wanted.Facility, plot => plot.OnTheGround),
            .. PlotsOf(drawn.FoodBuildings.Placed, building => building.Wanted.Building, building => building.OnTheGround),
            .. PlotsOf(drawn.Greenhouses.Placed, bay => bay.Kind, bay => bay.OnTheGround),
        ];

        DrawnThing HubThing(MobilityHub hub, HeldEntrance entrance) => new(
            PhyllotaxisRoles.MobilityHubPlot, null, entrance.Number, $"mobility hub {entrance.Number}",
            new Dictionary<string, WrittenValue>(ValuesOf(hub.OnTheGround, frame))
            {
                ["parkingLevels"] = WrittenValue.Whole(request.EachHub!.ParkingLevels),
                ["parkingFloorSquareMetres"] = WrittenValue.Decimal(request.EachHub.ParkingFloorSquareMetres),
                ["distanceFromTheVillageCoreMetres"] = WrittenValue.Decimal(hub.OnTheGround.Middle.DistanceTo(villageCore)),
            },
            null) { BesideEntrance = entrance.Id };
    }

    private static IEnumerable<DrawnThing> Numbered<T>(IEnumerable<T> plots, Func<T, string> wantedOf, Func<T, string, long, DrawnThing> drawn) =>
        plots.GroupBy(wantedOf).SelectMany(plotsOfOne => plotsOfOne.Select((plot, index) => drawn(plot, plotsOfOne.Key, index + 1)));

    private static Dictionary<string, WrittenValue> ValuesOf(DrawnBlock block, LocalFrame frame) => new()
    {
        ["boundary"] = WrittenValue.Shape("Polygon", new[] { Positions([.. block.Outline, block.Outline[0]], frame) }),
        ["landSquareMetres"] = WrittenValue.Decimal(new PlaneShape([new PlanePolygon([.. block.Outline.Select(OnThePlane)], [])]).AreaSquareMetres),
        ["neighbourhoodNumber"] = WrittenValue.Whole(block.Neighbourhood),
    };

    private static Dictionary<string, WrittenValue> ValuesOf(Street street, LocalFrame frame) => new()
    {
        ["line"] = WrittenValue.Shape("LineString", Positions(street.Line, frame)),
        ["widthMetres"] = WrittenValue.Decimal(street.WidthMetres),
        ["lengthMetres"] = WrittenValue.Decimal(street.LengthMetres),
        ["landSquareMetres"] = WrittenValue.Decimal(street.LandSquareMetres),
    };

    private static Dictionary<string, WrittenValue> ValuesOf(GroundRectangle plot, LocalFrame frame)
    {
        var middle = frame.PositionOf(OnThePlane(plot.Middle));
        return new()
        {
            ["latitude"] = WrittenValue.Decimal(middle.Latitude),
            ["longitude"] = WrittenValue.Decimal(middle.Longitude),
            ["widthMetres"] = WrittenValue.Decimal(plot.WidthMetres),
            ["depthMetres"] = WrittenValue.Decimal(plot.DepthMetres),
            ["bearingDegrees"] = WrittenValue.Decimal(plot.BearingDegrees),
        };
    }

    private static PlanePoint OnThePlane(Point point) => new(point.East, point.North);

    private static double[][] Positions(IReadOnlyList<Point> points, LocalFrame frame) =>
        [.. points.Select(point => frame.PositionOf(OnThePlane(point))).Select(position => new[] { position.Longitude, position.Latitude })];
}
