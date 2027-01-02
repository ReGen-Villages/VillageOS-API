using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Shared;
using vos.Service.Shared.Subscriptions;
using vos.Service.Shared.Roles;

namespace vos.Service.Phloem.Services;

// The HTTP implementation of IMyceliumGateway over Mycelium's API: loads the pipeline
// subgraph via a subscription snapshot, persists run state through the thing/relationship API, and calls
// nodes through the endpoint-forward route. Also registers Phloem as a managed microservice.
public sealed class MyceliumGateway : MyceliumClientBase, IMyceliumGateway, IAsyncDisposable
{
    // Everything this gateway records about a run is text, so one type name serves every property it writes.
    private const string PropertyType = "vos.String";

    private static readonly HashSet<Guid> RoleIds = typeof(PipelineRoles).GetFields()
        .Where(field => field.FieldType == typeof(Role))
        .Select(field => ((Role)field.GetValue(null)!).Id)
        .Concat(PlatformRoles.All.Select(role => role.Id))
        .ToHashSet();

    // A run is in here from its start or its reading back until its release. The status of a node run whose run is not in here
    // comes late, and is written as a change.
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Guid, NodeRunToWrite?>> _nodeRunsOfRunsGoingOn = new();

    // A node run whose first write the broker has not answered as done; null in its place once it has.
    private sealed record NodeRunToWrite(string Name, string StartedUtc);
    private readonly CancellationTokenSource _stopping = new();
    private int _disposed;

