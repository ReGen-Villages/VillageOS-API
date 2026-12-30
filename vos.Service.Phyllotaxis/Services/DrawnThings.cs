using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

public sealed record VillageElement(Guid Id, string Name);

public sealed record DrawnValue(string TypeInfo, object Value);

// Found again by its kind, the element it is a plot for and its number, so a second drawing uses the same Thing.
public sealed record DrawnThing(
    Role Kind, VillageElement? PlotFor, long Number, string Words, IReadOnlyDictionary<string, DrawnValue> Values, long? StandsInBlock);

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
                new Dictionary<string, DrawnValue>(ValuesOf(home.OnTheGround, frame)) { ["homes"] = Whole(home.Homes) }, BlockOf(home.Block))),
            .. Numbered(village.Services, service => service.Wanted.Service, (service, name, number) => new DrawnThing(
                PhyllotaxisRoles.ServicePlot, name == VillageSquare ? null : elements[name], number,
                name == VillageSquare ? VillageSquare : $"{elements[name].Name} plot {number}", ValuesOf(service.OnTheGround, frame), BlockOf(service.Block))),
        ];
    }

    private static IEnumerable<DrawnThing> Numbered<T>(IEnumerable<T> plots, Func<T, string> wantedOf, Func<T, string, long, DrawnThing> drawn) =>
        plots.GroupBy(wantedOf).SelectMany(plotsOfOne => plotsOfOne.Select((plot, index) => drawn(plot, plotsOfOne.Key, index + 1)));

    private static Dictionary<string, DrawnValue> ValuesOf(DrawnBlock block, LocalFrame frame) => new()
    {
        ["boundary"] = Geometry("Polygon", new[] { Positions([.. block.Outline, block.Outline[0]], frame) }),
        ["landSquareMetres"] = Decimal(new PlaneShape([new PlanePolygon([.. block.Outline.Select(OnThePlane)], [])]).AreaSquareMetres),
        ["neighbourhoodNumber"] = Whole(block.Neighbourhood),
    };

    private static Dictionary<string, DrawnValue> ValuesOf(Street street, LocalFrame frame) => new()
    {
        ["line"] = Geometry("LineString", Positions(street.Line, frame)),
        ["widthMetres"] = Decimal(street.WidthMetres),
        ["lengthMetres"] = Decimal(street.LengthMetres),
        ["landSquareMetres"] = Decimal(street.LandSquareMetres),
    };

    private static Dictionary<string, DrawnValue> ValuesOf(GroundRectangle plot, LocalFrame frame)
    {
        var middle = frame.PositionOf(OnThePlane(plot.Middle));
        return new()
        {
            ["latitude"] = Decimal(middle.Latitude),
            ["longitude"] = Decimal(middle.Longitude),
            ["widthMetres"] = Decimal(plot.WidthMetres),
            ["depthMetres"] = Decimal(plot.DepthMetres),
            ["bearingDegrees"] = Decimal(plot.BearingDegrees),
        };
    }

    private static PlanePoint OnThePlane(Point point) => new(point.East, point.North);

    private static double[][] Positions(IReadOnlyList<Point> points, LocalFrame frame) =>
        [.. points.Select(point => frame.PositionOf(OnThePlane(point))).Select(position => new[] { position.Longitude, position.Latitude })];

    private static DrawnValue Geometry(string type, object coordinates) => new("vos.GeoJson", new { type, coordinates });

    private static DrawnValue Decimal(double value) => new("vos.Double", value);

    private static DrawnValue Whole(long value) => new("vos.LongInteger", value);
}
