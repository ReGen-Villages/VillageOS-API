using System.Text.Json;
using vos.Service.Intake.Models;
using vos.Service.Shared;
using vos.Service.Shared.Roles;

namespace vos.Service.Intake.Services;

public sealed record ReadingBesideItsNames(
    IReadOnlyList<JsonElement> Things, IReadOnlyList<JsonElement> Relationships, AnsweredNames Names);

public static class InputNames
{
    private const string NamedProperty = "namedProperty";

    // Who may set an input stays beside the names, because the page reads that again after each change.
    public static ReadingBesideItsNames SetApart(
        JsonElement snapshot, string specification, List<JsonElement> things, List<JsonElement> relationships)
    {
        HashSet<Guid> Bound(Role role) =>
            [.. FindingsReader.Bound(snapshot, things, role).Select(FindingsReader.Identifier)];
        var (kinds, limitedBy, adjustableBy) =
            (Bound(LandIntakeRoles.PropertyName), Bound(LandIntakeRoles.HighestHeldBy), Bound(LandIntakeRoles.AdjustableBy));
        var isPredicates = things
            .Where(thing => FindingsReader.FieldText(thing, "Name") == PlatformPredicates.Is)
            .Select(FindingsReader.Identifier)
            .ToHashSet();
        var names = relationships
            .Where(edge => isPredicates.Contains(Predicate(edge)) && kinds.Contains(Target(edge)))
            .Select(Subject)
            .ToHashSet();

        var used = NamesUsed(specification, things, names);
        used.UnionWith(relationships
            .Where(edge => limitedBy.Contains(Predicate(edge)) && used.Contains(Subject(edge)) && names.Contains(Target(edge)))
            .Select(Target)
            .ToList());

        var reachedThroughNames = ReachedOnlyThrough(names, relationships, isPredicates);
        var setApart = ReachedFrom(used, relationships, within: reachedThroughNames);

        bool IsLeftOut(Guid thing) => (names.Contains(thing) || reachedThroughNames.Contains(thing)) && !setApart.Contains(thing);
        bool IsOfTheNames(JsonElement edge) => setApart.Contains(Subject(edge)) && !adjustableBy.Contains(Predicate(edge));
        var sentThings = things.Where(thing => !IsLeftOut(FindingsReader.Identifier(thing)))
            .ToLookup(thing => setApart.Contains(FindingsReader.Identifier(thing)));
        var sentRelationships = relationships.Where(edge => !IsLeftOut(Subject(edge)) && !IsLeftOut(Target(edge)))
            .ToLookup(IsOfTheNames);
        return new ReadingBesideItsNames(
            [.. sentThings[false]], [.. sentRelationships[false]],
            new AnsweredNames([.. sentThings[true]], [.. sentRelationships[true]]));
    }

    // The Things a reading without the names would not hold. Being the kind of something does not lead a reading to it.
    private static HashSet<Guid> ReachedOnlyThrough(
        HashSet<Guid> names, List<JsonElement> relationships, HashSet<Guid> isPredicates)
    {
        var leadingTo = relationships
            .SelectMany(edge => isPredicates.Contains(Predicate(edge))
                ? [(To: Target(edge), From: Subject(edge))]
                : new[] { (To: Target(edge), From: Subject(edge)), (To: Subject(edge), From: Target(edge)) })
            .ToLookup(step => step.To, step => step.From);
        var targets = relationships.ToLookup(Subject, Target);

        var reached = new HashSet<Guid>();
        var toFollow = new Queue<Guid>(names);
        while (toFollow.TryDequeue(out var from))
            foreach (var target in targets[from])
                if (!names.Contains(target) && !reached.Contains(target)
                    && leadingTo[target].All(source => names.Contains(source) || reached.Contains(source)))
                {
                    reached.Add(target);
                    toFollow.Enqueue(target);
                }
        return reached;
    }

    private static HashSet<Guid> ReachedFrom(HashSet<Guid> names, List<JsonElement> relationships, HashSet<Guid> within)
    {
        var targets = relationships.Where(edge => within.Contains(Target(edge))).ToLookup(Subject, Target);
        var reached = new HashSet<Guid>(names);
        var toFollow = new Queue<Guid>(names);
        while (toFollow.TryDequeue(out var from))
            foreach (var target in targets[from].Where(reached.Add))
                toFollow.Enqueue(target);
        return reached;
    }

    private static HashSet<Guid> NamesUsed(string specification, List<JsonElement> things, HashSet<Guid> names)
    {
        using var parsed = JsonDocument.Parse(specification);
        if (FindingsReader.OffersLevers(parsed.RootElement)) return [.. names];

        var properties = PropertiesSetOn(parsed.RootElement, things);
        return
        [
            .. things
                .Where(thing => names.Contains(FindingsReader.Identifier(thing))
                                && FindingsReader.PropertyText(thing, NamedProperty) is { } property && properties.Contains(property))
                .Select(FindingsReader.Identifier),
        ];
    }

    // An editable column names its row's figure, and what a person sets may be the input that figure's formula reads.
    private static HashSet<string> PropertiesSetOn(JsonElement specification, List<JsonElement> things)
    {
        var columns = new HashSet<string>();
        var properties = new HashSet<string>();
        foreach (var element in ObjectsIn(specification))
        {
            if (element.TryGetProperty("editable", out var editable) && editable.ValueKind == JsonValueKind.True
                && FindingsReader.FieldText(element, "key") is { } key)
                columns.Add(key);
            if (FindingsReader.FieldText(element, "type") is "shareBoxes" && FindingsReader.FieldText(element, "property") is { } share)
                properties.Add(share);
            if (FindingsReader.FieldText(element, "type") is "inputs"
                && element.TryGetProperty("fields", out var fields) && fields.ValueKind == JsonValueKind.Array)
                properties.UnionWith(fields.EnumerateArray().Select(field => FindingsReader.FieldText(field, "property")).OfType<string>());
        }
        return [.. properties, .. columns, .. columns.SelectMany(key => things.SelectMany(thing => TermsReadAlong(thing, key)))];
    }

    private static IEnumerable<string> TermsReadAlong(JsonElement thing, string property) =>
        thing.TryGetProperty("DerivedProperties", out var derived) && derived.ValueKind == JsonValueKind.Object
        && derived.TryGetProperty(property, out var definition) && definition.ValueKind == JsonValueKind.Object
        && definition.TryGetProperty("ReadsAlong", out var readAlong) && readAlong.ValueKind == JsonValueKind.Array
            ? readAlong.EnumerateArray().Select(read => FindingsReader.FieldText(read, "Term")).OfType<string>()
            : [];

    private static IEnumerable<JsonElement> ObjectsIn(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property => ObjectsIn(property.Value)).Prepend(element),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(ObjectsIn),
        _ => [],
    };

    private static Guid Subject(JsonElement edge) => FindingsReader.Field(edge, "SubjectId");
    private static Guid Predicate(JsonElement edge) => FindingsReader.Field(edge, "PredicateId");
    private static Guid Target(JsonElement edge) => FindingsReader.Field(edge, "TargetId");
}