    public TimeSpan CadenceStreamRetry { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan DisposeWait { get; init; } = TimeSpan.FromSeconds(5);
    public ServedModels Served { get; init; } = new(new ModelTokens());

    private readonly TimeProvider _launchClock;

    public MyceliumGateway(IHttpClientFactory httpClientFactory, ILogger<MyceliumGateway> logger, string myceliumUrl, TimeProvider clock,
        LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey) => _launchClock = clock;

    private string Now() => (Served.OfTheWorkInHand().Clock ?? _launchClock).GetUtcNow().ToString("o");

    public Task<bool> RegisterUntilSettledAsync(int port, CancellationToken cancellationToken) =>
        RegisterUntilSettledAsync(port, "Phloem", "endpoint-service", null, null, TimeProvider.System, cancellationToken);

    // Written like every other rule here, because the typed rules would go out with capitalised names and a null predicateRole.
    private static readonly object FollowBindingsAsSent = new
    {
        predicate = RoleBindings.FollowBindings.Predicate,
        direction = RoleBindings.FollowBindings.Direction,
        depth = RoleBindings.FollowBindings.Depth,
    };

    private static readonly object CarryBindingsAsSent = new
    {
        predicate = RoleBindings.CarryBindings.Predicate,
        direction = RoleBindings.CarryBindings.Direction,
    };

    // A role is read off the drawing only when its role Thing is in it.
    private static readonly IReadOnlyList<Role> DrawingRoles =
        [.. PipelineRoles.DagRoles, PipelineRoles.ExternalSystem, PipelineRoles.StandsFor, PipelineRoles.ToldThrough, PipelineRoles.Choice,
         PipelineRoles.CompletionRange, PipelineRoles.AwaitsThrough, PipelineRoles.PipelineTell, PipelineRoles.PipelineFollowOn,
         PipelineRoles.PipelineStop, PipelineRoles.RequestedBy, PipelineRoles.PipelineWait, PipelineRoles.ReachedAlong, PipelineRoles.PipelineRelate,
         PipelineRoles.NotifiedConnection, PipelineRoles.HoldsFailureRule, PipelineRoles.OfFailureKind, .. PipelineRoles.KindsOfFailure];

    private static readonly IReadOnlyList<Role> StartRoles =
    [
        PipelineRoles.Pipeline, PipelineRoles.PipelineInput, PipelineRoles.Connection,
        PipelineRoles.StateWatch, PipelineRoles.StandsFor, PipelineRoles.PipelineStart,
        PipelineRoles.MessageKind, PipelineRoles.ExternalSystem, PipelineRoles.NotifiedConnection, PipelineRoles.HoldsBox,
    ];

    public async Task<PipelineGraph> LoadPipelineSubgraphAsync(Guid pipelineId, CancellationToken cancellationToken)
    {
        // The predicate Things and the role Things are asked for outright: includeRelationships does not pull predicate
        // Things, and a role missing from the snapshot has to mean the model binds it to nothing. The rules run in
        // order: one step along each predicate a pipeline's parts are joined along, from the pipeline out to its
        // services, then one `is` step for the kind a service or node is, then one step for that kind's ports, which
        // the walk from the pipeline never reaches because includeIsAncestors closes over `is` only after the
        // traversal. The told-through step comes before the notifies step, so a told-through predicate's connection
        // is read, and the last step reaches that connection's service.
        // Only outgoing relationships travel: every edge the drawing is read along runs outward from a Thing in the
        // answer, and without the rule the broker also returns every `is` written to an ancestor such as Connection.
        var selector = new
        {
            ids = DrawingRoles.Select(role => role.Id).Prepend(pipelineId).ToArray(),
            names = new[] { PlatformPredicates.Is, ModelNames.Binds },
            traverse = new object[]
            {
                new { predicateRole = PipelineRoles.HoldsBox.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.CallsThrough.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.RunsOn.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.HoldsWire.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.HoldsPath.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.HoldsFailureRule.Id, direction = "outgoing", depth = 1 },
                new { predicate = PlatformPredicates.Is, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.HoldsPort.Id, direction = "outgoing", depth = 1 },
                FollowBindingsAsSent,
                new { predicateRole = PipelineRoles.InputConnector.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.OutputConnector.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.StandsFor.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.ToldThrough.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.NotifiedConnection.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.Choice.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.CompletionRange.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.ComparesWith.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.ReachedAlong.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.RunsOn.Id, direction = "outgoing", depth = 1 },
            },
            includeIsAncestors = true,
            includeRelationships = true,
            relationships = new object[] { new { direction = "outgoing" } },
        };

        return await LoadSnapshotAsync(selector, TimeSpan.FromSeconds(30), cancellationToken);
    }

    public async Task<PipelineGraph> LoadStartSubgraphAsync(Guid targetId, IReadOnlyCollection<Guid> arrivingRelatesTo, CancellationToken cancellationToken)
    {
        // Start nodes are selected by role and never walked to from what they stand for: a model may use the predicate
        // standsFor binds for other relationships, and one shared Thing would bring everything that points at it.
        // Relationship rules leave out the call records, one for each Thing that ever entered a connection's state.
        // Every stands-for edge out of a start node is read, so a node standing for a Thing the read leaves out
        // is not taken to fit.
        var selector = new
        {
            ids = StartRoles.Select(role => role.Id).Prepend(targetId).Concat(arrivingRelatesTo).ToArray(),
            names = new[] { PlatformPredicates.Is, ModelNames.Binds },
            boundTypes = new[] { PipelineRoles.PipelineInput.Id, PipelineRoles.Pipeline.Id },
            traverse = new object[]
            {
                FollowBindingsAsSent,
                new { predicateRole = PipelineRoles.StateWatch.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.NotifiedConnection.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.PipelineStart.Id, direction = "outgoing", depth = 1 },
            },
            includeIsAncestors = true,
            includeRelationships = true,
            relationships = new object[]
            {
                new { predicate = PlatformPredicates.Is, direction = "outgoing" },
                CarryBindingsAsSent,
                new { predicateRole = PipelineRoles.StateWatch.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.NotifiedConnection.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.StandsFor.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.HoldsBox.Id, direction = "incoming", farEndRole = new[] { PipelineRoles.Pipeline.Id } },
                new { predicateRole = PipelineRoles.PipelineStart.Id, direction = "outgoing" },
            },
        };

        return await LoadSnapshotAsync(selector, TimeSpan.FromSeconds(15), cancellationToken);
    }

    // The relationships out of a Thing are what it was written with, so they stay few however much is later related to it.
    public async Task<IReadOnlyList<Guid>> RelatedFromAsync(Guid thingId, CancellationToken cancellationToken)
    {
        var graph = await ReadWithOutgoingRelationshipsAsync(thingId, cancellationToken);
        return graph.Thing(thingId) is { } thing ? graph.TargetIdsFrom(thing).ToList() : [];
    }

    private Task<PipelineGraph> ReadWithOutgoingRelationshipsAsync(Guid thingId, CancellationToken cancellationToken) =>
        LoadSnapshotAsync(new
        {
            ids = new[] { thingId },
            includeIsAncestors = false,
            includeRelationships = true,
            relationships = new object[] { new { direction = "outgoing" } },
        }, TimeSpan.FromSeconds(15), cancellationToken);

    public async Task<IReadOnlyList<RunSubject>> ReachedAlongAsync(Guid thingId, Guid predicateId, CancellationToken cancellationToken)
    {
        var from = await ReadWithOutgoingRelationshipsAsync(thingId, cancellationToken);
        if (from.Thing(thingId) is not { } thing)
            throw new InvalidOperationException($"the model holds no Thing {thingId}");

        var reachedIds = from.TargetIdsFromAlong(thing, predicateId).Distinct().ToArray();
        if (reachedIds.Length == 0) return [];

        var reached = await LoadSnapshotAsync(new { ids = reachedIds, includeIsAncestors = false, includeRelationships = false },
            TimeSpan.FromSeconds(15), cancellationToken);
        return reachedIds.Select(id => new RunSubject(id, reached.Thing(id)?.Name ?? string.Empty)).ToList();
    }

    public async Task CreateRunAsync(
        Guid runId, Guid pipelineId, CancellationToken cancellationToken, RunSubject? subject = null, Guid? requestId = null,
        JsonElement? parameters = null, Guid? startedBy = null, string? refusal = null, bool rehearsal = false, Guid? repeats = null,
        Guid? callRecordId = null, long? queueNumber = null)
    {
        // The result, the error and the finish are declared here with no value. Each is known only once the
        // run ends, and the property route sets a property the Thing already carries — so a run given one
        // only at the end is a run that can never be given one.
        var now = Now();
        var properties = new Dictionary<string, string?>
        {
            [ModelNames.Status] = refusal is not null ? RunStatus.Refused : queueNumber is null ? RunStatus.Running : RunStatus.Queued,
            [ModelNames.StartedUtc] = now,
            [ModelNames.FinishedUtc] = refusal is null ? null : now,
            [ModelNames.Parameters] = parameters is { ValueKind: not JsonValueKind.Undefined } given ? SignedParts.LeftOutOf(given).GetRawText() : null,
            [ModelNames.Result] = null,
            [ModelNames.Error] = refusal,
            [ModelNames.Rehearsal] = rehearsal ? "true" : "false",
        };
        if (requestId is { } request) properties[ModelNames.RequestId] = request.ToString();
        if (callRecordId is { } callRecord) properties[ModelNames.CallRecordId] = callRecord.ToString();
        if (queueNumber is { } number) properties[ModelNames.QueueNumber] = number.ToString(CultureInfo.InvariantCulture);
        var runKind = await BoundAsync(PipelineRoles.PipelineRun, cancellationToken);
        var relationships = new List<(Guid, Guid, Guid)>
        {
            (runId, await ResolveByNameAsync(PlatformPredicates.Is, cancellationToken), runKind),
            (runId, await BoundAsync(PipelineRoles.RunOf, cancellationToken), pipelineId),
        };
        if (refusal is null || callRecordId is not null) relationships.AddRange(await HoldingAsync(runId, cancellationToken));
        if (startedBy is { } starter) relationships.AddRange(await RelatingIfBoundAsync(runId, PipelineRoles.StartingRun, starter, cancellationToken));
        if (repeats is { } repeated) relationships.AddRange(await RelatingIfBoundAsync(runId, PipelineRoles.RepeatedRun, repeated, cancellationToken));
        if (subject is { } about) relationships.AddRange(await RelatingIfBoundAsync(runId, PipelineRoles.RunSubject, about.Id, cancellationToken));
        await WriteThingInOneFragmentAsync(runId, RunName(runId), properties, relationships, cancellationToken);
        if (refusal is null) _nodeRunsOfRunsGoingOn.TryAdd(runId, new());
    }

    public Task BeginQueuedRunAsync(Guid runId, CancellationToken cancellationToken) =>
        WriteThingInOneFragmentAsync(runId, RunName(runId),
            new Dictionary<string, string?> { [ModelNames.Status] = RunStatus.Running, [ModelNames.StartedUtc] = Now() }, [], cancellationToken);

    // None when the model binds nothing to the role, so the run is recorded without the relationship rather than refused.
    private async Task<IReadOnlyList<(Guid Subject, Guid Predicate, Guid Target)>> RelatingIfBoundAsync(
        Guid runId, Role role, Guid targetId, CancellationToken cancellationToken)
    {
        if (await TryBoundAsync(role, cancellationToken) is { } predicateId) return [(runId, predicateId, targetId)];
        Logger.LogWarning("The model binds nothing to the role {Role}; run {RunId} is recorded without its relationship to {TargetId}",
            role.Word, runId, targetId);
        return [];
    }

    public async Task SetNodeRunStatusAsync(Guid runId, Guid nodeId, string nodeName, string status, string? error, CancellationToken cancellationToken, int? index = null, int total = 0,
        IReadOnlyDictionary<string, JsonElement>? outputs = null, Guid? decision = null, Watch? watch = null, bool ranOverNoItems = false, int? timesAsked = null)
    {
        var nodeRunId = NodeRunIdOf(runId, nodeId, index);
        var (watched, retracted) = await WatchEdgesAsync(nodeRunId, status, watch, cancellationToken);
        var now = Now();
        var nodeRuns = _nodeRunsOfRunsGoingOn.GetValueOrDefault(runId);
        var firstTried = nodeRuns?.TryAdd(nodeRunId, new NodeRunToWrite(NodeRunName(nodeName, index), now)) ?? false;
        if (nodeRuns?[nodeRunId] is { } toWrite)
        {
            // Not written yet — create the Thing and wire it into the run, declaring every
            // property a later transition writes.
            var properties = new Dictionary<string, string?>
            {
                [ModelNames.Status] = status,
                [ModelNames.Error] = error,
                [ModelNames.StartedUtc] = toWrite.StartedUtc,
                [ModelNames.FinishedUtc] = RunStatus.IsFinished(status) ? now : null,
                [ModelNames.Outputs] = outputs is null ? null : OutputsText(outputs),
                [ModelNames.Decision] = decision?.ToString(),
            };
            // After a failed first write an attempt may already have written the count.
            if (firstTried || timesAsked is not null) properties[ModelNames.Attempts] = timesAsked?.ToString(CultureInfo.InvariantCulture);
            foreach (var (name, instant) in DeadlinesOf(status, watch)) properties[name] = instant;
            if (index is int idx)
            {
                properties[ModelNames.Index] = idx.ToString();
                properties[ModelNames.Total] = total.ToString();
            }
            if (ranOverNoItems) properties[ModelNames.Total] = NoItems;
            var nodeRunKind = await BoundAsync(PipelineRoles.NodeRun, cancellationToken);
            await WriteFragmentAsync(toWrite.Name, [(nodeRunId, toWrite.Name, properties)],
            [
                (nodeRunId, await ResolveByNameAsync(PlatformPredicates.Is, cancellationToken), nodeRunKind),
                (runId, await BoundAsync(PipelineRoles.HoldsNodeRun, cancellationToken), nodeRunId),
                (nodeRunId, await BoundAsync(PipelineRoles.NodeRunOf, cancellationToken), nodeId),
                .. watched,
            ], retracted, cancellationToken);
            nodeRuns[nodeRunId] = null;
            return;
        }

        var changed = ChangedOnANodeRun(status, error, outputs, decision);
        foreach (var (name, instant) in DeadlinesOf(status, watch)) changed[name] = instant;
        if (ranOverNoItems) changed[ModelNames.Total] = NoItems;
        // An item that runs again may be one of another number of items than before.
        if (index is not null && status == RunStatus.Running) changed[ModelNames.Total] = total.ToString(CultureInfo.InvariantCulture);
        if (timesAsked is { } asked) changed[ModelNames.Attempts] = asked.ToString(CultureInfo.InvariantCulture);
        await WriteFragmentAsync(NodeRunName(nodeName, index), [(nodeRunId, NodeRunName(nodeName, index), changed)],
            watched, retracted, cancellationToken);
    }

    public async Task SetStatusOfADeletedNodesRunAsync(Guid nodeRunId, string status, string? error, Watch? watch, CancellationToken cancellationToken)
    {
        var (watched, retracted) = await WatchEdgesAsync(nodeRunId, status, watch, cancellationToken);
        var name = $"NodeRun {nodeRunId:N}";
        await WriteFragmentAsync(name, [(nodeRunId, name, ChangedOnANodeRun(status, error, outputs: null, decision: null))], watched, retracted, cancellationToken);
    }

    private const string NoItems = "0";

    private static IEnumerable<(string Name, string Instant)> DeadlinesOf(string status, Watch? watch)
    {
        if (status != RunStatus.Waiting || watch is null) yield break;
        if (watch.Until is { } until) yield return (ModelNames.WaitsUntil, until.ToString("o", CultureInfo.InvariantCulture));
        if (watch.RealUntil is { } realUntil) yield return (ModelNames.WaitsUntilRealTime, realUntil.ToString("o", CultureInfo.InvariantCulture));
    }

    // Changed on the same Thing, so the view watching it sees each property change rather than a new node.
    private Dictionary<string, string?> ChangedOnANodeRun(string status, string? error, IReadOnlyDictionary<string, JsonElement>? outputs, Guid? decision)
    {
        var changed = new Dictionary<string, string?> { [ModelNames.Status] = status };
        if (error != null) changed[ModelNames.Error] = error;
        if (RunStatus.IsFinished(status)) changed[ModelNames.FinishedUtc] = Now();
        if (outputs is not null) changed[ModelNames.Outputs] = OutputsText(outputs);
        if (decision is { } decided) changed[ModelNames.Decision] = decided.ToString();
        return changed;
    }

    private async Task<(IReadOnlyList<(Guid Subject, Guid Predicate, Guid Target)> Written, IReadOnlyList<(Guid Subject, Guid Predicate, Guid Target)> Retracted)>
        WatchEdgesAsync(Guid nodeRunId, string status, Watch? watch, CancellationToken cancellationToken)
    {
        if (watch is null) return ([], []);
        var edges = new List<(Guid Subject, Guid Predicate, Guid Target)>();
        if (watch.AwaitedId is { } awaited) edges.Add((nodeRunId, await BoundAsync(PipelineRoles.AwaitedThing, cancellationToken), awaited));
        if (watch.RangeId is { } range) edges.Add((nodeRunId, await BoundAsync(PipelineRoles.StateWatch, cancellationToken), range));
        return status == RunStatus.Waiting ? (edges, []) : ([], edges);
    }

    public async Task ResumeFromWaitAsync(Guid runId, Guid nodeId, string nodeName, IReadOnlyDictionary<string, JsonElement> outputs, Guid? decision, Watch watch,
        CancellationToken cancellationToken)
    {
        var nodeRunId = DeterministicGuid(runId, nodeId);
        var (_, retracted) = await WatchEdgesAsync(nodeRunId, RunStatus.Succeeded, watch, cancellationToken);
        await WriteFragmentAsync(NodeRunName(nodeName, null),
        [
            (nodeRunId, NodeRunName(nodeName, null), ChangedOnANodeRun(RunStatus.Succeeded, null, outputs, decision)),
            (runId, RunName(runId), new Dictionary<string, string?> { [ModelNames.Status] = RunStatus.Running }),
        ], await HoldingAsync(runId, cancellationToken), retracted, cancellationToken);
    }

    public async Task<HeldNodeRun?> NodeRunAsync(Guid thingId, CancellationToken cancellationToken)
    {
        var selector = new
        {
            ids = new[] { thingId, PipelineRoles.NodeRun.Id, PipelineRoles.HoldsNodeRun.Id, PipelineRoles.NodeRunOf.Id },
            names = new[] { PlatformPredicates.Is, ModelNames.Binds },
            traverse = new object[]
            {
                FollowBindingsAsSent,
                new { predicateRole = PipelineRoles.HoldsNodeRun.Id, direction = "incoming", depth = 1 },
            },
            includeIsAncestors = false,
            includeRelationships = true,
            relationships = new object[]
            {
                new { predicate = PlatformPredicates.Is, direction = "outgoing" },
                CarryBindingsAsSent,
                new { predicateRole = PipelineRoles.HoldsNodeRun.Id, direction = "incoming" },
                new { predicateRole = PipelineRoles.NodeRunOf.Id, direction = "outgoing" },
            },
        };
        var graph = await LoadSnapshotAsync(selector, TimeSpan.FromSeconds(15), cancellationToken);
        if (graph.Thing(thingId) is not { } nodeRun || !graph.IsOf(nodeRun, PipelineRoles.NodeRun)
            || graph.RelationshipsIntoAlong(nodeRun, PipelineRoles.HoldsNodeRun).FirstOrDefault() is not { } held)
            return null;
        return new HeldNodeRun(held.SubjectId, UndeletedTarget(graph, nodeRun, PipelineRoles.NodeRunOf));
    }

    // Deleting a Thing takes its relationships with it, so a missing one means the target is deleted. That holds only
    // while the role is bound, so an unbound role fails the read.
    private static Guid? UndeletedTarget(PipelineGraph graph, GraphThing record, Role role) =>
        graph.Bound(role) is null
            ? throw new InvalidOperationException($"The model binds nothing to the role {role.Word}.")
            : graph.RelationshipsAlong(record, role).Select(rel => (Guid?)rel.TargetId).FirstOrDefault();

    private static string NodeRunName(string nodeName, int? index) =>
        index is int item ? $"NodeRun {nodeName} #{item}" : $"NodeRun {nodeName}";

    private static string RunName(Guid runId) => $"PipelineRun {runId:N}";

    private static string OutputsText(IReadOnlyDictionary<string, JsonElement> outputs) =>
        JsonSerializer.Serialize(outputs.ToDictionary(output => output.Key, output => SignedParts.LeftOutOf(output.Value)));

    // The broker takes an edge it already holds as nothing new, so the status fragment of a run not released always holds it.
    public async Task SetRunStatusAsync(Guid runId, string status, CancellationToken cancellationToken, string? error = null, bool heldUntilReported = false)
    {
        var changed = new Dictionary<string, string?> { [ModelNames.Status] = status };
        if (error != null) changed[ModelNames.Error] = error;
        var finished = RunStatus.IsFinished(status);
        if (finished) changed[ModelNames.FinishedUtc] = Now();
        var released = finished && !heldUntilReported;
        await WriteFragmentAsync(RunName(runId), [(runId, RunName(runId), changed)],
            released ? [] : await HoldingAsync(runId, cancellationToken),
            released ? await HeldByTheOrchestratorAsync(runId, cancellationToken) : [], cancellationToken);
        if (released) _nodeRunsOfRunsGoingOn.TryRemove(runId, out _);
    }

    private async Task<IReadOnlyList<(Guid Subject, Guid Predicate, Guid Target)>> HoldingAsync(Guid runId, CancellationToken cancellationToken)
    {
        var holding = await HeldByTheOrchestratorAsync(runId, cancellationToken);
        if (holding.Count == 0)
            Logger.LogWarning("The model does not bind both roles {Orchestrator} and {HoldsRun}; run {RunId} is recorded unheld, so a restart cannot recover it",
                PipelineRoles.Orchestrator.Word, PipelineRoles.HoldsRun.Word, runId);
        return holding;
    }

    private async Task<IReadOnlyList<(Guid Subject, Guid Predicate, Guid Target)>> HeldByTheOrchestratorAsync(Guid runId, CancellationToken cancellationToken) =>
        await TryBoundAsync(PipelineRoles.Orchestrator, cancellationToken) is { } orchestrator
        && await TryBoundAsync(PipelineRoles.HoldsRun, cancellationToken) is { } holdsRun
            ? [(orchestrator, holdsRun, runId)]
            : [];

    public async Task ReleaseRunAsync(Guid runId, CancellationToken cancellationToken)
    {
        var held = await HeldByTheOrchestratorAsync(runId, cancellationToken);
        if (held.Count > 0) await WriteFragmentAsync($"Release of {RunName(runId)}", [], [], held, cancellationToken);
        _nodeRunsOfRunsGoingOn.TryRemove(runId, out _);
    }

    public int RunsGoingOn => _nodeRunsOfRunsGoingOn.Count;

    public async Task<RunRecord?> ReadRunRecordAsync(Guid runId, CancellationToken cancellationToken)
    {
        var selector = new
        {
            ids = (Guid[])
            [
                runId, PipelineRoles.RepeatedRun.Id, PipelineRoles.AwaitedThing.Id, PipelineRoles.StateWatch.Id,
                PipelineRoles.HoldsNodeRun.Id, PipelineRoles.HoldsAttempt.Id, PipelineRoles.RunOf.Id, PipelineRoles.NodeRunOf.Id,
                PipelineRoles.OfFailureKind.Id, .. PipelineRoles.KindsOfFailure.Select(role => role.Id),
            ],
            names = new[] { ModelNames.Binds },
            traverse = new object[]
            {
                new { predicateRole = PipelineRoles.HoldsNodeRun.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.HoldsAttempt.Id, direction = "outgoing", depth = 1 },
                FollowBindingsAsSent,
                new { predicateRole = PipelineRoles.RepeatedRun.Id, direction = "incoming", depth = 1 },
            },
            includeIsAncestors = false,
            includeRelationships = true,
            relationships = new object[]
            {
                new { predicateRole = PipelineRoles.HoldsNodeRun.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.HoldsAttempt.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.OfFailureKind.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.RunOf.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.NodeRunOf.Id, direction = "outgoing" },
                CarryBindingsAsSent,
                new { predicateRole = PipelineRoles.RepeatedRun.Id, direction = "incoming" },
                new { predicateRole = PipelineRoles.AwaitedThing.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.StateWatch.Id, direction = "outgoing" },
            },
        };
        var graph = await LoadSnapshotAsync(selector, TimeSpan.FromSeconds(15), cancellationToken);
        if (graph.Thing(runId) is not { } run) return null;
        var repeatedBy = graph.IncomingAlong(run, PipelineRoles.RepeatedRun).FirstOrDefault()?.Id;

        var nodes = new Dictionary<Guid, NodeRecord>();
        var ofDeletedNodes = new List<DeletedNodesRun>();
        var items = new Dictionary<Guid, SortedList<int, NodeRecord>>();
        var written = new List<Guid>();
        foreach (var held in graph.OutgoingAlong(run, PipelineRoles.HoldsNodeRun))
        {
            // A model may bind one predicate to holdsNodeRun and holdsMessage, and a message has no status.
            if (held.PropertyString(ModelNames.Status) is not { } nodeStatus) continue;
            var record = new NodeRecord(nodeStatus, OutputsOf(held), AttemptsOf(graph, held),
                held.PropertyString(ModelNames.Error),
                Decision: Guid.TryParse(held.PropertyString(ModelNames.Decision), out var decision) ? decision : null,
                Watching: WatchOf(graph, held) is { AwaitedId: null, RangeId: null } ? null : WatchOf(graph, held),
                TimesAsked: int.TryParse(held.PropertyString(ModelNames.Attempts), out var asked) ? asked : null);
            if (UndeletedTarget(graph, held, PipelineRoles.NodeRunOf) is not { } nodeId)
            {
                ofDeletedNodes.Add(new DeletedNodesRun(held.Id, record));
                continue;
            }
            written.Add(held.Id);
            if (!int.TryParse(held.PropertyString(ModelNames.Index), out var index))
            {
                nodes[nodeId] = held.PropertyString(ModelNames.Total) == NoItems ? record with { Items = [] } : record;
                continue;
            }
            if (!items.TryGetValue(nodeId, out var ofNode))
                items[nodeId] = ofNode = new SortedList<int, NodeRecord>();
            ofNode[index] = record with { Number = new ItemNumber(index, int.TryParse(held.PropertyString(ModelNames.Total), out var total) ? total : 0) };
        }
        foreach (var (nodeId, ofNode) in items)
            if (nodes.TryGetValue(nodeId, out var aggregate))
                nodes[nodeId] = aggregate with { Items = ofNode.Values.ToList() };
        var read = new RunRecord(runId, UndeletedTarget(graph, run, PipelineRoles.RunOf), JsonOf(run.PropertyString(ModelNames.Parameters)), nodes,
            run.CarriesFlag(ModelNames.Rehearsal), run.PropertyString(ModelNames.Status) ?? string.Empty, repeatedBy, CallRecordOf(run))
        {
            OfDeletedNodes = ofDeletedNodes,
        };
        // A run a restart stopped part way through a call is finished, and a person can still have it carried on.
        if (!RunStatus.IsFinished(read.Status) || read.HasAnInterruptedNodeRun)
        {
            var known = _nodeRunsOfRunsGoingOn.GetOrAdd(runId, _ => new());
            foreach (var nodeRunId in written) known[nodeRunId] = null;
        }
        return read;
    }

    private static IReadOnlyList<AttemptRecord> AttemptsOf(PipelineGraph graph, GraphThing nodeRun)
    {
        var attempts = new List<AttemptRecord>();
        foreach (var held in graph.OutgoingAlong(nodeRun, PipelineRoles.HoldsAttempt))
        {
            if (!int.TryParse(held.PropertyString(ModelNames.Number), out var number)
                || !DateTimeOffset.TryParse(held.PropertyString(ModelNames.StartedUtc), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var started)
                || !DateTimeOffset.TryParse(held.PropertyString(ModelNames.FinishedUtc), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var finished))
                continue;
            attempts.Add(new AttemptRecord(number, started, finished, held.PropertyString(ModelNames.Status) ?? string.Empty, held.PropertyString(ModelNames.Error),
                graph.KindOfFailure(held)));
        }
        return attempts.OrderBy(attempt => attempt.Number).ToList();
    }

    public async Task RecordAttemptAsync(Guid runId, Guid nodeId, int? index, AttemptRecord attempt, CancellationToken cancellationToken)
    {
        var made = await AttemptToWriteAsync(runId, NodeRunIdOf(runId, nodeId, index), attempt, cancellationToken);
        await WriteFragmentAsync(made.Name, [made.Attempt, made.NodeRun], made.Relationships, [], cancellationToken);
    }

    public async Task RecordCalculatingAgainAsync(Guid runId, Guid saveId, AttemptRecord attempt, IReadOnlyList<StepTakenBack> steps, CancellationToken cancellationToken)
    {
        var made = await AttemptToWriteAsync(runId, NodeRunIdOf(runId, saveId, null), attempt, cancellationToken);
        made.NodeRun.Properties[ModelNames.Status] = RunStatus.Trying;
        var takenBack = steps.SelectMany(step => step.NumbersOfItsItems.Select(number => (int?)number).Prepend(null).Select(index =>
            (NodeRunIdOf(runId, step.NodeId, index), NodeRunName(step.Name, index), new Dictionary<string, string?> { [ModelNames.Status] = RunStatus.Trying })));
        await WriteFragmentAsync(made.Name, [made.Attempt, made.NodeRun, .. takenBack], made.Relationships, [], cancellationToken);
    }

    private sealed record AttemptToWrite(
        string Name, (Guid Id, string Name, Dictionary<string, string?> Properties) Attempt, (Guid Id, string Name, Dictionary<string, string?> Properties) NodeRun,
        IReadOnlyList<(Guid Subject, Guid Predicate, Guid Target)> Relationships);

    private async Task<AttemptToWrite> AttemptToWriteAsync(Guid runId, Guid nodeRunId, AttemptRecord attempt, CancellationToken cancellationToken)
    {
        var attemptId = DeterministicGuid(nodeRunId, AttemptsOfANodeRun, attempt.Number);
        var properties = new Dictionary<string, string?>
        {
            [ModelNames.Number] = attempt.Number.ToString(CultureInfo.InvariantCulture),
            [ModelNames.StartedUtc] = attempt.StartedUtc.ToString("o"),
            [ModelNames.FinishedUtc] = attempt.FinishedUtc.ToString("o"),
            [ModelNames.Status] = attempt.Status,
            [ModelNames.Error] = attempt.Error,
        };
        var name = $"Attempt {attempt.Number} {nodeRunId:N}";
        // The broker names a Thing when it creates it and keeps that name, so a node run not written yet is given its own here.
        var nodeRunName = _nodeRunsOfRunsGoingOn.GetValueOrDefault(runId)?.GetValueOrDefault(nodeRunId)?.Name ?? $"NodeRun {nodeRunId:N}";
        var attemptKind = await BoundAsync(PipelineRoles.Attempt, cancellationToken);
        List<(Guid, Guid, Guid)> failedAs = PipelineRoles.KindsOfFailure.FirstOrDefault(role => role.Word == attempt.Kind) is { } failure
            ? [(attemptId, await BoundAsync(PipelineRoles.OfFailureKind, cancellationToken), await BoundAsync(failure, cancellationToken))]
            : [];
        return new AttemptToWrite(name,
            (attemptId, name, properties),
            (nodeRunId, nodeRunName, new Dictionary<string, string?> { [ModelNames.Attempts] = attempt.Number.ToString(CultureInfo.InvariantCulture) }),
            [
                (attemptId, await ResolveByNameAsync(PlatformPredicates.Is, cancellationToken), attemptKind),
                (nodeRunId, await BoundAsync(PipelineRoles.HoldsAttempt, cancellationToken), attemptId),
                .. failedAs,
            ]);
    }

    // Attempts are numbered under their node run, so their identifiers are derived in a space of their own.
    private static readonly Guid AttemptsOfANodeRun = new("a77e3b1c-6d0e-4c4f-9b2a-5f1e2d3c4b5a");

    public async Task<HeldRunsListing> ListHeldRunsAsync(CancellationToken cancellationToken)
    {
        var graph = await HeldRunsAsync(cancellationToken);
        return new HeldRunsListing(OwedIn(graph), WaitsIn(graph), UnfinishedIn(graph), QueuedIn(graph));
    }

    private static List<UnfinishedNodeRun> UnfinishedIn(PipelineGraph graph)
    {
        var unfinished = new List<UnfinishedNodeRun>();
        foreach (var nodeRun in graph.Things)
        {
            if (nodeRun.PropertyString(ModelNames.Status) is not (RunStatus.Trying or RunStatus.Running) || RunHolding(graph, nodeRun) is not { } runId)
                continue;
            unfinished.Add(new UnfinishedNodeRun(runId, UndeletedTarget(graph, nodeRun, PipelineRoles.NodeRunOf)));
        }
        return unfinished;
    }

    // A model may bind one predicate to holdsRun and holdsNodeRun, and what the orchestrator holds is a run.
    private static Guid? RunHolding(PipelineGraph graph, GraphThing nodeRun)
    {
        var orchestrator = graph.Bound(PipelineRoles.Orchestrator)?.Id;
        return graph.RelationshipsIntoAlong(nodeRun, PipelineRoles.HoldsNodeRun)
            .Where(held => held.SubjectId != orchestrator)
            .Select(held => (Guid?)held.SubjectId)
            .FirstOrDefault();
    }

    private static IReadOnlyDictionary<string, JsonElement> OutputsOf(GraphThing nodeRun) =>
        JsonOf(nodeRun.PropertyString(ModelNames.Outputs)) is { ValueKind: JsonValueKind.Object } outputs
            ? outputs.EnumerateObject().ToDictionary(output => output.Name, output => output.Value.Clone(), StringComparer.Ordinal)
            : new Dictionary<string, JsonElement>(StringComparer.Ordinal);

    private static JsonElement JsonOf(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return default;
        try { return JsonDocument.Parse(text).RootElement.Clone(); }
        catch (JsonException) { return default; }
    }

    private static async Task<string> ErrorOfAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        ReasonFor(response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));

