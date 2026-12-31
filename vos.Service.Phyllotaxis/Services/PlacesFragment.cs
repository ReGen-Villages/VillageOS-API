using System.Text.Json;
using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.StableIdentifiers;

namespace vos.Service.Phyllotaxis.Services;

// Everything one run writes, in one request: only what differs from what the model holds, and always the time.
public sealed class PlacesFragment
{
    public const string Stamp = "placesWorkedOutAt";
    public const string LayoutStamp = "layoutWorkedOutAt";
    public const string OverlappingPlots = "overlappingPlots";
    public const string VillageSquareMetres = "drawnVillageSquareMetres";

    private const string WindTurbinesThatFit = "windTurbinePlacesThatFit";
    private const string NumberProperty = "number";

    private readonly PlacementReading _reading;
    private readonly string _studyName;
    private readonly List<object> _things = [];
    private readonly List<RelationshipEnds> _relationships = [];
    private readonly List<RelationshipEnds> _retractions = [];

    private PlacesFragment(PlacementReading reading) => (_reading, _studyName) = (reading, reading.Study.Name ?? reading.Study.Id.ToString());

    public static object Of(
        PlacementReading reading, LocalFrame? frame, FirstPlaces places, VillageDrawing drawing, IReadOnlyList<Role> notLookedAt,
        ModelTimeReading modelNow)
    {
        var fragment = new PlacesFragment(reading);
        fragment._things.Add(new
        {
            reading.Study.Id,
            Name = fragment._studyName,
            Properties = fragment.StudyProperties(places, drawing.Layout, modelNow.Now.UtcDateTime),
        });

        fragment.Hold(PhyllotaxisRoles.VillageCore, "village core", frame, places.VillageCore);
        fragment.Hold(PhyllotaxisRoles.WastePlantPlace, "waste plant place", frame, places.WastePlant);
        fragment.HoldNumbered(PhyllotaxisRoles.WindTurbinePlace, "wind turbine place", frame, places.WindTurbines);
        var reservoirPlaces = fragment.HoldNumbered(PhyllotaxisRoles.ReservoirPlace, "reservoir place", frame, places.Reservoirs);
        foreach (var (reservoir, index) in reading.Reservoirs.Select((reservoir, index) => (reservoir, index)))
            fragment.RelateOnlyTo(reservoir.Id, PhyllotaxisRoles.StandsOn, index < reservoirPlaces.Count ? [reservoirPlaces[index]] : []);

        fragment.HoldDrawn(drawing.Layout?.Things ?? []);

        fragment.RelateOnlyTo(
            reading.Study.Id, PhyllotaxisRoles.FoundNoPlaceBecause, places.FoundNoPlaceBecause.Concat(drawing.FoundNoPlaceBecause).Select(reading.Bound));
        fragment.RelateOnlyTo(
            reading.Study.Id, PhyllotaxisRoles.FoundNoPlotFor, drawing.FoundNoPlotFor.Select(plot => plot.PlotFor?.Id ?? reading.Bound(plot.Kind)));
        fragment.RelateOnlyTo(
            reading.Study.Id, PhyllotaxisRoles.DidNotLookAt,
            [reading.Bound(PhyllotaxisRoles.UnstableGround), .. notLookedAt.Select(reading.Bound), .. reading.GroundNotShared]);

        return new
        {
            Name = $"{fragment._studyName} places worked out",
            Things = fragment._things,
            Relationships = fragment._relationships,
            Retractions = fragment._retractions,
        };
    }

    private void Hold(Role kind, string words, LocalFrame? frame, PlaceOnTheGround? place) =>
        HoldAll(kind, frame, place is null ? [] : [(null, words, place)]);

    private IReadOnlyList<Guid> HoldNumbered(Role kind, string words, LocalFrame? frame, IReadOnlyList<PlaceOnTheGround> places) =>
        HoldAll(kind, frame, [.. places.Select((place, index) => ((long?)(index + 1), $"{words} {index + 1}", place))]);

