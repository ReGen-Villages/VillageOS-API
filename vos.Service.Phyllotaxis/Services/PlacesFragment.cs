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

    private const string NumberProperty = "number";

    private readonly PlacementReading _reading;
    private readonly string _studyName;
    private readonly List<object> _things = [];
    private readonly List<RelationshipEnds> _relationships = [];
    private readonly List<RelationshipEnds> _retractions = [];

    private PlacesFragment(PlacementReading reading) => (_reading, _studyName) = (reading, reading.Study.Name ?? reading.Study.Id.ToString());

    public static object Of(
        PlacementReading reading, LocalFrame? frame, FirstPlaces places, IReadOnlyList<Role> stormWaterNotLookedAt, ModelTimeReading modelNow)
    {
        var fragment = new PlacesFragment(reading);
        fragment._things.Add(new
        {
            reading.Study.Id,
            Name = fragment._studyName,
            Properties = new Dictionary<string, object> { [Stamp] = new { typeInfo = "vos.DateTime", value = modelNow.Now.UtcDateTime } },
        });

        fragment.Hold(PhyllotaxisRoles.VillageCore, "village core", frame, places.VillageCore);
        fragment.Hold(PhyllotaxisRoles.WastePlantPlace, "waste plant place", frame, places.WastePlant);
        fragment.HoldNumbered(PhyllotaxisRoles.WindTurbinePlace, "wind turbine place", frame, places.WindTurbines);
        var reservoirPlaces = fragment.HoldNumbered(PhyllotaxisRoles.ReservoirPlace, "reservoir place", frame, places.Reservoirs);
        foreach (var (reservoir, index) in reading.Reservoirs.Select((reservoir, index) => (reservoir, index)))
            fragment.RelateOnlyTo(reservoir.Id, PhyllotaxisRoles.StandsOn, index < reservoirPlaces.Count ? [reservoirPlaces[index]] : []);

        List<Role> notLookedAt = [PhyllotaxisRoles.UnstableGround, .. stormWaterNotLookedAt];
        if (!reading.SharesALayer) notLookedAt.Add(PhyllotaxisRoles.ZonesProtectedAreasAndBrooks);
        fragment.RelateOnlyTo(reading.Study.Id, PhyllotaxisRoles.FoundNoPlaceBecause, places.FoundNoPlaceBecause.Select(reading.Bound));
        fragment.RelateOnlyTo(reading.Study.Id, PhyllotaxisRoles.DidNotLookAt, notLookedAt.Select(reading.Bound));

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

        _retractions.AddRange(held.Where(thing => !used.Contains(thing.Id))
            .Select(thing => new RelationshipEnds(_reading.Study.Id, _reading.Bound(PlatformRoles.Holding), thing.Id)));
        return used;
    }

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
