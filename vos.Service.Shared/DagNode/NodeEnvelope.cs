using System.Text.Json;
using System.Text.Json.Serialization;

namespace vos.Service.Shared.DagNode;

// One input or output port a service advertises when it acts as a pipeline step. The fields mirror
// the model's Port archetype (direction, type, portName, required), so a service's /manifest can seed
// those Port Things, and the Trellis editor can check that a wire joins matching types.
public sealed record PortDescriptor(
    [property: JsonPropertyName("portName")] string PortName,
    [property: JsonPropertyName("direction")] string Direction,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("required")] bool Required = false,
    [property: JsonPropertyName("collection"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Collection = false,
    [property: JsonPropertyName("eachItemOnce"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool EachItemOnce = false)
{
    // A collection input handed a list runs the step once per item, or once per different item where eachItemOnce is set.
    public static PortDescriptor Input(string portName, string type, bool required = false, bool collection = false, bool eachItemOnce = false) =>
        new(portName, "in", type, required, collection, eachItemOnce);

    // A collection output of a step that runs once per item is gathered into one flat list, without the items that left it empty.
    public static PortDescriptor Output(string portName, string type, bool collection = false) =>
        new(portName, "out", type, Collection: collection);
}

// The resolved invocation a node's business logic runs against: run/node identity, the node's static
// params, and its inputs keyed by input-port name. Any references to a Thing's property in the
// inputs have already been fetched, so every value here is a concrete JsonElement.
public sealed class NodeContext
{
    public Guid RunId { get; }
    public Guid NodeId { get; }
    public JsonElement Params { get; }
    public IReadOnlyDictionary<string, JsonElement> Inputs { get; }
    public PassedOnRequestDeadline Deadline { get; }

    public NodeContext(
        Guid runId, Guid nodeId, JsonElement @params, IReadOnlyDictionary<string, JsonElement> inputs, PassedOnRequestDeadline deadline)
    {
        RunId = runId;
        NodeId = nodeId;
        Params = @params;
        Inputs = inputs;
        Deadline = deadline;
    }

    public JsonElement? Input(string portName) =>
        Inputs.TryGetValue(portName, out var value) ? value : null;

    public JsonElement? Param(string name) =>
        Params.ValueKind == JsonValueKind.Object && Params.TryGetProperty(name, out var value) ? value : null;
}

// The result a step returns: output-port values, by port name. Each is a value, or a reference to a
// Thing's property that the orchestrator passes on to the next step.
public sealed class NodeResult
{
    public IReadOnlyDictionary<string, object?> Outputs { get; }

    private NodeResult(IReadOnlyDictionary<string, object?> outputs) => Outputs = outputs;

    public static readonly NodeResult Empty = new(new Dictionary<string, object?>());

    public static NodeResult Ok(IReadOnlyDictionary<string, object?> outputs) => new(outputs);

    public static NodeResult Ok(params (string Port, object? Value)[] outputs) =>
        new(outputs.ToDictionary(o => o.Port, o => o.Value, StringComparer.Ordinal));
}

// The parsed orchestrator envelope before reference inputs are resolved: run/node identity, the
// node's static params, and its raw inputs (literals or {"ref":{thingId,property}}).
public sealed record NodeRequest(
    Guid RunId,
    Guid NodeId,
    JsonElement Params,
    IReadOnlyDictionary<string, JsonElement> Inputs);

// Retry is set only on a failure the orchestrator may try again by the step's retry policy. Kind is one of FailureKinds.
public sealed record NodeResponse(
    [property: JsonPropertyName("result")] string Result,
    [property: JsonPropertyName("outputs")] IReadOnlyDictionary<string, object?> Outputs,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName(NodeResponse.RetryProperty), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RetryAnswer? Retry = null,
    [property: JsonPropertyName(NodeResponse.KindProperty), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Kind = null)
{
    public const string Succeeded = "success";
    public const string Failed = "fail";
    public const string RetryProperty = "retry";
    public const string KindProperty = "kind";
}

// The wait is in real seconds, not model time, because it is what an outside provider asked for. A step that says it
// sent nothing only waited, for its turn or for a call already under way, so the orchestrator does not count it as an attempt.
public sealed record RetryAnswer(
    [property: JsonPropertyName(RetryAnswer.AfterSecondsProperty), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? AfterSeconds,
    [property: JsonPropertyName(RetryAnswer.NothingSentProperty), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NothingSent = false)
{
    public const string AfterSecondsProperty = "afterSeconds";
    public const string NothingSentProperty = "nothingSent";
}