    private static string ReasonFor(HttpStatusCode status, string body) =>
        PlatformAnswer.ErrorWordsIn(body) ?? $"HTTP {(int)status}";

    private static List<HeldWait> WaitsIn(PipelineGraph graph)
    {
        var waits = new List<HeldWait>();
        foreach (var nodeRun in graph.Things)
        {
            if (nodeRun.PropertyString(ModelNames.Status) != RunStatus.Waiting || RunHolding(graph, nodeRun) is not { } runId)
                continue;
            waits.Add(new HeldWait(runId, UndeletedTarget(graph, nodeRun, PipelineRoles.NodeRunOf), WatchOf(graph, nodeRun), AnswerOf(graph, nodeRun),
                CallFailedWithOf(graph, nodeRun)));
        }
        return waits;
    }

    private static Watch WatchOf(PipelineGraph graph, GraphThing nodeRun) =>
        new(graph.RelationshipsAlong(nodeRun, PipelineRoles.AwaitedThing).Select(rel => (Guid?)rel.TargetId).FirstOrDefault(),
            graph.RelationshipsAlong(nodeRun, PipelineRoles.StateWatch).Select(rel => (Guid?)rel.TargetId).FirstOrDefault(),
            InstantOf(nodeRun, ModelNames.WaitsUntil), InstantOf(nodeRun, ModelNames.WaitsUntilRealTime));