    private IReadOnlyList<Guid> HoldAll(Role kind, LocalFrame? frame, IReadOnlyList<(long? Number, string Words, PlaceOnTheGround Place)> places)
    {
        var held = _reading.HeldBy(_reading.Study, kind).ToList();
        List<Guid> used = [];
        foreach (var (number, words, place) in places)
        {
            var derived = StableIdentifier.DeriveVersion5(_reading.Study.Id, number is null ? kind.Word : $"{kind.Word}:{number}");
            // Not by the derived identifier alone, because a promotion gives every Thing it copies a new one.
            var already = held.Where(thing => thing.StatedWholeNumber(NumberProperty) == number)
                .OrderByDescending(thing => thing.Id == derived).ThenBy(thing => thing.Id).FirstOrDefault();
            var identifier = already?.Id ?? derived;
            used.Add(identifier);

            var changed = PropertiesOf(number, frame!.PositionOf(new PlanePoint(place.Centre.East, place.Centre.North)), place)
                .Where(property => already?.StatedNumber(property.Name) != property.Value)
                .ToDictionary(
                    property => property.Name,
                    property => property.Name == NumberProperty
                        ? (object)new { typeInfo = "vos.LongInteger", value = number }
                        : new { typeInfo = "vos.Double", value = property.Value });
            if (changed.Count > 0) _things.Add(new { Id = identifier, Name = already?.Name ?? $"{_studyName} {words}", Properties = changed });
            Relate(new RelationshipEnds(identifier, _reading.Is, _reading.Bound(kind)));
            Relate(new RelationshipEnds(_reading.Study.Id, _reading.Bound(PlatformRoles.Holding), identifier));
        }

        LetGo(held, used);
        return used;
    }

    // Without a village the time is taken back, so the checks of the drawn village are open again.
    private Dictionary<string, object> StudyProperties(FirstPlaces places, DrawnLayout? layout, DateTime now)
    {
        var properties = new Dictionary<string, object> { [Stamp] = new { typeInfo = "vos.DateTime", value = now } };
        if (_reading.Study.StatedWholeNumber(WindTurbinesThatFit) != places.WindTurbinesThatFit)
            properties[WindTurbinesThatFit] = new { typeInfo = "vos.LongInteger", value = places.WindTurbinesThatFit };
        if (layout is not null)
        {
            properties[LayoutStamp] = new { typeInfo = "vos.DateTime", value = now };
            if (_reading.Study.StatedWholeNumber(OverlappingPlots) != layout.OverlappingPlots)
                properties[OverlappingPlots] = new { typeInfo = "vos.LongInteger", value = layout.OverlappingPlots };
            if (_reading.Study.StatedNumber(VillageSquareMetres) != layout.LandSquareMetres)
                properties[VillageSquareMetres] = new { typeInfo = "vos.Double", value = layout.LandSquareMetres };
        }
        else if (_reading.Study.StatedValue(LayoutStamp) is { Value.ValueKind: not JsonValueKind.Null })
        {
            properties[LayoutStamp] = new { typeInfo = "vos.DateTime", value = (DateTime?)null };
            properties[OverlappingPlots] = new { typeInfo = "vos.LongInteger", value = (long?)null };
            properties[VillageSquareMetres] = new { typeInfo = "vos.Double", value = (double?)null };
        }

        return properties;
    }

