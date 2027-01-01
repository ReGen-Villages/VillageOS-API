using System.Text.Json;
using vos.Service.Shared;

namespace vos.Service.Phloem.Model;

// A resolved port on a node: the bound service's, up its is-chain, and the node's own. Collection marks an
// input the node consumes as a list — the node fans out over it — or an output a fan-out gathers flat.
public sealed record DagPort(Guid Id, string PortName, string Direction, string Type, bool Required, bool Collection = false, bool Produces = false,
    bool EachItemOnce = false)
{
    public bool IsInput => string.Equals(Direction, ModelNames.DirectionIn, StringComparison.OrdinalIgnoreCase);
    public bool IsOutput => string.Equals(Direction, ModelNames.DirectionOut, StringComparison.OrdinalIgnoreCase);
    public bool IsNamed(string portName) => string.Equals(PortName, portName, StringComparison.OrdinalIgnoreCase);
}

// What a node does at execution: a callable Service node (the default), or a
// boundary node — an Input source (projects run params onto its output ports) or an
// Output sink (its collected inputs are the run's published result) — or a node the orchestrator
// runs itself: Tell sends what reached it to a system, FollowOn starts another pipeline with it, Stop stops the
// runs about the Things it is given, Wait holds the run until the Thing reaching it enters a state, Relate relates the
// Thing reaching it along a connection so the platform calls that connection's service. Only a Service node calls a
// service itself.
public enum DagNodeKind { Service, Input, Output, Tell, FollowOn, Stop, Wait, Relate }

// The external system an end node stands for, and the predicate a message to it is related along.
public sealed record Telling(Guid SystemId, string SystemName, Guid PredicateId);

// The pipeline an end node stands for: a run reaching the end starts a run of it with what reached the end.
public sealed record Starting(Guid PipelineId, string PipelineName);

// The length is model time. A pause given in real seconds counts against the trying time as it passes in real time.
public readonly record struct RetryPause(TimeSpan Length, bool CountsInRealTime);

// How a node keeps trying after failures of one kind. The pause is in real seconds, because a person may be waiting.
public sealed record FailureRule(int Attempts, double PauseSeconds, double PauseGrowth)
{
    public RetryPause? PauseBefore(int attemptNumber, double? askedSeconds, double clockRate, TimeSpan timeLeft)
    {
        var seconds = Math.Max(PauseSeconds * Math.Pow(PauseGrowth, attemptNumber - 2), askedSeconds ?? 0);
        return seconds > timeLeft.TotalSeconds
            ? null
            : new RetryPause(TimeSpan.FromSeconds(seconds * RetryPolicy.ModelSecondsInARealOne(clockRate)), CountsInRealTime: true);
    }
}

// How a node keeps calling a service it cannot reach, or one that answered its failure can be tried again: how many
// attempts, the pause before the second in model minutes, the multiplier the pause grows by each attempt, the
// fraction of the pause added at random, and how long trying may last from the first attempt.
public sealed record RetryPolicy(int Attempts, double PauseMinutes, double PauseGrowth, double PauseSpread, double TryingMinutes)
{
    private static readonly IReadOnlyDictionary<string, FailureRule> NoRules = new Dictionary<string, FailureRule>();

    // The trying time holds for every kind together.
    public IReadOnlyDictionary<string, FailureRule> ByKind { get; init; } = NoRules;

    public TimeSpan PauseBefore(int attemptNumber, double spreadDraw) =>
        TimeSpan.FromMinutes(PauseMinutes * Math.Pow(PauseGrowth, attemptNumber - 2) * (1 + PauseSpread * spreadDraw));

    // An asked wait is compared with the time left in the real seconds it was asked in, and turned into model time only to
    // be waited out; a clock standing still takes a pause in real time.
    public RetryPause? PauseBefore(int attemptNumber, double spreadDraw, double? askedSeconds, double clockRate, TimeSpan timeLeft)
    {
        var pause = PauseBefore(attemptNumber, spreadDraw);
        if (pause > timeLeft || askedSeconds > timeLeft.TotalSeconds) return null;
        return askedSeconds * ModelSecondsInARealOne(clockRate) is { } seconds && seconds > pause.TotalSeconds
            ? new RetryPause(TimeSpan.FromSeconds(seconds), CountsInRealTime: true)
            : new RetryPause(pause, CountsInRealTime: false);
    }

    // Nought seconds counts as no wait asked, or the step would be called over and over without a pause.
    public RetryPause? PauseAfterNothingWasSent(double? askedSeconds, double clockRate, TimeSpan timeLeft)
    {
        if (askedSeconds is not > 0) return PauseBefore(2, spreadDraw: 0, askedSeconds: null, clockRate, timeLeft);
        return askedSeconds > timeLeft.TotalSeconds
            ? null
            : new RetryPause(TimeSpan.FromSeconds(askedSeconds.Value * ModelSecondsInARealOne(clockRate)), CountsInRealTime: true);
    }

    public static double ModelSecondsInARealOne(double clockRate) => clockRate > 0 ? clockRate : 1;

    public TimeSpan TryingTime => TimeSpan.FromMinutes(TryingMinutes);
}

// A Thing the node chose among those an in port offers; the input is filled with it unless a wire or a
// parameter fills it.
public sealed record ChosenThing(Guid Id, string Name);