    private static DateTimeOffset? InstantOf(GraphThing nodeRun, string name) =>
        DateTimeOffset.TryParse(nodeRun.PropertyString(name), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var instant)
            ? instant : null;

    // The platform marks its record of calling the node run's connection Completed once this orchestrator answered the call.
    private static WaitAnswer AnswerOf(PipelineGraph graph, GraphThing nodeRun) =>
        graph.RelationshipsIntoAlong(nodeRun, PlatformRoles.CallRecord).FirstOrDefault() is not { } record ? WaitAnswer.None
        : record.Properties.TryGetValue(CallStateProperty, out var state) && state.ValueKind == JsonValueKind.String && state.GetString() == CallCompleted ? WaitAnswer.Done
        : WaitAnswer.Underway;

    private static string? CallFailedWithOf(PipelineGraph graph, GraphThing nodeRun) =>
        graph.RelationshipsIntoAlong(nodeRun, PlatformRoles.CallRecord).FirstOrDefault() is { } record
        && record.Properties.TryGetValue(ModelNames.CallFailedWith, out var error) && error.ValueKind == JsonValueKind.String
            ? error.GetString()
            : null;

    private const string CallStateProperty = "__CallState";
    private const string CallCompleted = "Completed";

    private static Guid? CallRecordOf(GraphThing run) =>
        Guid.TryParse(run.PropertyString(ModelNames.CallRecordId), out var callRecordId) ? callRecordId : null;

