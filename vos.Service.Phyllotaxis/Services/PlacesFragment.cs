using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

public static class PlacesFragment
{
    public const string Stamp = "placesWorkedOutAt";
    public const string LayoutStamp = "layoutWorkedOutAt";
    public const string OverlappingPlots = "overlappingPlots";
    public const string VillageSquareMetres = "drawnVillageSquareMetres";

    private const string WindTurbinesThatFit = "windTurbinePlacesThatFit";

    public static object Of(
        PlacementReading reading, LocalFrame? frame, FirstPlaces places, VillageDrawing drawing, IReadOnlyList<Role> notLookedAt,
        ModelTimeReading modelNow)
    {
        var (model, now) = (reading.Model, modelNow.Now.UtcDateTime);
        var fragment = new StudyFragment(model);
        fragment.State(Stamp, WrittenValue.Instant(now));
        fragment.State(WindTurbinesThatFit, WrittenValue.Whole(places.WindTurbinesThatFit));
        // Without a village the time is taken back, so the checks of the drawn village are open again.
        fragment.State(LayoutStamp, WrittenValue.Instant(drawing.Layout is null ? null : now));
        fragment.State(OverlappingPlots, WrittenValue.Whole(drawing.Layout?.OverlappingPlots));
        fragment.State(VillageSquareMetres, WrittenValue.Decimal(drawing.Layout?.LandSquareMetres));

        fragment.HoldOnly(
            [PhyllotaxisRoles.VillageCore],
            places.VillageCore is { } core ? [new(PhyllotaxisRoles.VillageCore, null, "village core", ValuesOf(core, frame!))] : []);
        HoldPlaces(PhyllotaxisRoles.WindTurbinePlace, "wind turbine place", places.WindTurbines);
        var reservoirPlaces = HoldPlaces(PhyllotaxisRoles.ReservoirPlace, "reservoir place", places.Reservoirs);
        foreach (var (reservoir, index) in reading.Reservoirs.Select((reservoir, index) => (reservoir, index)))
            fragment.RelateOnlyTo(reservoir.Id, PhyllotaxisRoles.StandsOn, index < reservoirPlaces.Count ? [reservoirPlaces[index]] : []);

        HoldDrawn(fragment, drawing.Layout?.Things ?? []);

        fragment.RelateOnlyTo(
            model.Study.Id, PhyllotaxisRoles.FoundNoPlaceBecause, places.FoundNoPlaceBecause.Concat(drawing.FoundNoPlaceBecause).Select(model.Bound));
        fragment.RelateOnlyTo(
            model.Study.Id, PhyllotaxisRoles.FoundNoPlotFor, drawing.FoundNoPlotFor.Select(plot => plot.PlotFor?.Id ?? model.Bound(plot.Kind)));
        fragment.RelateOnlyTo(
            model.Study.Id, PhyllotaxisRoles.DidNotLookAt,
            [model.Bound(PhyllotaxisRoles.UnstableGround), .. notLookedAt.Select(model.Bound), .. reading.GroundNotShared]);
        return fragment.Written("places worked out");

        IReadOnlyList<Guid> HoldPlaces(Role kind, string words, IReadOnlyList<PlaceOnTheGround> ofTheKind) => fragment.HoldOnly(
            [kind], [.. ofTheKind.Select((place, index) => new NumberedThing(kind, index + 1, $"{words} {index + 1}", ValuesOf(place, frame!)))]);
    }

    private static void HoldDrawn(StudyFragment fragment, IReadOnlyList<DrawnThing> drawn)
    {
        var identifiers = fragment.HoldOnly(
            PhyllotaxisRoles.Drawn,
            [.. drawn.Select(thing => new NumberedThing(thing.Kind, thing.Number, thing.Words, thing.Values, (PhyllotaxisRoles.PlotFor, thing.PlotFor?.Id)))]);
        var blocks = drawn.Zip(identifiers).Where(thing => thing.First.Kind == PhyllotaxisRoles.VillageBlock)
            .ToDictionary(block => block.First.Number, block => block.Second);
        foreach (var (thing, identifier) in drawn.Zip(identifiers))
        {
            fragment.RelateOnlyTo(identifier, PhyllotaxisRoles.StandsIn, thing.StandsInBlock is { } block ? [blocks[block]] : []);
            fragment.RelateOnlyTo(identifier, PhyllotaxisRoles.BesideEntrance, thing.BesideEntrance is { } entrance ? [entrance] : []);
        }
    }

    private static Dictionary<string, WrittenValue> ValuesOf(PlaceOnTheGround place, LocalFrame frame)
    {
        var position = frame.PositionOf(new PlanePoint(place.Centre.East, place.Centre.North));
        return new()
        {
            ["latitude"] = WrittenValue.Decimal(position.Latitude),
            ["longitude"] = WrittenValue.Decimal(position.Longitude),
            ["heightMetres"] = WrittenValue.Decimal(place.HeightMetres),
            ["slopePercent"] = WrittenValue.Decimal(place.SlopePercent),
        };
    }
}
