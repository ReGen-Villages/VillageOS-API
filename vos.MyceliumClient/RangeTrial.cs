using System.Text.Json;

namespace vos.PlatformClient;

public sealed record ConditionHeld(string Criteria, string? InheritedFrom, IReadOnlyList<string> Bounds)
{
    public bool IsOwn => InheritedFrom is null;

    public static ConditionHeld? Own(JsonElement ranges, string range) => Among(ranges.GetProperty("OwnRanges"), range, null);

    public static ConditionHeld? Inherited(JsonElement ranges, string range) =>
        ranges.TryGetProperty("InheritedRanges", out var kinds) ? InheritedFromOneOf(kinds, range) : null;

    // The platform follows one kind with everything above it before the next kind, so a farther kind can decide.
    private static ConditionHeld? InheritedFromOneOf(JsonElement kinds, string range) =>
        kinds.EnumerateArray()
            .Select(kind => Among(kind.GetProperty("Ranges"), range, kind.GetProperty("SourceName").GetString() ?? "")
                            ?? InheritedFromOneOf(kind.GetProperty("Inherited"), range))
            .FirstOrDefault(held => held is not null);

    private static ConditionHeld? Among(JsonElement ranges, string range, string? inheritedFrom) =>
        ranges.EnumerateArray().Where(each => each.GetProperty("Name").GetString() == range)
            .Select(each => new ConditionHeld(
                each.GetProperty("Criteria").GetString() ?? "", inheritedFrom,
                [.. each.GetProperty("Bindings").EnumerateArray().Select(bound =>
                    $"{bound.GetProperty("PropertyName").GetString()}: {bound.GetProperty("BoundsDescription").GetString()}")]))
            .FirstOrDefault();
}

public sealed record TriedThing(Guid Id, string Name);

public sealed record RangeTrial(int OfThings, int Tried, IReadOnlyList<TriedThing> WouldEnter, IReadOnlyList<TriedThing> WouldLeave)
{
    public const int MostTried = 20;

    private const string Holds = "holds";

    public static async Task<RangeTrial> OfAsync(
        MyceliumClient mycelium, TriedThing judged, bool isKind, string range, string? from, string? to)
    {
        var (things, ofThings) = isKind ? await MembersAsync(mycelium, judged.Name) : ([judged], 1);
        string[] conditions = [.. new[] { from, to }.OfType<string>()];
        List<TriedThing> wouldEnter = [], wouldLeave = [];
        foreach (var thing in things)
        {
            var verdicts = (await mycelium.JudgeCriteriaAsync(thing.Id, conditions)).GetProperty("verdicts");
            var held = from is not null && verdicts[0].GetString() == Holds;
            var holds = to is not null && verdicts[conditions.Length - 1].GetString() == Holds;
            if (held == holds || (isKind && !await TakesItFromTheKindAsync(mycelium, thing.Id, range, from))) continue;
            (holds ? wouldEnter : wouldLeave).Add(thing);
        }
        return new RangeTrial(ofThings, things.Count, wouldEnter, wouldLeave);
    }

    private static async Task<(IReadOnlyList<TriedThing> Things, int OfThings)> MembersAsync(MyceliumClient mycelium, string kind)
    {
        var listed = await mycelium.GetThingsWithCountAsync(new ThingListNarrowing(Type: kind, Limit: MostTried));
        IReadOnlyList<TriedThing> things =
        [
            .. listed.Things.EnumerateArray()
                .Select(thing => new TriedThing(thing.GetProperty("Id").GetGuid(), thing.GetProperty("Name").GetString() ?? "")),
        ];
        return (things, listed.Matched ?? things.Count);
    }

    // Asked only of a Thing whose state would change, because it costs a request for each.
    private static async Task<bool> TakesItFromTheKindAsync(MyceliumClient mycelium, Guid thing, string range, string? from)
    {
        var ranges = await mycelium.GetRangesAsync(thing);
        return ConditionHeld.Own(ranges, range) is null && ConditionHeld.Inherited(ranges, range)?.Criteria == from;
    }
}
