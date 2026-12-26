using System.Text.Json;
using System.Text.Json.Nodes;
using vos.Service.Phloem.Model;
using vos.Service.Shared;

namespace vos.Service.Phloem.Execution;

// CarriesAFail is true when a fail answer chose the wire, and the Output node counts it among the run's failures.
public sealed record WireDelivery(JsonElement Value, bool CarriesAFail, string? ItemTransformError = null);

// Which wires leaving a settled node carry, and what each carries. A wire carries when the answer names what it
// is taken on; the port's value is delivered as answered, and a port the answer left out delivers null.
public static class WireDeliveries
{
    private static readonly JsonElement Null = JsonSerializer.SerializeToElement<object?>(null);

    public static IEnumerable<(DagWire Wire, WireDelivery Delivery)> From(PipelineDag dag, DagNode node, NodeRunResult result, TimeProvider clock)
    {
        foreach (var wire in dag.WiresOutOf(node.NodeId))
            if (Delivered(dag, wire, result, clock) is { } delivery)
                yield return (wire, delivery);
    }

    // A node that runs once per item and failed as a whole keeps only its failed items, so only its fail wires carry.
    // One that ran over no items succeeded, and its success wires carry the empty list.
    private static WireDelivery? Delivered(PipelineDag dag, DagWire wire, NodeRunResult result, TimeProvider clock)
    {
        if (result.Items is not { } items)
            return Chooses(dag, wire, result) ? new WireDelivery(ValueAt(dag, wire.From.Port, result), result.Status == RunStatus.Failed) : null;

        var failedAsAWhole = result.Status == RunStatus.Failed;
        var chosen = items.Where(item => (!failedAsAWhole || item.Status == RunStatus.Failed) && Chooses(dag, wire, item)).ToList();
        var carriesAnEmptyList = result.RanOverNoItems && Chooses(dag, wire, result);
        if (chosen.Count == 0 && !carriesAnEmptyList) return null;
        var (gathered, error) = Gathered(dag, wire, chosen, clock);
        return new WireDelivery(gathered, chosen.Any(item => item.Status == RunStatus.Failed), error);
    }

    // Tells the next node to run over no items, where otherwise no item reaching it means its path was not taken.
    public static bool HandsOnNoItems(PipelineDag dag, DagWire wire, NodeRunResult result, TimeProvider clock) =>
        Delivered(dag, wire, result, clock) is { } delivery
        && (result.RanOverNoItems
            || PayloadMapping.Extract(delivery.Value, wire.FromPath) is { ValueKind: JsonValueKind.Array } list && list.GetArrayLength() == 0);

    // A node that ran once sends each element of a list it answered, or the value itself, numbered afresh.
    public static IEnumerable<NumberedItem> ItemsAlong(PipelineDag dag, DagWire wire, NodeRunResult result, TimeProvider clock)
    {
        if (result.Items is { } items)
        {
            var failedAsAWhole = result.Status == RunStatus.Failed;
            return items.Where(item => !failedAsAWhole || item.Status == RunStatus.Failed)
                .Select(item => ItemAlong(dag, wire, item, clock))
                .OfType<NumberedItem>()
                .ToList();
        }
        if (Delivered(dag, wire, result, clock) is not { } delivery || PayloadMapping.Extract(delivery.Value, wire.FromPath) is not { } value)
            return [];
        var values = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToList() : [value];
        return values.Select((element, index) => Numbered(wire, element.Clone(), new ItemNumber(index, values.Count), clock)).ToList();
    }

    public static NumberedItem? ItemAlong(PipelineDag dag, DagWire wire, NodeRunResult item, TimeProvider clock) =>
        item.Number is { } number && Chooses(dag, wire, item) && PayloadMapping.Extract(ValueAt(dag, wire.From.Port, item), wire.FromPath) is { } value
            ? Numbered(wire, value, number, clock)
            : null;

    private static NumberedItem Numbered(DagWire wire, JsonElement value, ItemNumber number, TimeProvider clock)
    {
        var (reshaped, error) = ItemReshaped(wire, value, clock);
        return new NumberedItem(reshaped, number, error);
    }

    // A failure is carried to what the wire feeds and fails that, as a list transform's failure does.
    private static (JsonElement Value, string? Error) ItemReshaped(DagWire wire, JsonElement value, TimeProvider clock)
    {
        if (string.IsNullOrEmpty(wire.ItemTransform)) return (value, null);
        try
        {
            return (new JsonataTransform(wire.ItemTransform).Eval(value, clock), null);
        }
        catch (Exception ex)
        {
            return (Null, ex.Message);
        }
    }

    private static bool Chooses(PipelineDag dag, DagWire wire, NodeRunResult answer) => answer.Status switch
    {
        RunStatus.Failed => wire.TakenOn.Contains(dag.Fail),
        RunStatus.Succeeded => wire.TakenOn.Contains(answer.Decision ?? dag.Success),
        RunStatus.Rehearsed => wire.TakenOn.Contains(dag.Success),
        _ => false,
    };

    private static JsonElement ValueAt(PipelineDag dag, DagPort port, NodeRunResult answer)
    {
        if (port.Id == dag.ErrorPort)
            return answer.Error is { } error ? JsonSerializer.SerializeToElement(error) : Null;
        return answer.Outputs.TryGetValue(port.PortName, out var value) ? value : Null;
    }

    // An out port marked as a collection gathers flat, so a list per item reaches the next node as one list.
    private static (JsonElement List, string? ItemTransformError) Gathered(PipelineDag dag, DagWire wire, IReadOnlyList<NodeRunResult> chosen, TimeProvider clock)
    {
        var port = wire.From.Port;
        var list = new JsonArray();
        foreach (var item in chosen)
        {
            var (value, error) = ItemReshaped(wire, ValueAt(dag, port, item), clock);
            if (error is not null) return (Null, error);
            if (port.Collection && value.ValueKind == JsonValueKind.Array)
                foreach (var element in value.EnumerateArray()) list.Add(JsonSerializer.SerializeToNode(element));
            else if (!port.Collection || value.ValueKind != JsonValueKind.Null)
                list.Add(JsonSerializer.SerializeToNode(value));
        }
        return (JsonSerializer.SerializeToElement(list), null);
    }
}
