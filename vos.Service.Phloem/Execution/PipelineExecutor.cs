using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using vos.Service.Phloem.Model;
using vos.Service.Phloem.Services;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;

namespace vos.Service.Phloem.Execution;

// Runs a pipeline and waits for it: loads the subgraph, builds the graph of steps, checks it has no cycle
// and that port types match, then runs the steps in dependency order, calling each through Mycelium and
// routing each step's outputs to the inputs downstream, and returns the full result. Independent steps in
// a level run at once, up to a bound. Run and node-run state is written for the console's live view; most
// of those writes are best effort, but a run that cannot be recorded does not start.
public sealed class PipelineExecutor
{
    private static readonly IReadOnlyDictionary<string, JsonElement> NoOutputs =
        new Dictionary<string, JsonElement>();
    private static readonly IReadOnlyDictionary<int, NodeRecord> NoItemsMade = new Dictionary<int, NodeRecord>();

    private readonly IMyceliumGateway _gateway;
    private readonly ILogger<PipelineExecutor> _logger;
    private readonly int _maxConcurrency;
    private readonly ModelClock _launchClock;
    private readonly RunTurns _turns = new();
    private readonly CallReporter _reports;
    // A stop asked for a run whose sweep is under way here, read between its steps and by a pause between attempts.
    // Held only while the sweep or the stop that set it is working, so nothing outlives a run.
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<StopRequested>> _stops = new();
    private readonly ServedModels _served;
    private readonly RunPlaces _places = new();
    private readonly Func<TimeSpan, Task> _pause;
    private readonly TaskCompletionSource _shuttingDown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TimeProvider _real;

    private const string Stopping = "The orchestrator is stopping, so the run was not begun.";
    private const string AlreadyStarted = "The relationship that starts this run was sent again, and the run already exists.";

    private WaitDeadlines Deadlines => _served.OfTheWorkInHand().Deadlines;
    private WaitDeadlines RealTimeDeadlines => _served.OfTheWorkInHand().RealTimeDeadlines;
    private BeginningGate Beginnings => _served.OfTheWorkInHand().Beginnings;
    private ModelClock Clock => _served.ClockOfTheWorkInHand(_launchClock);

    // A limit of their own, so a caller that went away never cancels them and a broker that does not answer cannot hold the run's turn for long.
    private static readonly TimeSpan EndingWritesLimit = TimeSpan.FromSeconds(30);
    private const string CallerWentAway = "The caller waiting for the run went away while it ran.";

    public PipelineExecutor(
        IMyceliumGateway gateway,
        ILogger<PipelineExecutor> logger,
        ModelClock clock,
        int maxConcurrency = 4,
        Func<TimeSpan, Task>? pause = null,
        IHostApplicationLifetime? lifetime = null,
        TimeProvider? real = null,
        ServedModels? served = null)
    {
        _gateway = gateway;
        _logger = logger;
        _maxConcurrency = Math.Max(1, maxConcurrency);
        _launchClock = clock;
        _real = real ?? TimeProvider.System;
        _served = served ?? new ServedModels(new ModelTokens());
        _pause = pause ?? (length => Task.Delay(length));
        _reports = new CallReporter(gateway, logger, _pause);
        lifetime?.ApplicationStopping.Register(() => _shuttingDown.TrySetResult());
    }

    // runId: Pre-generated run id for a run started in the background (the editor already holds it to
    // animate the run from the change stream, and a relationship the broker sends names the run it starts); when
    // null a fresh id is minted (a run the caller waits for).
    // startsOnce: a run whose record already exists is not started again, so a relationship sent twice starts one run.
    // subject: the Thing whose state entry or relationship started the run. It is recorded on the run and
    // reaches the pipeline as the run param `subject` — the name the page gives a start node's port — as
    // one value carrying the Thing's id and name, so a wire narrows it to either by its from-path.
    // waitsForItsPlace: a run no place is free for is answered only once it has ended, rather than as soon as it is queued.
    // recorded: given the run's refusal, or null, once the run is recorded, so a caller can wait for that and not for the sweep.
    public async Task<PipelineRunResult> RunAsync(
        Guid pipelineId, JsonElement runParams, CancellationToken cancellationToken, Guid? runId = null, RunSubject? subject = null,
        Guid? requestId = null, Guid? startedBy = null, bool rehearsal = false, Guid? callRecordId = null, bool waitsForItsPlace = false,
        TaskCompletionSource<string?>? recorded = null, bool startsOnce = false)
    {
        var rid = runId ?? Guid.NewGuid();
        if (!await Beginnings.UntilSettledAsync(cancellationToken)) return PipelineRunResult.Failed(rid, pipelineId, Stopping);
        if (subject is not null) runParams = WithSubject(runParams, subject);

        var handedOver = waitsForItsPlace ? new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) : null;
        string queued;