// What a node waits for: the Thing reaching PortName entering the range. A service node waits once its service has answered.
// Limit counts on the model clock and RealLimit on the real one; a node names at most one.
public sealed record DagWait(Guid RangeId, string RangeName, string PortName, TimeSpan? Limit = null, TimeSpan? RealLimit = null);

public sealed record FollowedPredicate(Guid Id, string Name);

// The predicate a relate node stands for, and the service of the connection it names, which a Thing related along it is related to.
public sealed record Relating(Guid PredicateId, string PredicateName, Guid ServiceId);

public sealed class DagNode
{
    public Guid NodeId { get; init; }
    public string Name { get; init; } = string.Empty;
    public DagNodeKind Kind { get; init; } = DagNodeKind.Service;
    public string Subdomain { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, JsonElement> Params { get; init; } =
        new Dictionary<string, JsonElement>(StringComparer.Ordinal);
    public IReadOnlyList<DagPort> Ports { get; init; } = Array.Empty<DagPort>();

    // Input-port → run-parameter-key bindings: when the node is called, each bound input is filled from the
    // run's parameters (an explicit wire into the same port takes precedence).
    public IReadOnlyDictionary<string, string> ParameterBindings { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    // Per-item failure policy when fanning out: fail (fail-fast, default) or
    // continue (collect-partial — failed items become null holes, node is partial).
    public string OnItemError { get; init; } = ModelNames.OnItemErrorFail;

    // Null leaves the orchestrator's own limit; a number lowers it for this node's items.
    public int? ItemsAtOnce { get; init; }

    // For an end node standing for an external system: who is sent what reaches it, and through what.
    public Telling? Tells { get; init; }

    public Starting? Starts { get; init; }

    public JsonataTransform? PassesWhen { get; init; }

    public RetryPolicy? Retries { get; init; }

    public IReadOnlyDictionary<string, ChosenThing> Choices { get; init; } =
        new Dictionary<string, ChosenThing>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<DagDecisionPath> DecisionPaths { get; init; } = [];

    public DagWait? Waits { get; init; }

    public FollowedPredicate? Follows { get; init; }

    public Relating? Relates { get; init; }

    public bool Rehearses { get; init; }

    public bool MayBeCalledAgain { get; init; }

    public bool ProposesWrites { get; init; }

    public bool SavesProposals { get; init; }

    public IEnumerable<DagPort> OutputPorts => Ports.Where(p => p.IsOutput);

    // A node with more than one is refused before it runs.
    public DagPort? CollectionInput => Ports.FirstOrDefault(p => p.IsInput && p.Collection);

    public DagPort? OutPort(string portName) => Ports.FirstOrDefault(p => p.IsOutput && p.IsNamed(portName));
}

// A choice a node holds of where its run goes next. When is null on the one choice taken when no rule holds;
// Things is what its rule sees as $things.
public sealed record DagDecisionPath(Guid Id, string Name, JsonataTransform? When, JsonElement Things);

public sealed record WireEnd(DagNode Node, DagPort Port);

// A wire: an output port on one node carries its value to an input port on another. FromPath and
// ToPath (both optional, empty = the whole payload) select a field of the upstream output
// and place it at a field of the downstream input, so several wires can compose one input. An optional
// ItemTransform is a JSONata expression that reshapes each item before it goes on, and an optional ListTransform
// reshapes the extracted value before placement. TakenOn holds the results and decisions whose answer the wire carries.
public sealed record DagWire(WireEnd From, WireEnd To, string FromPath = "", string ToPath = "", string ListTransform = "", string ItemTransform = "")
{
    public IReadOnlySet<Guid> TakenOn { get; init; } = new HashSet<Guid>();
}

public sealed class PipelineDag
{
    private readonly Lazy<Dictionary<Guid, DagNode>> _nodesById;
    private readonly Lazy<ILookup<Guid, DagWire>> _wiresInto;
    private readonly Lazy<ILookup<Guid, DagWire>> _wiresOutOf;

    public PipelineDag()
    {
        _nodesById = new(() => Nodes.ToDictionary(node => node.NodeId));
        _wiresInto = new(() => Wires.ToLookup(wire => wire.To.Node.NodeId));
        _wiresOutOf = new(() => Wires.ToLookup(wire => wire.From.Node.NodeId));
    }

    public Guid PipelineId { get; init; }
    public string Name { get; init; } = string.Empty;
    public bool Published { get; init; }
    public int? RunsAtOnce { get; init; }
    public IReadOnlyList<DagNode> Nodes { get; init; } = Array.Empty<DagNode>();
    public IReadOnlyList<DagWire> Wires { get; init; } = Array.Empty<DagWire>();
    public Guid Success { get; init; }
    public Guid Fail { get; init; }
    public Guid ErrorPort { get; init; }

    // What the build could not read, one sentence each; a node it could not read at all is left out of Nodes.
    public IReadOnlyList<string> Problems { get; init; } = Array.Empty<string>();

    public DagNode? Node(Guid id) => _nodesById.Value.GetValueOrDefault(id);

    public IEnumerable<DagWire> WiresInto(Guid nodeId) => _wiresInto.Value[nodeId];

    public IEnumerable<DagWire> WiresOutOf(Guid nodeId) => _wiresOutOf.Value[nodeId];
}
