using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace vos.Service.Shared.DagNode;

// The base a service inherits to act as a step in a pipeline. It maps Phloem's request
// {runId,nodeId,params,inputs} and answer {result,outputs,error,decision} onto the subclass's
// ExecuteNodeAsync, resolving any reference inputs first. A service detects a step call with
// IsNodeEnvelope and routes it here, leaving its other /handle behaviour untouched. Ports backs the
// optional /manifest endpoint and the Trellis palette.
public abstract class DagNodeService : MyceliumClientBase
{
    protected DagNodeService(IHttpClientFactory httpClientFactory, ILogger logger, string myceliumUrl, LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
    {
    }

    public abstract IReadOnlyList<PortDescriptor> Ports { get; }

    // The ports of one step of a service whose callParameters choose the step, or null for a step it does not have.
    public virtual IReadOnlyList<PortDescriptor>? PortsOfStep(string step) => null;

    // Map resolved inputs + params to outputs. Throw to fail the node — the failure is reported as
    // {result:"fail",error}, never as an unhandled 500. Throw NodeFailedException for a failure answer carrying outputs,
    // and FailureCanBeTriedAgainException for one the orchestrator may try again.
    protected abstract Task<NodeResult> ExecuteNodeAsync(NodeContext context, CancellationToken cancellationToken);

    // True when root is a step call, carrying both runId and nodeId, rather than another /handle body.
    public static bool IsNodeEnvelope(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("runId", out _)
        && root.TryGetProperty("nodeId", out _);

    public async Task<NodeResponse> HandleNodeAsync(
        JsonElement root, PassedOnRequestDeadline deadline, CancellationToken cancellationToken = default)
    {
        NodeRequest request;
        try
        {
            request = ParseEnvelope(root);
        }
        catch (Exception ex)
        {
            return Failure($"Malformed node envelope: {ex.Message}");
        }

        try
        {
            var inputs = await ResolveInputsAsync(request.Inputs, cancellationToken);
            var context = new NodeContext(request.RunId, request.NodeId, request.Params, inputs, deadline);
            var result = await ExecuteNodeAsync(context, cancellationToken);
            return new NodeResponse(NodeResponse.Succeeded, result.Outputs, null);
        }
        catch (NodeFailedException failure)
        {
            var again = failure as FailureCanBeTriedAgainException;
            Logger.LogWarning("DAG node {NodeId} (run {RunId}) failed: {Reason} (may be tried again: {MayBeTriedAgain})",
                request.NodeId, request.RunId, failure.Message, again is not null);
            return new NodeResponse(NodeResponse.Failed, failure.Outputs, failure.Message,
                again is null ? null : new RetryAnswer(again.Wait?.TotalSeconds, again.NothingSent), failure.Kind);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "DAG node {NodeId} (run {RunId}) failed", request.NodeId, request.RunId);
            return Failure(ex.Message);
        }
    }

    private static NodeRequest ParseEnvelope(JsonElement root)
    {
        var runId = root.GetProperty("runId").GetGuid();
        var nodeId = root.GetProperty("nodeId").GetGuid();
        var @params = root.TryGetProperty("params", out var p) ? p.Clone() : default;

        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (root.TryGetProperty("inputs", out var ins) && ins.ValueKind == JsonValueKind.Object)
            foreach (var prop in ins.EnumerateObject())
                inputs[prop.Name] = prop.Value.Clone();

        return new NodeRequest(runId, nodeId, @params, inputs);
    }

    // Replace any {"ref":{"thingId","property"}} input with the Thing's current value; pass literals through.
    private async Task<IReadOnlyDictionary<string, JsonElement>> ResolveInputsAsync(
        IReadOnlyDictionary<string, JsonElement> inputs, CancellationToken cancellationToken)
    {
        var resolved = new Dictionary<string, JsonElement>(inputs.Count, StringComparer.Ordinal);
        foreach (var (port, value) in inputs)
            resolved[port] = TryReadRef(value, out var thingId, out var property)
                ? await ReadPropertyAsync(thingId, property, cancellationToken)
                : value;
        return resolved;
    }

    private static bool TryReadRef(JsonElement value, out Guid thingId, out string property)
    {
        thingId = Guid.Empty;
        property = string.Empty;
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("ref", out var r) || r.ValueKind != JsonValueKind.Object)
            return false;
        if (!r.TryGetProperty("thingId", out var t) || !t.TryGetGuid(out thingId))
            return false;
        if (!r.TryGetProperty("property", out var p) || p.ValueKind != JsonValueKind.String)
            return false;
        property = p.GetString()!;
        return true;
    }

    protected async Task<JsonElement> ReadPropertyAsync(Guid thingId, string property, CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(10));
        var response = await client.GetAsync($"{MyceliumUrl}{MyceliumRoutes.ThingProperties(thingId)}", cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"Reading {thingId}.{property} failed ({(int)response.StatusCode} {response.StatusCode})",
                null, response.StatusCode);

        var root = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        if (root.ValueKind == JsonValueKind.Object)
            foreach (var prop in root.EnumerateObject())
                if (string.Equals(prop.Name, property, StringComparison.OrdinalIgnoreCase))
                    return ExtractValue(prop.Value);

        throw new KeyNotFoundException($"Property '{property}' not found on thing {thingId}");
    }

    // The route returns each property as { "Value": <v>, ... } (case-insensitive key).
    private static JsonElement ExtractValue(JsonElement propertyEnvelope)
    {
        if (propertyEnvelope.ValueKind == JsonValueKind.Object)
            foreach (var field in propertyEnvelope.EnumerateObject())
                if (string.Equals(field.Name, "Value", StringComparison.OrdinalIgnoreCase))
                    return field.Value.Clone();
        return propertyEnvelope.Clone();
    }

    private static NodeResponse Failure(string error) => new(NodeResponse.Failed, NodeResult.Empty.Outputs, error);
}