    private static List<OwedReport> OwedIn(PipelineGraph graph)
    {
        if (graph.Bound(PipelineRoles.Orchestrator) is not { } orchestrator) return [];
        return graph.OutgoingAlong(orchestrator, PipelineRoles.HoldsRun)
            .Select(run => CallRecordOf(run) is { } callRecordId
                ? new OwedReport(run.Id, callRecordId, run.PropertyString(ModelNames.Status) ?? string.Empty, run.PropertyString(ModelNames.Error))
                : null)
            .OfType<OwedReport>()
            .ToList();
    }

    private static List<QueuedRun> QueuedIn(PipelineGraph graph)
    {
        if (graph.Bound(PipelineRoles.Orchestrator) is not { } orchestrator) return [];
        return graph.OutgoingAlong(orchestrator, PipelineRoles.HoldsRun)
            .Where(run => run.PropertyString(ModelNames.Status) == RunStatus.Queued)
            .Select(run => long.TryParse(run.PropertyString(ModelNames.QueueNumber), NumberStyles.Integer, CultureInfo.InvariantCulture, out var queueNumber)
                ? new QueuedRun(run.Id, UndeletedTarget(graph, run, PipelineRoles.RunOf), queueNumber, CallRecordOf(run))
                : null)
            .OfType<QueuedRun>()
            .ToList();
    }

