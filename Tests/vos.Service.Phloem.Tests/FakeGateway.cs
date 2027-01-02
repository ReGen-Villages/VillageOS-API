using System.Collections.Concurrent;
using System.Text.Json;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Shared;
using vos.Service.Shared.ServiceCalls;

namespace vos.Service.Phloem.Tests;

// Mycelium faked behind the gateway interface: one graph answers every read, and every write is recorded so a
// test can say what the orchestrator told the model.
internal sealed class FakeGateway : IMyceliumGateway
{
    public FakeGateway(PipelineGraph graph) => Graph = graph;

    public PipelineGraph Graph { get; set; }
    public Exception? LoadFailure { get; set; }

    // As the real gateway's HTTP calls do: a write given a cancelled token throws, and a held answer or read stops waiting.
    public bool HonoursCancellation { get; set; }

    public Func<string, JsonElement, NodeCallResult> OnCall { get; set; } = (_, _) => new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{}}");
    public List<string> Called { get; } = new();
    public List<(string Subdomain, JsonElement Envelope)> Envelopes { get; } = new();
    public List<string> StatusUpdates { get; } = new();
    public List<(string Name, string Status)> NodeStatuses { get; } = new();
    public List<(Guid RunId, Guid PipelineId, RunSubject? Subject, Guid? RequestId, Guid? StartedBy, Guid? Repeats)> RunsCreated { get; } = new();
    public List<Guid> StartTargetsAsked { get; } = new();
    public List<Guid> RelatedFromAsked { get; } = new();
    public List<IReadOnlyCollection<Guid>> StartReadsWidenedBy { get; } = new();
    public JsonElement? RunResult { get; private set; }

    // A null token stands for the service's own credential.
    public ConcurrentQueue<(Guid RunId, string? Token)> WrittenUnder { get; } = new();

    private void RecordToken(Guid runId) => WrittenUnder.Enqueue((runId, MyceliumModelToken.Current));

    // A graph caches what it has resolved, as each snapshot the broker answers does, so runs read at once each need
    // their own; set this where runs start concurrently.
    public Func<PipelineGraph>? FreshGraph { get; set; }

    public Task<PipelineGraph> LoadPipelineSubgraphAsync(Guid pipelineId, CancellationToken ct) =>
        LoadFailure is { } failure ? Task.FromException<PipelineGraph>(failure) : Task.FromResult(FreshGraph?.Invoke() ?? Graph);

    public Task<PipelineGraph> LoadStartSubgraphAsync(Guid targetId, IReadOnlyCollection<Guid> arrivingRelatesTo, CancellationToken ct)
    {
        lock (StartTargetsAsked) StartTargetsAsked.Add(targetId);
        lock (StartReadsWidenedBy) StartReadsWidenedBy.Add(arrivingRelatesTo);
        return Task.FromResult(FreshGraph?.Invoke() ?? Graph);
    }

    public Task<IReadOnlyList<Guid>> RelatedFromAsync(Guid thingId, CancellationToken ct)
    {
        lock (RelatedFromAsked) RelatedFromAsked.Add(thingId);
        IReadOnlyList<Guid> related = Graph.Thing(thingId) is { } thing ? Graph.TargetIdsFrom(thing).ToList() : [];
        return Task.FromResult(related);
    }

    public List<Guid> SubjectsRead { get; } = new();
    public Exception? SubjectReadFailure { get; set; }
    public HashSet<Guid> DeletedThings { get; } = new();

    public Task<RunSubject?> SubjectAsync(Guid thingId, CancellationToken ct)
    {
        lock (SubjectsRead) SubjectsRead.Add(thingId);
        return Task.FromResult(Graph.Thing(thingId) is { } thing ? new RunSubject(thing.Id, thing.Name) : null);
    }

    public Task<bool> IsDeletedAsync(Guid thingId, CancellationToken ct)
    {
        lock (SubjectsRead) SubjectsRead.Add(thingId);
        if (SubjectReadFailure is { } failure) return Task.FromException<bool>(failure);
        lock (DeletedThings) return Task.FromResult(DeletedThings.Contains(thingId));
    }

    // The relationships the model holds, by id, answered with their predicate; any other id is one it does not hold.
    public Dictionary<Guid, Guid> PredicatesByRelationship { get; } = new();
    public List<Guid> RelationshipsRead { get; } = new();

    public Task<Guid?> PredicateOfAsync(Guid relationshipId, CancellationToken ct)
    {
        RelationshipsRead.Add(relationshipId);
        return Task.FromResult(PredicatesByRelationship.TryGetValue(relationshipId, out var predicate) ? predicate : (Guid?)null);
    }

    public Action OnSend { get; set; } = () => { };
    public List<(Guid RunId, Telling Telling, JsonElement Payload)> MessagesSent { get; } = new();

    public Task SendMessageAsync(Guid runId, Telling telling, JsonElement payload, CancellationToken ct)
    {
        OnSend();
        MessagesSent.Add((runId, telling, payload.Clone()));
        return Task.CompletedTask;
    }

    public JsonElement? ParametersRecorded { get; private set; }

    public HashSet<Guid> Rehearsals { get; } = new();

    public Exception? RunCreationFailure { get; set; }

    public Task RunCreationHeldUntil { get; set; } = Task.CompletedTask;

    public bool RunCreationStarted { get; private set; }

    public async Task CreateRunAsync(Guid runId, Guid pipelineId, CancellationToken ct, RunSubject? subject = null, Guid? requestId = null, JsonElement? parameters = null, Guid? startedBy = null,
        string? refusal = null, bool rehearsal = false, Guid? repeats = null, Guid? callRecordId = null, long? queueNumber = null)
    {
        RunCreationStarted = true;
        RecordToken(runId);
        await RunCreationHeldUntil;
        if (RunCreationFailure is not null) throw RunCreationFailure;
        if (rehearsal) lock (Rehearsals) Rehearsals.Add(runId);
        if (callRecordId is { } callRecord) lock (_model) CallRecordsOfRuns[runId] = callRecord;
        lock (RunsCreated) RunsCreated.Add((runId, pipelineId, subject, requestId, startedBy, repeats));
        if (refusal is not null)
        {
            lock (StatusUpdates) StatusUpdates.Add(RunStatus.Refused);
            RunError = refusal;
        }
        var recorded = parameters is { ValueKind: not JsonValueKind.Undefined } given ? given.Clone() : (JsonElement?)null;
        ParametersRecorded = recorded;
        lock (_model)
        {
            Runs[runId] = (pipelineId, recorded ?? default);
            RunStatuses[runId] = refusal is not null ? RunStatus.Refused : queueNumber is null ? RunStatus.Running : RunStatus.Queued;
            if (queueNumber is { } number) QueueNumbers[runId] = number;
        }
    }

    public Dictionary<Guid, long> QueueNumbers { get; } = new();
    public Exception? BeginFailure { get; set; }
    public Task BeginHeldUntil { get; set; } = Task.CompletedTask;

    private int _beginsAsked;
    public int BeginsAsked => Volatile.Read(ref _beginsAsked);

    public async Task BeginQueuedRunAsync(Guid runId, CancellationToken ct)
    {
        Interlocked.Increment(ref _beginsAsked);
        RecordToken(runId);
        await BeginHeldUntil;
        if (BeginFailure is { } failure) throw failure;
        lock (_model) RunStatuses[runId] = RunStatus.Running;
    }

    private readonly TaskCompletionSource _listed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task Listed => _listed.Task;

    // Read, then held here, so a test can act while the caller does not yet have the listing.
    public Task ListingHeldUntil { get; set; } = Task.CompletedTask;

    private int _listingsRead;
    public int ListingsRead => Volatile.Read(ref _listingsRead);

    public Queue<Exception> ListingFailures { get; } = new();

    public ConcurrentQueue<string?> ListedUnder { get; } = new();

    public async Task<HeldRunsListing> ListHeldRunsAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref _listingsRead);
        ListedUnder.Enqueue(MyceliumModelToken.Current);
        if (ListingFailures.TryDequeue(out var failure)) throw failure;
        HeldRunsListing listing;
        lock (_model)
            listing = new HeldRunsListing(Owed.ToList(), WaitingNodeRuns(), UnfinishedNodeRuns(),
                RunStatuses.Where(run => run.Value == RunStatus.Queued)
                    .Select(run => new QueuedRun(run.Key, PipelineOf(run.Key), QueueNumbers[run.Key],
                        CallRecordsOfRuns.TryGetValue(run.Key, out var callRecord) ? callRecord : null)).ToList());
        _listed.TrySetResult();
        await ListingHeldUntil;
        return listing;
    }

    public List<(string Name, int? Index, string Status, IReadOnlyDictionary<string, JsonElement>? Outputs)> NodeRunsPersisted { get; } = new();
    public List<(string Name, string Status, string Error)> NodeErrorsWritten { get; } = new();

    // What the model holds, as the writes below leave it, so a run can be paused and resumed from its record.
    private readonly object _model = new();
    public Dictionary<Guid, (Guid PipelineId, JsonElement Parameters)> Runs { get; } = new();
    public Dictionary<(Guid RunId, Guid NodeId), NodeRecord> Records { get; } = new();
    private readonly Dictionary<(Guid RunId, Guid NodeId), SortedList<int, NodeRecord>> _itemRecords = new();
    public Exception? RecordReadFailure { get; set; }
    public Func<Guid, Exception?> RecordReadFailureOf { get; set; } = _ => null;

    public Func<Guid, string, bool> RefuseNodeRunWrite { get; set; } = (_, _) => false;

    private readonly List<(string Name, int Index, int Total)> _itemNumbersWritten = new();

    public List<(int Index, int Total)> ItemRecordsOf(string nodeName)
    {
        lock (NodeStatuses)
            return _itemNumbersWritten.Where(item => item.Name == nodeName).Select(item => (item.Index, item.Total)).Distinct().OrderBy(item => item.Index).ToList();
    }

    public Task SetNodeRunStatusAsync(Guid runId, Guid nodeId, string nodeName, string status, string? error, CancellationToken ct, int? index = null, int total = 0,
        IReadOnlyDictionary<string, JsonElement>? outputs = null, Guid? decision = null, Watch? watch = null, bool ranOverNoItems = false, int? timesAsked = null)
    {
        if (HonoursCancellation) ct.ThrowIfCancellationRequested();
        RecordToken(runId);
        lock (NodeStatuses)
        {
            NodeStatuses.Add((nodeName, status));
            NodeRunsPersisted.Add((nodeName, index, status, outputs));
            if (index is int numbered) _itemNumbersWritten.Add((nodeName, numbered, total));
            if (error is not null) NodeErrorsWritten.Add((nodeName, status, error));
            if (watch is not null) WatchWrites.Add((nodeName, status, watch));
        }
        if (RefuseNodeRunWrite(nodeId, status)) throw new HttpRequestException("the model refused the write");
        if (status == RunStatus.Waiting && watch is not null && WatchRefusal is { } refusal) throw new InvalidOperationException(refusal);
        Guid nodeRunId;
        lock (_model)
        {
            nodeRunId = NodeRunIdOf(runId, nodeId);
            if (index is null && watch is not null)
            {
                if (status == RunStatus.Waiting)
                {
                    var held = Watches.GetValueOrDefault((runId, nodeId));
                    Watches[(runId, nodeId)] = new Watch(watch.AwaitedId ?? held?.AwaitedId, watch.RangeId ?? held?.RangeId, watch.Until ?? held?.Until,
                        watch.RealUntil ?? held?.RealUntil);
                }
                else
                {
                    Watches.Remove((runId, nodeId));
                    Answers.Remove((runId, nodeId));
                }
            }
        }
        if (index is null && status == RunStatus.Waiting && watch is { IsWhole: true }) OnWatchPlaced(nodeRunId);
        lock (_model)
        {
            if (index is int item)
            {
                if (!_itemRecords.TryGetValue((runId, nodeId), out var items))
                    _itemRecords[(runId, nodeId)] = items = new SortedList<int, NodeRecord>();
                var before = items.GetValueOrDefault(item);
                items[item] = new NodeRecord(status, outputs ?? new Dictionary<string, JsonElement>(), before?.Attempts, Error: error, Decision: decision,
                    Number: before is null || status == RunStatus.Running ? new ItemNumber(item, total) : before.Number);
            }
            else
            {
                var before = Records.TryGetValue((runId, nodeId), out var kept) ? kept : null;
                Records[(runId, nodeId)] = new NodeRecord(status, outputs ?? before?.Outputs ?? new Dictionary<string, JsonElement>(), before?.Attempts,
                    error ?? before?.Error, Items: ranOverNoItems ? [] : null, Decision: decision ?? before?.Decision, TimesAsked: timesAsked ?? before?.TimesAsked);
            }
        }
        if (index is null) OnNodeRunWritten(nodeId, status);
        return Task.CompletedTask;
    }

    public Action<Guid, string> OnNodeRunWritten { get; set; } = (_, _) => { };

    // What an orchestrator that starts again finds in the model when the one before it stopped at this moment.
    public FakeGateway AsARestartFindsIt()
    {
        var found = new FakeGateway(Graph) { OnCall = OnCall };
        lock (_model)
        {
            foreach (var (runId, run) in Runs) found.Runs[runId] = run;
            foreach (var (runId, status) in RunStatuses) found.RunStatuses[runId] = status;
            foreach (var (nodeRun, record) in Records) found.Records[nodeRun] = record;
            foreach (var (nodeRun, items) in _itemRecords) found._itemRecords[nodeRun] = new SortedList<int, NodeRecord>(items);
        }
        return found;
    }

    public List<(Guid RunId, Guid NodeId, int? Index, AttemptRecord Attempt)> AttemptsRecorded { get; } = new();

    public Task RecordAttemptAsync(Guid runId, Guid nodeId, int? index, AttemptRecord attempt, CancellationToken ct)
    {
        lock (_model)
        {
            AttemptsRecorded.Add((runId, nodeId, index, attempt));
            if (index is null && Records.TryGetValue((runId, nodeId), out var record))
                Records[(runId, nodeId)] = record with { Attempts = [.. record.AttemptsMade, attempt], TimesAsked = attempt.Number };
            if (index is int item && _itemRecords.TryGetValue((runId, nodeId), out var items) && items.TryGetValue(item, out var itemRecord))
                items[item] = itemRecord with { Attempts = [.. itemRecord.AttemptsMade, attempt] };
        }
        return Task.CompletedTask;
    }

    public Func<Task> OnCalculatingAgain { get; set; } = () => Task.CompletedTask;

    public async Task RecordCalculatingAgainAsync(Guid runId, Guid saveId, AttemptRecord attempt, IReadOnlyList<StepTakenBack> steps, CancellationToken ct)
    {
        RecordToken(runId);
        await OnCalculatingAgain();
        if (steps.Any(step => RefuseNodeRunWrite(step.NodeId, RunStatus.Trying))) throw new HttpRequestException("the model refused the write");
        lock (_model)
        {
            AttemptsRecorded.Add((runId, saveId, null, attempt));
            var save = Records[(runId, saveId)];
            Records[(runId, saveId)] = save with { Status = RunStatus.Trying, Attempts = [.. save.AttemptsMade, attempt], TimesAsked = attempt.Number };
            foreach (var step in steps)
            {
                Records[(runId, step.NodeId)] = Records[(runId, step.NodeId)] with { Status = RunStatus.Trying };
                foreach (var number in step.NumbersOfItsItems)
                    _itemRecords[(runId, step.NodeId)][number] = _itemRecords[(runId, step.NodeId)][number] with { Status = RunStatus.Trying };
            }
        }
        foreach (var nodeId in steps.Select(step => step.NodeId).Append(saveId)) OnNodeRunWritten(nodeId, RunStatus.Trying);
    }

    public void RecordItem(Guid runId, Guid nodeId, NodeRecord item)
    {
        lock (_model)
        {
            if (!_itemRecords.TryGetValue((runId, nodeId), out var items))
                _itemRecords[(runId, nodeId)] = items = new SortedList<int, NodeRecord>();
            items[item.Number!.Index] = item;
        }
    }

    public List<Cadence> Cadences { get; } = new();
    public List<(Guid CadenceId, DateTimeOffset Due)> LastDueWritten { get; } = new();
    public Exception? LastDueFailure { get; set; }

    public Exception? CadencesFailure { get; set; }

    public ConcurrentDictionary<Guid, List<Cadence>> CadencesOfModelsHandedOver { get; } = new();

    private List<Cadence> CadencesOfTheModelInHand() =>
        ModelScopedBearer.Read(MyceliumModelToken.Current) is { } bearer
        && CadencesOfModelsHandedOver.TryGetValue(bearer.ModelId, out var held)
            ? held
            : Cadences;

    public Task<IReadOnlyList<Cadence>> CadencesAsync(CancellationToken ct)
    {
        if (CadencesFailure is { } failure) return Task.FromException<IReadOnlyList<Cadence>>(failure);
        var cadences = CadencesOfTheModelInHand();
        lock (cadences) return Task.FromResult<IReadOnlyList<Cadence>>(cadences.ToList());
    }

    public Task SetLastDueAsync(Guid cadenceId, DateTimeOffset due, CancellationToken ct)
    {
        if (LastDueFailure is { } failure) return Task.FromException(failure);
        var cadences = CadencesOfTheModelInHand();
        lock (cadences)
        {
            lock (LastDueWritten) LastDueWritten.Add((cadenceId, due));
            var index = cadences.FindIndex(cadence => cadence.Id == cadenceId);
            if (index >= 0) cadences[index] = cadences[index] with { LastDue = due };
        }
        return Task.CompletedTask;
    }

    private List<UnfinishedNodeRun> UnfinishedNodeRuns() =>
        Records.Where(record => Unfinished(record.Value)).Select(record => record.Key)
            .Concat(_itemRecords.Where(items => items.Value.Values.Any(Unfinished)).Select(items => items.Key))
            .Select(key => new UnfinishedNodeRun(key.RunId, NodeOf(key))).ToList();

    // Deleting a Thing takes its relationships with it, so a run or a node run no longer names it.
    public HashSet<Guid> DeletedPipelines { get; } = [];
    public HashSet<Guid> DeletedNodes { get; } = [];

    private Guid? PipelineOf(Guid runId) => DeletedPipelines.Contains(Runs[runId].PipelineId) ? null : Runs[runId].PipelineId;

    private Guid? NodeOf((Guid RunId, Guid NodeId) nodeRun) => DeletedNodes.Contains(nodeRun.NodeId) ? null : nodeRun.NodeId;

    public List<(Guid NodeId, string Status, string? Error)> WrittenOfDeletedNodes { get; } = new();

    public Task SetStatusOfADeletedNodesRunAsync(Guid nodeRunId, string status, string? error, Watch? watch, CancellationToken ct)
    {
        lock (_model)
        {
            var nodeRun = _nodeRuns[nodeRunId];
            WrittenOfDeletedNodes.Add((nodeRun.NodeId, status, error));
            Records[nodeRun] = Records[nodeRun] with { Status = status, Error = error };
            Watches.Remove(nodeRun);
        }
        return Task.CompletedTask;
    }

    private static bool Unfinished(NodeRecord record) => record.Status is RunStatus.Trying or RunStatus.Running;

    public Task RecordReadHeldUntil { get; set; } = Task.CompletedTask;

    private int _recordReadsHeld;
    public int RecordReadsHeld => Volatile.Read(ref _recordReadsHeld);

    public async Task<RunRecord?> ReadRunRecordAsync(Guid runId, CancellationToken ct)
    {
        if (!RecordReadHeldUntil.IsCompleted)
        {
            Interlocked.Increment(ref _recordReadsHeld);
            await (HonoursCancellation ? RecordReadHeldUntil.WaitAsync(ct) : RecordReadHeldUntil);
        }
        if ((RecordReadFailure ?? RecordReadFailureOf(runId)) is { } failure) throw failure;
        lock (_model)
        {
            if (!Runs.TryGetValue(runId, out var run)) return null;
            var nodes = Records.Where(record => record.Key.RunId == runId).ToDictionary(record => record.Key.NodeId,
                record => (_itemRecords.TryGetValue(record.Key, out var items) ? record.Value with { Items = items.Values.ToList() } : record.Value)
                    with { Watching = Watches.GetValueOrDefault(record.Key) });
            bool rehearsal;
            lock (Rehearsals) rehearsal = Rehearsals.Contains(runId);
            Guid? repeatedBy;
            lock (RunsCreated) repeatedBy = RunsCreated.Where(created => created.Repeats == runId).Select(created => (Guid?)created.RunId).FirstOrDefault();
            return new RunRecord(runId, PipelineOf(runId), run.Parameters, nodes.Where(node => !DeletedNodes.Contains(node.Key)).ToDictionary(), rehearsal,
                RunStatuses.GetValueOrDefault(runId, RunStatus.Running), repeatedBy, CallRecordsOfRuns.TryGetValue(runId, out var callRecord) ? callRecord : null)
            {
                OfDeletedNodes = nodes.Where(node => DeletedNodes.Contains(node.Key))
                    .Select(node => new DeletedNodesRun(NodeRunIdOf(runId, node.Key), node.Value)).ToList(),
            };
        }
    }

    public Dictionary<(Guid RunId, Guid NodeId), Watch> Watches { get; } = new();
    public Dictionary<(Guid RunId, Guid NodeId), WaitAnswer> Answers { get; } = new();
    public Dictionary<(Guid RunId, Guid NodeId), string> CallsFailedWith { get; } = new();
    public List<(string Name, string Status, Watch Watch)> WatchWrites { get; } = new();
    public string? WatchRefusal { get; set; }

    // Called as a watch's second relationship commits, where the platform answers a Thing already in the range.
    public Action<Guid> OnWatchPlaced { get; set; } = _ => { };

    private readonly Dictionary<Guid, (Guid RunId, Guid NodeId)> _nodeRuns = new();

    public Guid NodeRunIdOf(Guid runId, Guid nodeId)
    {
        lock (_model)
        {
            var id = new Guid(System.Security.Cryptography.MD5.HashData([.. runId.ToByteArray(), .. nodeId.ToByteArray()]));
            _nodeRuns[id] = (runId, nodeId);
            return id;
        }
    }

    public List<(Guid RunId, Guid NodeId)> ResumesWritten { get; } = new();

    public Task ResumeFromWaitAsync(Guid runId, Guid nodeId, string nodeName, IReadOnlyDictionary<string, JsonElement> outputs, Guid? decision, Watch watch,
        CancellationToken ct)
    {
        RecordToken(runId);
        lock (NodeStatuses)
        {
            NodeStatuses.Add((nodeName, RunStatus.Succeeded));
            NodeRunsPersisted.Add((nodeName, null, RunStatus.Succeeded, outputs));
            WatchWrites.Add((nodeName, RunStatus.Succeeded, watch));
        }
        lock (StatusUpdates) StatusUpdates.Add(RunStatus.Running);
        lock (_model)
        {
            ResumesWritten.Add((runId, nodeId));
            var before = Records.TryGetValue((runId, nodeId), out var kept) ? kept : null;
            Records[(runId, nodeId)] = new NodeRecord(RunStatus.Succeeded, outputs, before?.Attempts, before?.Error, Decision: decision ?? before?.Decision);
            Watches.Remove((runId, nodeId));
            Answers.Remove((runId, nodeId));
            RunStatuses[runId] = RunStatus.Running;
        }
        return Task.CompletedTask;
    }

    public List<(Guid Subject, Guid Predicate, Guid Target)> RelationshipsWritten { get; } = new();
    public Func<Guid, Guid, Guid, string?> RefuseRelationship { get; set; } = (_, _, _) => null;

    public Task WriteRelationshipAsync(Guid subjectId, Guid predicateId, Guid targetId, CancellationToken ct)
    {
        if (RefuseRelationship(subjectId, predicateId, targetId) is { } refusal)
            return Task.FromException(new HttpRequestException($"The platform refused a relationship: {refusal}"));
        lock (_model)
        {
            RelationshipsWritten.Add((subjectId, predicateId, targetId));
            var key = (subjectId, predicateId);
            ReachedAlong[key] = [.. ReachedAlong.GetValueOrDefault(key) ?? [], new RunSubject(targetId, string.Empty)];
        }
        return Task.CompletedTask;
    }

    public Dictionary<(Guid ThingId, Guid PredicateId), IReadOnlyList<RunSubject>> ReachedAlong { get; } = new();
    public Exception? ReachedAlongFailure { get; set; }

    public Task<IReadOnlyList<RunSubject>> ReachedAlongAsync(Guid thingId, Guid predicateId, CancellationToken ct)
    {
        if (ReachedAlongFailure is not null) throw ReachedAlongFailure;
        lock (_model)
            return Task.FromResult(ReachedAlong.GetValueOrDefault((thingId, predicateId)) ?? []);
    }

    public Task<HeldNodeRun?> NodeRunAsync(Guid thingId, CancellationToken ct)
    {
        lock (_model)
        {
            return Task.FromResult(_nodeRuns.TryGetValue(thingId, out var key) && Records.ContainsKey(key) ? new HeldNodeRun(key.RunId, NodeOf(key)) : null);
        }
    }

    private List<HeldWait> WaitingNodeRuns() =>
        Records.Where(record => record.Value.Status == RunStatus.Waiting)
            .Select(record => new HeldWait(record.Key.RunId, NodeOf(record.Key),
                Watches.GetValueOrDefault(record.Key) ?? new Watch(null, null), Answers.GetValueOrDefault(record.Key),
                CallsFailedWith.GetValueOrDefault(record.Key)))
            .ToList();

    public List<(Guid NodeId, int? Index, IReadOnlyList<Guid> Things)> Produced { get; } = new();

    public Task RelateProducedAsync(Guid runId, Guid nodeId, int? index, IReadOnlyList<Guid> producedThingIds, CancellationToken ct)
    {
        lock (Produced) Produced.Add((nodeId, index, producedThingIds));
        return Task.CompletedTask;
    }

    public string? RunError { get; private set; }

    public Task RunEndHeldUntil { get; set; } = Task.CompletedTask;

    public async Task SetRunStatusAsync(Guid runId, string status, CancellationToken ct, string? error = null, bool heldUntilReported = false)
    {
        if (HonoursCancellation) ct.ThrowIfCancellationRequested();
        if (RunStatus.IsFinished(status) && !RunEndHeldUntil.IsCompleted)
            await (HonoursCancellation ? RunEndHeldUntil.WaitAsync(ct) : RunEndHeldUntil);
        RecordToken(runId);
        lock (StatusUpdates) StatusUpdates.Add(status);
        if (error != null) RunError = error;
        lock (_model)
        {
            RunStatuses[runId] = status;
            if (RunStatus.IsFinished(status) && heldUntilReported) HeldUntilReported.Add(runId);
        }
        if (RunStatus.IsFinished(status)) OnRunFinished();
    }

    public Action OnRunFinished { get; set; } = () => { };

    public Dictionary<Guid, string> RunStatuses { get; } = new();

    public Dictionary<Guid, Guid> CallRecordsOfRuns { get; } = new();
    public HashSet<Guid> HeldUntilReported { get; } = new();
    public List<Guid> Released { get; } = new();

    public Task ReleaseRunAsync(Guid runId, CancellationToken ct)
    {
        lock (Released) Released.Add(runId);
        return Task.CompletedTask;
    }

    private readonly List<(Guid CallRecordId, CallReport Report)> _reportsSent = new();
    public Func<Guid, CallReport, Task> OnReport { get; set; } = (_, _) => Task.CompletedTask;

    public async Task ReportCallAsync(Guid callRecordId, CallReport report, CancellationToken ct = default)
    {
        lock (_reportsSent) _reportsSent.Add((callRecordId, report));
        await OnReport(callRecordId, report);
    }

    public List<(Guid CallRecordId, CallReport Report)> ReportsSentSoFar()
    {
        lock (_reportsSent) return _reportsSent.ToList();
    }

    public List<OwedReport> Owed { get; } = new();

    public string? RunStatusOf(Guid runId)
    {
        lock (_model) return RunStatuses.GetValueOrDefault(runId);
    }

    // The predicate the model binds to runStopping; a relationship the broker sends along it is a stop.
    public Guid StopsConnection { get; } = Guid.NewGuid();
    public string StopReason { get; set; } = "withdrawn by its owner";
    public List<(Guid RunId, Guid StopRequestId)> StoppedBy { get; } = new();

    private readonly HashSet<Guid> _stopsMarkedAnswered = new();

    public Task<StopDelivery> ReadStopDeliveryAsync(Guid relationshipId, CancellationToken ct)
    {
        if (!PredicatesByRelationship.TryGetValue(relationshipId, out var predicate) || predicate != StopsConnection)
            return Task.FromResult(StopDelivery.NotAStop);
        return Task.FromResult(StopMarkedAnswered(relationshipId) ? StopDelivery.Answered : StopDelivery.NotYetAnswered);
    }

    public Task MarkStopAnsweredAsync(Guid relationshipId, CancellationToken ct)
    {
        lock (_stopsMarkedAnswered) _stopsMarkedAnswered.Add(relationshipId);
        return Task.CompletedTask;
    }

    public bool StopMarkedAnswered(Guid relationshipId)
    {
        lock (_stopsMarkedAnswered) return _stopsMarkedAnswered.Contains(relationshipId);
    }

    public Task<StopRequested> StopRequestedAsync(Guid stopRequestId, Guid targetId, CancellationToken ct)
    {
        Guid? requestedBy;
        lock (StopRequestsWritten) requestedBy = StopRequestsWritten.FirstOrDefault(written => written.RequestId == stopRequestId)?.RunId;
        lock (_model)
        {
            if (Runs.ContainsKey(targetId))
                return Task.FromResult(new StopRequested(stopRequestId, StopReason, targetId == requestedBy ? [] : [targetId]));
            List<Guid> about;
            lock (RunsCreated) about = RunsCreated.Where(run => run.Subject?.Id == targetId).Select(run => run.RunId).ToList();
            var going = about.Where(run => run != requestedBy
                && RunStatuses.GetValueOrDefault(run) is RunStatus.Queued or RunStatus.Running or RunStatus.Waiting or RunStatus.Trying).ToList();
            return Task.FromResult(new StopRequested(stopRequestId, StopReason, going));
        }
    }

    public sealed record StopRequestWritten(Guid RequestId, Guid RunId, Guid ThingId, string? Reason);

    public List<StopRequestWritten> StopRequestsWritten { get; } = new();
    public HashSet<Guid> StopRequestWriteFailsFor { get; } = new();
    public Action<StopRequestWritten> OnStopRequestWritten { get; set; } = _ => { };

    public Task WriteStopRequestAsync(Guid runId, Guid thingId, string? reason, CancellationToken ct)
    {
        if (StopRequestWriteFailsFor.Contains(thingId)) throw new HttpRequestException("the broker refused the write");
        var written = new StopRequestWritten(Guid.NewGuid(), runId, thingId, reason);
        lock (StopRequestsWritten) StopRequestsWritten.Add(written);
        OnStopRequestWritten(written);
        return Task.CompletedTask;
    }

    public Task RelateStoppedByAsync(Guid runId, Guid stopRequestId, CancellationToken ct)
    {
        lock (StoppedBy) StoppedBy.Add((runId, stopRequestId));
        return Task.CompletedTask;
    }

    public Task SetRunResultAsync(Guid runId, JsonElement result, CancellationToken ct) { RunResult = result.Clone(); return Task.CompletedTask; }

    public Task<NodeCallResult> CallAsync(string subdomain, JsonElement envelope, CancellationToken ct)
    {
        lock (Called) { Called.Add(subdomain); Envelopes.Add((subdomain, envelope.Clone())); }
        var answer = OnCallAsync?.Invoke(subdomain, envelope) ?? Task.FromResult(OnCall(subdomain, envelope));
        return HonoursCancellation ? answer.WaitAsync(ct) : answer;
    }

    // OnCall answers before the sweep can start anything else; this answers when the test completes the task.
    public Func<string, JsonElement, Task<NodeCallResult>>? OnCallAsync { get; set; }

    public List<string> CalledSoFar()
    {
        lock (Called) return Called.ToList();
    }
}
