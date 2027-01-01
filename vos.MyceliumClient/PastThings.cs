using System.Text.Json;

namespace vos.PlatformClient;

public sealed record PropertyThen(string Name, JsonElement Value, string? InheritedFromName);

public sealed record KindThen(string Name, JsonElement Then);

public sealed record KindsThen(IReadOnlyList<IReadOnlyDictionary<Guid, KindThen>> Levels, bool OneIsMissing)
{
    public IEnumerable<Guid> Identifiers => Levels.SelectMany(level => level.Keys);
}

// The platform answers only a Thing's own values for a past instant, so the values of its kinds are read from each kind at the same instant.
public static class PastThings
{
    public static async Task<KindsThen> KindsAboveAsync(
        Guid thing, JsonElement then, IReadOnlyCollection<Guid> isPredicates, Func<Guid, Task<JsonElement?>> thenAsync)
    {
        IEnumerable<Guid> KindsOf(JsonElement each) => IsRelationships(each, isPredicates)
            .Select(relationship => relationship.GetProperty("TargetId").GetGuid());

        var levels = new List<IReadOnlyDictionary<Guid, KindThen>>();
        var oneIsMissing = false;
        var reached = new HashSet<Guid> { thing };
        var next = KindsOf(then).Where(reached.Add).ToList();
        while (next.Count > 0)
        {
            var read = await Task.WhenAll(next.Select(async kind => (Id: kind, Then: await thenAsync(kind))));
            oneIsMissing |= read.Any(kind => kind.Then is null);
            var level = read.Where(kind => kind.Then is not null).ToDictionary(
                kind => kind.Id, kind => new KindThen(kind.Then!.Value.GetStringOrDefault("Name", ""), kind.Then.Value));
            levels.Add(level);
            next = level.Values.SelectMany(kind => KindsOf(kind.Then)).Where(reached.Add).ToList();
        }
        return new KindsThen(levels, oneIsMissing);
    }

    public static IEnumerable<JsonElement> IsRelationships(JsonElement then, IReadOnlyCollection<Guid> isPredicates) =>
        then.GetProperty("OutgoingRelationships").EnumerateArray()
            .Where(relationship => isPredicates.Contains(relationship.GetProperty("PredicateId").GetGuid()));

    public static IEnumerable<PropertyThen> ValuesOf(JsonElement then, KindsThen kinds)
    {
        var decided = new HashSet<string>();
        foreach (var own in then.GetProperty("Properties").EnumerateObject())
        {
            decided.Add(own.Name);
            yield return new PropertyThen(own.Name, own.Value.Clone(), null);
        }

        var replaced = new HashSet<(Guid Source, string Property)>();
        foreach (var source in Sources(then.GetProperty("InheritedOverrides")))
            foreach (var value in source.GetProperty("Properties").EnumerateObject())
                if (replaced.Add((source.GetProperty("SourceId").GetGuid(), value.Name)))
                    yield return new PropertyThen(value.Name, value.Value.Clone(), source.GetStringOrDefault("SourceName", ""));

        foreach (var level in kinds.Levels)
        {
            var stated = level
                .SelectMany(kind => kind.Value.Then.GetProperty("Properties").EnumerateObject()
                    .Select(value => (Kind: kind.Key, KindName: kind.Value.Name, Value: value)))
                .Where(each => !decided.Contains(each.Value.Name))
                .ToList();
            foreach (var each in stated.Where(each => !replaced.Contains((each.Kind, each.Value.Name))))
                yield return new PropertyThen(each.Value.Name, each.Value.Value.Clone(), each.KindName);
            decided.UnionWith(stated.Select(each => each.Value.Name));
        }
    }

    // A deleted Thing has no properties now, so what the platform works out for it is read from its kinds.
    public static async Task<IReadOnlySet<string>> WorkedOutAsync(MyceliumClient mycelium, JsonElement? propertiesNow, KindsThen kinds)
    {
        if (propertiesNow is { } held) return WorkedOutIn(held).ToHashSet();

        var declared = await Task.WhenAll(kinds.Identifiers.Select(kind => ThingReads.UnlessNotFound(mycelium.GetPropertiesAsync(kind))));
        return declared.OfType<JsonElement>().SelectMany(WorkedOutIn).ToHashSet();
    }

    private static IEnumerable<JsonElement> Sources(JsonElement sets) => sets.EnumerateObject()
        .SelectMany(set => Sources(set.Value.GetProperty("Inherited")).Prepend(set.Value));

    // Where two sources declare one name, the platform puts the source's name and a dot before it.
    private static IEnumerable<string> WorkedOutIn(JsonElement properties) => properties.EnumerateObject()
        .Where(property => PropertyTypeNames.IsWorkedOut(property.Value.GetStringOrDefault("Type", "")))
        .Select(property => property.Name[(property.Name.LastIndexOf('.') + 1)..]);
}