    private async Task<PipelineGraph> HeldRunsAsync(CancellationToken cancellationToken)
    {
        var selector = new
        {
            ids = new[]
            {
                PipelineRoles.Orchestrator.Id, PipelineRoles.AwaitedThing.Id, PipelineRoles.StateWatch.Id, PlatformRoles.CallRecord.Id,
                PipelineRoles.HoldsRun.Id, PipelineRoles.HoldsNodeRun.Id, PipelineRoles.RunOf.Id, PipelineRoles.NodeRunOf.Id,
            },
            names = new[] { ModelNames.Binds },
            traverse = new object[]
            {
                FollowBindingsAsSent,
                new { predicateRole = PipelineRoles.HoldsRun.Id, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.HoldsNodeRun.Id, direction = "outgoing", depth = 1 },
            },
            includeIsAncestors = false,
            includeRelationships = true,
            relationships = new object[]
            {
                CarryBindingsAsSent,
                new { predicateRole = PipelineRoles.HoldsRun.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.HoldsNodeRun.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.RunOf.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.NodeRunOf.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.AwaitedThing.Id, direction = "outgoing" },
                new { predicateRole = PipelineRoles.StateWatch.Id, direction = "outgoing" },
                new { predicateRole = PlatformRoles.CallRecord.Id, direction = "incoming" },
            },
        };
        return await LoadSnapshotAsync(selector, TimeSpan.FromSeconds(60), cancellationToken);
    }

    public async Task RelateProducedAsync(Guid runId, Guid nodeId, int? index, IReadOnlyList<Guid> producedThingIds, CancellationToken cancellationToken)
    {
        if (producedThingIds.Count == 0) return;
        var predicateId = await TryBoundAsync(PipelineRoles.ProducedThing, cancellationToken);
        if (predicateId is null)
        {
            Logger.LogWarning("The model binds nothing to the role {Role}; run {RunId} records what node {NodeId} produced without relating to it",
                PipelineRoles.ProducedThing.Word, runId, nodeId);
            return;
        }
        var nodeRunId = NodeRunIdOf(runId, nodeId, index);
        await WriteFragmentAsync($"What NodeRun {nodeRunId:N} produced", [],
            producedThingIds.Distinct().Select(producedId => (nodeRunId, predicateId.Value, producedId)).ToList(), [], cancellationToken);
    }

    public Task SetRunResultAsync(Guid runId, JsonElement result, CancellationToken cancellationToken) =>
        SetPropertyAsync(runId, ModelNames.Result, SignedParts.LeftOutOf(result).GetRawText(), cancellationToken);

    public async Task<StopDelivery> ReadStopDeliveryAsync(Guid relationshipId, CancellationToken cancellationToken)
    {
        if (await ReadRelationshipAsync(relationshipId, cancellationToken) is not { } relationship
            || PredicateOf(relationship) is not { } predicateId
            || await TryBoundAsync(PipelineRoles.RunStopping, cancellationToken) != predicateId)
            return StopDelivery.NotAStop;
        return TryGetPropertyCaseInsensitive(relationship, "Properties", out var properties) && properties.ValueKind == JsonValueKind.Object
            && properties.TryGetProperty(ModelNames.AnsweredUtc, out var answered) && answered.ValueKind != JsonValueKind.Null
                ? StopDelivery.Answered
                : StopDelivery.NotYetAnswered;
    }

    public Task MarkStopAnsweredAsync(Guid relationshipId, CancellationToken cancellationToken) =>
        PutPropertyAsync($"relationships/{relationshipId}", ModelNames.AnsweredUtc, Now(), cancellationToken, "vos.DateTime");

    // The broker sends the relationship to the Thing back as a stop only once the whole fragment is written, so the request
    // already names the run that wrote it, and that run is never stopped by it.
    public async Task WriteStopRequestAsync(Guid runId, Guid thingId, string? reason, CancellationToken cancellationToken)
    {
        var requestId = Guid.NewGuid();
        await WriteThingInOneFragmentAsync(requestId, $"StopRequest {requestId:N}", new Dictionary<string, string?> { [ModelNames.Reason] = reason },
        [
            (requestId, await ResolveByNameAsync(PlatformPredicates.Is, cancellationToken), await BoundAsync(PipelineRoles.StopRequest, cancellationToken)),
            (requestId, await BoundAsync(PipelineRoles.RequestedBy, cancellationToken), runId),
            (requestId, await BoundAsync(PipelineRoles.RunStopping, cancellationToken), thingId),
        ], cancellationToken);
    }

    public async Task<StopRequested> StopRequestedAsync(Guid stopRequestId, Guid targetId, CancellationToken cancellationToken)
    {
        var selector = new
        {
            ids = new[] { stopRequestId, targetId, PipelineRoles.RunSubject.Id, PipelineRoles.PipelineRun.Id, PipelineRoles.RequestedBy.Id },
            names = new[] { ModelNames.Binds, PlatformPredicates.Is },
            traverse = new object[]
            {
                FollowBindingsAsSent,
                new { predicateRole = PipelineRoles.RunSubject.Id, direction = "incoming", depth = 1 },
            },
            includeIsAncestors = false,
            includeRelationships = true,
            relationships = new object[]
            {
                CarryBindingsAsSent,
                new { predicate = PlatformPredicates.Is, direction = "outgoing" },
                new { predicateRole = PipelineRoles.RunSubject.Id, direction = "incoming" },
                new { predicateRole = PipelineRoles.RequestedBy.Id, direction = "outgoing" },
            },
        };
        var graph = await LoadSnapshotAsync(selector, TimeSpan.FromSeconds(15), cancellationToken);
        var request = graph.Thing(stopRequestId);
        var reason = request?.PropertyString(ModelNames.Reason) is { Length: > 0 } stated ? stated : "Stopped by request.";
        var requestedBy = request is null ? [] : graph.RelationshipsAlong(request, PipelineRoles.RequestedBy).Select(along => along.TargetId).ToHashSet();
        if (graph.Thing(targetId) is not { } target) return new StopRequested(stopRequestId, reason, []);
        if (graph.IsOf(target, PipelineRoles.PipelineRun))
            return new StopRequested(stopRequestId, reason, requestedBy.Contains(target.Id) ? [] : [target.Id]);

        var going = graph.IncomingAlong(target, PipelineRoles.RunSubject)
            .Where(run => !requestedBy.Contains(run.Id) && run.PropertyString(ModelNames.Status) is { } status && !RunStatus.IsFinished(status))
            .Select(run => run.Id)
            .ToList();
        return new StopRequested(stopRequestId, reason, going);
    }

    public async Task RelateStoppedByAsync(Guid runId, Guid stopRequestId, CancellationToken cancellationToken)
    {
        foreach (var (run, stoppedBy, request) in await RelatingIfBoundAsync(runId, PipelineRoles.StoppedBy, stopRequestId, cancellationToken))
            await WriteRelationshipAsync(run, stoppedBy, request, cancellationToken);
    }