        // Held from before the run exists, so a stop finds either no run or one whose sweep sees the stop.
        using (await _turns.TakeAsync(rid, cancellationToken))
        {
            if (startsOnce && await _gateway.ReadRunRecordAsync(rid, cancellationToken) is not null)
            {
                recorded?.TrySetResult(null);
                return PipelineRunResult.Failed(rid, pipelineId, AlreadyStarted);
            }
            var (dag, refusal) = await LoadAsync(pipelineId, cancellationToken, new Start(runParams, rehearsal));
            var queueNumber = dag is null ? null : TakePlaceOrQueue(dag, rid, callRecordId, handedOver);
            try
            {
                await _gateway.CreateRunAsync(rid, pipelineId, cancellationToken, subject, requestId, runParams, startedBy, refusal, rehearsal,
                    callRecordId: callRecordId, queueNumber: queueNumber);
            }
            catch (Exception error)
            {
                handedOver?.TrySetCanceled(CancellationToken.None);
                if (cancellationToken.IsCancellationRequested)
                {
                    LeavePlace(pipelineId, rid);
                    throw;
                }
                _logger.LogError(error, "Run {RunId} of pipeline {PipelineId} could not be recorded, so it does not start", rid, pipelineId);
                LeavePlace(pipelineId, rid);
                Report(rid, callRecordId, RunStatus.Failed, refusal ?? error.Message);
                if (error is RefusedByTheModelException) recorded?.TrySetException(error);
                return PipelineRunResult.Failed(rid, pipelineId, refusal ?? error.Message);
            }
            recorded?.TrySetResult(refusal);
            Report(rid, callRecordId, dag is null ? RunStatus.Refused : RunStatus.Running, refusal);
            if (dag is null) return PipelineRunResult.Failed(rid, pipelineId, refusal!);
            if (queueNumber is null) return await SweepAsync(rid, dag, runParams, new Progress(Clock), rehearsal, callRecordId, cancellationToken);
            queued = $"The run is queued: '{dag.Name}' holds {dag.RunsAtOnce} run(s) at once.";
        }
        return handedOver is null
            ? PipelineRunResult.Failed(rid, pipelineId, queued)
            : await BeginOnceHandedOverAsync(rid, pipelineId, callRecordId, handedOver, cancellationToken);
    }

    private static readonly Guid RunsStartedByARelationship = new("ada7c206-28a2-4c8d-a29f-c2e635949ea4");

    // Never the relationship's own identifier, which the model already holds for the relationship.
    public static Guid RunStartedBy(Guid relationshipId)
    {
        Span<byte> buffer = stackalloc byte[32];
        RunsStartedByARelationship.TryWriteBytes(buffer[..16]);
        relationshipId.TryWriteBytes(buffer[16..]);
        return new Guid(System.Security.Cryptography.MD5.HashData(buffer));
    }

    public async Task<Guid?> RunStartedByAsync(Guid relationshipId, CancellationToken cancellationToken)
    {
        var runId = RunStartedBy(relationshipId);
        return await _gateway.ReadRunRecordAsync(runId, cancellationToken) is null ? null : runId;
    }

    public int PipelinesHoldingPlaces => _places.PipelinesHeld;

    // Answers the queue number of a run no place was free for, which is begun once one is handed over to it.
    private long? TakePlaceOrQueue(PipelineDag dag, Guid runId, Guid? callRecordId, TaskCompletionSource? handedOver)
    {
        var pipelineId = dag.PipelineId;
        var held = HeldModelToken.Current;
        var joining = _places.Join(pipelineId, runId, dag.RunsAtOnce, () =>
        {
            if (handedOver is null || !handedOver.TrySetResult())
                BeginInBackground(runId, pipelineId, callRecordId, work => held.ActAsync(work));
        });
        foreach (var begin in joining.HandedOver) begin();
        return joining.QueueNumber;
    }

    private void LeavePlace(Guid pipelineId, Guid runId)
    {
        if (_places.Leave(pipelineId, runId) && !_shuttingDown.Task.IsCompleted) _ = Task.Run(() => HandOverAsync(pipelineId));
    }

    private async Task HandOverAsync(Guid pipelineId)
    {
        var graph = await UntilTheModelAnswersAsync(pipelineId, () => _gateway.LoadPipelineSubgraphAsync(pipelineId, CancellationToken.None), _shuttingDown.Task);
        if (graph is null) return;
        int? limit;
        try { limit = PipelineDagBuilder.Build(graph, pipelineId).RunsAtOnce; }
        // Every queued run is handed over, so that each is refused with the reason its drawing cannot be read.
        catch (Exception) { limit = null; }
        foreach (var begin in _places.HandOver(pipelineId, limit)) begin();
    }

    // A queue whose next run cannot be read waits for the model, because going on to the next would leave every run
    // behind it queued with nothing to begin it. Null once it is given up or the orchestrator stops.
    private async Task<T?> UntilTheModelAnswersAsync<T>(Guid pipelineId, Func<Task<T>> read, Task givenUp) where T : class?
    {
        for (var failuresInARow = 0; ; failuresInARow++)
        {
            try { return await read(); }
            catch (Exception unanswered)
            {
                if (failuresInARow == 0)
                    _logger.LogWarning(unanswered, "The model could not be read to begin a queued run of pipeline {PipelineId}; it is read again, each pause longer, until it answers", pipelineId);
                await Task.WhenAny(_pause(AskingAgain.PauseAfter(failuresInARow + 1)), givenUp, _shuttingDown.Task);
                if (givenUp.IsCompleted || _shuttingDown.Task.IsCompleted) return null;
            }
        }
    }

    private void BeginInBackground(Guid runId, Guid pipelineId, Guid? callRecordId, Func<Func<Task>, Task> actUnderItsToken)
    {
        // Its place is handed over in the context of another run, whose token it must not act under.
        using var detached = ExecutionContext.SuppressFlow();
        _ = Task.Run(async () =>
        {
            try { await actUnderItsToken(() => BeginQueuedAsync(runId, pipelineId, callRecordId, CancellationToken.None)); }
            catch (Exception ex) { _logger.LogError(ex, "Queued run {RunId} of pipeline {PipelineId} failed to run", runId, pipelineId); }
            finally { LeavePlace(pipelineId, runId); }
        });
    }

    private async Task<PipelineRunResult> BeginOnceHandedOverAsync(
        Guid runId, Guid pipelineId, Guid? callRecordId, TaskCompletionSource handedOver, CancellationToken cancellationToken)
    {
        try
        {
            await handedOver.Task.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try { await CancelQueuedAsync(runId); }
            finally
            {
                if (!handedOver.TrySetCanceled(CancellationToken.None)) LeavePlace(pipelineId, runId);
            }
            throw;
        }
        try { return await BeginQueuedAsync(runId, pipelineId, callRecordId, cancellationToken); }
        finally { LeavePlace(pipelineId, runId); }
    }

    private async Task CancelQueuedAsync(Guid runId)
    {
        using var turn = await _turns.TakeAsync(runId, CancellationToken.None);
        if (await _gateway.ReadRunRecordAsync(runId, CancellationToken.None) is { Status: RunStatus.Queued } record)
            await EndRunAsync(record, RunStatus.Cancelled, "The caller waiting for the run went away while it was queued.", CancellationToken.None);
    }

    // Read back from its record, so a queued run holds only identifiers here. A run that ended while it was queued is
    // passed over.
    private async Task<PipelineRunResult> BeginQueuedAsync(Guid runId, Guid pipelineId, Guid? callRecordId, CancellationToken cancellationToken)
    {
        try
        {
            using var turn = await _turns.TakeAsync(runId, CancellationToken.None);
            var record = await UntilTheModelAnswersAsync(pipelineId, () => _gateway.ReadRunRecordAsync(runId, CancellationToken.None),
                _stops.GetOrAdd(runId, _ => NewStop()).Task);
            if (record is null && StopOf(runId) is { } stop)
            {
                await RecordStoppedAsync(runId, callRecordId, stop, CancellationToken.None);
                return PipelineRunResult.Failed(runId, pipelineId, RunStatus.StoppedBecause(stop.Reason));
            }
            if (record is not { Status: RunStatus.Queued })
                return PipelineRunResult.Failed(runId, pipelineId, "The run never began: " + (
                    record is not null ? $"it was {record.Status} while it was queued."
                    : _shuttingDown.Task.IsCompleted ? "the orchestrator is stopping."
                    : "the model no longer holds it."));

            var (dag, refusal) = await LoadAsync(pipelineId, CancellationToken.None, new Start(record.Parameters, record.Rehearsal));
            if (dag is not null)
            {
                try { await _gateway.BeginQueuedRunAsync(runId, CancellationToken.None); }
                catch (Exception error)
                {
                    _logger.LogError(error, "Queued run {RunId} of pipeline {PipelineId} could not be recorded as begun, so it does not run", runId, pipelineId);
                    (dag, refusal) = (null, error.Message);
                }
            }
            if (dag is null)
            {
                await EndRunAsync(record, RunStatus.Refused, refusal!, CancellationToken.None);
                return PipelineRunResult.Failed(runId, pipelineId, refusal!);
            }
            return await SweepAsync(runId, dag, record.Parameters, new Progress(Clock), record.Rehearsal, record.CallRecordId, cancellationToken);
        }
        // The caller leaves the place, once it has logged a failure, so the log reads in the order things happened.
        finally
        {
            _stops.TryRemove(runId, out _);
        }
    }

    // On start, once the runs that had begun are carried on, so those hold their places first. The model's token is
    // read when each run begins, because a token renewed while the run waited is the one the model accepts.
    public async Task<int> RecoverQueuedAsync(HeldRunsListing listing, Func<string?>? tokenOfItsModel = null)
    {
        var queued = listing.Queued;
        foreach (var run in queued)
        {
            if (run.PipelineId is not { } pipelineId)
            {
                await RefuseQueuedRunOfADeletedPipelineAsync(run.RunId);
                continue;
            }
            _places.JoinAgain(pipelineId, run.RunId, run.QueueNumber,
                () => BeginInBackground(run.RunId, pipelineId, run.CallRecordId,
                    work => tokenOfItsModel?.Invoke() is { } token ? MyceliumModelToken.ActingForAsync(token, work) : work()));
        }
        foreach (var pipelineId in queued.Select(run => run.PipelineId).OfType<Guid>().Distinct())
            await HandOverAsync(pipelineId);
        return queued.Count;
    }

    private async Task RefuseQueuedRunOfADeletedPipelineAsync(Guid runId)
    {
        try
        {
            using var turn = await _turns.TakeAsync(runId, CancellationToken.None);
            if (await _gateway.ReadRunRecordAsync(runId, CancellationToken.None) is { Status: RunStatus.Queued } record)
                await EndRunAsync(record, RunStatus.Refused, PipelineDeleted, CancellationToken.None);
        }
        catch (Exception ex) { _logger.LogError(ex, "Queued run {RunId}, whose pipeline is deleted, could not be recorded refused", runId); }
    }

    private void Report(Guid runId, Guid? callRecordId, string status, string? error)
    {
        if (callRecordId is { } callRecord)
            _ = _reports.SendAsync(runId, callRecord, CallReporter.ReportFor(status, error));
    }

    public Task<HeldRunsListing> ListHeldRunsAsync(CancellationToken cancellationToken) => _gateway.ListHeldRunsAsync(cancellationToken);

    public int SendOwedReports(HeldRunsListing listing) => _reports.SendOwed(listing.Owed);

    public Task<StopDelivery> ReadStopDeliveryAsync(Guid relationshipId, CancellationToken cancellationToken) =>
        _gateway.ReadStopDeliveryAsync(relationshipId, cancellationToken);

    // A run whose sweep is under way here stops at its next step, or at once from a pause between attempts, and its
    // sweep records the stop. A run waiting for a state, or left running by an orchestrator that stopped, has no sweep
    // to see it, so it is ended here under its turn: each node not finished recorded stopped, a waiting node's watch
    // retracted in that same write.
    // Every run is told before any turn is waited for, and each is ended on its own, so a run in the middle of a
    // long call holds up none of the others. The stop is marked answered only once every run is ended, so a stop that
    // did not finish is done again on its next delivery.
    public async Task StopAsync(Guid stopRequestId, Guid targetId, Guid stopRelationshipId, CancellationToken cancellationToken)
    {
        var request = await _gateway.StopRequestedAsync(stopRequestId, targetId, cancellationToken);
        foreach (var runId in request.Runs)
            _stops.GetOrAdd(runId, _ => NewStop()).TrySetResult(request);
        await Task.WhenAll(request.Runs.Select(runId => EndUnlessItsSweepDoesAsync(runId, request, cancellationToken)));
        await _gateway.MarkStopAnsweredAsync(stopRelationshipId, cancellationToken);
    }

    private async Task EndUnlessItsSweepDoesAsync(Guid runId, StopRequested request, CancellationToken cancellationToken)
    {
        try
        {
            using var turn = await _turns.TakeAsync(runId, cancellationToken);
            if (await _gateway.ReadRunRecordAsync(runId, cancellationToken) is { } record && !RunStatus.IsFinished(record.Status))
                await EndStoppedRunAsync(record, request, cancellationToken);
        }
        finally
        {
            _stops.TryRemove(runId, out _);
        }
    }

    private async Task EndStoppedRunAsync(RunRecord record, StopRequested request, CancellationToken cancellationToken)
    {
        var (dag, _) = await LoadAsync(record.PipelineId, cancellationToken);
        var nodes = dag?.Nodes.Select(node => (node.NodeId, node.Name)) ?? record.Nodes.Keys.Select(nodeId => (nodeId, nodeId.ToString()));
        await CancelUnfinishedNodeRunsAsync(record, nodes, request.Reason, cancellationToken);
        await RecordStoppedAsync(record.RunId, record.CallRecordId, request, cancellationToken);
    }

    private async Task CancelUnfinishedNodeRunsAsync(
        RunRecord record, IEnumerable<(Guid NodeId, string Name)> nodes, string reason, CancellationToken cancellationToken)
    {
        foreach (var (nodeId, name) in nodes)
        {
            record.Nodes.TryGetValue(nodeId, out var recorded);
            if (recorded is not null && RunStatus.IsFinished(recorded.Status)) continue;
            await PersistStatusAsync(record.RunId, new NodeRunResult(nodeId, name, RunStatus.Cancelled, NoOutputs, reason), cancellationToken,
                recorded?.Watching);
        }
        await EndRunsOfDeletedNodesAsync(record, RunStatus.Cancelled, reason, cancellationToken);
    }

    private async Task EndRunsOfDeletedNodesAsync(RunRecord record, string status, string error, CancellationToken cancellationToken)
    {
        foreach (var (nodeRunId, nodeRun) in record.OfDeletedNodes)
            if (!RunStatus.IsFinished(nodeRun.Status))
                await BestEffort(() => _gateway.SetStatusOfADeletedNodesRunAsync(nodeRunId, status, error, nodeRun.Watching, cancellationToken),
                    "end the run of a deleted node");
    }

    private async Task RecordStoppedAsync(Guid runId, Guid? callRecordId, StopRequested request, CancellationToken cancellationToken)
    {
        await BestEffort(() => _gateway.SetRunStatusAsync(runId, RunStatus.Cancelled, cancellationToken, request.Reason,
            heldUntilReported: callRecordId is not null), "set run stopped");
        await RelateStoppedByAsync(runId, request, cancellationToken);
        Report(runId, callRecordId, RunStatus.Cancelled, request.Reason);
    }

    private async Task RelateStoppedByAsync(Guid runId, StopRequested stop, CancellationToken cancellationToken)
    {
        if (stop.RequestId is { } requestId)
            await BestEffort(() => _gateway.RelateStoppedByAsync(runId, requestId, cancellationToken), "relate the stop");
    }

    private static TaskCompletionSource<StopRequested> NewStop() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private StopRequested? StopOf(Guid runId) =>
        _stops.TryGetValue(runId, out var stop) && stop.Task.IsCompletedSuccessfully ? stop.Task.Result : null;

    // What a run is judged against when it starts, beside its drawing.
    private sealed record Start(JsonElement Parameters, bool Rehearsal);

    // The answer to a node run's wait: it succeeds with the outputs its service answered before the wait, and the run
    // carries on from its record. Nothing is called a second time.
    public Task<ResumeOutcome> ResumeAsync(Guid runId, Guid nodeId, CancellationToken cancellationToken) =>
        EndWaitAsync(runId, nodeId, expired: false, callFailedWith: null, cancellationToken);

    public async Task<int> ExpireDueWaitsAsync(CancellationToken cancellationToken)
    {
        var due = Deadlines.TakeDue(Clock.GetUtcNow()).Concat(RealTimeDeadlines.TakeDue(_real.GetUtcNow())).ToList();
        foreach (var (runId, nodeId) in due)
        {
            try { await EndWaitAsync(runId, nodeId, expired: true, callFailedWith: null, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Ending the wait of node {NodeId} in run {RunId} once its time passed failed", nodeId, runId);
            }
        }
        return due.Count;
    }

    public int WaitsHeldWithATimeLimit => Deadlines.Count + RealTimeDeadlines.Count;

    private void ReleaseDeadline(Guid runId, Guid nodeId)
    {
        Deadlines.Release(runId, nodeId);
        RealTimeDeadlines.Release(runId, nodeId);
    }

    // A wait left because the orchestrator is stopping stays in the model, where the next start's recovery finds it.
    private async Task<ResumeOutcome> EndWaitAsync(Guid runId, Guid? waitingNodeId, bool expired, string? callFailedWith, CancellationToken cancellationToken)
    {
        if (!await Beginnings.UntilSettledAsync(cancellationToken)) return ResumeOutcome.NothingWaiting;
        using var turn = await _turns.TakeAsync(runId, cancellationToken);
        var record = await _gateway.ReadRunRecordAsync(runId, cancellationToken);
        if (record is null) return ResumeOutcome.NothingWaiting;
        if (waitingNodeId is not { } nodeId || !record.Nodes.TryGetValue(nodeId, out var held))
        {
            if (RunStatus.IsFinished(record.Status) || record.OfDeletedNodes.All(nodeRun => nodeRun.Record.Status != RunStatus.Waiting))
                return ResumeOutcome.NothingWaiting;
            await FailRunAsync(record, WaitedAtADeletedNode, cancellationToken);
            return ResumeOutcome.Resumed;
        }
        if (held.Status != RunStatus.Waiting) return ResumeOutcome.NothingWaiting;
        ReleaseDeadline(runId, nodeId);

        var (dag, refusal) = await LoadAsync(record.PipelineId, cancellationToken);
        if (dag is null)
        {
            await FailRunAsync(record, refusal!, cancellationToken);
            return ResumeOutcome.Resumed;
        }

        var (progress, cannotResume) = ProgressFrom(dag, record, "resume");
        if (cannotResume is not null)
        {
            await FailRunAsync(record, cannotResume, cancellationToken);
            return ResumeOutcome.Resumed;
        }

        var watch = progress.Watches.Remove(nodeId, out var watching) ? watching : new Watch(null, null);
        var resumed = expired
            ? progress.Waiting[nodeId] with { Status = RunStatus.Failed, Awaits = null, Error = WaitedTooLong(dag.Node(nodeId)!, record, watch) }
            : callFailedWith is not null
                ? progress.Waiting[nodeId] with { Status = RunStatus.Failed, Awaits = null, Error = callFailedWith }
                : progress.Waiting[nodeId] with { Status = RunStatus.Succeeded, Awaits = null };
        if (resumed.Status == RunStatus.Succeeded && dag.Node(nodeId) is { Follows: { } followed } waitNode)
            resumed = await WithWhatItReachesAsync(resumed, followed, watch.AwaitedId ?? AwaitedThroughItsPort(dag, waitNode, record), cancellationToken);
        progress.Waiting.Remove(nodeId);
        var carriedOn = progress.Settle(dag, resumed);
        if (resumed.Status == RunStatus.Succeeded)
            await BestEffort(() => _gateway.ResumeFromWaitAsync(record.RunId, nodeId, resumed.Name, resumed.Outputs, resumed.Decision, watch, cancellationToken),
                "resume the node run");
        else
        {
            await BestEffort(() => _gateway.SetNodeRunStatusAsync(record.RunId, nodeId, resumed.Name, resumed.Status, resumed.Error, cancellationToken,
                outputs: resumed.Outputs, watch: watch), "fail the wait");
            if (!carriedOn && AnswerReachingNoWire(dag, resumed) is { } unhandled)
            {
                await FailRunAsync(record, unhandled, cancellationToken);
                return ResumeOutcome.Resumed;
            }
        }

        await SweepAsync(record.RunId, dag, record.Parameters, progress, record.Rehearsal, record.CallRecordId, cancellationToken);
        return ResumeOutcome.Resumed;
    }

    // The run's subject is named when it is the Thing waited for, which a wait for the subject's own state always is.
    private static string WaitedTooLong(DagNode node, RunRecord record, Watch watch)
    {
        var howLong = node.Waits!.Limit is { } limit ? $"{limit.TotalMinutes:0} model minutes" : $"{node.Waits.RealLimit!.Value.TotalMinutes:0} real minutes";
        var awaited = watch.AwaitedId is { } id && SubjectCarriedBy(record.Parameters) is { } subject && subject.Id == id ? $"'{subject.Name}'"
            : watch.AwaitedId is { } other ? $"Thing {other}" : "its Thing";
        return $"'{node.Name}' waited {howLong} for {awaited} to enter '{node.Waits.RangeName}', and it did not.";
    }

    private async Task<NodeRunResult> WithWhatItReachesAsync(NodeRunResult resumed, FollowedPredicate followed, Guid? awaitedId, CancellationToken cancellationToken)
    {
        if (awaitedId is not { } awaited)
            return resumed with { Status = RunStatus.Failed, Error = $"'{resumed.Name}' waited for a Thing the model no longer names, so what it reaches along '{followed.Name}' could not be read." };
        try
        {
            var reached = await _gateway.ReachedAlongAsync(awaited, followed.Id, cancellationToken);
            return resumed with
            {
                Outputs = new Dictionary<string, JsonElement>(resumed.Outputs)
                {
                    [ModelNames.Reached] = JsonSerializer.SerializeToElement(reached.Select(thing => new { id = thing.Id, name = thing.Name })),
                },
            };
        }
        catch (Exception ex)
        {
            return resumed with { Status = RunStatus.Failed, Error = $"'{resumed.Name}' could not read what the Thing it waited for reaches along '{followed.Name}': {ex.Message}" };
        }
    }

    // True when the Thing is a node run, whose wait the platform answered. Its run carries on once the sweep holding it,
    // if one is, lets go: along the fail wire when the answer carries the error of a call that failed for good.
    public async Task<bool> TakesAsAnAnswerAsync(Guid thingId, string? callFailedWith, AnswerTimings timings, CancellationToken cancellationToken)
    {
        if (await timings.TimeAsync("looking up the node run", () => _gateway.NodeRunAsync(thingId, cancellationToken)) is not { } nodeRun)
            return false;
        _ = Task.Run(async () =>
        {
            try { await EndWaitAsync(nodeRun.RunId, nodeRun.NodeId, expired: false, callFailedWith, CancellationToken.None); }
            catch (Exception ex) { _logger.LogError(ex, "Resuming run {RunId} from node run {NodeRunId} failed", nodeRun.RunId, thingId); }
        });
        return true;
    }

    // On start: a wait the platform answered while this orchestrator was away resumes its run, one the platform is still
    // answering is left to it, and one whose watch lost a relationship is watched again.
    public async Task<RecoveredWaits> RecoverWaitsAsync(HeldRunsListing listing, CancellationToken cancellationToken)
    {
        var resumed = 0;
        var watchedAgain = 0;
        foreach (var wait in listing.Waits)
        {
            if (wait.Answer == WaitAnswer.Done || wait.NodeId is not { } nodeId)
            {
                if (await EndWaitAsync(wait.RunId, wait.NodeId, expired: false, wait.CallFailedWith, cancellationToken) == ResumeOutcome.Resumed) resumed++;
                continue;
            }
            if (wait.Watching.Until is { } until) Deadlines.Hold(wait.RunId, nodeId, until);
            if (wait.Watching.RealUntil is { } realUntil) RealTimeDeadlines.Hold(wait.RunId, nodeId, realUntil);
            if (wait.Answer == WaitAnswer.Underway || wait.Watching.IsWhole) continue;
            if (await WatchAgainAsync(wait, nodeId, cancellationToken)) watchedAgain++;
        }
        return new RecoveredWaits(resumed, watchedAgain);
    }

    private async Task<bool> WatchAgainAsync(HeldWait wait, Guid nodeId, CancellationToken cancellationToken)
    {
        using var turn = await _turns.TakeAsync(wait.RunId, cancellationToken);
        var record = await _gateway.ReadRunRecordAsync(wait.RunId, cancellationToken);
        if (record is null) return false;
        var (dag, refusal) = await LoadAsync(record.PipelineId, cancellationToken);
        var node = dag?.Node(nodeId);
        var name = node?.Name ?? nodeId.ToString();

        string failure;
        if (dag is null)
            failure = refusal!;
        else if (node?.Waits is not { } waits)
            failure = $"'{name}' no longer waits for a state, so nothing could resume it.";
        else if ((wait.Watching.AwaitedId ?? AwaitedThroughItsPort(dag, node, record)) is not { } awaited)
            failure = $"'{name}' waited for a Thing the model no longer names, so nothing could resume it.";
        else
        {
            try
            {
                await _gateway.SetNodeRunStatusAsync(record.RunId, node.NodeId, name, RunStatus.Waiting, null, cancellationToken,
                    watch: new Watch(awaited, waits.RangeId, wait.Watching.Until, wait.Watching.RealUntil));
                return true;
            }
            catch (Exception ex)
            {
                failure = $"'{name}' cannot wait: {ex.Message}";
            }
        }
        ReleaseDeadline(record.RunId, nodeId);
        await BestEffort(() => _gateway.SetNodeRunStatusAsync(record.RunId, nodeId, name, RunStatus.Failed, failure, cancellationToken,
            watch: wait.Watching), "fail the wait");
        await FailRunAsync(record, failure, cancellationToken);
        return false;
    }

    // The Thing that reached the node's waiting port, read from the records of the nodes before it as the sweep read it.
    private Guid? AwaitedThroughItsPort(PipelineDag dag, DagNode node, RunRecord record)
    {
        var (progress, _) = ProgressFrom(dag, record, "wait");
        try
        {
            return AssembleInputs(dag, node, DeliveredInto(dag, node, progress.Deliveries), record.Parameters)
                .TryGetValue(node.Waits!.PortName, out var reaching) ? ThingNamedBy(reaching)?.Id : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not read the Thing reaching '{Node}' in run {RunId}", node.Name, record.RunId);
            return null;
        }
    }

    // On start: a run with a node or item paused between attempts, or caught in the middle of a call, carries on from its
    // record, its next attempt numbered after the ones made, or is failed with the reason it cannot. Answers how many runs
    // were carried on.
    public async Task<int> RecoverUnfinishedAsync(HeldRunsListing listing, CancellationToken cancellationToken)
    {
        var carriedOn = 0;
        var seen = new HashSet<Guid>();
        foreach (var trying in listing.Unfinished)
        {
            if (!seen.Add(trying.RunId)) continue;
            using var turn = await _turns.TakeAsync(trying.RunId, cancellationToken);
            var record = await _gateway.ReadRunRecordAsync(trying.RunId, cancellationToken);
            // A run that ended while one of its node runs still said running, as an older orchestrator could leave it,
            // is not called again.
            if (record is null || RunStatus.IsFinished(record.Status)) continue;
            var (dag, refusal) = await LoadAsync(record.PipelineId, cancellationToken);
            var (progress, cannotGoOn) = dag is null ? (null, refusal) : ProgressFrom(dag, record, "be carried on");
            var failure = cannotGoOn;

            if (failure is not null)
            {
                if (trying.NodeId is { } nodeId)
                    await BestEffort(() => _gateway.SetNodeRunStatusAsync(record.RunId, nodeId, dag?.Node(nodeId)?.Name ?? nodeId.ToString(), RunStatus.Interrupted,
                        failure, cancellationToken), "mark the caught node interrupted");
                await FailRunAsync(record, failure, cancellationToken, runsOfDeletedNodesEndAs: RunStatus.Interrupted);
                continue;
            }

            carriedOn++;
            // Taken before this answers, so the queued runs recovered next find the place held.
            _places.Take(dag!.PipelineId, record.RunId, dag.RunsAtOnce);
            _ = Task.Run(async () =>
            {
                try
                {
                    using var ownTurn = await _turns.TakeAsync(record.RunId, CancellationToken.None);
                    await SweepAsync(record.RunId, dag!, record.Parameters, progress!, record.Rehearsal, record.CallRecordId, CancellationToken.None);
                }
                catch (Exception ex) { _logger.LogError(ex, "Carrying on run {RunId} from its trying node failed", record.RunId); }
            });
        }
        return carriedOn;
    }

    // A person's word that a call a restart caught may be made again stands in for the mark on its service. Answers
    // why the run cannot be carried on, or nothing once it is carrying on.
    public async Task<string?> CarryOnAsync(Guid runId, CancellationToken cancellationToken)
    {
        if (!await Beginnings.UntilSettledAsync(cancellationToken)) return Stopping;
        using var turn = await _turns.TakeAsync(runId, cancellationToken);
        var record = await _gateway.ReadRunRecordAsync(runId, cancellationToken);
        if (record is null || !StoppedByARestart(record)) return NotStoppedByARestart(runId);
        if (record.RepeatedBy is { } repeatedBy) return StartedAgain(runId, repeatedBy);
        var (dag, refusal) = await LoadAsync(record.PipelineId, cancellationToken);
        if (dag is null) return refusal;
        var (progress, cannotGoOn) = ProgressFrom(dag, record, "be carried on", aPersonSaysCaughtCallsMayBeMadeAgain: true);
        if (cannotGoOn is not null) return cannotGoOn;

        await _gateway.SetRunStatusAsync(runId, RunStatus.Running, cancellationToken, error: string.Empty);
        _ = Task.Run(async () =>
        {
            try
            {
                using var ownTurn = await _turns.TakeAsync(runId, CancellationToken.None);
                await SweepAsync(runId, dag, record.Parameters, progress, record.Rehearsal, record.CallRecordId, CancellationToken.None);
            }
            catch (Exception ex) { _logger.LogError(ex, "Carrying on run {RunId} for a person failed", runId); }
        });
        return null;
    }

    // The fresh run is recorded under the run's turn before the person is answered, so a second ask finds it and is refused.
    public async Task<(Guid? RunId, string? Refusal)> StartAgainAsync(Guid runId, CancellationToken cancellationToken)
    {
        if (!await Beginnings.UntilSettledAsync(cancellationToken)) return (null, Stopping);
        using var turn = await _turns.TakeAsync(runId, cancellationToken);
        var record = await _gateway.ReadRunRecordAsync(runId, cancellationToken);
        if (record is null || !StoppedByARestart(record)) return (null, NotStoppedByARestart(runId));
        if (record.RepeatedBy is { } repeatedBy) return (null, StartedAgain(runId, repeatedBy));

        var (dag, refusal) = await LoadAsync(record.PipelineId, cancellationToken, new Start(record.Parameters, record.Rehearsal));
        if (dag is null) return (null, refusal);

        var fresh = Guid.NewGuid();
        var freshTurn = await _turns.TakeAsync(fresh, cancellationToken);
        var queueNumber = TakePlaceOrQueue(dag, fresh, callRecordId: null, handedOver: null);
        var recorded = false;
        var sweeping = false;
        try
        {
            await _gateway.CreateRunAsync(fresh, dag.PipelineId, cancellationToken, parameters: record.Parameters, rehearsal: record.Rehearsal, repeats: runId,
                queueNumber: queueNumber);
            recorded = true;
            if (queueNumber is not null) return (fresh, null);
            sweeping = true;
            _ = Task.Run(async () =>
            {
                using var ownTurn = freshTurn;
                try { await SweepAsync(fresh, dag, record.Parameters, new Progress(Clock), record.Rehearsal, null, CancellationToken.None); }
                catch (Exception ex) { _logger.LogError(ex, "Starting run {RunId} again as {FreshRunId} failed", runId, fresh); }
            });
            return (fresh, null);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(error, "Run {RunId} could not be started again, because its fresh run could not be recorded", runId);
            return (null, error.Message);
        }
        finally
        {
            if (!recorded) LeavePlace(dag.PipelineId, fresh);
            if (!sweeping) freshTurn.Dispose();
        }
    }

    private static bool StoppedByARestart(RunRecord record) =>
        record.Status == RunStatus.Failed && record.HasAnInterruptedNodeRun;

    private static string NotStoppedByARestart(Guid runId) =>
        $"Run {runId} is not one a restart of the orchestrator stopped part way through a call.";

    private static string StartedAgain(Guid runId, Guid repeatedBy) => $"Run {runId} was started again as run {repeatedBy}.";

    private const string PipelineDeleted = "The run's pipeline is deleted.";
    private const string WaitedAtADeletedNode = "The node the run waited at is deleted, so nothing could resume it.";

    private async Task<(PipelineDag? Dag, string? Refusal)> LoadAsync(Guid? pipelineOfTheRun, CancellationToken cancellationToken, Start? start = null)
    {
        if (pipelineOfTheRun is not { } pipelineId) return (null, PipelineDeleted);
        PipelineDag dag;
        try
        {
            var graph = await _gateway.LoadPipelineSubgraphAsync(pipelineId, cancellationToken);
            dag = PipelineDagBuilder.Build(graph, pipelineId);
        }
        catch (PipelineModelException ex)
        {
            return (null, ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load pipeline {PipelineId}", pipelineId);
            return (null, $"Failed to load pipeline: {ex.Message}");
        }

        var reasons = DagValidator.Validate(dag).ToList();
        if (start is not null)
        {
            reasons.AddRange(DagValidator.UnfilledByParameters(dag, start.Parameters));
            if (!dag.Published && !start.Rehearsal)
                reasons.Add($"'{dag.Name}' is a draft, so it runs only as a rehearsal.");
        }
        return reasons.Count == 0 ? (dag, null) : (null, "Pipeline is invalid: " + string.Join(" ", reasons));
    }

    // What a sweep has settled so far: a fresh run starts with nothing, a resumed one with its record.
    private sealed class Progress(TimeProvider clock)
    {
        public Dictionary<Guid, NodeRunResult> Results { get; } = new();
        // Keyed by the wire itself, since two wires between the same ports are equal as values.
        public Dictionary<DagWire, WireDelivery> Deliveries { get; } = new(ReferenceEqualityComparer.Instance);
        public Dictionary<Guid, NodeRunResult> Waiting { get; } = new();
        // The watch each waiting node holds, which any write ending its wait retracts.
        public Dictionary<Guid, Watch> Watches { get; } = new();
        // Nodes read back mid-trying, with the attempts their record holds, so the next attempt is numbered after them.
        public Dictionary<Guid, IReadOnlyList<AttemptRecord>> Trying { get; } = new();
        // Once-per-item nodes read back part way through, with each item's record by its number.
        public Dictionary<Guid, IReadOnlyDictionary<int, NodeRecord>> ItemsMade { get; } = new();
        public Dictionary<Guid, int> TimesAsked { get; } = new();

        // An attempt carries its own number, so only a step that makes none is counted here.
        public int? AskedOnceMore(DagNode node) =>
            node is { ProposesWrites: true, Retries: null } ? TimesAsked[node.NodeId] = TimesAsked.GetValueOrDefault(node.NodeId) + 1 : null;

        // The steps before a save that calculate again: each one startsWith holds for and every step between it and the save.
        // A step whose path was not taken is judged again too, because the new answers may take it.
        public (IReadOnlyList<DagNode> Steps, string? Refusal) StepsToCalculateAgain(PipelineDag dag, DagNode save, Func<DagNode, bool> startsWith)
        {
            bool NotTaken(DagNode node) => Results.TryGetValue(node.NodeId, out var result) && result.Status == RunStatus.NotTaken;
            bool HasAnswered(DagNode node) => !NotTaken(node) && (Results.ContainsKey(node.NodeId) || ItemsMade.ContainsKey(node.NodeId));
            bool HasBegun(DagNode node) => HasAnswered(node) || Trying.ContainsKey(node.NodeId) || Waiting.ContainsKey(node.NodeId);

            var before = Upstream(dag, save.NodeId);
            var first = dag.Nodes.Where(node => before.Contains(node.NodeId) && HasBegun(node) && startsWith(node))
                .Select(node => node.NodeId).ToHashSet();
            if (first.Count == 0) return ([], null);

            var after = Downstream(dag, first);
            var again = dag.Nodes.Where(node => first.Contains(node.NodeId) || after.Contains(node.NodeId) && before.Contains(node.NodeId)).ToList();
            if (again.FirstOrDefault(node => Waiting.ContainsKey(node.NodeId)) is { } waiting)
                return ([], $"'{waiting.Name}' is waiting for its Thing");
            if (again.FirstOrDefault(node => HasAnswered(node) && !node.ProposesWrites && !node.MayBeCalledAgain) is { } calledOnce)
                return ([], $"'{calledOnce.Name}' may not be called again");
            return ([.. again.Union(dag.Nodes.Where(node => after.Contains(node.NodeId) && NotTaken(node)))], null);
        }

        // Attempts already made are kept, so the next ones are numbered after them.
        public void TakeBack(PipelineDag dag, IEnumerable<DagNode> steps)
        {
            foreach (var id in steps.Select(step => step.NodeId))
            {
                var attemptsByItem = AttemptsByItemOf(id);
                if (attemptsByItem.Count > 0)
                    ItemsMade[id] = attemptsByItem.ToDictionary(item => item.Key, item => new NodeRecord(RunStatus.Trying, NoOutputs, item.Value));
                else if (Results.TryGetValue(id, out var settled))
                    Trying[id] = settled.AttemptsMade;
                Results.Remove(id);
                foreach (var wire in dag.WiresOutOf(id)) Deliveries.Remove(wire);
            }
        }

        public StepTakenBack ToTakeBack(DagNode step) => new(step.NodeId, step.Name, [.. AttemptsByItemOf(step.NodeId).Keys]);

        // Holds the items of every round, because a later round may hand out an item the last one did not.
        private Dictionary<int, IReadOnlyList<AttemptRecord>> AttemptsByItemOf(Guid stepId)
        {
            var attempts = ItemsMade.TryGetValue(stepId, out var made) ? made.ToDictionary(item => item.Key, item => item.Value.AttemptsMade) : [];
            foreach (var item in Results.GetValueOrDefault(stepId)?.Items ?? [])
                if (item.Number is { } number && (item.AttemptsMade.Count > 0 || !attempts.ContainsKey(number.Index)))
                    attempts[number.Index] = item.AttemptsMade;
            return attempts;
        }

        public IEnumerable<int> ItemsNotHandedOutAgain(NodeRunResult ended)
        {
            if (!ItemsMade.TryGetValue(ended.NodeId, out var made)) return [];
            var handedOut = (ended.Items ?? []).Select(item => item.Number?.Index).ToHashSet();
            return made.Where(item => item.Value.Status == RunStatus.Trying && !handedOut.Contains(item.Key)).Select(item => item.Key);
        }

        // Answers whether anything carried on from the node, so an answer that reaches no wire can end the run.
        public bool Settle(PipelineDag dag, NodeRunResult result)
        {
            Results[result.NodeId] = result;
            var carried = false;
            foreach (var (wire, delivery) in WireDeliveries.From(dag, dag.Node(result.NodeId)!, result, clock))
            {
                Deliveries[wire] = delivery;
                carried = true;
            }
            return carried;
        }
    }

    // A node with no record is one the run had not reached, which only a node behind a wait can be; any other
    // missing record means the run would have to call that node again to carry on. A node or item caught in the middle
    // of a call may already have reached its service, so it is called again only when its service says it may be.
    private (Progress Progress, string? CannotGoOn) ProgressFrom(PipelineDag dag, RunRecord record, string goingOn,
        bool aPersonSaysCaughtCallsMayBeMadeAgain = false)
    {
        var progress = new Progress(Clock);
        foreach (var node in dag.Nodes)
        {
            if (!record.Nodes.TryGetValue(node.NodeId, out var recorded)) continue;
            if (recorded.TimesAsked is { } asked) progress.TimesAsked[node.NodeId] = asked;
            var caught = recorded.Status is RunStatus.Running or RunStatus.Interrupted;
            var mayBeCalledAgain = node.MayBeCalledAgain || aPersonSaysCaughtCallsMayBeMadeAgain;
            if ((caught || recorded.Status == RunStatus.Trying) && recorded.Items is { Count: > 0 } items)
            {
                if (!mayBeCalledAgain && items.FirstOrDefault(item => item.Status == RunStatus.Running)?.Number is { } calling)
                    return (progress, $"'{node.Name}' was calling for item {calling.Index + 1} of {calling.Total} when the orchestrator stopped, " +
                                      $"and that call may have reached its service, which does not say it may be called again, so the run cannot {goingOn} without calling it again.");
                progress.ItemsMade[node.NodeId] = items.Where(item => item.Number is not null).ToDictionary(item => item.Number!.Index);
                continue;
            }
            if (caught)
            {
                if (node.Kind is DagNodeKind.Input or DagNodeKind.Output || mayBeCalledAgain)
                {
                    progress.Trying[node.NodeId] = recorded.AttemptsMade;
                    continue;
                }
                return (progress, node.Kind == DagNodeKind.Service
                    ? $"'{node.Name}' was calling its service when the orchestrator stopped, and that call may have reached its service, " +
                      $"which does not say it may be called again, so the run cannot {goingOn} without calling it again."
                    : $"'{node.Name}' was running when the orchestrator stopped, and what it does may already be done, so the run cannot {goingOn} without doing it again.");
            }
            // Kept for the attempts they made in an earlier round; the last round did not hand them out, so they answered nothing in it.
            var leftOut = recorded.Items?.Where(item => item.Status == RunStatus.NotTaken && item.Number is not null).ToDictionary(item => item.Number!.Index) ?? [];
            if (leftOut.Count > 0) progress.ItemsMade[node.NodeId] = leftOut;
            var itemsOfTheLastRound = recorded.Status == RunStatus.NotTaken ? null : recorded.Items?.Where(item => item.Status != RunStatus.NotTaken);
            var result = new NodeRunResult(node.NodeId, node.Name, recorded.Status, recorded.Outputs, recorded.Error,
                Items: itemsOfTheLastRound?.Select(item => new NodeRunResult(node.NodeId, node.Name, item.Status, item.Outputs, item.Error, Decision: item.Decision,
                    Number: item.Number) { AttemptsMade = item.AttemptsMade }).ToList(),
                Decision: recorded.Decision) { AttemptsMade = recorded.AttemptsMade };
            if (recorded.Status == RunStatus.Waiting)
            {
                progress.Waiting[node.NodeId] = result;
                if (recorded.Watching is { } watching) progress.Watches[node.NodeId] = watching;
                continue;
            }
            if (recorded.Status == RunStatus.Trying)
            {
                progress.Trying[node.NodeId] = recorded.AttemptsMade;
                continue;
            }
            progress.Settle(dag, result);
        }

        // No record holds what a step proposed, so a save not made yet has nothing to save until those steps calculate again.
        foreach (var save in dag.Nodes.Where(node => node.SavesProposals && !progress.Results.ContainsKey(node.NodeId)))
        {
            var (steps, refusal) = progress.StepsToCalculateAgain(dag, save, node =>
                (progress.Results.GetValueOrDefault(node.NodeId) ?? progress.Waiting.GetValueOrDefault(node.NodeId)) is { } result
                    ? LacksAProposal(result)
                    : node.ProposesWrites);
            if (refusal is not null)
                return (progress, $"The steps before '{save.Name}' must calculate again and {refusal}, so the run cannot {goingOn}.");
            progress.TakeBack(dag, steps);
        }

        if (record.OfDeletedNodes.Any(nodeRun => nodeRun.Record.Status is RunStatus.Running or RunStatus.Trying or RunStatus.Interrupted))
            return (progress, $"The node the run was at when the orchestrator stopped is deleted, so the run cannot {goingOn}.");

        var underWay = progress.Waiting.Keys.Concat(progress.Trying.Keys).Concat(progress.ItemsMade.Keys.Where(id => !progress.Results.ContainsKey(id))).ToHashSet();
        var behindAPause = Downstream(dag, underWay);
        var missing = dag.Nodes.FirstOrDefault(node => !progress.Results.ContainsKey(node.NodeId) && !underWay.Contains(node.NodeId)
            && !behindAPause.Contains(node.NodeId));
        return (progress, missing is null ? null : $"The record of '{missing.Name}' is missing, so the run cannot {goingOn} without running it again.");
    }

    private static bool LacksAProposal(NodeRunResult result) =>
        result.Outputs.Values.Any(SignedParts.LacksOne) || result.Items is { } items && items.Any(LacksAProposal);

    private static HashSet<Guid> Downstream(PipelineDag dag, IEnumerable<Guid> from) =>
        Reached(from, node => dag.WiresOutOf(node).Select(wire => wire.To.Node.NodeId));

    private static HashSet<Guid> Upstream(PipelineDag dag, Guid from) =>
        Reached([from], node => dag.WiresInto(node).Select(wire => wire.From.Node.NodeId));

    private static HashSet<Guid> Reached(IEnumerable<Guid> from, Func<Guid, IEnumerable<Guid>> next)
    {
        var reached = new HashSet<Guid>();
        var frontier = new Stack<Guid>(from);
        while (frontier.Count > 0)
            foreach (var node in next(frontier.Pop()))
                if (reached.Add(node))
                    frontier.Push(node);
        return reached;
    }

    private async Task<PipelineRunResult> SweepAsync(
        Guid rid, PipelineDag dag, JsonElement runParams, Progress progress, bool rehearsal, Guid? callRecordId, CancellationToken cancellationToken)
    {
        _places.Take(dag.PipelineId, rid, dag.RunsAtOnce);
        try
        {
            return await SweepUntilSettledAsync(rid, dag, runParams, progress, rehearsal, callRecordId, cancellationToken);
        }
        // A shutdown aborts every waiting caller too, and its runs are carried on by the recovery at the next start.
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && !_shuttingDown.Task.IsCompleted)
        {
            await EndForACallerThatWentAwayAsync(rid, dag);
            throw;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            _logger.LogError(error, "Run {RunId} of pipeline {PipelineId} failed as it ran", rid, dag.PipelineId);
            return PipelineRunResult.Failed(rid, dag.PipelineId, error.Message);
        }
        finally
        {
            _stops.TryRemove(rid, out _);
            LeavePlace(dag.PipelineId, rid);
        }
    }

    private async Task<PipelineRunResult> SweepUntilSettledAsync(
        Guid rid, PipelineDag dag, JsonElement runParams, Progress progress, bool rehearsal, Guid? callRecordId, CancellationToken cancellationToken)
    {
        var swept = await RunUntilNothingIsReadyAsync(rid, dag, runParams, progress, rehearsal, cancellationToken);
        // A service call cut short by the caller's going away comes back as a failure, and that is not why the run ends.
        cancellationToken.ThrowIfCancellationRequested();
        var (paused, ended) = await PauseWhileWaitingAsync(rid, dag, progress, swept, cancellationToken);
        if (paused is not null)
            return paused;
        using var ending = new CancellationTokenSource(EndingWritesLimit, _real);
        await RecordNeverReachedAsync(rid, dag, progress, ended, ending.Token);
        var closed = await CloseRunAsync(rid, dag, runParams, progress, rehearsal, callRecordId, ended, ending.Token);
        if (ending.IsCancellationRequested)
            _logger.LogError("Run {RunId}'s ending writes ran past {Seconds} s, so its record may not say how it ended", rid, EndingWritesLimit.TotalSeconds);
        return closed;
    }

    private async Task EndForACallerThatWentAwayAsync(Guid runId, PipelineDag dag)
    {
        using var ending = new CancellationTokenSource(EndingWritesLimit, _real);
        Exception? failure = null;
        try
        {
            if (await _gateway.ReadRunRecordAsync(runId, ending.Token) is { } record && !RunStatus.IsFinished(record.Status))
            {
                await CancelUnfinishedNodeRunsAsync(record, dag.Nodes.Select(node => (node.NodeId, node.Name)), CallerWentAway, ending.Token);
                await EndRunAsync(record, RunStatus.Cancelled, CallerWentAway, ending.Token);
            }
        }
        catch (Exception exception)
        {
            failure = exception;
        }
        if (failure is not null || ending.IsCancellationRequested)
            _logger.LogError(failure, "Run {RunId}, whose waiting caller went away, could not be recorded cancelled within {Seconds} s",
                runId, EndingWritesLimit.TotalSeconds);
    }

    private sealed record SweepEnd(bool Halted, string? Unhandled, StopRequested? Stopped, List<DagNode> Pending);

    private async Task<SweepEnd> RunUntilNothingIsReadyAsync(
        Guid rid, PipelineDag dag, JsonElement runParams, Progress progress, bool rehearsal, CancellationToken cancellationToken)
    {
        var results = progress.Results;
        var deliveries = progress.Deliveries;
        var halted = false;
        string? unhandled = null;
        StopRequested? stopped = null;

        bool Unsettled(DagNode node) => !results.ContainsKey(node.NodeId) && !progress.Waiting.ContainsKey(node.NodeId);

        var itemWires = new HashSet<DagWire>(dag.Wires.Where(wire => ItemWires.Carries(dag, wire)), ReferenceEqualityComparer.Instance);
        IEnumerable<DagWire> ItemWiresOutOf(DagNode node) => dag.WiresOutOf(node.NodeId).Where(itemWires.Contains);

        var itemsAlong = new Dictionary<DagWire, ItemsOnAWire>(ReferenceEqualityComparer.Instance);
        ItemsOnAWire ItemsAlong(DagWire wire) =>
            itemsAlong.TryGetValue(wire, out var items) ? items : itemsAlong[wire] = new ItemsOnAWire();

        // A node set to fail as a whole holds its items until every one has answered, so nothing runs for an item of a
        // node that then fails.
        bool SendsEachItemOn(DagNode node) =>
            string.Equals(node.OnItemError, ModelNames.OnItemErrorContinue, StringComparison.OrdinalIgnoreCase) && ItemWiresOutOf(node).Any();

        Action<NodeRunResult>? SendingEachItemOn(DagNode node)
        {
            if (!SendsEachItemOn(node)) return null;
            var sending = ItemWiresOutOf(node).Select(wire => (Wire: wire, Items: ItemsAlong(wire))).ToList();
            return item =>
            {
                foreach (var (wire, items) in sending)
                    if (WireDeliveries.ItemAlong(dag, wire, item, Clock) is { } numbered)
                        items.Send(numbered);
            };
        }

        void ReleaseItemsAlong(DagWire wire, NodeRunResult result, bool eachItemWentOn)
        {
            var items = ItemsAlong(wire);
            if (!eachItemWentOn)
                foreach (var item in WireDeliveries.ItemsAlong(dag, wire, result, Clock))
                    items.Send(item);
            items.End(handsOnNoItems: WireDeliveries.HandsOnNoItems(dag, wire, result, Clock));
        }

        void ReleaseItems(NodeRunResult result, bool eachItemWentOn)
        {
            foreach (var wire in ItemWiresOutOf(dag.Node(result.NodeId)!)) ReleaseItemsAlong(wire, result, eachItemWentOn);
        }

        foreach (var settled in results.Values.ToList())
            ReleaseItems(settled, eachItemWentOn: false);

        var pending = dag.Nodes.Where(Unsettled).ToList();

        // Saves that found something changed while a step before them was still calculating again for another save.
        var keptAside = new List<NodeRunResult>();
        var pauses = new List<(Task Over, IReadOnlyList<DagNode> CalculateAgain)>();
        using var pausesEnd = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        async Task CalculateAgainForAsync(NodeRunResult failedSave)
        {
            if (halted || StopOf(rid) is not null)
            {
                await EndTheSaveAsync(failedSave);
                return;
            }
            var save = dag.Node(failedSave.NodeId)!;
            var (steps, refusal) = progress.StepsToCalculateAgain(dag, save, node => node.ProposesWrites);
            if (refusal is null && steps.Any(step => !results.ContainsKey(step.NodeId)))
            {
                keptAside.Add(failedSave);
                return;
            }
            if (refusal is null && steps.Count > 0)
            {
                refusal = await WhyNotRecordedAsync(failedSave, steps);
                if (refusal is null)
                {
                    TakeBack(save, failedSave, steps);
                    return;
                }
            }
            await EndTheSaveAsync(refusal is null ? failedSave
                : failedSave with { Error = $"{failedSave.Error} The steps before it cannot calculate again: {refusal}." });
        }

        async Task<string?> WhyNotRecordedAsync(NodeRunResult failedSave, IReadOnlyList<DagNode> steps)
        {
            try
            {
                await _gateway.RecordCalculatingAgainAsync(rid, failedSave.NodeId, failedSave.AttemptsMade[^1], [.. steps.Select(progress.ToTakeBack)], cancellationToken);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Run {RunId} could not record that the steps before '{Save}' calculate again", rid, failedSave.Name);
                return $"the run's record could not say so ({ex.Message})";
            }
        }

        void TakeBack(DagNode save, NodeRunResult failedSave, IReadOnlyList<DagNode> steps)
        {
            progress.TakeBack(dag, steps);
            progress.Trying[save.NodeId] = failedSave.AttemptsMade;
            pauses.Add((PauseUntilAsync(rid, failedSave.CalculateAgainFrom!.Value, pausesEnd.Token), [.. steps, save]));
            // The steps have read the items handed to them before, so those are handed to them afresh.
            foreach (var wire in steps.SelectMany(step => dag.WiresInto(step.NodeId).Concat(dag.WiresOutOf(step.NodeId))).Where(itemWires.Contains).ToList())
            {
                itemsAlong.Remove(wire);
                if (results.TryGetValue(wire.From.Node.NodeId, out var settled)) ReleaseItemsAlong(wire, settled, eachItemWentOn: false);
            }
        }

        async Task EndTheSaveAsync(NodeRunResult failedSave)
        {
            await BestEffort(() => _gateway.RecordAttemptAsync(rid, failedSave.NodeId, null, failedSave.AttemptsMade[^1], cancellationToken), "record attempt");
            await SettleAsync(StopOf(rid) is { } stop ? failedSave with { Status = RunStatus.Cancelled, Outputs = NoOutputs, Error = stop.Reason } : failedSave);
        }

        async Task AskForTheSavesKeptAsideAsync()
        {
            var asking = keptAside.ToList();
            keptAside.Clear();
            foreach (var save in asking) await CalculateAgainForAsync(save);
        }

        Task TakeAsync(NodeRunResult result) => result.CalculateAgainFrom is null ? SettleAsync(result) : CalculateAgainForAsync(result);

        async Task SettleAsync(NodeRunResult result)
        {
            ReleaseItems(result, eachItemWentOn: result.Items is not null && SendsEachItemOn(dag.Node(result.NodeId)!));
            if (result.Status == RunStatus.Waiting)
            {
                var waits = dag.Node(result.NodeId)!.Waits!;
                var until = waits.Limit is { } limit ? Clock.GetUtcNow() + limit : (DateTimeOffset?)null;
                var realUntil = waits.RealLimit is { } realLimit ? _real.GetUtcNow() + realLimit : (DateTimeOffset?)null;
                progress.Waiting[result.NodeId] = result;
                progress.Watches[result.NodeId] = new Watch(result.Awaits!.Id, waits.RangeId, until, realUntil);
                if (until is { } due) Deadlines.Hold(rid, result.NodeId, due);
                if (realUntil is { } realDue) RealTimeDeadlines.Hold(rid, result.NodeId, realDue);
            }
            else if (!progress.Settle(dag, result) && AnswerReachingNoWire(dag, result) is { } reason)
            {
                halted = true;
                unhandled = reason;
            }
            if (result.Status == RunStatus.CannotRehearse)
                halted = true;
            if (result.Status == RunStatus.Cancelled)
                stopped ??= StopOf(rid);
            await PersistEndAsync(rid, progress, result, cancellationToken);
        }

        using var gate = new SemaphoreSlim(_maxConcurrency);
        var calling = new Dictionary<Task<NodeRunResult>, DagNode>();

        async Task TakeTheNextAnswerAsync()
        {
            var first = await Task.WhenAny(calling.Keys.Concat(pauses.Select(pause => pause.Over)));
            if (pauses.FindIndex(pause => pause.Over == first) is >= 0 and var ended)
            {
                pending.AddRange(pauses[ended].CalculateAgain);
                pauses.RemoveAt(ended);
                return;
            }
            var answered = (Task<NodeRunResult>)first;
            calling.Remove(answered);
            await TakeAsync(await answered);
        }

        try
        {
            while (!halted && stopped is null)
            {
                // The Output node calls nothing, so a run left with only it to reach has finished its work.
                if (StopOf(rid) is { } stop && pending.Any(node => node.Kind != DagNodeKind.Output))
                {
                    stopped = stop;
                    break;
                }

                await AskForTheSavesKeptAsideAsync();
                if (halted || stopped is not null) break;

                // A node behind a waiting one is not ready until the wait is over.
                bool Started(Guid nodeId) => calling.Values.Any(node => node.NodeId == nodeId);
                var ready = pending.Where(n => dag.WiresInto(n.NodeId).All(w =>
                    results.ContainsKey(w.From.Node.NodeId) || itemWires.Contains(w) && Started(w.From.Node.NodeId))).ToList();
                pending = pending.Except(ready).ToList();
                var fedWhileSending = ready.Where(n => dag.WiresInto(n.NodeId).Any(w => !results.ContainsKey(w.From.Node.NodeId))).ToList();

                // A node no wire carried into is on a path not taken: it is recorded and nothing is called for it, so a
                // node where paths meet runs once, from the paths that carried.
                var notTaken = ready.Except(fedWhileSending)
                    .Where(n => dag.WiresInto(n.NodeId).Any() && !dag.WiresInto(n.NodeId).Any(deliveries.ContainsKey)).ToList();
                foreach (var node in notTaken)
                {
                    var result = new NodeRunResult(node.NodeId, node.Name, RunStatus.NotTaken, NoOutputs, null);
                    progress.Settle(dag, result);
                    ReleaseItems(result, eachItemWentOn: false);
                    await PersistEndAsync(rid, progress, result, cancellationToken);
                }

                var starting = ready.Except(notTaken).ToList();
                foreach (var node in starting)
                {
                    var itemWire = dag.WiresInto(node.NodeId).FirstOrDefault(itemWires.Contains);
                    var items = itemWire is not null && (fedWhileSending.Contains(node) || deliveries.ContainsKey(itemWire)) ? ItemsAlong(itemWire) : null;
                    calling[RunNodeGuardedAsync(gate, dag, node, rid, DeliveredInto(dag, node, deliveries), runParams,
                        progress.Trying.TryGetValue(node.NodeId, out var made) ? made : [],
                        progress.ItemsMade.TryGetValue(node.NodeId, out var itemsMade) ? itemsMade : NoItemsMade,
                        rehearsal, items, SendingEachItemOn(node), progress.AskedOnceMore(node), cancellationToken)] = node;
                }

                if (notTaken.Count > 0 || starting.Any(node => ItemWiresOutOf(node).Any())) continue;
                if (calling.Count == 0 && pauses.Count == 0) break;
                await TakeTheNextAnswerAsync();
            }
            while (calling.Count > 0)
                await TakeTheNextAnswerAsync();
            pending.AddRange(pauses.SelectMany(pause => pause.CalculateAgain));
            foreach (var save in keptAside) await EndTheSaveAsync(save);
        }
        catch when (calling.Count > 0)
        {
            await ((Task)Task.WhenAll(calling.Keys)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw;
        }
        finally
        {
            await pausesEnd.CancelAsync();
        }
        return new SweepEnd(halted, unhandled, stopped, pending);
    }

    private async Task<(PipelineRunResult? Paused, SweepEnd Ended)> PauseWhileWaitingAsync(
        Guid rid, PipelineDag dag, Progress progress, SweepEnd ended, CancellationToken cancellationToken)
    {
        var results = progress.Results;
        if (!ended.Halted && ended.Stopped is null && progress.Waiting.Count > 0)
        {
            var failures = await WriteMissingRecordsAsync(rid, progress, cancellationToken);
            foreach (var failure in failures)
                await PersistStatusAsync(rid, failure, cancellationToken, progress.Watches.GetValueOrDefault(failure.NodeId));
            if (failures.Count == 0)
            {
                await BestEffort(() => _gateway.SetRunStatusAsync(rid, RunStatus.Waiting, cancellationToken), "set run waiting");
                var waits = progress.Waiting.Values.Select(wait =>
                    $"The run waits for {(wait.Awaits is { } thing ? $"'{thing.Name}'" : "its Thing")} to enter '{dag.Node(wait.NodeId)!.Waits!.RangeName}' at '{wait.Name}'.");
                return (new PipelineRunResult(rid, dag.PipelineId, false,
                    dag.Nodes.Where(node => results.ContainsKey(node.NodeId) || progress.Waiting.ContainsKey(node.NodeId))
                        .Select(node => results.TryGetValue(node.NodeId, out var settled) ? settled : progress.Waiting[node.NodeId]).ToList(),
                    string.Join(" ", waits)), ended);
            }
            return (null, ended with { Halted = true, Unhandled = failures[0].Error });
        }
        return (null, ended);
    }

    // Anything still pending, or waiting, was blocked by an upstream failure, or not reached because the run was stopped.
    private async Task RecordNeverReachedAsync(Guid rid, PipelineDag dag, Progress progress, SweepEnd ended, CancellationToken cancellationToken)
    {
        var results = progress.Results;
        var (_, _, stopped, pending) = ended;
        var pendingStatus = stopped is not null ? RunStatus.Cancelled : RunStatus.Skipped;
        foreach (var node in pending.Concat(progress.Waiting.Keys.Select(id => dag.Node(id)!)).Where(node => !results.ContainsKey(node.NodeId)))
        {
            var result = new NodeRunResult(node.NodeId, node.Name, pendingStatus, NoOutputs, stopped?.Reason);
            results[node.NodeId] = result;
            await PersistEndAsync(rid, progress, result, cancellationToken);
        }
    }

    private async Task<PipelineRunResult> CloseRunAsync(
        Guid rid, PipelineDag dag, JsonElement runParams, Progress progress, bool rehearsal, Guid? callRecordId, SweepEnd ended,
        CancellationToken cancellationToken)
    {
        var pipelineId = dag.PipelineId;
        var results = progress.Results;
        var deliveries = progress.Deliveries;
        var (_, unhandled, stopped, _) = ended;

        var outputNode = dag.Nodes.Single(n => n.Kind == DagNodeKind.Output);
        var failuresReachingTheEnd = dag.WiresInto(outputNode.NodeId)
            .Where(wire => deliveries.TryGetValue(wire, out var delivery) && delivery.CarriesAFail)
            .Select(wire => new DeliveredFailure(wire.From.Node.Name, wire.To.Port.PortName, results[wire.From.Node.NodeId].Error))
            .ToList();
        var verdict = OutputVerdict.Judge(
            outputNode, () => AssembleInputs(dag, outputNode, deliveries, runParams), failuresReachingTheEnd, Clock);
        var runStatus = stopped is not null ? RunStatus.Cancelled
            : unhandled is not null ? RunStatus.Failed
            : results.Values.Any(r => r.Status == RunStatus.CannotRehearse) ? RunStatus.CannotRehearse
            : !verdict.Passes ? RunStatus.Failed
            : rehearsal ? RunStatus.Rehearsed
            : RunStatus.Succeeded;
        var recordedError = stopped?.Reason ?? (runStatus == RunStatus.Failed ? unhandled ?? verdict.Reason : null);
        await BestEffort(() => _gateway.SetRunStatusAsync(rid, runStatus, cancellationToken, recordedError, heldUntilReported: callRecordId is not null),
            "set run status");
        if (stopped is not null) await RelateStoppedByAsync(rid, stopped, cancellationToken);
        Report(rid, callRecordId, runStatus, recordedError);

        var success = runStatus is RunStatus.Succeeded or RunStatus.Rehearsed;
        var ordered = dag.Nodes.Select(n => results[n.NodeId]).ToList();

        // The pipeline's published result: the Output boundary node's collected inputs. Persisted on the
        // PipelineRun Thing (so it reaches the change stream and can be read at a past instant) and returned
        // to the caller.
        JsonElement? runResult = null;
        if (success && results[outputNode.NodeId].Status is RunStatus.Succeeded or RunStatus.Rehearsed)
        {
            try
            {
                var collected = AssembleInputs(dag, outputNode, deliveries, runParams);
                runResult = JsonSerializer.SerializeToElement(collected);
                await BestEffort(() => _gateway.SetRunResultAsync(rid, runResult.Value, cancellationToken), "set run result");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to assemble the Output node result for run {RunId}", rid);
            }
        }

        return new PipelineRunResult(rid, pipelineId, success, ordered,
            success ? null
                : stopped is not null ? RunStatus.StoppedBecause(stopped.Reason)
                : runStatus == RunStatus.CannotRehearse ? "The rehearsal stopped at a node it cannot rehearse."
                : unhandled ?? verdict.Reason,
            runResult);
    }

    // A node reads its own copy, because the sweep settles other nodes into the shared one while this node calls.
    private static Dictionary<DagWire, WireDelivery> DeliveredInto(PipelineDag dag, DagNode node, Dictionary<DagWire, WireDelivery> deliveries)
    {
        var copy = new Dictionary<DagWire, WireDelivery>(ReferenceEqualityComparer.Instance);
        foreach (var wire in dag.WiresInto(node.NodeId).Where(deliveries.ContainsKey))
            copy[wire] = deliveries[wire];
        return copy;
    }

    // An answer no wire carries on from would end the run short of its Output node, so the run fails and says where.
    private static string? AnswerReachingNoWire(PipelineDag dag, NodeRunResult result)
    {
        if (dag.Node(result.NodeId) is { Kind: DagNodeKind.Output })
            return result.Status == RunStatus.Failed ? result.Error : null;
        return result.Status switch
        {
            RunStatus.Failed => $"'{result.Name}' failed, and no fail wire leaves it.",
            RunStatus.Succeeded or RunStatus.Partial => $"'{result.Name}' succeeded, and no success wire leaves it.",
            _ => null,
        };
    }

    private async Task FailRunAsync(RunRecord record, string error, CancellationToken cancellationToken, string runsOfDeletedNodesEndAs = RunStatus.Failed)
    {
        await EndRunsOfDeletedNodesAsync(record, runsOfDeletedNodesEndAs, error, cancellationToken);
        await EndRunAsync(record, RunStatus.Failed, error, cancellationToken);
    }

    private async Task EndRunAsync(RunRecord record, string status, string error, CancellationToken cancellationToken)
    {
        await BestEffort(() => _gateway.SetRunStatusAsync(record.RunId, status, cancellationToken, error,
            heldUntilReported: record.CallRecordId is not null), $"set run {status}");
        Report(record.RunId, record.CallRecordId, status, error);
    }

    // A resumed run reads every settled node back from the model, so the record is made whole before the sweep lets go of
    // the run and an answer can resume it. A waiting node's watch travels in its record's write. A node whose record still
    // cannot be written fails, and the run with it, rather than waiting on a record it could not resume from. Answers the
    // nodes that failed, none when every record is written.
    private async Task<IReadOnlyList<NodeRunResult>> WriteMissingRecordsAsync(Guid runId, Progress progress, CancellationToken cancellationToken)
    {
        var settled = progress.Results.Values.Concat(progress.Waiting.Values).ToList();
        var refusals = new Dictionary<Guid, string>();
        foreach (var unwritten in await UnrecordedAsync(runId, settled, cancellationToken))
        {
            try
            {
                await _gateway.SetNodeRunStatusAsync(runId, unwritten.NodeId, unwritten.Name, unwritten.Status, unwritten.Error, cancellationToken,
                    outputs: unwritten.Outputs, watch: progress.Watches.GetValueOrDefault(unwritten.NodeId), ranOverNoItems: unwritten.RanOverNoItems);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not write the record of '{Node}' in run {RunId} again", unwritten.Name, runId);
                refusals[unwritten.NodeId] = ex.Message;
            }
        }

        var failures = new List<NodeRunResult>();
        foreach (var unwritten in await UnrecordedAsync(runId, settled, cancellationToken))
        {
            var reason = unwritten.Status == RunStatus.Waiting && refusals.TryGetValue(unwritten.NodeId, out var refusal)
                ? $"'{unwritten.Name}' cannot wait: {refusal}"
                : $"The record of '{unwritten.Name}' could not be written to the model, so the run could not resume from it.";
            var failed = unwritten with { Status = RunStatus.Failed, Error = reason, Outputs = NoOutputs };
            progress.Waiting.Remove(unwritten.NodeId);
            progress.Results[unwritten.NodeId] = failed;
            failures.Add(failed);
        }
        return failures;
    }

    private async Task<IReadOnlyList<NodeRunResult>> UnrecordedAsync(Guid runId, IReadOnlyList<NodeRunResult> settled, CancellationToken cancellationToken)
    {
        RunRecord? record = null;
        try { record = await _gateway.ReadRunRecordAsync(runId, cancellationToken); }
        catch (Exception ex) { _logger.LogWarning(ex, "Could not read run {RunId} back", runId); }
        return settled.Where(node => record is null
            || !record.Nodes.TryGetValue(node.NodeId, out var recorded) || recorded.Status != node.Status).ToList();
    }

    // An item left at trying would have every later start of the orchestrator read this run again.
    private async Task PersistEndAsync(Guid runId, Progress progress, NodeRunResult result, CancellationToken cancellationToken)
    {
        foreach (var index in progress.ItemsNotHandedOutAgain(result))
            await BestEffort(() => _gateway.SetNodeRunStatusAsync(runId, result.NodeId, result.Name, RunStatus.NotTaken, null, cancellationToken, index), "persist item not taken");
        await PersistStatusAsync(runId, result, cancellationToken, progress.Watches.GetValueOrDefault(result.NodeId));
    }

    private Task PersistStatusAsync(Guid runId, NodeRunResult result, CancellationToken cancellationToken, Watch? watch = null)
    {
        if (result.Status != RunStatus.Waiting) ReleaseDeadline(runId, result.NodeId);
        return BestEffort(() => _gateway.SetNodeRunStatusAsync(runId, result.NodeId, result.Name, result.Status, result.Error, cancellationToken,
            outputs: result.Outputs, decision: result.Decision, watch: watch, ranOverNoItems: result.RanOverNoItems), "persist node run");
    }

    // Each Thing answered under an out port marked as producing one: a value carrying an `id`, an identifier
    // on its own, or a list of either.
    private Task RecordProducedAsync(Guid runId, DagNode node, int? index, NodeRunResult result, CancellationToken cancellationToken)
    {
        var produced = new List<Guid>();
        foreach (var port in node.OutputPorts)
            if (port.Produces && result.Outputs.TryGetValue(port.PortName, out var answered))
                produced.AddRange(ThingIdentifiersIn(answered));
        return produced.Count == 0
            ? Task.CompletedTask
            : BestEffort(() => _gateway.RelateProducedAsync(runId, node.NodeId, index, produced, cancellationToken), "relate produced Things");
    }

    private static IEnumerable<Guid> ThingIdentifiersIn(JsonElement answered)
    {
        switch (answered.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var item in answered.EnumerateArray())
                    foreach (var id in ThingIdentifiersIn(item)) yield return id;
                break;
            case JsonValueKind.Object when answered.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && Guid.TryParse(id.GetString(), out var parsed):
                yield return parsed;
                break;
            case JsonValueKind.String when Guid.TryParse(answered.GetString(), out var bare):
                yield return bare;
                break;
        }
    }

    // A node fed items one at a time takes a calling place only once its first item arrives, so other nodes can run while it waits.
    private async Task<NodeRunResult> RunNodeGuardedAsync(
        SemaphoreSlim gate, PipelineDag dag, DagNode node, Guid runId,
        IReadOnlyDictionary<DagWire, WireDelivery> deliveries, JsonElement runParams,
        IReadOnlyList<AttemptRecord> attemptsMade, IReadOnlyDictionary<int, NodeRecord> itemsMade, bool rehearsal, ItemsOnAWire? items,
        Action<NodeRunResult>? answered, int? timesAsked, CancellationToken cancellationToken)
    {
        if (items is not null && !await items.AreHandedOnAsync(cancellationToken))
            return new NodeRunResult(node.NodeId, node.Name, RunStatus.NotTaken, NoOutputs, null);
        await gate.WaitAsync(cancellationToken);
        try
        {
            return await RunNodeAsync(dag, node, runId, deliveries, runParams, attemptsMade, itemsMade, rehearsal, items?.Reader, answered, timesAsked, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private sealed class ItemsOnAWire
    {
        private readonly Channel<NumberedItem> _items = Channel.CreateUnbounded<NumberedItem>();
        private bool _handsOnNoItems;

        public ChannelReader<NumberedItem> Reader => _items.Reader;

        public void Send(NumberedItem item) => _items.Writer.TryWrite(item);

        // Set before the channel completes, so a reader that sees the end sees it too.
        public void End(bool handsOnNoItems)
        {
            _handsOnNoItems = handsOnNoItems;
            _items.Writer.TryComplete();
        }

        public async Task<bool> AreHandedOnAsync(CancellationToken cancellationToken) =>
            await _items.Reader.WaitToReadAsync(cancellationToken) || _handsOnNoItems;
    }

    // Sending is writing: the broker delivers the message once from the model, so a failure here is a write the
    // broker refused, never a message half sent.
    private async Task<NodeRunResult> TellAsync(
        PipelineDag dag, DagNode node, Telling telling, Guid runId,
        IReadOnlyDictionary<DagWire, WireDelivery> deliveries, JsonElement runParams, CancellationToken cancellationToken)
    {
        try
        {
            var sent = AssembleInputs(dag, node, deliveries, runParams);
            await _gateway.SendMessageAsync(runId, telling, JsonSerializer.SerializeToElement(sent), cancellationToken);
            return new NodeRunResult(node.NodeId, node.Name, RunStatus.Succeeded, sent, null);
        }
        catch (Exception ex)
        {
            return new NodeRunResult(node.NodeId, node.Name, RunStatus.Failed, NoOutputs,
                $"The message to '{telling.SystemName}' could not be written: {ex.Message}");
        }
    }

    // Each request is written on its own, so one the broker refuses leaves the others written, and the node names only
    // the Things it could not write one for.
    private async Task<NodeRunResult> StopThingsAsync(
        PipelineDag dag, DagNode node, Guid runId,
        IReadOnlyDictionary<DagWire, WireDelivery> deliveries, JsonElement runParams, CancellationToken cancellationToken)
    {
        if (FailureToAssemble(dag, node, deliveries, runParams, out var inputs) is { } failure) return failure;

        List<JsonElement> given = !inputs.TryGetValue(ModelNames.Things, out var things) ? []
            : things.ValueKind == JsonValueKind.Array ? things.EnumerateArray().ToList()
            : [things];
        var reason = inputs.TryGetValue(ModelNames.Reason, out var stated) && stated.ValueKind == JsonValueKind.String ? stated.GetString() : null;
        var written = 0;
        var unwritten = new List<string>();
        foreach (var value in given)
        {
            if (ThingNamedBy(value) is not { } thing)
            {
                unwritten.Add($"{value.GetRawText()}, which names no Thing");
                continue;
            }
            try
            {
                await _gateway.WriteStopRequestAsync(runId, thing.Id, reason, cancellationToken);
                written++;
            }
            catch (Exception ex)
            {
                unwritten.Add($"'{thing.Name}' ({ex.Message})");
            }
        }

        var outputs = new Dictionary<string, JsonElement> { [ModelNames.Requested] = JsonSerializer.SerializeToElement(written) };
        return unwritten.Count == 0
            ? new NodeRunResult(node.NodeId, node.Name, RunStatus.Succeeded, outputs, null)
            : new NodeRunResult(node.NodeId, node.Name, RunStatus.Failed, outputs,
                $"'{node.Name}' could not write a stop request for {string.Join("; ", unwritten)}.");
    }

    private NodeRunResult WaitFor(PipelineDag dag, DagNode node, IReadOnlyDictionary<DagWire, WireDelivery> deliveries, JsonElement runParams)
    {
        if (FailureToAssemble(dag, node, deliveries, runParams, out var reached) is { } failure) return failure;

        var wait = node.Waits!;
        return reached.TryGetValue(wait.PortName, out var reaching) && ThingNamedBy(reaching) is { } awaited
            ? new NodeRunResult(node.NodeId, node.Name, RunStatus.Waiting, reached, null, Awaits: awaited)
            : Failure(node, $"'{node.Name}' waits for the Thing reaching its port '{wait.PortName}', but what reached it names no Thing.");
    }

    private async Task<NodeRunResult> RelateAsync(PipelineDag dag, DagNode node, Relating relating,
        IReadOnlyDictionary<DagWire, WireDelivery> deliveries, JsonElement runParams, CancellationToken cancellationToken)
    {
        if (FailureToAssemble(dag, node, deliveries, runParams, out var reached) is { } failure) return failure;
        if (!reached.TryGetValue(ModelNames.Thing, out var reaching) || ThingNamedBy(reaching) is not { } thing)
            return Failure(node, $"'{node.Name}' relates the Thing reaching its port '{ModelNames.Thing}', but what reached it names no Thing.");

        async Task<bool> AlreadyRelatedAsync() =>
            (await _gateway.ReachedAlongAsync(thing.Id, relating.PredicateId, cancellationToken)).Any(target => target.Id == relating.ServiceId);

        bool written;
        try
        {
            written = !await AlreadyRelatedAsync();
        }
        catch (Exception ex)
        {
            return Failure(node, $"'{node.Name}' could not read whether '{thing.Name}' is related along '{relating.PredicateName}': {ex.Message}");
        }
        if (written)
        {
            try
            {
                await _gateway.WriteRelationshipAsync(thing.Id, relating.PredicateId, relating.ServiceId, cancellationToken);
            }
            catch (Exception ex)
            {
                var landedMeanwhile = false;
                try { landedMeanwhile = await AlreadyRelatedAsync(); }
                catch (Exception readAgain) { _logger.LogWarning(readAgain, "Could not read again whether '{Thing}' is related along '{Predicate}'", thing.Name, relating.PredicateName); }
                if (!landedMeanwhile)
                    return Failure(node, $"'{node.Name}' could not relate '{thing.Name}' along '{relating.PredicateName}': {ex.Message}");
                written = false;
            }
        }

        var outputs = new Dictionary<string, JsonElement>
        {
            [ModelNames.Thing] = reaching,
            [ModelNames.Written] = JsonSerializer.SerializeToElement(written),
        };
        return new NodeRunResult(node.NodeId, node.Name, RunStatus.Waiting, outputs, null, Awaits: thing);
    }

    // What would have been sent, started, stopped or waited for is kept as the node's outputs, so the page can show it; nothing is
    // written but the record.
    private NodeRunResult Rehearse(
        PipelineDag dag, DagNode node, IReadOnlyDictionary<DagWire, WireDelivery> deliveries, JsonElement runParams) =>
        FailureToAssemble(dag, node, deliveries, runParams, out var inputs)
            ?? new NodeRunResult(node.NodeId, node.Name, RunStatus.Rehearsed, inputs, null);

    private NodeRunResult? FailureToAssemble(
        PipelineDag dag, DagNode node, IReadOnlyDictionary<DagWire, WireDelivery> deliveries, JsonElement runParams,
        out Dictionary<string, JsonElement> inputs)
    {
        try
        {
            inputs = AssembleInputs(dag, node, deliveries, runParams);
            return null;
        }
        catch (Exception ex)
        {
            inputs = [];
            return Failure(node, $"What reaches '{node.Name}' could not be put together: {ex.Message}");
        }
    }

    // The next run is swept on its own, as a run a state entry starts is, so this run waits only until the next is
    // recorded. The subject carries over; what reached the node is the new run's parameters.
    private async Task<NodeRunResult> StartFollowOnAsync(
        PipelineDag dag, DagNode node, Starting starting, Guid runId,
        IReadOnlyDictionary<DagWire, WireDelivery> deliveries, JsonElement runParams, CancellationToken cancellationToken)
    {
        NodeRunResult NotStarted(string why) => Failure(node, $"'{starting.PipelineName}' could not be started from '{node.Name}': {why}");

        Dictionary<string, JsonElement> reached;
        var nextRunId = Guid.NewGuid();
        string? refusal;
        try
        {
            reached = AssembleInputs(dag, node, deliveries, runParams);
            var parameters = JsonSerializer.SerializeToElement(reached);
            var subject = SubjectCarriedBy(runParams);
            var recorded = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = Task.Run(async () =>
            {
                try
                {
                    var ended = await RunAsync(starting.PipelineId, parameters, CancellationToken.None, nextRunId, subject, startedBy: runId, recorded: recorded);
                    recorded.TrySetResult(ended.Error);
                }
                catch (Exception ex)
                {
                    recorded.TrySetException(ex);
                    _logger.LogError(ex, "Run {NextRunId} of '{Pipeline}', started from run {RunId}, failed to run", nextRunId, starting.PipelineName, runId);
                }
            });
            refusal = await recorded.Task.WaitAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            return NotStarted(ex.Message);
        }
        if (refusal is not null) return NotStarted(refusal);

        reached[ModelNames.StartedRun] = JsonSerializer.SerializeToElement(nextRunId.ToString());
        return new NodeRunResult(node.NodeId, node.Name, RunStatus.Succeeded, reached, null);
    }

    private static RunSubject? SubjectCarriedBy(JsonElement runParams) =>
        runParams.ValueKind == JsonValueKind.Object && runParams.TryGetProperty(SubjectParam, out var carried)
            && ThingNamedBy(carried) is { } named
            ? new RunSubject(named.Id, named.Name)
            : null;

    private static ChannelReader<NumberedItem> NumberedAfresh(JsonElement list, bool eachItemOnce)
    {
        var values = list.EnumerateArray().ToList();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var channel = Channel.CreateUnbounded<NumberedItem>();
        for (var index = 0; index < values.Count; index++)
            if (!eachItemOnce || taken.Add(values[index].GetRawText()))
                channel.Writer.TryWrite(new NumberedItem(values[index], new ItemNumber(index, values.Count)));
        channel.Writer.Complete();
        return channel.Reader;
    }

    private async Task<NodeRunResult> RunNodeAsync(
        PipelineDag dag, DagNode node, Guid runId,
        IReadOnlyDictionary<DagWire, WireDelivery> deliveries, JsonElement runParams,
        IReadOnlyList<AttemptRecord> attemptsMade, IReadOnlyDictionary<int, NodeRecord> itemsMade, bool rehearsal, ChannelReader<NumberedItem>? items,
        Action<NodeRunResult>? answered, int? timesAsked, CancellationToken cancellationToken)
    {
        // Mark the node (aggregate) running before its service is called so the editor animates it live; the terminal status
        // is written by RunAsync from the value returned here.
        await BestEffort(() => _gateway.SetNodeRunStatusAsync(runId, node.NodeId, node.Name, RunStatus.Running, null, cancellationToken, timesAsked: timesAsked), "persist node running");

        // Boundary nodes never call a service: an Input node projects the run's params onto its output ports
        // (which then flow downstream via wires); an Output node is a sink — its inputs are collected as the
        // run result after the sweep (see RunAsync), so here it simply succeeds.
        if (node.Kind == DagNodeKind.Input)
            return new NodeRunResult(node.NodeId, node.Name, RunStatus.Succeeded, ProjectParamsOntoOutputs(node, runParams), null);
        if (node.Kind == DagNodeKind.Output)
            return new NodeRunResult(node.NodeId, node.Name, RunStatus.Succeeded, NoOutputs, null);
        if (node.Kind == DagNodeKind.Wait)
            return rehearsal ? Rehearse(dag, node, deliveries, runParams) : WaitFor(dag, node, deliveries, runParams);
        if (node.Kind == DagNodeKind.Relate)
            return rehearsal ? Rehearse(dag, node, deliveries, runParams) : await RelateAsync(dag, node, node.Relates!, deliveries, runParams, cancellationToken);
        if (node.Kind is DagNodeKind.Tell or DagNodeKind.FollowOn or DagNodeKind.Stop)
            return node switch
            {
                _ when rehearsal => Rehearse(dag, node, deliveries, runParams),
                { Kind: DagNodeKind.Stop } => await StopThingsAsync(dag, node, runId, deliveries, runParams, cancellationToken),
                { Tells: { } telling } => await TellAsync(dag, node, telling, runId, deliveries, runParams, cancellationToken),
                _ => await StartFollowOnAsync(dag, node, node.Starts!, runId, deliveries, runParams, cancellationToken),
            };

        Dictionary<string, JsonElement> inputs;
        try
        {
            inputs = AssembleInputs(dag, node, deliveries, runParams);
        }
        catch (Exception ex)
        {
            return new NodeRunResult(node.NodeId, node.Name, RunStatus.Failed, NoOutputs, $"Wire transform failed: {ex.Message}");
        }

        if (rehearsal && node.Waits is { } awaitedState)
            return new NodeRunResult(node.NodeId, node.Name, RunStatus.CannotRehearse, NoOutputs,
                $"'{node.Name}' waits for '{awaitedState.RangeName}', which a rehearsal cannot do, so the rehearsal stops here.");
        if (rehearsal && !node.Rehearses)
            return new NodeRunResult(node.NodeId, node.Name, RunStatus.CannotRehearse, NoOutputs,
                $"'{node.Name}' calls '{node.Subdomain}', whose service does not rehearse, so the rehearsal stops here.");

        // Fan-out: if the node has a collection input and it carries a list, run the node once per item.
        var collection = node.CollectionInput;
        var subject = SubjectCarriedBy(runParams);
        if (collection != null && items is not null)
            return await RunFanOutAsync(node, runId, subject, inputs, collection.PortName, items, itemsMade, answered, rehearsal, cancellationToken);
        if (collection != null && inputs.TryGetValue(collection.PortName, out var collValue) && collValue.ValueKind == JsonValueKind.Array)
            return await RunFanOutAsync(node, runId, subject, inputs, collection.PortName, NumberedAfresh(collValue, collection.EachItemOnce), itemsMade, answered, rehearsal, cancellationToken);

        AwaitedThing? awaited = null;
        if (node.Waits is { } wait)
        {
            awaited = inputs.TryGetValue(wait.PortName, out var reaching) ? ThingNamedBy(reaching) : null;
            if (awaited is null)
                return Failure(node, $"'{node.Name}' waits for the Thing reaching its port '{wait.PortName}', but what reached it names no Thing.");
        }

        var result = await AttemptAsync(node, runId, subject, inputs, index: null, total: 0, attemptsMade, place: null, rehearsal, cancellationToken);
        if (!rehearsal) await RecordProducedAsync(runId, node, index: null, result, cancellationToken);
        return awaited is not null && result.Status == RunStatus.Succeeded
            ? result with { Status = RunStatus.Waiting, Awaits = awaited }
            : result;
    }

    // A Thing as a run carries it: a value with an `id` and usually a `name`, or an identifier on its own.
    private static AwaitedThing? ThingNamedBy(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object when value.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                                  && Guid.TryParse(id.GetString(), out var parsed) =>
            new AwaitedThing(parsed, value.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                ? name.GetString()!
                : parsed.ToString()),
        JsonValueKind.String when Guid.TryParse(value.GetString(), out var bare) => new AwaitedThing(bare, bare.ToString()),
        _ => null,
    };

    // Assemble a node's inputs: the Thing chosen on the node, then param-bound inputs, then wires. Each
    // wire extracts its from-path of the upstream output and deep-merges it at its to-path into the target
    // input, so several wires compose one input value; empty paths carry the whole payload and a scalar
    // wire overrides. Wires into a collection input are gathered into one list instead, in wire order.
    private Dictionary<string, JsonElement> AssembleInputs(
        PipelineDag dag, DagNode node,
        IReadOnlyDictionary<DagWire, WireDelivery> deliveries, JsonElement runParams)
    {
        var accumulated = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        foreach (var (port, chosen) in node.Choices)
            accumulated[port] = new JsonObject { ["id"] = chosen.Id.ToString(), ["name"] = chosen.Name };
        foreach (var (port, paramKey) in node.ParameterBindings)
            if (TryGetParam(runParams, paramKey, out var bound))
                accumulated[port] = JsonSerializer.SerializeToNode(bound);
        foreach (var wire in dag.WiresInto(node.NodeId))
        {
            if (!deliveries.TryGetValue(wire, out var delivery)) continue;
            if (delivery.ItemTransformError is { } itemTransformError) throw new InvalidOperationException(itemTransformError);
            var extracted = PayloadMapping.Extract(delivery.Value, wire.FromPath);
            if (extracted is null) continue; // the from-path is not present in the upstream output
            var reshaped = string.IsNullOrEmpty(wire.ListTransform)
                ? extracted.Value
                : new JsonataTransform(wire.ListTransform).Eval(extracted.Value, Clock);
            var inPort = wire.To.Port.PortName;
            if (wire.To.Port.Collection)
            {
                var gathered = accumulated.TryGetValue(inPort, out var soFar) ? AsList(soFar) : new JsonArray();
                AppendItems(gathered, reshaped);
                accumulated[inPort] = gathered;
                continue;
            }
            var placed = PayloadMapping.Place(wire.ToPath, reshaped);
            accumulated[inPort] = accumulated.TryGetValue(inPort, out var existing)
                ? PayloadMapping.Merge(existing, placed)
                : placed;
        }

        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (port, node2) in accumulated)
            inputs[port] = PayloadMapping.ToElement(node2);
        return inputs;
    }

    // The subject is the broker's word on what entered, so it wins over a relationship property of the
    // same name, and it comes first.
    private static JsonElement WithSubject(JsonElement runParams, RunSubject subject)
    {
        var merged = new JsonObject { [SubjectParam] = new JsonObject { ["id"] = subject.Id.ToString(), ["name"] = subject.Name } };
        if (runParams.ValueKind == JsonValueKind.Object)
            foreach (var given in runParams.EnumerateObject().Where(given => given.Name != SubjectParam))
                merged[given.Name] = JsonSerializer.SerializeToNode(given.Value);
        return JsonSerializer.SerializeToElement(merged);
    }

    public const string SubjectParam = "subject";

    // An Input boundary node's outputs: each output port is filled from the run param of the
    // same name, so downstream nodes receive the run's external inputs through ordinary wires.
    private static IReadOnlyDictionary<string, JsonElement> ProjectParamsOntoOutputs(DagNode node, JsonElement runParams)
    {
        var outputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var port in node.OutputPorts)
            if (TryGetParam(runParams, port.PortName, out var value))
                outputs[port.PortName] = value;
        return outputs;
    }

    // Run the node once per item of its collection input (bounded), writing a per-item NodeRun for each,
    // and gather each output port into a list. onItemError chooses fail-fast vs collect-partial.
    private async Task<NodeRunResult> RunFanOutAsync(
        DagNode node, Guid runId, RunSubject? subject, IReadOnlyDictionary<string, JsonElement> baseInputs, string collectionPort,
        ChannelReader<NumberedItem> items, IReadOnlyDictionary<int, NodeRecord> itemsMade, Action<NodeRunResult>? answered, bool rehearsal,
        CancellationToken cancellationToken)
    {
        var places = Math.Min(node.ItemsAtOnce ?? _maxConcurrency, _maxConcurrency);
        using var itemGate = new SemaphoreSlim(places, places);
        var running = new List<Task<NodeRunResult>>();
        await foreach (var item in items.ReadAllAsync(cancellationToken))
            running.Add(itemsMade.TryGetValue(item.Number.Index, out var made) && made.Status != RunStatus.NotTaken && RunStatus.IsFinished(made.Status)
                ? Task.FromResult(AnsweredBefore(node, item, made, answered))
                : RunItemAsync(node, runId, subject, baseInputs, collectionPort, item, made?.AttemptsMade ?? [], itemGate, answered, rehearsal, cancellationToken));
        var results = (await Task.WhenAll(running)).OrderBy(result => result.Number!.Index).ToArray();
        if (results.FirstOrDefault(result => result.Status == RunStatus.Cancelled) is { } stopped)
            return new NodeRunResult(node.NodeId, node.Name, RunStatus.Cancelled, NoOutputs, stopped.Error, Items: results);

        var total = results.Length;
        var failures = results.Count(r => r.Status != RunStatus.Succeeded);
        var continueOnError = string.Equals(node.OnItemError, ModelNames.OnItemErrorContinue, StringComparison.OrdinalIgnoreCase);

        if (failures > 0 && !continueOnError)
        {
            var firstError = results.First(r => r.Status != RunStatus.Succeeded).Error ?? "an item failed";
            return new NodeRunResult(node.NodeId, node.Name, RunStatus.Failed, NoOutputs, $"Fan-out failed: {firstError}", Items: results);
        }

        var gathered = GatherOutputs(node, results);
        var status = failures == 0 ? RunStatus.Succeeded
            : failures == total ? RunStatus.Failed
            : RunStatus.Partial;
        return new NodeRunResult(node.NodeId, node.Name, status, gathered, failures > 0 ? $"{failures}/{total} items failed" : null, Items: results);
    }

    private static NodeRunResult AnsweredBefore(DagNode node, NumberedItem item, NodeRecord made, Action<NodeRunResult>? answered)
    {
        var result = new NodeRunResult(node.NodeId, node.Name, made.Status, made.Outputs, made.Error, Decision: made.Decision, Number: item.Number)
        {
            AttemptsMade = made.AttemptsMade,
        };
        answered?.Invoke(result);
        return result;
    }

    private async Task<NodeRunResult> RunItemAsync(
        DagNode node, Guid runId, RunSubject? subject, IReadOnlyDictionary<string, JsonElement> baseInputs, string collectionPort, NumberedItem item,
        IReadOnlyList<AttemptRecord> attemptsMade, SemaphoreSlim itemGate, Action<NodeRunResult>? answered, bool rehearsal, CancellationToken cancellationToken)
    {
        var place = new ItemPlace(itemGate);
        await place.TakeAsync(cancellationToken);
        try
        {
            var (index, total) = (item.Number.Index, item.Number.Total);
            if (StopOf(runId) is { } stop)
            {
                var stopped = new NodeRunResult(node.NodeId, node.Name, RunStatus.Cancelled, NoOutputs, stop.Reason, Number: item.Number);
                await BestEffort(() => _gateway.SetNodeRunStatusAsync(runId, node.NodeId, node.Name, stopped.Status, stopped.Error, cancellationToken, index, total), "persist item stopped");
                return stopped;
            }
            await BestEffort(() => _gateway.SetNodeRunStatusAsync(runId, node.NodeId, node.Name, RunStatus.Running, null, cancellationToken, index, total), "persist item running");
            var inputs = new Dictionary<string, JsonElement>(baseInputs, StringComparer.Ordinal) { [collectionPort] = item.Value };
            var attempted = item.ItemTransformError is { } itemTransformError
                ? new NodeRunResult(node.NodeId, node.Name, RunStatus.Failed, NoOutputs, $"Wire transform failed: {itemTransformError}")
                : await AttemptAsync(node, runId, subject, inputs, index, total, attemptsMade, place, rehearsal, cancellationToken);
            var result = attempted with { Number = item.Number };
            await BestEffort(() => _gateway.SetNodeRunStatusAsync(runId, node.NodeId, node.Name, result.Status, result.Error, cancellationToken, index, total, result.Outputs,
                result.Decision), "persist item terminal");
            if (!rehearsal) await RecordProducedAsync(runId, node, index, result, cancellationToken);
            answered?.Invoke(result);
            return result;
        }
        finally
        {
            place.GiveUp();
        }
    }

    // A cancelled wait for a place leaves the item holding none, so giving up releases only a place that was taken.
    private sealed class ItemPlace(SemaphoreSlim gate)
    {
        private bool _held;

        public async Task TakeAsync(CancellationToken cancellationToken)
        {
            await gate.WaitAsync(cancellationToken);
            _held = true;
        }

        public void GiveUp()
        {
            if (!_held) return;
            _held = false;
            gate.Release();
        }
    }

    // Gather per-item results into one list per output port (item order; null for a failed item). An out
    // port marked as a collection gathers flat: every item's list is concatenated, a failed item adds nothing,
    // so a fan-out nested however deep still answers one list of items.
    private static IReadOnlyDictionary<string, JsonElement> GatherOutputs(DagNode node, NodeRunResult[] results)
    {
        var portNames = new HashSet<string>(node.OutputPorts.Select(p => p.PortName), StringComparer.Ordinal);
        foreach (var r in results)
            foreach (var key in r.Outputs.Keys)
                portNames.Add(key);

        var gathered = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var port in portNames)
        {
            if (node.OutPort(port) is { Collection: true })
            {
                var flat = new JsonArray();
                foreach (var r in results)
                    if (r.Status == RunStatus.Succeeded && r.Outputs.TryGetValue(port, out var answered))
                        AppendItems(flat, answered);
                gathered[port] = PayloadMapping.ToElement(flat);
                continue;
            }
            var values = results
                .Select(r => r.Status == RunStatus.Succeeded && r.Outputs.TryGetValue(port, out var v) ? v : NullJson)
                .ToArray();
            gathered[port] = JsonSerializer.SerializeToElement(values);
        }
        return gathered;
    }

    private static void AppendItems(JsonArray list, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
            foreach (var item in value.EnumerateArray()) list.Add(JsonSerializer.SerializeToNode(item));
        else
            list.Add(JsonSerializer.SerializeToNode(value));
    }

    // A value already on a collection input, bound from a parameter or chosen on the node, is the first item
    // unless it is a list already.
    private static JsonArray AsList(JsonNode? value) =>
        value is JsonArray list ? list : new JsonArray { value?.DeepClone() };

    // A node with a retry policy is called again while its calls never reach the service or the service answers that
    // its failure can be tried again, each attempt written as it happens, with a pause between them measured on the
    // model clock. A failure of a kind the node has a rule for is tried again by that rule, which counts only the attempts
    // that failed as that kind. Any other answer from the service is final, a refusal among them.
    private async Task<NodeRunResult> AttemptAsync(
        DagNode node, Guid runId, RunSubject? subject, IReadOnlyDictionary<string, JsonElement> inputs, int? index, int total,
        IReadOnlyList<AttemptRecord> attemptsMade, ItemPlace? place, bool rehearsal, CancellationToken cancellationToken)
    {
        if (node.Retries is not { } policy)
        {
            var only = (await CallOnceAsync(node, runId, inputs, index, rehearsal, cancellationToken)).Result;
            return await EndedWithItsSubjectAsync(runId, subject, only, cancellationToken) ?? only;
        }

        FailureRule? RuleFor(string? kind) => kind is null ? null : policy.ByKind.GetValueOrDefault(kind);
        var attempts = attemptsMade.ToList();
        // A step that succeeded and is asked to calculate again has all its tries again.
        var counted = attempts.Skip(attempts.FindLastIndex(attempt => attempt.Status == RunStatus.Succeeded) + 1).ToList();
        int MadeOf(string? kind) => counted.Count(attempt => attempt.Kind == kind);
        Task RecordTheLastAttemptAsync() =>
            BestEffort(() => _gateway.RecordAttemptAsync(runId, node.NodeId, index, attempts[^1], cancellationToken), "record attempt");

        var tryingCountedFrom = counted.Count > 0 ? counted[0].StartedUtc : Clock.GetUtcNow();
        if (counted.Count > 0)
        {
            var (last, next) = (counted[^1], MadeOf(counted[^1].Kind) + 1);
            var pause = RuleFor(last.Kind)?.PauseBefore(next, askedSeconds: null, Clock.Rate, TimeSpan.MaxValue)?.Length ?? policy.PauseBefore(next, 0);
            await PauseWithoutAPlaceAsync(place, runId, last.FinishedUtc + pause, cancellationToken);
        }

        while (true)
        {
            if (StopOf(runId) is { } stop)
                return new NodeRunResult(node.NodeId, node.Name, RunStatus.Cancelled, NoOutputs, stop.Reason);
            var started = NowOnBothClocks();
            var outcome = await CallOnceAsync(node, runId, inputs, index, rehearsal, cancellationToken);
            var finished = NowOnBothClocks();
            var rule = RuleFor(outcome.Kind);
            var kind = rule is null ? null : outcome.Kind;
            var foundSomethingChanged = node.SavesProposals && kind == FailureKinds.SomethingChanged;
            // The same parts would be refused again. The steps before the save calculated for every item, so one item cannot ask them to.
            var asksForNewParts = foundSomethingChanged && index is null;
            if (outcome.NothingSent && !asksForNewParts)
            {
                tryingCountedFrom += finished.ModelAheadOfRealSince(started);
            }
            else
            {
                var attempt = new AttemptRecord(attempts.Count + 1, started.Model, finished.Model, outcome.Result.Status, outcome.Result.Error, kind);
                attempts.Add(attempt);
                counted.Add(attempt);
                if (!asksForNewParts) await RecordTheLastAttemptAsync();
            }
            var result = outcome.Result with { AttemptsMade = attempts };
            var ended = await EndedWithItsSubjectAsync(runId, subject, result, cancellationToken);

            var made = MadeOf(kind);
            var hasAttemptsLeft = (rule is not null || outcome.CanBeTriedAgain) && made < (rule?.Attempts ?? policy.Attempts);
            var timeLeft = tryingCountedFrom + policy.TryingTime - finished.Model;
            var nextPause = ended is not null || !hasAttemptsLeft ? null
                : outcome.NothingSent ? policy.PauseAfterNothingWasSent(outcome.AskedSeconds, Clock.Rate, timeLeft)
                : rule is not null ? rule.PauseBefore(made + 1, outcome.AskedSeconds, Clock.Rate, timeLeft)
                : policy.PauseBefore(made + 1, Random.Shared.NextDouble(), outcome.AskedSeconds, Clock.Rate, timeLeft);
            if (asksForNewParts)
            {
                if (nextPause is { } wait) return result with { CalculateAgainFrom = finished.Model + wait.Length };
                await RecordTheLastAttemptAsync();
            }
            if (ended is not null) return ended;
            if (foundSomethingChanged || nextPause is not { } pause) return result;
            await BestEffort(() => _gateway.SetNodeRunStatusAsync(runId, node.NodeId, node.Name, RunStatus.Trying, null, cancellationToken, index, total), "persist node trying");
            await PauseWithoutAPlaceAsync(place, runId, finished.Model + pause.Length, cancellationToken);
            if (pause.CountsInRealTime) tryingCountedFrom += NowOnBothClocks().ModelAheadOfRealSince(finished);
        }
    }

    // A service names a wait, and holds a call for its turn, in real seconds. On a model clock that runs faster than real
    // time the trying time would be gone before such a wait is over, so it counts as it passes in real time.
    private readonly record struct BothClocks(DateTimeOffset Model, DateTimeOffset Real)
    {
        public TimeSpan ModelAheadOfRealSince(BothClocks earlier) => Model - earlier.Model - (Real - earlier.Real);
    }

    private BothClocks NowOnBothClocks() => new(Clock.GetUtcNow(), _real.GetUtcNow());

    private async Task<NodeRunResult?> EndedWithItsSubjectAsync(Guid runId, RunSubject? subject, NodeRunResult result, CancellationToken cancellationToken)
    {
        if (result.Status != RunStatus.Failed || subject is null || !await IsDeletedAsync(subject, cancellationToken)) return null;
        var reason = $"'{subject.Name}', which the run is about, was deleted.";
        _stops.GetOrAdd(runId, _ => NewStop()).TrySetResult(new StopRequested(RequestId: null, reason, [runId]));
        return result with { Status = RunStatus.Cancelled, Outputs = NoOutputs, Error = $"{reason} The call failed with: {result.Error}" };
    }

    private async Task<bool> IsDeletedAsync(RunSubject subject, CancellationToken cancellationToken)
    {
        try
        {
            return await _gateway.IsDeletedAsync(subject.Id, cancellationToken);
        }
        catch (Exception unread)
        {
            _logger.LogWarning(unread, "Whether '{Subject}' still exists could not be read, so its run goes on", subject.Name);
            return false;
        }
    }

    private async Task PauseWithoutAPlaceAsync(ItemPlace? place, Guid runId, DateTimeOffset modelEnd, CancellationToken cancellationToken)
    {
        place?.GiveUp();
        await PauseUntilAsync(runId, modelEnd, cancellationToken);
        if (place is not null) await place.TakeAsync(cancellationToken);
    }

    // The pause is over when the model clock says so, not when the timer fires: a timer can fire a little early, and the
    // clock's rate can change while the pause runs. A clock that stands still can never reach the end, so it takes the
    // pause once in real time.
    private async Task PauseUntilAsync(Guid runId, DateTimeOffset modelEnd, CancellationToken cancellationToken)
    {
        var stop = _stops.GetOrAdd(runId, _ => NewStop()).Task;
        for (var remaining = modelEnd - Clock.GetUtcNow(); remaining > TimeSpan.Zero; remaining = modelEnd - Clock.GetUtcNow())
        {
            var ended = await Task.WhenAny(Task.Delay(remaining / (Clock.Rate > 0 ? Clock.Rate : 1.0), cancellationToken), stop);
            if (ended == stop || ended.IsCanceled || Clock.Rate <= 0) return;
        }
    }

    // AskedSeconds is the real time the service asked to be left before the next attempt.
    private sealed record CallOutcome(NodeRunResult Result, bool CanBeTriedAgain, double? AskedSeconds = null, bool NothingSent = false, string? Kind = null);

    // A call that threw, or that the broker answered for a service it could not reach, never reached the service and
    // can be tried again. An answer from the service can be tried again only where it says so.
    private async Task<CallOutcome> CallOnceAsync(
        DagNode node, Guid runId, IReadOnlyDictionary<string, JsonElement> inputs, int? index, bool rehearsal, CancellationToken cancellationToken)
    {
        var envelope = BuildEnvelope(runId, node, inputs, index, rehearsal);

        NodeCallResult nodeCall;
        try
        {
            nodeCall = await _gateway.CallAsync(node.Subdomain, envelope, cancellationToken);
        }
        catch (Exception ex)
        {
            return new CallOutcome(Failure(node, $"Service call to '{node.Subdomain}' failed: {ex.Message}"), CanBeTriedAgain: true, Kind: FailureKinds.NotReached);
        }

        if (nodeCall.StatusCode is < 200 or >= 300)
        {
            var why = PlatformAnswer.ErrorWordsIn(nodeCall.Body) is { } words ? $": {words}" : ".";
            var unreached = nodeCall.StatusCode >= 500;
            return new CallOutcome(Failure(node, $"Node '{node.Name}' returned HTTP {nodeCall.StatusCode}{why}"), CanBeTriedAgain: unreached,
                Kind: unreached ? FailureKinds.NotReached : null);
        }

        var (answer, retry, kind) = ParseNodeResponse(node, nodeCall.Body);
        return new CallOutcome(NodeChoices.Choose(node, inputs, answer, Clock), retry is not null, retry?.AfterSeconds, retry is { NothingSent: true }, kind);
    }

    private static readonly JsonElement NullJson = JsonSerializer.SerializeToElement<object?>(null);

    // Retry is null unless a fail answer says it can be tried again, and Kind unless it names the kind of its failure.
    private static (NodeRunResult Answer, RetryAnswer? Retry, string? Kind) ParseNodeResponse(DagNode node, string body)
    {
        try
        {
            var root = JsonDocument.Parse(body).RootElement;
            var answered = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String
                ? r.GetString()
                : null;
            if (answered is not (ModelNames.ResultSuccess or ModelNames.ResultFail))
                return (Failure(node, $"'{node.Name}' answered no result: an answer says \"result\": \"{ModelNames.ResultSuccess}\" or \"{ModelNames.ResultFail}\"."), null, null);

            var outputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            if (root.TryGetProperty("outputs", out var o) && o.ValueKind == JsonValueKind.Object)
                foreach (var p in o.EnumerateObject())
                    outputs[p.Name] = p.Value.Clone();
            if (root.TryGetProperty(ModelNames.Proposal, out var proposal) && proposal.ValueKind == JsonValueKind.String)
                outputs[ModelNames.Proposal] = proposal.Clone();

            if (answered == ModelNames.ResultFail)
            {
                var error = root.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
                var kind = root.TryGetProperty(NodeResponse.KindProperty, out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;
                return (new NodeRunResult(node.NodeId, node.Name, RunStatus.Failed, outputs, error ?? $"'{node.Name}' answered fail."), RetryAskedIn(root), kind);
            }

            return (new NodeRunResult(node.NodeId, node.Name, RunStatus.Succeeded, outputs, null), null, null);
        }
        catch (JsonException)
        {
            return (Failure(node, $"Node '{node.Name}' returned a non-JSON response."), null, null);
        }
    }

    // A wait that is not a number of seconds from now is no wait, and the policy's pause stands.
    private static RetryAnswer? RetryAskedIn(JsonElement answer)
    {
        if (!answer.TryGetProperty(NodeResponse.RetryProperty, out var retry) || retry.ValueKind != JsonValueKind.Object) return null;
        var nothingSent = retry.TryGetProperty(RetryAnswer.NothingSentProperty, out var said) && said.ValueKind == JsonValueKind.True;
        return retry.TryGetProperty(RetryAnswer.AfterSecondsProperty, out var after) && after.ValueKind == JsonValueKind.Number
               && after.TryGetDouble(out var seconds) && seconds >= 0
            ? new RetryAnswer(seconds, nothingSent)
            : new RetryAnswer(null, nothingSent);
    }

    private static NodeRunResult Failure(DagNode node, string error) =>
        new(node.NodeId, node.Name, RunStatus.Failed, NoOutputs, error);

    private static bool TryGetParam(JsonElement runParams, string key, out JsonElement value)
    {
        if (runParams.ValueKind == JsonValueKind.Object && runParams.TryGetProperty(key, out value))
            return true;
        value = default;
        return false;
    }

    // index is the fan-out item's, null for a single call; rehearsal is sent only when true, so a block that knows
    // nothing of rehearsals reads the envelope it always has.
    private static JsonElement BuildEnvelope(Guid runId, DagNode node, IReadOnlyDictionary<string, JsonElement> inputs, int? index, bool rehearsal)
    {
        var envelope = new JsonObject
        {
            ["runId"] = runId,
            ["nodeId"] = node.NodeId,
            ["index"] = index,
            ["params"] = JsonSerializer.SerializeToNode(node.Params),
            ["inputs"] = JsonSerializer.SerializeToNode(inputs),
        };
        if (rehearsal) envelope[ModelNames.Rehearsal] = true;
        return JsonSerializer.SerializeToElement(envelope);
    }

    private async Task BestEffort(Func<Task> action, string what)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Best-effort run persistence step failed: {What}", what);
        }
    }
}
