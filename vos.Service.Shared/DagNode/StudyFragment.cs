using System.Globalization;
using System.Text.Json;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.StableIdentifiers;

namespace vos.Service.Shared.DagNode;

public sealed record WrittenValue(string TypeInfo, object? Value)
{
    public const string ShapeType = "vos.GeoJson";

    public static WrittenValue Decimal(double? value) => new("vos.Double", value);

    public static WrittenValue Whole(long? value) => new("vos.LongInteger", value);

    public static WrittenValue Mark(bool? value) => new("vos.Boolean", value);

    public static WrittenValue Instant(DateTime? value) => new("vos.DateTime", value);

    public static WrittenValue Shape(string type, object coordinates) => new(ShapeType, new { type, coordinates });

    public static WrittenValue NoShape { get; } = new(ShapeType, null);

    public object Written() => new { typeInfo = TypeInfo, value = Value };
}

// Found again by its kind, what it stands for along the predicate, and its number, which the only one of its kind does without.
public sealed record NumberedThing(
    Role Kind, long? Number, string Words, IReadOnlyDictionary<string, WrittenValue> Values, (Role Predicate, Guid? Target)? StandsFor = null);

// Everything one run of a study step writes, in one request: only what differs from what the model holds.
public sealed class StudyFragment(StudyReading reading)
{
    private const string NumberProperty = "number";

    private readonly string _studyName = reading.Study.Name ?? reading.Study.Id.ToString();
    private readonly IReadOnlySet<Guid> _held = reading.TargetsOf(reading.Study.Id, PlatformRoles.Holding).ToHashSet();
    private readonly Dictionary<string, object> _ofTheStudy = [];
    private readonly List<object> _things = [];
    private readonly List<RelationshipEnds> _relationships = [];
    private readonly List<RelationshipEnds> _retractions = [];

    // Null takes the value back, and is not written where the study states none.
    public void State(string property, WrittenValue value)
    {
        if (!Holds(reading.Study, property, value)) _ofTheStudy[property] = value.Written();
    }

    // The study holds these and no others of the kinds. The identifiers come back in the order of the Things. What a Thing let go
    // stands for stays, because that is how it is found again.
    public IReadOnlyList<Guid> HoldOnly(IReadOnlyList<Role> kinds, IReadOnlyList<NumberedThing> things)
    {
        var known = kinds.SelectMany(kind => reading.OfNearestKind(kind).Select(thing => (Kind: kind, Thing: thing))).ToList();
        var found = known.ToLookup(one => (one.Kind, one.Thing.StatedWholeNumber(NumberProperty)), one => one.Thing);

        var identifiers = things.Select(thing => Hold(thing, found[(thing.Kind, thing.Number)])).ToList();
        _retractions.AddRange(known.Select(one => one.Thing.Id).Where(_held.Contains).Except(identifiers).Select(HeldByTheStudy));
        return identifiers;
    }

    public void RelateOnlyTo(Guid subject, Role predicate, IEnumerable<Guid> targets)
    {
        var wanted = targets.ToHashSet();
        foreach (var target in wanted) Relate(new(subject, reading.Bound(predicate), target));
        _retractions.AddRange(reading.TargetsOf(subject, predicate).Except(wanted).Select(target => new RelationshipEnds(subject, reading.Bound(predicate), target)));
    }

    public object Written(string words)
    {
        List<object> things = _ofTheStudy.Count > 0 ? [new { reading.Study.Id, Name = _studyName, Properties = _ofTheStudy }, .. _things] : _things;
        return new { Name = $"{_studyName} {words}", Things = things, Relationships = _relationships, Retractions = _retractions };
    }

    private Guid Hold(NumberedThing thing, IEnumerable<SnapshotThing> sameNumber)
    {
        var target = thing.StandsFor?.Target;
        var derived = StableIdentifier.DeriveVersion5(
            reading.Study.Id, string.Join(':', new[] { thing.Kind.Word, target?.ToString(), thing.Number?.ToString(CultureInfo.InvariantCulture) }.OfType<string>()));
        // Not by the derived identifier alone, because a promotion gives every Thing it copies a new one.
        var already = sameNumber.Where(known => thing.StandsFor is not { } standsFor || TargetOf(known, standsFor.Predicate) == target)
            .OrderByDescending(known => _held.Contains(known.Id)).ThenByDescending(known => known.Id == derived).ThenBy(known => known.Id).FirstOrDefault();
        var identifier = already?.Id ?? derived;

        var changed = thing.Values.Append(new(NumberProperty, WrittenValue.Whole(thing.Number)))
            .Where(value => !Holds(already, value.Key, value.Value)).ToDictionary(value => value.Key, value => value.Value.Written());
        if (changed.Count > 0) _things.Add(new { Id = identifier, Name = already?.Name ?? $"{_studyName} {thing.Words}", Properties = changed });

        Relate(new(identifier, reading.Is, reading.Bound(thing.Kind)));
        Relate(HeldByTheStudy(identifier));
        if (thing.StandsFor is { Target: { } one } along) Relate(new(identifier, reading.Bound(along.Predicate), one));
        return identifier;
    }

    private Guid? TargetOf(SnapshotThing thing, Role predicate) => reading.TargetsOf(thing.Id, predicate).Select(target => (Guid?)target).FirstOrDefault();

    private RelationshipEnds HeldByTheStudy(Guid thing) => new(reading.Study.Id, reading.Bound(PlatformRoles.Holding), thing);

    private void Relate(RelationshipEnds edge)
    {
        if (!reading.Relationships.Contains(edge)) _relationships.Add(edge);
    }

    private static bool Holds(SnapshotThing? thing, string property, WrittenValue value)
    {
        if (thing?.StatedValue(property) is not { Value.ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } stated) return value.Value is null;
        if (value.Value is null) return false;
        // The model may answer a shape as text.
        var held = value.TypeInfo == WrittenValue.ShapeType && stated.Value.ValueKind == JsonValueKind.String
            ? JsonDocument.Parse(stated.Value.GetString()!).RootElement
            : stated.Value;
        return JsonElement.DeepEquals(held, JsonSerializer.SerializeToElement(value.Value));
    }
}