    public async Task<RunSubject?> SubjectAsync(Guid thingId, CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(10));
        var response = await client.GetAsync($"{MyceliumUrl}/api/things/{thingId}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        await EnsureAcceptedAsync(response, $"the read of the Thing {thingId}", cancellationToken);

        var thing = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return new RunSubject(thingId,
            TryGetPropertyCaseInsensitive(thing, "Name", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString()! : string.Empty);
    }

    // The broker answers 404 for a deleted Thing and for one the caller may not read, but answers the state history of the deleted one only.
    public async Task<bool> IsDeletedAsync(Guid thingId, CancellationToken cancellationToken)
    {
        if (await SubjectAsync(thingId, cancellationToken) is not null) return false;

        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(10));
        using var stateHistory = await client.GetAsync($"{MyceliumUrl}/api/things/{thingId}/state-transitions", HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (stateHistory.StatusCode == HttpStatusCode.NotFound) return false;
        await EnsureAcceptedAsync(stateHistory, $"the read of the state history of the Thing {thingId}", cancellationToken);
        return true;
    }

    public async Task<Guid?> PredicateOfAsync(Guid relationshipId, CancellationToken cancellationToken) =>
        await ReadRelationshipAsync(relationshipId, cancellationToken) is { } relationship ? PredicateOf(relationship) : null;

    private async Task<JsonElement?> ReadRelationshipAsync(Guid relationshipId, CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(10));
        var response = await client.GetAsync($"{MyceliumUrl}/api/relationships/{relationshipId}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        await EnsureAcceptedAsync(response, $"the read of the relationship {relationshipId}", cancellationToken);
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
    }

    private static Guid? PredicateOf(JsonElement relationship) =>
        TryGetPropertyCaseInsensitive(relationship, "PredicateId", out var predicate)
        && predicate.ValueKind == JsonValueKind.String && Guid.TryParse(predicate.GetString(), out var predicateId)
            ? predicateId
            : null;

    public async Task SendMessageAsync(Guid runId, Telling telling, JsonElement payload, CancellationToken cancellationToken)
    {
        var messageId = Guid.NewGuid();
        var messageKind = await BoundAsync(PipelineRoles.SentMessage, cancellationToken);
        await WriteThingInOneFragmentAsync(messageId, $"Message to {telling.SystemName} {runId:N}",
            new Dictionary<string, string?> { [ModelNames.Payload] = SignedParts.LeftOutOf(payload).GetRawText() },
        [
            (messageId, await ResolveByNameAsync(PlatformPredicates.Is, cancellationToken), messageKind),
            (runId, await BoundAsync(PipelineRoles.HoldsMessage, cancellationToken), messageId),
            (messageId, telling.PredicateId, telling.SystemId),
        ], cancellationToken);
    }

    public async Task<NodeCallResult> CallAsync(string subdomain, JsonElement envelope, CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromMinutes(5));
        var response = await client.PostAsync($"{MyceliumUrl}/api/endpoints/{Uri.EscapeDataString(subdomain)}",
            new StringContent(envelope.GetRawText(), Encoding.UTF8, "application/json"), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return new NodeCallResult((int)response.StatusCode, body);
    }

    private async Task<PipelineGraph> LoadSnapshotAsync(object selector, TimeSpan timeout, CancellationToken cancellationToken) =>
        SnapshotParser.Parse(await SnapshotAsync(selector, timeout, cancellationToken));

    private async Task<JsonElement> SnapshotAsync(object selector, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(timeout);
        var response = await client.PostAsync($"{MyceliumUrl}/api/snapshots",
            new StringContent(JsonSerializer.Serialize(selector), Encoding.UTF8, "application/json"), cancellationToken);
        await EnsureAcceptedAsync(response, "a snapshot", cancellationToken);
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
    }

    public Task<IReadOnlyList<Cadence>> CadencesAsync(CancellationToken cancellationToken)
    {
        var model = Served.OfTheWorkInHand();
        if (model.HasEnded) return Task.FromResult<IReadOnlyList<Cadence>>([]);
        lock (model.FollowLock) model.FollowingCadences ??= FollowCadencesAsync(model, _stopping.Token);
        return model.Cadences.CurrentAsync(cancellationToken);
    }

    // A dropped stream is not resumed: the gateway subscribes again and takes the fresh snapshot.
    // A renewal replaces the token the follow started with, so each subscription is opened under the token held at that moment.
    private async Task FollowCadencesAsync(ServedModel followed, CancellationToken serviceStopping)
    {
        using var followEnds = CancellationTokenSource.CreateLinkedTokenSource(serviceStopping, followed.Ending);
        var stopping = followEnds.Token;
        var startedWith = MyceliumModelToken.Current;
        var failuresInARow = 0;
        while (!stopping.IsCancellationRequested)
        {
            Guid? subscriptionId = null;
            try
            {
                await UnderTheHeldTokenAsync(followed, startedWith, async () =>
                {
                    var opened = await SubscribeToCadencesAsync(stopping);
                    subscriptionId = opened.SubscriptionId;
                    followed.BoundByRole.Clear();
                    followed.Cadences.Replace(opened.Snapshot.Things.Where(thing => !thing.IsArchetype && !RoleIds.Contains(thing.Id)).Select(HeldCadences.CadenceOf));
                    if (failuresInARow > 0) Logger.LogInformation("Following the cadences works again");
                    failuresInARow = 0;
                    await foreach (var change in StreamAsync(opened.SubscriptionId, opened.Watermark, stopping))
                    {
                        if (change.Kind.StartsWith("Relationship", StringComparison.Ordinal)) followed.BoundByRole.Clear();
                        else followed.Cadences.Apply(change);
                    }
                    Logger.LogInformation("The cadence stream ended; subscribing again");
                });
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
            catch (Exception failure)
            {
                followed.Cadences.NoteFailure(failure);
                if (failuresInARow++ == 0) Logger.LogWarning(failure, "Following the cadences failed; subscribing again less often until it works");
            }
            if (subscriptionId is { } left) await UnderTheHeldTokenAsync(followed, startedWith, () => UnsubscribeQuietlyAsync(left));
            if (stopping.IsCancellationRequested) return;
            try { await Task.Delay(failuresInARow == 0 ? CadenceStreamRetry : CadenceKeeper.WaitBeforeLook(failuresInARow), stopping); }
            catch (OperationCanceledException) { return; }
        }
    }

    private Task UnderTheHeldTokenAsync(ServedModel model, string? startedWith, Func<Task> work) =>
        (Served.HeldTokenOf(model) ?? startedWith) is { } token ? MyceliumModelToken.ActingForAsync(token, work) : work();

    // A kind of cadence is not one, so the archetype is left out of what is held. The role Things come with their
    // `binds` relationships alone, so any relationship on this stream is a role bound to another Thing.
    private async Task<SubscribeResult> SubscribeToCadencesAsync(CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(30));
        var response = await client.PostAsync($"{MyceliumUrl}/api/subscriptions", JsonContent.Create(new
        {
            boundTypes = new[] { PipelineRoles.Cadence.Id },
            ids = RoleIds,
            includeIsAncestors = false,
            includeRelationships = true,
            relationships = new object[] { CarryBindingsAsSent },
            includeLaterMatches = true,
            includeSnapshot = true,
        }), cancellationToken);
        await EnsureAcceptedAsync(response, "the subscription to the cadences", cancellationToken);
        return await response.Content.ReadFromJsonAsync<SubscribeResult>(SnapshotJson, cancellationToken)
            ?? throw new InvalidOperationException("The platform opened a subscription and answered nothing.");
    }

    private async IAsyncEnumerable<ModelChangeEvent> StreamAsync(Guid subscriptionId, long watermark, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(Timeout.InfiniteTimeSpan);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{MyceliumUrl}/api/subscriptions/{subscriptionId}/stream?lastEventId={watermark}");
        request.Headers.TryAddWithoutValidation("Accept", "text/event-stream");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await EnsureAcceptedAsync(response, "the cadence stream", cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await foreach (var frame in SseEventReader.ReadAsync(stream, cancellationToken))
            if (ChangeOf(frame) is { } change) yield return change;
    }

    // The kind is read off the frame's event line: the data names it too, but as a number.
    private static ModelChangeEvent? ChangeOf(SseFrame frame)
    {
        if (string.IsNullOrEmpty(frame.EventType) || string.IsNullOrEmpty(frame.Data)) return null;
        try
        {
            using var document = JsonDocument.Parse(frame.Data);
            var data = document.RootElement;
            return new ModelChangeEvent
            {
                Kind = frame.EventType,
                EntityId = TryGetPropertyCaseInsensitive(data, "EntityId", out var entity) && entity.TryGetGuid(out var entityId) ? entityId : Guid.Empty,
                PropertyName = TryGetPropertyCaseInsensitive(data, "PropertyName", out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() : null,
                Value = TryGetPropertyCaseInsensitive(data, "Value", out var value) ? value.Clone() : null,
                Thing = TryGetPropertyCaseInsensitive(data, "Thing", out var thing) && thing.ValueKind == JsonValueKind.Object
                    ? thing.Deserialize<SnapshotThing>(SnapshotJson)
                    : null,
            };
        }
        catch (JsonException) { return null; }
    }

    private async Task UnsubscribeQuietlyAsync(Guid subscriptionId)
    {
        try
        {
            var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(5));
            await client.DeleteAsync($"{MyceliumUrl}/api/subscriptions/{subscriptionId}");
        }
        catch (Exception failure)
        {
            Logger.LogDebug(failure, "Subscription {SubscriptionId} to the cadences could not be deleted", subscriptionId);
        }
    }

    // Registered under its own type and under the interface, so the container disposes the one instance twice.
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        await _stopping.CancelAsync();
        var following = Served.All.Select(model => model.FollowingCadences).OfType<Task>().ToList();
        try { await Task.WhenAll(following).WaitAsync(DisposeWait); }
        catch (Exception) { }
        _stopping.Dispose();
    }

    private static readonly JsonSerializerOptions SnapshotJson = new(JsonSerializerDefaults.Web);

    // Applied to the held cadence as it is written: the next look comes before the stream need have carried it,
    // and a held cadence read with the old instant would start the same run again.
    public async Task SetLastDueAsync(Guid cadenceId, DateTimeOffset due, CancellationToken cancellationToken)
    {
        await SetPropertyAsync(cadenceId, ModelNames.LastDue, due.ToString("o"), cancellationToken, "vos.DateTime");
        Served.OfTheWorkInHand().Cadences.MarkDue(cadenceId, due);
    }

    // The Thing playing a role, found through the role Thing rather than by a name this orchestrator was told.
    // Asked for on its own: boundTypes would answer with every Thing that already `is` it, which for a run
    // archetype is every run ever recorded. This runs once per node run, so the answer is kept until the cadence
    // stream carries a role bound to another Thing.
    private async Task<Guid> BoundAsync(Role role, CancellationToken cancellationToken) =>
        await TryBoundAsync(role, cancellationToken)
        ?? throw new RefusedByTheModelException($"The model binds nothing to the role {role.Word}.");

    private async Task<Guid?> TryBoundAsync(Role role, CancellationToken cancellationToken)
    {
        var model = Served.OfTheWorkInHand();
        if (model.BoundByRole.TryGetValue(role.Id, out var cached)) return cached;

        var selector = new
        {
            ids = new[] { role.Id },
            names = new[] { ModelNames.Binds },
            traverse = new object[] { FollowBindingsAsSent },
            includeIsAncestors = false,
            includeRelationships = true,
            relationships = new object[] { CarryBindingsAsSent },
        };
        var graph = await LoadSnapshotAsync(selector, TimeSpan.FromSeconds(15), cancellationToken);

        if (graph.Bound(role) is not { } bound) return null;
        model.BoundByRole[role.Id] = bound.Id;
        return bound.Id;
    }

    // Written apart, the `is` of a Thing already holding a value its kind declares is refused; in one fragment the broker stores that value as the kind's override.
    // A fragment naming a Thing that already exists changes its values and leaves its name alone.
    private Task WriteThingInOneFragmentAsync(
        Guid id, string name, IReadOnlyDictionary<string, string?> properties,
        IReadOnlyList<(Guid Subject, Guid Predicate, Guid Target)> relationships, CancellationToken cancellationToken) =>
        WriteFragmentAsync(name, [(id, name, properties)], relationships, [], cancellationToken);

    // A relationship retracted here goes in the same commit as the writes; one already gone is passed over.
    private async Task WriteFragmentAsync(
        string name, IReadOnlyList<(Guid Id, string Name, IReadOnlyDictionary<string, string?> Properties)> things,
        IReadOnlyList<(Guid Subject, Guid Predicate, Guid Target)> relationships,
        IReadOnlyList<(Guid Subject, Guid Predicate, Guid Target)> retractions, CancellationToken cancellationToken)
    {
        var answer = await AskToApplyFragmentAsync(JsonContent.Create(new
        {
            name,
            things = things.Select(thing => new { id = thing.Id, name = thing.Name, properties = Envelopes(thing.Properties) }),
            relationships = relationships.Select(edge => new
            {
                id = DeterministicGuid(DeterministicGuid(edge.Subject, edge.Predicate), edge.Target),
                subject = edge.Subject,
                predicate = edge.Predicate,
                target = edge.Target,
            }),
            retractions = retractions.Count == 0 ? null : retractions.Select(edge => new { subject = edge.Subject, predicate = edge.Predicate, target = edge.Target }),
        }), TimeSpan.FromSeconds(15), cancellationToken);
        if (answer.IsDone) return;
        var reason = $"The platform refused '{name}': {ReasonFor(answer.Status, answer.Body)}";
        throw answer.Status is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.NotFound
            ? new RefusedByTheModelException(reason)
            : new InvalidOperationException(reason);
    }

    // The broker refuses a property written as a bare value, with a 400 carrying no body to say why.
    private static Dictionary<string, object> Envelopes(IReadOnlyDictionary<string, string?> properties) =>
        properties.ToDictionary(
            property => property.Key,
            property => (object)new { typeInfo = PropertyType, value = SignedParts.LeftOutOf(property.Value) });

    private Task SetPropertyAsync(Guid thingId, string name, string value, CancellationToken cancellationToken, string type = PropertyType) =>
        PutPropertyAsync($"things/{thingId}", name, value, cancellationToken, type);

    private async Task PutPropertyAsync(string holder, string name, string value, CancellationToken cancellationToken, string type)
    {
        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(15));
        var response = await client.PutAsync($"{MyceliumUrl}/api/{holder}/properties",
            JsonContent.Create(new { name, type, value = SignedParts.LeftOutOf(value) }), cancellationToken);
        await EnsureAcceptedAsync(response, $"the write of {name}", cancellationToken);
    }