    private void HoldDrawn(IReadOnlyList<DrawnThing> drawn)
    {
        var heldByTheStudy = _reading.Along(_reading.Study.Id, PlatformRoles.Holding).ToHashSet();
        var found = PhyllotaxisRoles.Drawn.SelectMany(kind => _reading.OfKind(kind).Select(thing => (Kind: kind, Thing: thing)))
            .ToLookup(held => (held.Kind, PlotFor: ElementOf(held.Thing.Id), Number: held.Thing.StatedWholeNumber(NumberProperty)), held => held.Thing);

        List<(DrawnThing Drawn, Guid Id)> written = [];
        foreach (var thing in drawn)
        {
            var element = thing.PlotFor?.Id;
            var derived = StableIdentifier.DeriveVersion5(
                _reading.Study.Id, element is null ? $"{thing.Kind.Word}:{thing.Number}" : $"{thing.Kind.Word}:{element}:{thing.Number}");
            var already = found[(thing.Kind, element, thing.Number)]
                .OrderByDescending(held => heldByTheStudy.Contains(held.Id)).ThenByDescending(held => held.Id == derived).ThenBy(held => held.Id).FirstOrDefault();
            var identifier = already?.Id ?? derived;
            written.Add((thing, identifier));

            var changed = thing.Values.Append(new(NumberProperty, new DrawnValue("vos.LongInteger", thing.Number)))
                .Where(value => !Holds(already, value.Key, value.Value.Value))
                .ToDictionary(value => value.Key, value => (object)new { typeInfo = value.Value.TypeInfo, value = value.Value.Value });
            if (changed.Count > 0) _things.Add(new { Id = identifier, Name = already?.Name ?? $"{_studyName} {thing.Words}", Properties = changed });
            Relate(new RelationshipEnds(identifier, _reading.Is, _reading.Bound(thing.Kind)));
            Relate(new RelationshipEnds(_reading.Study.Id, _reading.Bound(PlatformRoles.Holding), identifier));
            if (element is { } plotFor) Relate(new RelationshipEnds(identifier, _reading.Bound(PhyllotaxisRoles.PlotFor), plotFor));
        }

        var blocks = written.Where(thing => thing.Drawn.Kind == PhyllotaxisRoles.VillageBlock).ToDictionary(block => block.Drawn.Number, block => block.Id);
        foreach (var (thing, identifier) in written)
        {
            RelateOnlyTo(identifier, PhyllotaxisRoles.StandsIn, thing.StandsInBlock is { } block ? [blocks[block]] : []);
            RelateOnlyTo(identifier, PhyllotaxisRoles.BesideEntrance, thing.BesideEntrance is { } entrance ? [entrance] : []);
        }

        // A plot let go keeps its element, because that is how a project finds it again.
        LetGo(PhyllotaxisRoles.Drawn.SelectMany(kind => _reading.HeldBy(_reading.Study, kind)), written.Select(thing => thing.Id));
    }

    private Guid? ElementOf(Guid plot) => _reading.Along(plot, PhyllotaxisRoles.PlotFor).Select(element => (Guid?)element).FirstOrDefault();

    private static bool Holds(SnapshotThing? thing, string property, object value)
    {
        if (thing?.StatedValue(property) is not { } stated) return false;
        // The model may answer a shape as text.
        var held = stated.Value is { ValueKind: JsonValueKind.String } text ? JsonDocument.Parse(text.GetString()!).RootElement : stated.Value;
        return JsonElement.DeepEquals(held, JsonSerializer.SerializeToElement(value));
    }

    private void LetGo(IEnumerable<SnapshotThing> held, IEnumerable<Guid> used) =>
        _retractions.AddRange(held.ExceptBy(used, thing => thing.Id)
            .Select(thing => new RelationshipEnds(_reading.Study.Id, _reading.Bound(PlatformRoles.Holding), thing.Id)));

    private static IEnumerable<(string Name, double Value)> PropertiesOf(long? number, Position position, PlaceOnTheGround place)
    {
        if (number is { } counted) yield return (NumberProperty, counted);
        yield return ("latitude", position.Latitude);
        yield return ("longitude", position.Longitude);
        yield return ("heightMetres", place.HeightMetres);
        yield return ("slopePercent", place.SlopePercent);
    }

    private void RelateOnlyTo(Guid subject, Role predicate, IEnumerable<Guid> targets)
    {
        var wanted = targets.ToHashSet();
        foreach (var target in wanted) Relate(new RelationshipEnds(subject, _reading.Bound(predicate), target));
        _retractions.AddRange(_reading.Along(subject, predicate).Where(target => !wanted.Contains(target))
            .Select(target => new RelationshipEnds(subject, _reading.Bound(predicate), target)));
    }

    private void Relate(RelationshipEnds edge)
    {
        if (!_reading.Relationships.Contains(edge)) _relationships.Add(edge);
    }
}
