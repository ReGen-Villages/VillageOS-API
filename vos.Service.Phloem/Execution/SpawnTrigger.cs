using System.Text.Json;
using vos.Service.Phloem.Model;

namespace vos.Service.Phloem.Execution;

public enum SpawnKind
{
    // http endpoint-forward: { pipelineId, parameters } — synchronous spawn-and-wait.
    Http,
    // A relationship the broker sent: a `X runs Pipeline` write, or a Thing entering a watched state.
    // Which pipeline it starts is read from the model, not from the body, and nothing waits on the run.
    Relationship,
    StartAgain,
    CarryOn,
    Invalid,
}

// Classifies a /handle body into a spawn. Phloem is reachable two ways through Mycelium, both via the
// same /handle: an http endpoint-forward carrying {pipelineId, parameters} (Trellis Run, or any caller), or a
// relationship the broker sends as {relationshipId, subjectId, targetId, subjectName, targetName,
// properties}, whose properties are the run's parameters. The body alone cannot say what the target starts —
// PipelineStart reads that from the model — so it travels as it came, with the subject.
// Detected by shape — pipelineId ⇒ http, else targetId ⇒ relationship.
// Async: for an http spawn, {"async":true} asks Phloem to return the run id once the run is recorded and run the pipeline
// in the background (the editor animates it from the change stream) instead of blocking for the result. A relationship never
// blocks for the result. {"rehearsal":true} on an http spawn asks for a rehearsal; the model never starts one.
// {"startAgain": runId} and {"carryOn": runId} are a person's answer to a run a restart stopped; the broker's
// endpoint route lets only a caller allowed to change data send them.
public sealed record SpawnTrigger(
    SpawnKind Kind, Guid PipelineId, Guid TargetId, RunSubject? Subject, JsonElement Parameters, bool Async, string? Error,
    Guid? RelationshipId = null, bool Rehearsal = false, string? CallFailedWith = null)
{
    public static SpawnTrigger Resolve(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return Invalid("Request body must be a JSON object.");

        foreach (var (asked, kind) in new[] { ("startAgain", SpawnKind.StartAgain), ("carryOn", SpawnKind.CarryOn) })
            if (root.TryGetProperty(asked, out var run))
                return run.ValueKind == JsonValueKind.String && Guid.TryParse(run.GetString(), out var runId)
                    ? new SpawnTrigger(kind, Guid.Empty, runId, null, default, true, null)
                    : Invalid($"'{asked}' must be a guid.");

        if (root.TryGetProperty("pipelineId", out var pid))
            return pid.ValueKind == JsonValueKind.String && Guid.TryParse(pid.GetString(), out var httpId)
                ? new SpawnTrigger(SpawnKind.Http, httpId, Guid.Empty, null, CloneProp(root, "parameters"), IsAsync(root), null,
                    Rehearsal: root.TryGetProperty("rehearsal", out var rehearsal) && rehearsal.ValueKind == JsonValueKind.True)
                : Invalid("'pipelineId' must be a guid.");

        if (root.TryGetProperty("targetId", out var tid))
            return tid.ValueKind == JsonValueKind.String && Guid.TryParse(tid.GetString(), out var targetId)
                ? new SpawnTrigger(SpawnKind.Relationship, Guid.Empty, targetId, SubjectOf(root), CloneProp(root, "properties"), true, null,
                    GuidOf(root, "relationshipId"), CallFailedWith: CallFailedWithIn(root))
                : Invalid("'targetId' must be a guid.");

        return Invalid("Request must include 'pipelineId' (http spawn) or 'targetId' (a relationship the broker sends).");
    }

    private static Guid? GuidOf(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
        && Guid.TryParse(value.GetString(), out var parsed)
            ? parsed
            : null;

    private static RunSubject? SubjectOf(JsonElement root)
    {
        if (GuidOf(root, "subjectId") is not { } subjectId)
            return null;
        var name = root.TryGetProperty("subjectName", out var sn) && sn.ValueKind == JsonValueKind.String
            ? sn.GetString() ?? string.Empty
            : string.Empty;
        return new RunSubject(subjectId, name);
    }

    private static string? CallFailedWithIn(JsonElement root) =>
        root.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object
        && properties.TryGetProperty(ModelNames.CallFailedWith, out var error) && error.ValueKind == JsonValueKind.String
            ? error.GetString()
            : null;

    private static bool IsAsync(JsonElement root) =>
        root.TryGetProperty("async", out var a) && a.ValueKind == JsonValueKind.True;

    private static JsonElement CloneProp(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) ? v.Clone() : default;

    private static SpawnTrigger Invalid(string error) => new(SpawnKind.Invalid, Guid.Empty, Guid.Empty, null, default, false, error);
}