    private static Guid NodeRunIdOf(Guid runId, Guid nodeId, int? index) =>
        index is int item ? DeterministicGuid(runId, nodeId, item) : DeterministicGuid(runId, nodeId);

    // A stable id per (run, node) so a node's NodeRun is one Thing across its running→terminal
    // transitions — required for the live animation to see property changes, not duplicate creates.
    private static Guid DeterministicGuid(Guid runId, Guid nodeId)
    {
        Span<byte> buffer = stackalloc byte[32];
        runId.TryWriteBytes(buffer[..16]);
        nodeId.TryWriteBytes(buffer[16..]);
        return new Guid(System.Security.Cryptography.MD5.HashData(buffer));
    }

    // Per-item NodeRun id for a fan-out — stable per (run, node, item index).
    private static Guid DeterministicGuid(Guid runId, Guid nodeId, int index)
    {
        Span<byte> buffer = stackalloc byte[36];
        runId.TryWriteBytes(buffer[..16]);
        nodeId.TryWriteBytes(buffer[16..32]);
        BitConverter.TryWriteBytes(buffer[32..], index);
        return new Guid(System.Security.Cryptography.MD5.HashData(buffer));
    }

    public async Task WriteRelationshipAsync(Guid subjectId, Guid predicateId, Guid targetId, CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(15));
        var response = await client.PostAsync($"{MyceliumUrl}/api/relationships",
            JsonContent.Create(new { subjectId, predicateId, targetId }), cancellationToken);
        await EnsureAcceptedAsync(response, "a relationship", cancellationToken);
    }

    private static async Task EnsureAcceptedAsync(HttpResponseMessage response, string what, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"The platform refused {what}: {await ErrorOfAsync(response, cancellationToken)}", null, response.StatusCode);
    }

    private async Task<Guid> ResolveByNameAsync(string name, CancellationToken cancellationToken)
    {
        var model = Served.OfTheWorkInHand();
        if (model.ThingIdByName.TryGetValue(name, out var cached)) return cached;

        var answer = await AskForThingNamedAsync(name, TimeSpan.FromSeconds(15), cancellationToken);
        if (!answer.IsDone)
            throw new HttpRequestException(
                $"The platform refused the lookup of '{name}': {ReasonFor(answer.Status, answer.Body)}", null, answer.Status);

        if (IdentifierOf(answer.Json()) is not { } id)
            throw new InvalidOperationException($"Could not resolve a Thing named '{name}'.");
        model.ThingIdByName[name] = id;
        return id;
    }
}
