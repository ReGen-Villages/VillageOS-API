using System.Text.Json;

namespace vos.Service.Phloem.Execution;

// One call of a node's service as the model holds it: when it ran on the model clock and how it ended. Kind is the kind
// of failure whose rule on the node the attempt counts against, and null for every other attempt.
public sealed record AttemptRecord(int Number, DateTimeOffset StartedUtc, DateTimeOffset FinishedUtc, string Status, string? Error, string? Kind = null);

public sealed record StepTakenBack(Guid NodeId, string Name, IReadOnlyList<int> NumbersOfItsItems);

// What the model holds of one node in one run: its node run's status, the outputs it answered, the attempts it made,
// the error it failed with, the decision it named, and each item's own record, with its number, when it ran once per item.
// TimesAsked counts every call the node made, and is null for a node whose calls are not counted.
public sealed record NodeRecord(string Status, IReadOnlyDictionary<string, JsonElement> Outputs, IReadOnlyList<AttemptRecord>? Attempts = null,
    string? Error = null, IReadOnlyList<NodeRecord>? Items = null, Guid? Decision = null, ItemNumber? Number = null, Watch? Watching = null,
    int? TimesAsked = null)
{
    public IReadOnlyList<AttemptRecord> AttemptsMade => Attempts ?? [];
}

// A run as the model holds it, read back so a waiting run resumes from its record rather than from memory.
// Deleting a Thing takes its relationships with it, so a run of a deleted pipeline names none, and the node runs of
// deleted nodes are held apart from Nodes.
public sealed record RunRecord(Guid RunId, Guid? PipelineId, JsonElement Parameters, IReadOnlyDictionary<Guid, NodeRecord> Nodes, bool Rehearsal = false,
    string Status = "", Guid? RepeatedBy = null, Guid? CallRecordId = null)
{
    public IReadOnlyList<DeletedNodesRun> OfDeletedNodes { get; init; } = [];

    public bool HasAnInterruptedNodeRun =>
        Nodes.Values.Concat(OfDeletedNodes.Select(nodeRun => nodeRun.Record)).Any(record => record.Status == RunStatus.Interrupted);
}

public sealed record DeletedNodesRun(Guid NodeRunId, NodeRecord Record);

public sealed record OwedReport(Guid RunId, Guid CallRecordId, string Status, string? Error);

// RequestId is null when Phloem itself ends a run, whose subject was deleted.
public sealed record StopRequested(Guid? RequestId, string Reason, IReadOnlyList<Guid> Runs);

public enum StopDelivery { NotAStop, NotYetAnswered, Answered }

// The two relationships a waiting node run holds, to the Thing it waits for and to the range that Thing must enter.
// The platform answers a node run holding both when the Thing enters the range. Either may be missing from the model.
// Until is the model instant the wait fails at, for a box that waits at most a while; RealUntil is the real instant,
// for a box that waits at most a number of real minutes.
public sealed record Watch(Guid? AwaitedId, Guid? RangeId, DateTimeOffset? Until = null, DateTimeOffset? RealUntil = null)
{
    public bool IsWhole => AwaitedId is not null && RangeId is not null;
}

public enum WaitAnswer { None, Done, Underway }

// A node run waiting for a Thing, with its watch as the model holds it, how far the platform's answer to it got, and the
// error the answer carries when the call the node run waited on failed for good.
public sealed record HeldWait(Guid RunId, Guid? NodeId, Watch Watching, WaitAnswer Answer = WaitAnswer.None, string? CallFailedWith = null);

public sealed record HeldNodeRun(Guid RunId, Guid? NodeId);

// A node run, or one of its items, paused between attempts or caught in the middle of a call.
public sealed record UnfinishedNodeRun(Guid RunId, Guid? NodeId);

public sealed record QueuedRun(Guid RunId, Guid? PipelineId, long QueueNumber, Guid? CallRecordId = null);

// What the orchestrator holds when it starts, read once, so the start-up recovery works only on runs an earlier orchestrator left.
public sealed record HeldRunsListing(
    IReadOnlyList<OwedReport> Owed, IReadOnlyList<HeldWait> Waits, IReadOnlyList<UnfinishedNodeRun> Unfinished, IReadOnlyList<QueuedRun> Queued);
