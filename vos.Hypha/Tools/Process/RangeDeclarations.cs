using System.Text.Json.Nodes;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Process;

public sealed record RangeDeclarations(NamedThing? DeclaredBy, IReadOnlyList<ServiceCalledByRelating> MayStart)
{
    // Each is the version 5 identifier of its word, so every model declares the same role Thing.
    public static readonly Guid RangeRole = new("c081de17-c325-55b7-99ca-16fb835ae545");
    public static readonly Guid JudgedThingRole = new("63d59765-a9b7-53b8-8a2b-0de3899add18");
    public static readonly Guid StateWatchRole = new("03590900-eb28-55bf-9731-e9a0c03dce82");
    public static readonly Guid ServiceOfAConnectionRole = new("8d474436-c6b3-565d-901f-5ef043ee6fb5");

    private const int SelectionReadsAtMost = 4;
    private static readonly RangeDeclarations None = new(null, []);

    public static async Task<RangeDeclarations> OfAsync(MyceliumClient mycelium, Guid judged, string range)
    {
        if (await mycelium.GetThingBoundByAsync(RangeRole) is not { } kind) return None;

        var declarations = (await mycelium.GetThingsAsync(
                new ThingListNarrowing(Type: kind.GetProperty("Name").GetString(), NameContains: range))).EnumerateArray()
            .Where(thing => thing.GetProperty("Name").GetString() == range)
            .Select(thing => thing.GetProperty("Id").GetGuid())
            .ToList();
        if (declarations.Count == 0) return None;

        var selection = (await mycelium.ReadSelectionAsync(SelectorOf(
            [judged, .. declarations, JudgedThingRole, StateWatchRole, ServiceOfAConnectionRole, ServiceCalls.ConnectionRole, ServiceCalls.ServiceRole])))
            .GetProperty("snapshot");
        for (var reads = 1; reads < SelectionReadsAtMost; reads++)
        {
            var selected = new ServiceCalls.Selected(selection);
            var missing = ServiceCalls.NamedButNotCarried(judged, selection)
                .Concat(selected.Edges.Where(edge => edge.Predicate == selected.BoundBy(StateWatchRole)).Select(edge => edge.Subject))
                .Where(id => !selected.Names.ContainsKey(id)).Distinct().ToList();
            if (missing.Count == 0) break;
            selection = ServiceCalls.Together(selection, (await mycelium.ReadSelectionAsync(SelectorOf(missing))).GetProperty("snapshot"));
        }
        return In(new ServiceCalls.Selected(selection), judged, declarations);
    }

    private static RangeDeclarations In(ServiceCalls.Selected selected, Guid judged, IReadOnlyList<Guid> declarations)
    {
        var (judges, watches) = (selected.BoundBy(JudgedThingRole), selected.BoundBy(StateWatchRole));
        var (connection, service) = (selected.BoundBy(ServiceCalls.ConnectionRole), selected.BoundBy(ServiceCalls.ServiceRole));
        var judgings = selected.Edges.Where(edge => edge.Predicate == judges && declarations.Contains(edge.Subject)).ToList();
        var reaching = judgings
            .Where(edge => edge.Target == judged || selected.IsOf(judged, edge.Target) || selected.IsOf(edge.Target, judged))
            .Select(edge => edge.Subject).ToHashSet();

        return new RangeDeclarations(
            judgings.Where(edge => edge.Target == judged).Select(edge => selected.Named(edge.Subject)).FirstOrDefault(),
            [
                .. selected.Edges
                    .Where(edge => edge.Predicate == watches && reaching.Contains(edge.Target) && selected.IsOf(edge.Subject, connection))
                    .Select(edge => edge.Subject).Distinct()
                    .Select(watching => new ServiceCalledByRelating(selected.Named(watching), selected.ServiceOf(watching, service)))
                    .OrderBy(each => each.Connection.Name, StringComparer.Ordinal).ThenBy(each => each.Connection.Id),
            ]);
    }

    // Only the relationships named are asked for, because a kind is reached by every Thing of it.
    private static JsonObject SelectorOf(IEnumerable<Guid> things)
    {
        static JsonObject Along(string predicate) => new() { ["predicate"] = predicate, ["direction"] = "outgoing" };
        static JsonObject AlongTheRole(Guid role, string direction) => new() { ["predicateRole"] = role.ToString(), ["direction"] = direction };
        static JsonObject OneStep(JsonObject along)
        {
            along["depth"] = 1;
            return along;
        }

        return new JsonObject
        {
            ["ids"] = new JsonArray([.. things.Select(id => (JsonNode)id.ToString())]),
            ["names"] = new JsonArray("is", "binds"),
            ["includeIsAncestors"] = true,
            ["relationships"] = new JsonArray(
                Along("is"), Along("binds"), AlongTheRole(JudgedThingRole, "outgoing"),
                AlongTheRole(StateWatchRole, "incoming"), AlongTheRole(ServiceOfAConnectionRole, "outgoing")),
            ["traverse"] = new JsonArray(
                OneStep(Along("binds")), OneStep(AlongTheRole(JudgedThingRole, "outgoing")), OneStep(AlongTheRole(StateWatchRole, "incoming"))),
        };
    }
}
