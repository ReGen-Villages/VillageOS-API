using System.Text.Json;
using System.Text.Json.Serialization;

namespace vos.Service.Phloem.Execution;

public static class RunStatus
{
    // Recorded, and not begun: its pipeline already holds as many runs at once as it allows.
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
    public const string Skipped = "skipped";
    public const string Cancelled = "cancelled";
    public const string Partial = "partial";
    // Every wire into the node was settled and none carried a value: the branch was not the one taken.
    public const string NotTaken = "notTaken";
    // The run waits for the Thing the node names to enter the node's state; a service node's service has answered by then.
    public const string Waiting = "waiting";
    // A call never reached the node's service, or its service answered that the failure can be tried again, and the
    // node pauses before the next attempt.
    public const string Trying = "trying";
    // The orchestrator stopped while the node was in the middle of a call, and the run could not be carried on
    // without calling it again; a person may carry the run on.
    public const string Interrupted = "interrupted";
    // The drawing was judged unable to run, so nothing ran.
    public const string Refused = "refused";
    // A rehearsal reached its ends; an end that would have sent or started something did neither.
    public const string Rehearsed = "rehearsed";
    // A rehearsal stopped at a node whose service does not rehearse, or that waits.
    public const string CannotRehearse = "cannotRehearse";

    public static bool IsFinished(string status) => status is not (Queued or Running or Waiting or Trying);

    public static string StoppedBecause(string? reason) => $"Run stopped: {reason}";
}

// Decision is the decision path a successful answer named. Items holds each item's own answer when the node ran
// once per item, and Number is an item's place among the items where they were spread out.
public sealed record NodeRunResult(
    Guid NodeId,
    string Name,
    string Status,
    IReadOnlyDictionary<string, JsonElement> Outputs,
    string? Error,
    AwaitedThing? Awaits = null,
    IReadOnlyList<NodeRunResult>? Items = null,
    Guid? Decision = null,
    ItemNumber? Number = null)
{
    [JsonIgnore]
    public bool RanOverNoItems => Items is { Count: 0 };

    [JsonIgnore]
    public IReadOnlyList<AttemptRecord> AttemptsMade { get; init; } = [];

    // Set on a save that found something changed: the instant the steps before it may calculate again. Its last attempt is
    // not recorded yet, because the record must say in the same write which steps calculate again.
    [JsonIgnore]
    public DateTimeOffset? CalculateAgainFrom { get; init; }
}

public sealed record ItemNumber(int Index, int Total);

public sealed record NumberedItem(JsonElement Value, ItemNumber Number, string? ItemTransformError = null);

public sealed record AwaitedThing(Guid Id, string Name);

public enum ResumeOutcome { Resumed, NothingWaiting }

public sealed record RecoveredWaits(int Resumed, int WatchedAgain);

// The synchronous result Phloem returns to whoever spawned the run. Result is the
// pipeline's published output — the Output boundary node's collected inputs — or null when the pipeline has
// no Output node or did not succeed.
public sealed record PipelineRunResult(
    Guid RunId,
    Guid PipelineId,
    bool Success,
    IReadOnlyList<NodeRunResult> Nodes,
    string? Error,
    JsonElement? Result = null)
{
    public static PipelineRunResult Failed(Guid runId, Guid pipelineId, string error, IReadOnlyList<NodeRunResult>? nodes = null) =>
        new(runId, pipelineId, false, nodes ?? Array.Empty<NodeRunResult>(), error);
}
