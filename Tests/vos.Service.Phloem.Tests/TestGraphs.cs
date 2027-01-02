using System.Text.Json;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Shared.Roles;

namespace vos.Service.Phloem.Tests;

// The built-in `is`, the predicates a pipeline's parts are joined along, and the archetype for each role a pipeline
// is resolved from. The broker selects the role Things by identifier, so a snapshot holds all of them whether or not
// the pipeline in it has a node playing that role. Each joining predicate has a name of this fixture's own, so a
// test passes only when the orchestrator finds it through its role.
public sealed record PipelineVocabulary(
    GraphThing Is,
    GraphThing HoldsBox,
    GraphThing HoldsPort,
    GraphThing CallsThrough,
    GraphThing RunsOn,
    GraphThing HoldsWire,
    GraphThing HoldsPath,
    GraphThing Pipeline,
    GraphThing PipelineNode,
    GraphThing Connection,
    GraphThing Service,
    GraphThing Port,
    GraphThing PipelineWire,
    GraphThing PipelineInput,
    GraphThing PipelineOutput,
    GraphThing InputConnector,
    GraphThing OutputConnector,
    GraphThing TakenOn,
    GraphThing Success,
    GraphThing Fail);

// Builds a PipelineGraph programmatically for tests — Things + Relationships with
// the same shapes Phloem reads from a Mycelium snapshot.
public sealed class GraphFixture
{
    private readonly Dictionary<Guid, GraphThing> _things = new();
    private readonly List<GraphRelationship> _rels = new();
    private readonly Dictionary<string, GraphThing> _byName = new(StringComparer.Ordinal);

    private static int _identifiersGiven;

    // Identifiers rise in the order Things are drawn, because a drawing's wires are read in the order of theirs.
    private static Guid NextIdentifier() => new(Interlocked.Increment(ref _identifiersGiven), 0, 0, new byte[8]);

    public GraphThing Thing(string name, params (string Name, object Value)[] props)
    {
        var t = new GraphThing
        {
            Id = NextIdentifier(),
            Name = name,
            Properties = props.ToDictionary(p => p.Name, p => JsonSerializer.SerializeToElement(p.Value), StringComparer.OrdinalIgnoreCase),
        };
        _things[t.Id] = t;
        _byName[name] = t;
        return t;
    }

    public void Hold(GraphThing thing, string name, object value) =>
        ((Dictionary<string, JsonElement>)thing.Properties)[name] = JsonSerializer.SerializeToElement(value);

    private GraphThing? _binds;

    // The role Thing, under the identifier every model gives it, binding the Thing that plays the role. The
    // played Thing's name is this fixture's own choice: nothing in the orchestrator reads it.
    public GraphThing Playing(string name, Role role, params (string Name, object Value)[] props) =>
        Binding(role, Thing(name, props));

    public GraphThing Binding(Role role, GraphThing played)
    {
        _binds ??= Thing(ModelNames.Binds);
        var roleThing = new GraphThing { Id = role.Id, Name = $"{role.Word} role" };
        _things[roleThing.Id] = roleThing;
        _byName[roleThing.Name] = roleThing;
        Rel(roleThing, _binds, played);
        return played;
    }

    public PipelineVocabulary DeclareVocabulary(string namePrefix = "")
    {
        var isPredicate = Thing("is");
        var holdsBox = Playing(namePrefix + "containsBox", PipelineRoles.HoldsBox);
        var holdsPort = Playing(namePrefix + "containsPort", PipelineRoles.HoldsPort);
        var callsThrough = Playing(namePrefix + "dialsThrough", PipelineRoles.CallsThrough);
        var runsOn = Playing(namePrefix + "servedBy", PipelineRoles.RunsOn);
        var holdsWire = Playing(namePrefix + "containsWire", PipelineRoles.HoldsWire);
        var holdsPath = Playing(namePrefix + "containsPath", PipelineRoles.HoldsPath);
        var node = Playing(namePrefix + "PipelineNode", PipelineRoles.PipelineNode);
        var input = Playing(namePrefix + "PipelineInput", PipelineRoles.PipelineInput);
        var output = Playing(namePrefix + "PipelineOutput", PipelineRoles.PipelineOutput);
        Rel(input, isPredicate, node);  // boundary archetypes ARE pipeline nodes (multiple inheritance)
        Rel(output, isPredicate, node);

        var port = Playing(namePrefix + "Port", PipelineRoles.Port);
        _decisionPath = Playing(namePrefix + "DecisionPath", PipelineRoles.DecisionPath);
        _comparesWith = Playing(namePrefix + "comparesWith", PipelineRoles.ComparesWith);
        var errorPort = Playing(namePrefix + "error", PipelineRoles.ErrorPort,
            (ModelNames.PortName, "error"), (ModelNames.Direction, ModelNames.DirectionOut), (ModelNames.PortType, "string"));
        Rel(errorPort, isPredicate, port);
        _vocabulary = new PipelineVocabulary(
            isPredicate,
            holdsBox,
            holdsPort,
            callsThrough,
            runsOn,
            holdsWire,
            holdsPath,
            Playing(namePrefix + "Pipeline", PipelineRoles.Pipeline),
            node,
            Playing(namePrefix + "PlatformServiceConnection", PipelineRoles.Connection),
            Playing(namePrefix + "Service", PipelineRoles.Service),
            port,
            Playing(namePrefix + "PipelineWire", PipelineRoles.PipelineWire),
            input,
            output,
            Playing(namePrefix + "inputConnector", PipelineRoles.InputConnector),
            Playing(namePrefix + "outputConnector", PipelineRoles.OutputConnector),
            Playing(namePrefix + "takenOn", PipelineRoles.TakenOn),
            Playing(namePrefix + "success", PipelineRoles.Success),
            Playing(namePrefix + "fail", PipelineRoles.Fail));
        return _vocabulary;
    }

    private PipelineVocabulary? _vocabulary;
    public PipelineVocabulary Vocabulary => _vocabulary ?? throw new InvalidOperationException("Declare the vocabulary first.");
    private GraphThing? _decisionPath;
    private GraphThing? _comparesWith;

    public GraphThing ChoiceOf(GraphThing node, string name, string? when = null, params GraphThing[] comparedWith)
    {
        var path = when is null ? Thing(name) : Thing(name, (ModelNames.When, when));
        Rel(path, _vocabulary!.Is, _decisionPath!);
        Rel(node, _vocabulary.HoldsPath, path);
        foreach (var compared in comparedWith) Rel(path, _comparesWith!, compared);
        return path;
    }

    public GraphThing Wire(GraphThing from, string fromPort, GraphThing to, string toPort, params (string Name, object Value)[] mapping) =>
        WireBetween(from, PortOf(from, fromPort, "out"), to, PortOf(to, toPort, "in"), mapping);

    // A wire drawn without saying what it is taken on is a success wire, as the editor draws one.
    public GraphThing WireBetween(GraphThing from, GraphThing? outPort, GraphThing to, GraphThing? inPort, params (string Name, object Value)[] mapping)
    {
        var vocabulary = _vocabulary ?? throw new InvalidOperationException("Declare the vocabulary before drawing a wire.");
        var wire = Thing($"{from.Name}.{outPort?.Name} to {to.Name}.{inPort?.Name}", mapping);
        Rel(wire, vocabulary.Is, vocabulary.PipelineWire);
        Rel(from, vocabulary.HoldsWire, wire);
        Rel(wire, _byName.GetValueOrDefault("carries") ?? Thing("carries"), to);
        if (outPort is not null) Rel(wire, vocabulary.InputConnector, outPort);
        if (inPort is not null) Rel(wire, vocabulary.OutputConnector, inPort);
        Rel(wire, vocabulary.TakenOn, vocabulary.Success);
        return wire;
    }

    public void TakeOn(GraphThing wire, params GraphThing[] resultsOrDecisions)
    {
        var vocabulary = _vocabulary ?? throw new InvalidOperationException("Declare the vocabulary before marking a wire.");
        _rels.RemoveAll(rel => rel.SubjectId == wire.Id && rel.PredicateId == vocabulary.TakenOn.Id);
        foreach (var taken in resultsOrDecisions) Rel(wire, vocabulary.TakenOn, taken);
    }

    // Every node no wire leaves is wired to one new Output node, from its first out port or, with none, its error port.
    public GraphThing EndEveryPath(GraphThing pipeline)
    {
        var vocabulary = _vocabulary ?? throw new InvalidOperationException("Declare the vocabulary before drawing an end.");
        var nodes = _rels.Where(rel => rel.SubjectId == pipeline.Id && rel.PredicateId == vocabulary.HoldsBox.Id).Select(rel => _things[rel.TargetId]).ToList();
        if (nodes.FirstOrDefault(node => IsA(node, vocabulary.PipelineOutput)) is { } drawn) return drawn;
        var leavesAWire = _rels.Where(rel => rel.PredicateId == vocabulary.HoldsWire.Id && IsWire(_things[rel.TargetId])).Select(rel => rel.SubjectId).ToHashSet();
        var ends = nodes.Where(node => !leavesAWire.Contains(node.Id) && !IsA(node, vocabulary.PipelineOutput))
            .Select(node => (node, FirstOutPortName(node) ?? "error")).ToArray();
        return EndAt(pipeline, ends);
    }

    private bool IsWire(GraphThing thing) =>
        _rels.Any(rel => rel.SubjectId == thing.Id && rel.PredicateId == _vocabulary!.Is.Id && rel.TargetId == _vocabulary.PipelineWire.Id);

    private bool IsA(GraphThing thing, GraphThing archetype) =>
        _rels.Any(rel => rel.SubjectId == thing.Id && rel.PredicateId == _vocabulary!.Is.Id && rel.TargetId == archetype.Id);

    private bool LeadsToAPort(GraphRelationship rel) =>
        new[] { _vocabulary!.Is, _vocabulary.HoldsPort, _vocabulary.CallsThrough, _vocabulary.RunsOn }.Any(predicate => predicate.Id == rel.PredicateId);

    private string? FirstOutPortName(GraphThing node)
    {
        var seen = new HashSet<Guid>();
        var queue = new Queue<Guid>([node.Id]);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!seen.Add(id)) continue;
            foreach (var rel in _rels.Where(rel => rel.SubjectId == id && LeadsToAPort(rel)))
            {
                var target = _things[rel.TargetId];
                if (IsA(target, _vocabulary!.Port) && Text(target, ModelNames.Direction, "in") == "out")
                    return Text(target, ModelNames.PortName, target.Name);
                queue.Enqueue(target.Id);
            }
        }
        return null;
    }

    // Ends each given node's path at one new Output node, through an in port of the Output node's own per path.
    public GraphThing EndAt(GraphThing pipeline, params (GraphThing Node, string Port)[] ends)
    {
        var vocabulary = _vocabulary ?? throw new InvalidOperationException("Declare the vocabulary before drawing an end.");
        var output = Thing($"{pipeline.Name} end");
        Rel(output, vocabulary.Is, vocabulary.PipelineOutput);
        Rel(pipeline, vocabulary.HoldsBox, output);
        foreach (var (node, port) in ends)
        {
            var reached = Thing($"{output.Name}.{node.Name}", (ModelNames.Direction, "in"), (ModelNames.PortType, "any"), (ModelNames.PortName, node.Name));
            Rel(reached, vocabulary.Is, vocabulary.Port);
            Rel(output, vocabulary.HoldsPort, reached);
            var outPort = port == "error" ? _things.Values.Single(thing => IsA(thing, vocabulary.Port) && Text(thing, ModelNames.PortName, "") == "error") : PortOf(node, port, "out");
            WireBetween(node, outPort, output, reached);
        }
        return output;
    }

    public GraphThing WireInto(GraphThing node)
    {
        var vocabulary = _vocabulary ?? throw new InvalidOperationException("Declare the vocabulary before looking a wire up.");
        var wires = _rels.Where(rel => rel.TargetId == node.Id).Select(rel => _things[rel.SubjectId])
            .Where(subject => _rels.Any(isWire => isWire.SubjectId == subject.Id && isWire.PredicateId == vocabulary.Is.Id && isWire.TargetId == vocabulary.PipelineWire.Id))
            .ToList();
        return wires.Count == 1 ? wires[0] : throw new InvalidOperationException($"{wires.Count} wires carry into '{node.Name}'.");
    }

    public GraphThing WireFrom(GraphThing from, GraphThing to) =>
        _rels.Where(held => held.SubjectId == from.Id && held.PredicateId == _vocabulary!.HoldsWire.Id && IsWire(_things[held.TargetId]))
            .Select(held => _things[held.TargetId])
            .Single(wire => _rels.Any(rel => rel.SubjectId == wire.Id && rel.TargetId == to.Id));

    // The node's own ports are searched first, so one of them wins over its service's port of the same name.
    public GraphThing PortOf(GraphThing node, string portName, string direction)
    {
        var vocabulary = _vocabulary ?? throw new InvalidOperationException("Declare the vocabulary before looking a port up.");
        var seen = new HashSet<Guid>();
        var queue = new Queue<Guid>([node.Id]);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!seen.Add(id)) continue;
            foreach (var rel in _rels.Where(rel => rel.SubjectId == id && LeadsToAPort(rel)))
            {
                var target = _things[rel.TargetId];
                if (_rels.Any(isPort => isPort.SubjectId == target.Id && isPort.PredicateId == vocabulary.Is.Id && isPort.TargetId == vocabulary.Port.Id)
                    && Text(target, ModelNames.PortName, target.Name) == portName && Text(target, ModelNames.Direction, "in") == direction)
                    return target;
                queue.Enqueue(target.Id);
            }
        }
        throw new InvalidOperationException($"'{node.Name}' has no {direction} port '{portName}'.");
    }

    private static string Text(GraphThing thing, string property, string fallback) =>
        thing.Properties.TryGetValue(property, out var value) ? value.ToString() : fallback;

    public GraphThing Get(string name) => _byName[name];

    public void Rel(GraphThing subject, GraphThing predicate, GraphThing target)
        => _rels.Add(new GraphRelationship
        {
            Id = Guid.NewGuid(),
            SubjectId = subject.Id,
            PredicateId = predicate.Id,
            TargetId = target.Id,
        });

    // A pipeline the model may start; one left unpublished is a draft.
    public void Publish(GraphThing pipeline) => State(pipeline, ModelNames.Published, true);

    public void State(GraphThing thing, string property, object value) =>
        _things[thing.Id] = new GraphThing
        {
            Id = thing.Id,
            Name = thing.Name,
            Properties = new Dictionary<string, JsonElement>(_things[thing.Id].Properties, StringComparer.OrdinalIgnoreCase)
            {
                [property] = JsonSerializer.SerializeToElement(value),
            },
        };

    private GraphThing? _holdsFailureRule;
    private GraphThing? _ofFailureKind;
    private readonly Dictionary<Role, GraphThing> _failureKinds = new();

    public GraphThing TriesAgain(GraphThing node, Role kind, params (string Name, object Value)[] numbers)
    {
        _holdsFailureRule ??= Playing("triesAgainBy", PipelineRoles.HoldsFailureRule);
        _ofFailureKind ??= Playing("onKind", PipelineRoles.OfFailureKind);
        if (!_failureKinds.TryGetValue(kind, out var failure))
            _failureKinds[kind] = failure = Playing($"kind played for {kind.Word}", kind);
        var rule = Thing($"{node.Name} on {kind.Word}", numbers);
        Rel(node, _holdsFailureRule, rule);
        Rel(rule, _ofFailureKind, failure);
        return rule;
    }

    public void Unrelate(GraphThing subject, GraphThing predicate, GraphThing target)
        => _rels.RemoveAll(rel => rel.SubjectId == subject.Id && rel.PredicateId == predicate.Id && rel.TargetId == target.Id);

    // As a snapshot that left the Thing out while keeping the relationships that reach it.
    public void Forget(GraphThing thing) => _things.Remove(thing.Id);

    public PipelineGraph Build() => new(_things, _rels);

    public string AsSnapshot() => JsonSerializer.Serialize(new
    {
        snapshot = new
        {
            things = _things.Values.Select(thing => new
            {
                id = thing.Id,
                name = thing.Name,
                properties = thing.Properties.ToDictionary(property => property.Key, property => new { value = property.Value, typeInfo = "vos.String" }),
            }),
            relationships = _rels.Select(rel => new { id = rel.Id, subjectId = rel.SubjectId, predicateId = rel.PredicateId, targetId = rel.TargetId }),
        },
    });

    public PipelineGraph BuildListedInReverse() => new(_things, Enumerable.Reverse(_rels).ToList());
}

// The canonical demo: Generate carries its echo output to Echo's message input. Each node binds a
// Connection, by subdomain, which reaches a Service and the shared EchoProto prototype with typed ports.
public static class TestGraphs
{
    public static (GraphFixture Fixture, Guid PipelineId) DemoPipeline(bool anotherService = false)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        fx.Thing("carries");

        var proto = fx.Thing("EchoProto");
        fx.Rel(proto, vocabulary.Is, vocabulary.Service);
        var portIn = fx.Thing("p.in", ("direction", "in"), ("type", "string"), ("portName", "message"), ("required", "true"));
        var portOut = fx.Thing("p.out", ("direction", "out"), ("type", "string"), ("portName", "echo"));
        fx.Rel(portIn, vocabulary.Is, vocabulary.Port);
        fx.Rel(portOut, vocabulary.Is, vocabulary.Port);
        fx.Rel(proto, vocabulary.HoldsPort, portIn);
        fx.Rel(proto, vocabulary.HoldsPort, portOut);

        // The first node is fed by nothing, so its service has no required input.
        var sourceProto = fx.Thing("SourceProto");
        fx.Rel(sourceProto, vocabulary.Is, vocabulary.Service);
        var sourceOut = fx.Thing("s.out", ("direction", "out"), ("type", "string"), ("portName", "echo"));
        fx.Rel(sourceOut, vocabulary.Is, vocabulary.Port);
        fx.Rel(sourceProto, vocabulary.HoldsPort, sourceOut);

        var genSvc = fx.Thing("genSvc");
        fx.Rel(genSvc, vocabulary.Is, sourceProto);
        var echSvc = fx.Thing("echSvc");
        fx.Rel(echSvc, vocabulary.Is, proto);

        var genConn = fx.Thing("genConn", ("Subdomain", "gen"));
        fx.Rel(genConn, vocabulary.Is, vocabulary.Connection);
        fx.Rel(genConn, vocabulary.RunsOn, genSvc);
        var echConn = fx.Thing("echConn", ("Subdomain", "ech"));
        fx.Rel(echConn, vocabulary.Is, vocabulary.Connection);
        if (anotherService)
        {
            var displayProto = fx.Thing("DisplayProto");
            fx.Rel(displayProto, vocabulary.Is, vocabulary.Service);
            var shown = fx.Thing("d.in", ("direction", "in"), ("type", "string"), ("portName", "shown"));
            fx.Rel(shown, vocabulary.Is, vocabulary.Port);
            fx.Rel(displayProto, vocabulary.HoldsPort, shown);
            var displaySvc = fx.Thing("displaySvc");
            fx.Rel(displaySvc, vocabulary.Is, displayProto);
            fx.Rel(echConn, fx.Thing("has"), displaySvc);
        }
        fx.Rel(echConn, vocabulary.RunsOn, echSvc);

        var gen = fx.Thing("Generate");
        fx.Rel(gen, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(gen, vocabulary.CallsThrough, genConn);
        var ech = fx.Thing("Echo");
        fx.Rel(ech, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(ech, vocabulary.CallsThrough, echConn);

        var pipe = fx.Thing("Demo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, gen);
        fx.Rel(pipe, vocabulary.HoldsBox, ech);

        fx.Wire(gen, "echo", ech, "message");

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    public static (GraphFixture Fixture, Guid PipelineId) DemoPipelineInACycle()
    {
        var (fx, pipelineId) = DemoPipeline();
        var messageIn = fx.Thing("s.in", ("direction", "in"), ("type", "string"), ("portName", "message"));
        fx.Rel(messageIn, fx.Get("is"), fx.Get("Port"));
        fx.Rel(fx.Get("SourceProto"), fx.Vocabulary.HoldsPort, messageIn);
        fx.Wire(fx.Get("Echo"), "echo", fx.Get("Generate"), "message");
        return (fx, pipelineId);
    }

    // Boundary I/O demo: In (PipelineInput, out port `seed`) → Echo (message→echo) → Out
    // (PipelineOutput, in port `result`). The Input node's `seed` output is filled from the run param `seed`;
    // the value wired into the Output node's `result` input becomes the run's published result.
    public static (GraphFixture Fixture, Guid PipelineId) BoundaryPipeline() => BoundaryPipelineThrough(null);

    // BoundaryPipeline with a node of the kind the role binds between Echo and Out, taking `result` in and passing it on.
    private static (GraphFixture Fixture, Guid PipelineId) BoundaryPipelineThrough((Role Kind, string Name)? through)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        fx.Thing("carries");

        var proto = fx.Thing("EchoProto");
        fx.Rel(proto, vocabulary.Is, vocabulary.Service);
        var portIn = fx.Thing("e.in", ("direction", "in"), ("type", "string"), ("portName", "message"), ("required", "true"));
        var portOut = fx.Thing("e.out", ("direction", "out"), ("type", "string"), ("portName", "echo"));
        fx.Rel(portIn, vocabulary.Is, vocabulary.Port);
        fx.Rel(portOut, vocabulary.Is, vocabulary.Port);
        fx.Rel(proto, vocabulary.HoldsPort, portIn);
        fx.Rel(proto, vocabulary.HoldsPort, portOut);
        var echSvc = fx.Thing("echSvc");
        fx.Rel(echSvc, vocabulary.Is, proto);
        var echConn = fx.Thing("echConn", ("Subdomain", "ech"));
        fx.Rel(echConn, vocabulary.Is, vocabulary.Connection);
        fx.Rel(echConn, vocabulary.RunsOn, echSvc);
        var ech = fx.Thing("Echo");
        fx.Rel(ech, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(ech, vocabulary.CallsThrough, echConn);

        var input = fx.Thing("In");
        fx.Rel(input, vocabulary.Is, vocabulary.PipelineInput);
        var seedPort = fx.Thing("in.seed", ("direction", "out"), ("type", "string"), ("portName", "seed"));
        fx.Rel(seedPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(input, vocabulary.HoldsPort, seedPort);

        var output = fx.Thing("Out");
        fx.Rel(output, vocabulary.Is, vocabulary.PipelineOutput);
        var resultPort = fx.Thing("out.result", ("direction", "in"), ("type", "string"), ("portName", "result"));
        fx.Rel(resultPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(output, vocabulary.HoldsPort, resultPort);

        var pipe = fx.Thing("BoundaryDemo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, input);
        fx.Rel(pipe, vocabulary.HoldsBox, ech);
        fx.Rel(pipe, vocabulary.HoldsBox, output);

        fx.Wire(input, "seed", ech, "message");
        if (through is { } between)
        {
            var kind = fx.Playing($"{between.Kind.Word} kind", between.Kind);
            fx.Rel(kind, vocabulary.Is, vocabulary.PipelineNode);
            var node = fx.Thing(between.Name);
            fx.Rel(node, vocabulary.Is, kind);
            foreach (var direction in new[] { "in", "out" })
            {
                var port = fx.Thing($"{between.Name}.{direction}", ("direction", direction), ("type", "string"), ("portName", "result"));
                fx.Rel(port, vocabulary.Is, vocabulary.Port);
                fx.Rel(node, vocabulary.HoldsPort, port);
            }
            fx.Rel(pipe, vocabulary.HoldsBox, node);
            fx.Wire(ech, "echo", node, "result");
            fx.Wire(node, "result", output, "result");
        }
        else
        {
            fx.Wire(ech, "echo", output, "result");
        }

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    public const string TellNode = "Tell the office";
    public const string FollowOnNode = "Follow on";
    public const string NextNode = "Carry on";
    public const string NextSubdomain = "nxt";

    public sealed record TellingFixture(GraphFixture Fixture, Guid PipelineId, Guid SystemId, Guid PredicateId);

    // In → Echo → a tell node standing for an external system → Out. Unless told otherwise the system is told
    // through a predicate that names its connection along the predicate bound to the notified-connection role.
    public static TellingFixture TellingPipeline(bool namesItsConnection = true)
    {
        var (fx, pipelineId) = BoundaryPipelineThrough((PipelineRoles.PipelineTell, TellNode));
        var isPredicate = fx.Get("is");
        var standsFor = fx.Playing("standsFor", PipelineRoles.StandsFor);
        var toldThrough = fx.Playing("toldThrough", PipelineRoles.ToldThrough);
        var notifies = fx.Playing("notifies", PipelineRoles.NotifiedConnection);
        var systemKind = fx.Playing("Neighbour", PipelineRoles.ExternalSystem);
        var system = fx.Thing("Reporting office");
        fx.Rel(system, isPredicate, systemKind);
        fx.Rel(fx.Get(TellNode), standsFor, system);
        var tells = fx.Thing("tellsReportingOffice");
        var connection = fx.Thing("tellsReportingOffice connection");
        fx.Rel(connection, isPredicate, fx.Get("PlatformServiceConnection"));
        fx.Rel(tells, notifies, connection);
        if (namesItsConnection) fx.Rel(system, toldThrough, tells);
        return new TellingFixture(fx, pipelineId, system.Id, tells.Id);
    }

    public sealed record StoppingFixture(GraphFixture Fixture, Guid PipelineId, GraphThing Stop, GraphThing Output, GraphThing ThingsWire);

    public const string StopNode = "Stop the runs about them";

    // In → a stop node → Out. In's ports `things` and `reason` are filled from the run's parameters of those names; the
    // stop node's ports are declared once on its kind, as the shared site template declares them.
    public static StoppingFixture StoppingPipeline(bool bindsRequestedBy = true)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        fx.Thing("carries");
        if (bindsRequestedBy) fx.Playing("requestedBy", PipelineRoles.RequestedBy);

        GraphThing Port(GraphThing holder, string name, string direction, string type, bool required = false)
        {
            var port = fx.Thing($"{holder.Name}.{direction}.{name}", ("direction", direction), ("type", type), ("portName", name), ("required", required ? "true" : "false"));
            fx.Rel(port, vocabulary.Is, vocabulary.Port);
            fx.Rel(holder, vocabulary.HoldsPort, port);
            return port;
        }

        var stopKind = fx.Playing("PipelineStop", PipelineRoles.PipelineStop);
        fx.Rel(stopKind, vocabulary.Is, vocabulary.PipelineNode);
        Port(stopKind, ModelNames.Things, "in", "any", required: true);
        Port(stopKind, ModelNames.Reason, "in", "string");
        Port(stopKind, ModelNames.Requested, "out", "number");
        var stop = fx.Thing(StopNode);
        fx.Rel(stop, vocabulary.Is, stopKind);

        var input = fx.Thing("In");
        fx.Rel(input, vocabulary.Is, vocabulary.PipelineInput);
        Port(input, ModelNames.Things, "out", "any");
        Port(input, ModelNames.Reason, "out", "string");
        var output = fx.Thing("Out");
        fx.Rel(output, vocabulary.Is, vocabulary.PipelineOutput);
        Port(output, ModelNames.Requested, "in", "number");

        var pipe = fx.Thing("Retire a site");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, input);
        fx.Rel(pipe, vocabulary.HoldsBox, stop);
        fx.Rel(pipe, vocabulary.HoldsBox, output);
        var thingsWire = fx.Wire(input, ModelNames.Things, stop, ModelNames.Things);
        fx.Wire(input, ModelNames.Reason, stop, ModelNames.Reason);
        fx.Wire(stop, ModelNames.Requested, output, ModelNames.Requested);
        return new StoppingFixture(fx, pipe.Id, stop, output, thingsWire);
    }

    public sealed record StartingFixture(GraphFixture Fixture, Guid PipelineId, Guid NextPipelineId);

    // In → Echo → a follow-on node standing for another pipeline, or for its own → Out. The other pipeline's one node
    // calls the service at NextSubdomain with the run parameter nextReads.
    public static StartingFixture StartingPipeline(bool itself = false, string? transformIntoTheFollowOn = null,
        bool nextPublished = true, string nextReads = "result")
    {
        var (fx, pipelineId) = BoundaryPipelineThrough((PipelineRoles.PipelineFollowOn, FollowOnNode));
        var standsFor = fx.Playing("standsFor", PipelineRoles.StandsFor);
        var next = fx.Thing("What follows");
        fx.Rel(next, fx.Get("is"), fx.Get("Pipeline"));
        if (nextPublished) fx.Publish(next);
        var nextService = fx.Thing("nextSvc");
        fx.Rel(nextService, fx.Get("is"), fx.Get("EchoProto"));
        var nextConnection = fx.Thing("nextConn", ("Subdomain", NextSubdomain));
        fx.Rel(nextConnection, fx.Get("is"), fx.Get("PlatformServiceConnection"));
        fx.Rel(nextConnection, fx.Vocabulary.RunsOn, nextService);
        var nextNode = fx.Thing(NextNode, (ModelNames.ParameterBindings, JsonSerializer.Serialize(new { message = nextReads })));
        fx.Rel(nextNode, fx.Get("is"), fx.Get("PipelineNode"));
        fx.Rel(nextNode, fx.Vocabulary.CallsThrough, nextConnection);
        fx.Rel(next, fx.Vocabulary.HoldsBox, nextNode);
        fx.EndEveryPath(next);
        fx.Rel(fx.Get(FollowOnNode), standsFor, itself ? fx.Get("BoundaryDemo") : next);
        if (transformIntoTheFollowOn is not null)
        {
            fx.State(fx.WireInto(fx.Get(FollowOnNode)), ModelNames.ListTransform, transformIntoTheFollowOn);
        }
        return new StartingFixture(fx, pipelineId, next.Id);
    }

    public static readonly Role RemovedHandOver = new("handsOverTo", new("5ee3e03b-c8a6-5ed2-83c7-77448c913175"));

    public sealed record RetryFixture(GraphFixture Fixture, Guid PipelineId, Guid NextPipelineId, GraphThing In, GraphThing Echo);

    // In → Echo → Out, with Echo carrying a retry policy as its properties and, when asked, related to another
    // pipeline along the hand-over binding a model drawn before hand-over was removed still holds.
    public static RetryFixture RetryPipeline(bool bindsHandOver = false, bool besideAFailingNode = false, bool perItem = false,
        params (string Name, object Value)[] policy)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        fx.Thing("carries");

        var echoPrototype = perItem ? CollectionInPrototype(fx, vocabulary, "EchoProto") : InputOutputPrototype(fx, vocabulary, "EchoProto");
        var echo = ServiceNode(fx, vocabulary, echoPrototype, "Echo", "ech", policy);

        var input = fx.Thing("In");
        fx.Rel(input, vocabulary.Is, vocabulary.PipelineInput);
        var seedPort = fx.Thing("in.seed", ("direction", "out"), ("type", "any"), ("portName", "seed"));
        fx.Rel(seedPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(input, vocabulary.HoldsPort, seedPort);

        var output = fx.Thing("Out");
        fx.Rel(output, vocabulary.Is, vocabulary.PipelineOutput);
        var resultPort = fx.Thing("out.result", ("direction", "in"), ("type", "any"), ("portName", "result"));
        fx.Rel(resultPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(output, vocabulary.HoldsPort, resultPort);

        var pipe = fx.Thing("RetryDemo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, input);
        fx.Rel(pipe, vocabulary.HoldsBox, echo);
        fx.Rel(pipe, vocabulary.HoldsBox, output);
        fx.Wire(input, "seed", echo, "in");
        fx.Wire(echo, "out", output, "result");
        if (besideAFailingNode)
        {
            var broken = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "BrokenProto"), "Broken", "broken");
            fx.Rel(pipe, vocabulary.HoldsBox, broken);
            fx.Wire(input, "seed", broken, "in");
            fx.Wire(broken, "out", output, "result");
        }

        var next = fx.Thing("What follows");
        fx.Rel(next, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(next);
        if (bindsHandOver) fx.Rel(echo, fx.Playing("handsOverTo", RemovedHandOver), next);
        return new RetryFixture(fx, pipe.Id, next.Id, input, echo);
    }

    public sealed record SaveFixture(GraphFixture Fixture, Guid PipelineId, GraphThing In, GraphThing First, GraphThing Second, GraphThing Save, GraphThing Out);

    // In → Level → Draw → Save → Out, and with a second save also Draw → Archive → Out. Level proposes what it calculates, Draw may, and Save saves it.
    public static SaveFixture SavePipeline(
        bool secondProposes, bool secondMayBeCalledAgain, (string Name, object Value)[]? policyOfTheFirst = null, bool withASecondSave = false)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        fx.Thing("carries");
        GraphThing Step(string name, string subdomain, params (string Name, object Value)[] properties) =>
            ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, $"{name}Proto"), name, subdomain, properties);
        var (first, second, save) = (Step("Level", "level", policyOfTheFirst ?? []), Step("Draw", "draw"), Step("Save", "save"));
        fx.State(fx.Get("LevelSvc"), ModelNames.ProposesWrites, true);
        fx.State(fx.Get("DrawSvc"), ModelNames.ProposesWrites, secondProposes);
        fx.State(fx.Get("DrawSvc"), ModelNames.MayBeCalledAgain, secondMayBeCalledAgain);
        fx.State(fx.Get("SaveSvc"), ModelNames.SavesProposals, true);

        var input = fx.Thing("In");
        fx.Rel(input, vocabulary.Is, vocabulary.PipelineInput);
        var seedPort = fx.Thing("in.seed", ("direction", "out"), ("type", "any"), ("portName", "seed"));
        fx.Rel(seedPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(input, vocabulary.HoldsPort, seedPort);
        var output = fx.Thing("Out");
        fx.Rel(output, vocabulary.Is, vocabulary.PipelineOutput);
        var resultPort = fx.Thing("out.result", ("direction", "in"), ("type", "any"), ("portName", "result"));
        fx.Rel(resultPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(output, vocabulary.HoldsPort, resultPort);

        var pipe = fx.Thing("SaveDemo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        foreach (var box in new[] { input, first, second, save, output }) fx.Rel(pipe, vocabulary.HoldsBox, box);
        fx.Wire(input, "seed", first, "in");
        fx.Wire(first, "out", second, "in");
        fx.Wire(second, "out", save, "in");
        fx.Wire(save, "out", output, "result");
        if (withASecondSave)
        {
            var archive = Step("Archive", "archive");
            fx.State(fx.Get("ArchiveSvc"), ModelNames.SavesProposals, true);
            fx.Rel(pipe, vocabulary.HoldsBox, archive);
            fx.Wire(second, "out", archive, "in");
            fx.Wire(archive, "out", output, "result");
        }
        return new SaveFixture(fx, pipe.Id, input, first, second, save, output);
    }

    // The three ways the target of a relationship the broker sends can start a pipeline, and one way it cannot.
    public sealed record StartFixture(
        GraphFixture Fixture,
        Guid DrawnPipelineId,
        Guid WatchingConnectionId,
        Guid ReachedPipelineId,
        Guid ReachingConnectionId,
        Guid LooseConnectionId);

    // A state connection with a pipeline drawn from it: Arrival (a start node standing for the connection,
    // out port `subject`, the name the page gives it) → Echo (message→echo, the wire narrowing the subject
    // to its id) → Out. Beside it a second connection reaching another
    // pipeline along the predicate bound to starting one, and a third reaching nothing.
    public static StartFixture StatePipeline()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        fx.Thing("carries");
        var standsFor = fx.Playing("standsFor", PipelineRoles.StandsFor);
        var starts = fx.Playing("starts", PipelineRoles.PipelineStart);

        var proto = fx.Thing("EchoProto");
        fx.Rel(proto, vocabulary.Is, vocabulary.Service);
        var portIn = fx.Thing("e.in", ("direction", "in"), ("type", "string"), ("portName", "message"), ("required", "true"));
        var portOut = fx.Thing("e.out", ("direction", "out"), ("type", "string"), ("portName", "echo"));
        fx.Rel(portIn, vocabulary.Is, vocabulary.Port);
        fx.Rel(portOut, vocabulary.Is, vocabulary.Port);
        fx.Rel(proto, vocabulary.HoldsPort, portIn);
        fx.Rel(proto, vocabulary.HoldsPort, portOut);
        var echSvc = fx.Thing("echSvc");
        fx.Rel(echSvc, vocabulary.Is, proto);
        var echConn = fx.Thing("echConn", ("Subdomain", "ech"));
        fx.Rel(echConn, vocabulary.Is, vocabulary.Connection);
        fx.Rel(echConn, vocabulary.RunsOn, echSvc);
        var ech = fx.Thing("Echo");
        fx.Rel(ech, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(ech, vocabulary.CallsThrough, echConn);

        var watching = fx.Thing("watchingConn");
        fx.Rel(watching, vocabulary.Is, vocabulary.Connection);

        var arrival = fx.Thing("Arrival");
        fx.Rel(arrival, vocabulary.Is, vocabulary.PipelineInput);
        var subjectPort = fx.Thing("arrival.subject", ("direction", "out"), ("type", "any"), ("portName", PipelineExecutor.SubjectParam));
        fx.Rel(subjectPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(arrival, vocabulary.HoldsPort, subjectPort);
        fx.Rel(arrival, standsFor, watching);

        var output = fx.Thing("Out");
        fx.Rel(output, vocabulary.Is, vocabulary.PipelineOutput);
        var resultPort = fx.Thing("out.result", ("direction", "in"), ("type", "string"), ("portName", "result"));
        fx.Rel(resultPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(output, vocabulary.HoldsPort, resultPort);

        var drawn = fx.Thing("Drawn from the state");
        fx.Rel(drawn, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(drawn);
        fx.Rel(drawn, vocabulary.HoldsBox, arrival);
        fx.Rel(drawn, vocabulary.HoldsBox, ech);
        fx.Rel(drawn, vocabulary.HoldsBox, output);
        fx.Wire(arrival, PipelineExecutor.SubjectParam, ech, "message", ("fromPath", "id"));
        fx.Wire(ech, "echo", output, "result");

        var reached = fx.Thing("Reached along the start mark");
        fx.Rel(reached, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(reached);
        var reaching = fx.Thing("reachingConn");
        fx.Rel(reaching, vocabulary.Is, vocabulary.Connection);
        fx.Rel(reaching, starts, reached);

        var loose = fx.Thing("looseConn");
        fx.Rel(loose, vocabulary.Is, vocabulary.Connection);

        return new StartFixture(fx, drawn.Id, watching.Id, reached.Id, reaching.Id, loose.Id);
    }

    public sealed record CadenceFixture(GraphFixture Fixture, Guid PipelineId, Guid CadenceId);

    // StatePipeline's drawing, its start node standing for a cadence rather than for the state connection.
    public static CadenceFixture CadencePipeline()
    {
        var state = StatePipeline();
        var fx = state.Fixture;
        var cadence = fx.Thing("Every hour");
        fx.Unrelate(fx.Get("Arrival"), fx.Get("standsFor"), fx.Get("watchingConn"));
        fx.Rel(fx.Get("Arrival"), fx.Get("standsFor"), cadence);
        return new CadenceFixture(fx, state.DrawnPipelineId, cadence.Id);
    }

    // Field-merge demo: A and B both feed node C's single `in` input, A at to-path `a` and B
    // at to-path `b`, so C receives the two outputs deep-merged into one object. All three nodes share an IO
    // prototype with an `in` input and an `out` output.
    public static (GraphFixture Fixture, Guid PipelineId) FieldMergePipeline()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        fx.Thing("carries");

        var proto = InputOutputPrototype(fx, vocabulary, "IOProto");
        var a = ServiceNode(fx, vocabulary, proto, "A", "a");
        var b = ServiceNode(fx, vocabulary, proto, "B", "b");
        var c = ServiceNode(fx, vocabulary, proto, "C", "c");

        var pipe = fx.Thing("MergeDemo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, a);
        fx.Rel(pipe, vocabulary.HoldsBox, b);
        fx.Rel(pipe, vocabulary.HoldsBox, c);

        // Both wires target C.in, but land at different to-paths so they deep-merge instead of overwriting.
        fx.Wire(a, "out", c, "in", ("toPath", "a"));
        fx.Wire(b, "out", c, "in", ("toPath", "b"));

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    // Wire-transform demo: A → C over one wire carrying JSONata transforms
    // that reshape A's output before it reaches C's `in` input.
    public static (GraphFixture Fixture, Guid PipelineId) WireTransformPipeline(string listTransform, string itemTransform = "")
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        fx.Thing("carries");

        var proto = InputOutputPrototype(fx, vocabulary, "IOProto");
        var a = ServiceNode(fx, vocabulary, proto, "A", "a");
        var c = ServiceNode(fx, vocabulary, proto, "C", "c");

        var pipe = fx.Thing("TransformDemo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, a);
        fx.Rel(pipe, vocabulary.HoldsBox, c);
        fx.Wire(a, "out", c, "in", (ModelNames.ListTransform, listTransform), (ModelNames.ItemTransform, itemTransform));

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    // A single Echo node whose input port `message` is bound to the run param `greeting`
    // (no wires) — exercises run-level param routing.
    public static (GraphFixture Fixture, Guid PipelineId) ParamBoundPipeline()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();

        var proto = fx.Thing("EchoProto");
        fx.Rel(proto, vocabulary.Is, vocabulary.Service);
        var portIn = fx.Thing("p.in", ("direction", "in"), ("type", "string"), ("portName", "message"), ("required", "true"));
        var portOut = fx.Thing("p.out", ("direction", "out"), ("type", "string"), ("portName", "echo"));
        fx.Rel(portIn, vocabulary.Is, vocabulary.Port);
        fx.Rel(portOut, vocabulary.Is, vocabulary.Port);
        fx.Rel(proto, vocabulary.HoldsPort, portIn);
        fx.Rel(proto, vocabulary.HoldsPort, portOut);

        var echSvc = fx.Thing("echSvc");
        fx.Rel(echSvc, vocabulary.Is, proto);
        var echConn = fx.Thing("echConn", ("Subdomain", "ech"));
        fx.Rel(echConn, vocabulary.Is, vocabulary.Connection);
        fx.Rel(echConn, vocabulary.RunsOn, echSvc);

        var ech = fx.Thing("Echo", ("parameterBindings","{\"message\":\"greeting\"}"));
        fx.Rel(ech, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(ech, vocabulary.CallsThrough, echConn);

        var pipe = fx.Thing("ParamDemo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, ech);

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    // The Water-reserve site-analysis pipeline: a single WaterReserve node whose three inputs
    // (population, domesticWaterLitresPerResidentPerDay, storageCapacityM3) are param-bound, so a run supplies them.
    public static (GraphFixture Fixture, Guid PipelineId) SiteAnalysisWaterPipeline()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();

        var proto = fx.Thing("WaterReserveProto");
        fx.Rel(proto, vocabulary.Is, vocabulary.Service);
        NumberPort(fx, vocabulary, proto, "population", "in", required: true);
        NumberPort(fx, vocabulary, proto, "domesticWaterLitresPerResidentPerDay", "in", required: true);
        NumberPort(fx, vocabulary, proto, "storageCapacityM3", "in", required: true);
        NumberPort(fx, vocabulary, proto, "daysOfSupply", "out");

        var svc = fx.Thing("waterSvc");
        fx.Rel(svc, vocabulary.Is, proto);
        var conn = fx.Thing("waterConn", ("Subdomain", "water-reserve"));
        fx.Rel(conn, vocabulary.Is, vocabulary.Connection);
        fx.Rel(conn, vocabulary.RunsOn, svc);

        var node = fx.Thing("WaterReserve",
            ("parameterBindings","{\"population\":\"population\",\"domesticWaterLitresPerResidentPerDay\":\"domesticWaterLitresPerResidentPerDay\",\"storageCapacityM3\":\"storageCapacityM3\"}"));
        fx.Rel(node, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(node, vocabulary.CallsThrough, conn);

        var pipe = fx.Thing("SiteAnalysis");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, node);

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    // The Energy site-analysis pipeline: an EnergyBalance node whose inputs are all param-bound,
    // so a run supplies them. Same shape as SiteAnalysisWaterPipeline — every analysis domain composes
    // the same way.
    public static (GraphFixture Fixture, Guid PipelineId) SiteAnalysisEnergyPipeline()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();

        var proto = fx.Thing("EnergyBalanceProto");
        fx.Rel(proto, vocabulary.Is, vocabulary.Service);
        NumberPort(fx, vocabulary, proto, "solarPvAreaM2", "in", required: true);
        NumberPort(fx, vocabulary, proto, "solarResourceKwhPerM2PerYear", "in", required: true);
        NumberPort(fx, vocabulary, proto, "moduleEfficiency", "in", required: true);
        NumberPort(fx, vocabulary, proto, "performanceRatio", "in", required: true);
        NumberPort(fx, vocabulary, proto, "solarSoilingLoss", "in", required: true);
        NumberPort(fx, vocabulary, proto, "otherGenerationMwhPerYear", "in", required: true);
        NumberPort(fx, vocabulary, proto, "annualConsumptionMwhPerYear", "in", required: true);
        NumberPort(fx, vocabulary, proto, "percentOfConsumption", "out");

        var svc = fx.Thing("energySvc");
        fx.Rel(svc, vocabulary.Is, proto);
        var conn = fx.Thing("energyConn", ("Subdomain", "energy-balance"));
        fx.Rel(conn, vocabulary.Is, vocabulary.Connection);
        fx.Rel(conn, vocabulary.RunsOn, svc);

        var node = fx.Thing("EnergyBalance",
            ("parameterBindings","{\"solarPvAreaM2\":\"solarPvAreaM2\",\"solarResourceKwhPerM2PerYear\":\"solarResourceKwhPerM2PerYear\",\"moduleEfficiency\":\"moduleEfficiency\",\"performanceRatio\":\"performanceRatio\",\"solarSoilingLoss\":\"solarSoilingLoss\",\"otherGenerationMwhPerYear\":\"otherGenerationMwhPerYear\",\"annualConsumptionMwhPerYear\":\"annualConsumptionMwhPerYear\"}"));
        fx.Rel(node, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(node, vocabulary.CallsThrough, conn);

        var pipe = fx.Thing("EnergyAnalysis");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, node);

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    // A single Scorer node whose input port `item` is a collection (fan-out) and `weight` is a
    // scalar (broadcast). Both inputs are param-bound (`item`→`items`, `weight`→`w`) so a run supplies the list.
    // onItemError sets the node's failure policy.
    public static (GraphFixture Fixture, Guid PipelineId) FanOutPipeline(string onItemError = "fail")
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();

        var proto = fx.Thing("ScoreProto");
        fx.Rel(proto, vocabulary.Is, vocabulary.Service);
        var pItem = fx.Thing("p.item", ("direction", "in"), ("type", "string"), ("portName", "item"), ("collection", "true"));
        var pWeight = fx.Thing("p.weight", ("direction", "in"), ("type", "number"), ("portName", "weight"));
        var pScore = fx.Thing("p.score", ("direction", "out"), ("type", "string"), ("portName", "score"));
        fx.Rel(pItem, vocabulary.Is, vocabulary.Port);
        fx.Rel(pWeight, vocabulary.Is, vocabulary.Port);
        fx.Rel(pScore, vocabulary.Is, vocabulary.Port);
        fx.Rel(proto, vocabulary.HoldsPort, pItem);
        fx.Rel(proto, vocabulary.HoldsPort, pWeight);
        fx.Rel(proto, vocabulary.HoldsPort, pScore);

        var svc = fx.Thing("scoreSvc");
        fx.Rel(svc, vocabulary.Is, proto);
        var conn = fx.Thing("scoreConn", ("Subdomain", "score"));
        fx.Rel(conn, vocabulary.Is, vocabulary.Connection);
        fx.Rel(conn, vocabulary.RunsOn, svc);

        var node = fx.Thing("Scorer", ("onItemError", onItemError), ("parameterBindings","{\"item\":\"items\",\"weight\":\"w\"}"));
        fx.Rel(node, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(node, vocabulary.CallsThrough, conn);

        var pipe = fx.Thing("FanDemo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, node);

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    // FanOutPipeline whose prototype also answers `parts`, an out port marked as a collection: each item
    // answers a list under it, and the node gathers them as one flat list.
    public static (GraphFixture Fixture, Guid PipelineId) FanOutWithCollectionOutPipeline(string onItemError = "fail")
    {
        var (fx, pipelineId) = FanOutPipeline(onItemError);
        var parts = fx.Thing("p.parts", ("direction", "out"), ("type", "any"), ("portName", "parts"), ("collection", "true"));
        fx.Rel(parts, fx.Get("is"), fx.Get("Port"));
        fx.Rel(fx.Get("ScoreProto"), fx.Vocabulary.HoldsPort, parts);
        return (fx, pipelineId);
    }

    // A two-way decision: Start (out `subject`) → Decide → Notify on `accept`, Return on `refuse` → End (in `result`)
    // wired from both. Decide takes `accept` when its `verdict` is the Thing `approved`, and `refuse` otherwise.
    public static (GraphFixture Fixture, Guid PipelineId) DecisionPipeline(string acceptWhen = "outputs.verdict in $things.id", string? refuseWhen = null)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        fx.Thing("carries");

        var decideProto = InputOutputPrototype(fx, vocabulary, "DecideProto");
        var echoProto = InputOutputPrototype(fx, vocabulary, "EchoProto");

        var decide = ServiceNode(fx, vocabulary, decideProto, "Decide", "decide");
        var accept = fx.ChoiceOf(decide, "accept", acceptWhen, fx.Thing("approved"));
        var refuse = fx.ChoiceOf(decide, "refuse", refuseWhen);
        var notify = ServiceNode(fx, vocabulary, echoProto, "Notify", "notify");
        var giveBack = ServiceNode(fx, vocabulary, echoProto, "Return", "return");

        var start = fx.Thing("Start");
        fx.Rel(start, vocabulary.Is, vocabulary.PipelineInput);
        var subjectPort = fx.Thing("start.subject", ("direction", "out"), ("type", "any"), ("portName", "subject"));
        fx.Rel(subjectPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(start, vocabulary.HoldsPort, subjectPort);
        var end = fx.Thing("End");
        fx.Rel(end, vocabulary.Is, vocabulary.PipelineOutput);
        var resultPort = fx.Thing("end.result", ("direction", "in"), ("type", "any"), ("portName", "result"));
        fx.Rel(resultPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(end, vocabulary.HoldsPort, resultPort);

        var pipe = fx.Thing("DecisionDemo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        foreach (var node in new[] { start, decide, notify, giveBack, end }) fx.Rel(pipe, vocabulary.HoldsBox, node);

        fx.Wire(start, "subject", decide, "in");
        fx.TakeOn(fx.Wire(decide, "out", notify, "in"), accept);
        fx.TakeOn(fx.Wire(decide, "out", giveBack, "in"), refuse);
        fx.Wire(notify, "out", end, "result");
        fx.Wire(giveBack, "out", end, "result");

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    // One Maker node whose service answers `made`, an out port marked as producing a Thing, beside `note`,
    // which is not. Per item, its `in` port is a collection bound to the run parameter `items`.
    public static (GraphFixture Fixture, Guid PipelineId) ProducingPipeline(bool perItem = false)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var proto = fx.Thing("MakerProto");
        fx.Rel(proto, vocabulary.Is, vocabulary.Service);
        var portIn = perItem
            ? fx.Thing("m.in", ("direction", "in"), ("type", "any"), ("portName", "in"), ("collection", true))
            : fx.Thing("m.in", ("direction", "in"), ("type", "any"), ("portName", "in"));
        var made = fx.Thing("m.made", ("direction", "out"), ("type", "any"), ("portName", "made"), ("produces", true));
        var note = fx.Thing("m.note", ("direction", "out"), ("type", "any"), ("portName", "note"));
        foreach (var port in new[] { portIn, made, note })
        {
            fx.Rel(port, vocabulary.Is, vocabulary.Port);
            fx.Rel(proto, vocabulary.HoldsPort, port);
        }
        var node = ServiceNode(fx, vocabulary, proto, "Maker", "maker", ("parameterBindings", "{\"in\":\"items\"}"));
        var pipe = fx.Thing("MakerDemo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, node);
        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    public sealed record ChoiceFixture(GraphFixture Fixture, Guid PipelineId, GraphThing Offers, GraphThing Node, GraphThing[] Offered);

    // One Choose node whose service's in port `strategy` offers three Things along the predicate bound to the
    // choice role; which one the node chose, if any, is the caller's to relate along the same predicate.
    public static ChoiceFixture ChoicePipeline(bool wiredFromASource = false, params (string Name, object Value)[] nodeProperties)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var offers = fx.Playing("offers", PipelineRoles.Choice);

        var proto = fx.Thing("ChooseProto");
        fx.Rel(proto, vocabulary.Is, vocabulary.Service);
        var strategy = fx.Thing("p.strategy", ("direction", "in"), ("type", "any"), ("portName", "strategy"));
        var outPort = fx.Thing("p.out", ("direction", "out"), ("type", "any"), ("portName", "out"));
        fx.Rel(strategy, vocabulary.Is, vocabulary.Port);
        fx.Rel(outPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(proto, vocabulary.HoldsPort, strategy);
        fx.Rel(proto, vocabulary.HoldsPort, outPort);
        var offered = new[] { fx.Thing("Nearest first"), fx.Thing("Cheapest first"), fx.Thing("Soonest first") };
        foreach (var option in offered) fx.Rel(strategy, offers, option);

        var service = fx.Thing("chooseSvc");
        fx.Rel(service, vocabulary.Is, proto);
        var connection = fx.Thing("chooseConn", ("Subdomain", "choose"));
        fx.Rel(connection, vocabulary.Is, vocabulary.Connection);
        fx.Rel(connection, vocabulary.RunsOn, service);
        var node = fx.Thing("Choose", nodeProperties);
        fx.Rel(node, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(node, vocabulary.CallsThrough, connection);
        var pipe = fx.Thing("ChoiceDemo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, node);

        if (wiredFromASource)
        {
            fx.Thing("carries");
            var source = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "SourceProto"), "Source", "source");
            fx.Rel(pipe, vocabulary.HoldsBox, source);
            fx.Wire(source, "out", node, "strategy");
        }

        fx.EndEveryPath(pipe);
        return new ChoiceFixture(fx, pipe.Id, offers, node, offered);
    }

    // A (out `out`) and B (out `out`) both wired into Gather's collection input `items`, which may also be
    // bound to a run parameter; Gather answers `out`. sourcesRunPerItem has A and B run once per item of the run
    // parameters `a` and `b`.
    public static (GraphFixture Fixture, Guid PipelineId) GatheredCollectionPipeline(string? boundTo = null, bool sourcesRunPerItem = false)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        fx.Thing("carries");

        var sourceProto = InputOutputPrototype(fx, vocabulary, "SourceProto", collectionIn: sourcesRunPerItem);
        (string, object)[] ReadsParameter(string name) => sourcesRunPerItem ? [("parameterBindings", $"{{\"in\":\"{name}\"}}")] : [];
        var gatherProto = fx.Thing("GatherProto");
        fx.Rel(gatherProto, vocabulary.Is, vocabulary.Service);
        var items = fx.Thing("g.items", ("direction", "in"), ("type", "any"), ("portName", "items"), ("collection", "true"));
        var outPort = fx.Thing("g.out", ("direction", "out"), ("type", "any"), ("portName", "out"));
        fx.Rel(items, vocabulary.Is, vocabulary.Port);
        fx.Rel(outPort, vocabulary.Is, vocabulary.Port);
        fx.Rel(gatherProto, vocabulary.HoldsPort, items);
        fx.Rel(gatherProto, vocabulary.HoldsPort, outPort);

        var a = ServiceNode(fx, vocabulary, sourceProto, "A", "a", ReadsParameter("a"));
        var b = ServiceNode(fx, vocabulary, sourceProto, "B", "b", ReadsParameter("b"));
        var gather = boundTo is null
            ? ServiceNode(fx, vocabulary, gatherProto, "Gather", "gather")
            : ServiceNode(fx, vocabulary, gatherProto, "Gather", "gather", ("parameterBindings", $"{{\"items\":\"{boundTo}\"}}"));
        var pipe = fx.Thing("GatherDemo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        foreach (var node in new[] { a, b, gather }) fx.Rel(pipe, vocabulary.HoldsBox, node);

        fx.Wire(a, "out", gather, "items");
        fx.Wire(b, "out", gather, "items");

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    // The part of the Site discovery drawing that copies and fetches.
    public static (GraphFixture Fixture, Guid PipelineId) FetchedBesideCopiesPipeline()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var copyProto = InputOutputPrototype(fx, vocabulary, "CopyProto", collectionIn: true, collectionOut: true);
        var handedBack = fx.Thing("c.call", ("direction", "out"), ("type", "any"), ("portName", "call"), ("collection", "true"));
        fx.Rel(handedBack, vocabulary.Is, vocabulary.Port);
        fx.Rel(copyProto, vocabulary.HoldsPort, handedBack);
        var fetchProto = InputOutputPrototype(fx, vocabulary, "FetchProto", collectionIn: true);

        var fetch = ServiceNode(fx, vocabulary, fetchProto, "Fetch", "fetch", ("onItemError", "continue"), ("parameterBindings", "{\"in\":\"calls\"}"));
        var copy = ServiceNode(fx, vocabulary, copyProto, "Copy", "copy", ("onItemError", "continue"), ("parameterBindings", "{\"in\":\"copies\"}"));
        var fetchAgain = ServiceNode(fx, vocabulary, fetchProto, "Fetch again", "fetchagain", ("onItemError", "continue"));
        var record = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "RecordProto"), "Record level", "record");
        var pipe = fx.Thing("Reservoir readings");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        foreach (var node in new[] { fetch, copy, fetchAgain, record }) fx.Rel(pipe, vocabulary.HoldsBox, node);

        fx.TakeOn(fx.Wire(copy, "call", fetchAgain, "in"), vocabulary.Success, vocabulary.Fail);
        fx.Wire(fetch, "out", record, "in", ("toPath", "fetched"));
        fx.Wire(copy, "out", record, "in", ("toPath", "copied"));
        fx.Wire(fetchAgain, "out", record, "in", ("toPath", "fetchedAfterCopying"));

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    public sealed record WaitingFixture(
        GraphFixture Fixture, PipelineVocabulary Vocabulary, Guid PipelineId, GraphThing Review, GraphThing Publish,
        GraphThing Decided, GraphThing Submission, GraphThing ProvenBy, GraphThing AwaitsThrough);

    // A start node hands the run's subject to Review, which sends it for review and waits for it to enter `decided`;
    // Publish then runs on what Review answered.
    // sortedBeside adds Sort, which decides keep or drop on the run parameter `items` (once per item when sortsPerItem);
    // what it keeps reaches Publish at `sorted`, beside Review's notice at `notice`. recordedPerItem adds Record, which runs
    // once for each item Sort keeps and needs Review's notice too, so it runs only once the run resumes.
    public static WaitingFixture WaitingPipeline(bool wired = true, bool collection = false, bool approvedBeside = false,
        bool sortedBeside = false, bool sortsPerItem = false, string keepWhen = "$contains(outputs.out, 'kept')", bool recordedPerItem = false)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var provenBy = fx.Playing("provenBy", PipelineRoles.CompletionRange);
        var awaitsThrough = fx.Playing("awaitsThrough", PipelineRoles.AwaitsThrough);
        fx.Thing("carries");

        var reviewProto = fx.Thing("ReviewProto");
        fx.Rel(reviewProto, vocabulary.Is, vocabulary.Service);
        var submission = collection
            ? fx.Thing("p.submission", ("direction", "in"), ("type", "any"), ("portName", "submission"), ("collection", "true"))
            : fx.Thing("p.submission", ("direction", "in"), ("type", "any"), ("portName", "submission"));
        var notice = fx.Thing("p.notice", ("direction", "out"), ("type", "any"), ("portName", "notice"));
        fx.Rel(submission, vocabulary.Is, vocabulary.Port);
        fx.Rel(notice, vocabulary.Is, vocabulary.Port);
        fx.Rel(reviewProto, vocabulary.HoldsPort, submission);
        fx.Rel(reviewProto, vocabulary.HoldsPort, notice);
        var review = ServiceNode(fx, vocabulary, reviewProto, "Review", "review");
        var decided = fx.Thing("decided");
        fx.Rel(review, provenBy, decided);
        fx.Rel(review, awaitsThrough, submission);

        var publish = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "PublishProto"), "Publish", "publish");

        var start = fx.Thing("A submission arrives");
        fx.Rel(start, vocabulary.Is, vocabulary.PipelineInput);
        var subject = fx.Thing("start.subject", ("direction", "out"), ("type", "any"), ("portName", "subject"));
        fx.Rel(subject, vocabulary.Is, vocabulary.Port);
        fx.Rel(start, vocabulary.HoldsPort, subject);

        var pipe = fx.Thing("Review a submission");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, start);
        fx.Rel(pipe, vocabulary.HoldsBox, review);
        fx.Rel(pipe, vocabulary.HoldsBox, publish);
        if (wired) fx.Wire(start, "subject", review, "submission");
        if (!sortedBeside)
            fx.Wire(review, "notice", publish, "in");
        else
        {
            fx.Wire(review, "notice", publish, "in", ("toPath", "notice"));
            var items = fx.Thing("start.items", ("direction", "out"), ("type", "any"), ("portName", "items"));
            fx.Rel(items, vocabulary.Is, vocabulary.Port);
            fx.Rel(start, vocabulary.HoldsPort, items);
            var sortProto = InputOutputPrototype(fx, vocabulary, "SortProto", collectionIn: sortsPerItem);
            var sort = ServiceNode(fx, vocabulary, sortProto, "Sort", "sort");
            var discard = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "DiscardProto"), "Discard", "discard");
            fx.Rel(pipe, vocabulary.HoldsBox, sort);
            fx.Rel(pipe, vocabulary.HoldsBox, discard);
            fx.Wire(start, "items", sort, "in");
            var keep = fx.ChoiceOf(sort, "keep", keepWhen);
            fx.TakeOn(fx.Wire(sort, "out", publish, "in", ("toPath", "sorted")), keep);
            fx.TakeOn(fx.Wire(sort, "out", discard, "in"), fx.ChoiceOf(sort, "drop"));
            if (recordedPerItem)
            {
                var recordProto = CollectionInPrototype(fx, vocabulary, "RecordProto");
                var reviewed = fx.Thing("p.notice", ("direction", "in"), ("type", "any"), ("portName", "notice"));
                fx.Rel(reviewed, vocabulary.Is, vocabulary.Port);
                fx.Rel(recordProto, vocabulary.HoldsPort, reviewed);
                var record = ServiceNode(fx, vocabulary, recordProto, "Record", "record");
                fx.Rel(pipe, vocabulary.HoldsBox, record);
                fx.TakeOn(fx.Wire(sort, "out", record, "in"), keep);
                fx.Wire(review, "notice", record, "notice");
            }
        }

        // A second branch waiting on the same Thing for another state, with nothing after it.
        if (approvedBeside)
        {
            var approve = ServiceNode(fx, vocabulary, reviewProto, "Approve", "approve");
            fx.Rel(approve, provenBy, fx.Thing("approved"));
            fx.Rel(approve, awaitsThrough, submission);
            fx.Rel(pipe, vocabulary.HoldsBox, approve);
            fx.Wire(start, "subject", approve, "submission");
        }

        fx.EndEveryPath(pipe);
        return new WaitingFixture(fx, vocabulary, pipe.Id, review, publish, decided, submission, provenBy, awaitsThrough);
    }

    public sealed record MarkDiscoveredFixture(GraphFixture Fixture, Guid PipelineId, GraphThing ResolveWords, GraphThing MarkDiscovered);

    // The end of the discovery drawing: Resolve words, then Forage's markDiscovered, which takes its site from the run's
    // subject through a parameter binding and is wired only from Resolve words' `written` on success.
    public static MarkDiscoveredFixture MarkDiscoveredPipeline(bool reportsAFailure = false)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();

        GraphThing Prototype(string name, params (string Name, string Direction, bool Required)[] ports)
        {
            var prototype = fx.Thing(name);
            fx.Rel(prototype, vocabulary.Is, vocabulary.Service);
            foreach (var (portName, direction, required) in ports)
            {
                var port = fx.Thing($"{name}.{direction}.{portName}",
                    ("direction", direction), ("type", "any"), ("portName", portName), ("required", required ? "true" : "false"));
                fx.Rel(port, vocabulary.Is, vocabulary.Port);
                fx.Rel(prototype, vocabulary.HoldsPort, port);
            }
            return prototype;
        }

        var resolveWords = ServiceNode(fx, vocabulary, Prototype("ResolveWordsProto", ("resolved", "in", false), ("written", "out", false)),
            "Resolve words", "resolve");
        var markDiscovered = ServiceNode(fx, vocabulary,
            Prototype("MarkDiscoveredProto", ("site", "in", false), ("written", "in", true), ("site", "out", false), ("study", "out", false)),
            "Mark discovered", "mark", (ModelNames.ParameterBindings, "{\"site\":\"subject\"}"));

        var start = fx.Thing("A site awaits discovery");
        fx.Rel(start, vocabulary.Is, vocabulary.PipelineInput);
        var subject = fx.Thing("start.subject", ("direction", "out"), ("type", "any"), ("portName", "subject"));
        fx.Rel(subject, vocabulary.Is, vocabulary.Port);
        fx.Rel(start, vocabulary.HoldsPort, subject);

        var pipe = fx.Thing("Discover a site");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, start);
        fx.Rel(pipe, vocabulary.HoldsBox, resolveWords);
        fx.Rel(pipe, vocabulary.HoldsBox, markDiscovered);
        fx.Wire(start, "subject", resolveWords, "resolved");
        fx.Wire(resolveWords, "written", markDiscovered, "written");
        if (reportsAFailure)
        {
            var report = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "ReportProto"), "Report", "report");
            fx.Rel(pipe, vocabulary.HoldsBox, report);
            fx.TakeOn(fx.WireBetween(resolveWords, fx.Get("error"), report, fx.PortOf(report, "in", "in")), vocabulary.Fail);
        }
        fx.EndEveryPath(pipe);
        return new MarkDiscoveredFixture(fx, pipe.Id, resolveWords, markDiscovered);
    }

    public sealed record WaitBoxFixture(
        GraphFixture Fixture, Guid PipelineId, GraphThing Wait, GraphThing Publish, GraphThing Decided, GraphThing? ResolvedAs, GraphThing? SubjectWire);

    public const string WaitBox = "Wait until decided";
    public const string WaitBoxPort = "thing";

    // A start node hands the run's subject to a wait box, which calls nothing and waits for it to enter `decided`;
    // Publish then runs on the Thing waited for, or on what that Thing reaches along `resolvedAs` when the box follows it.
    // The box's ports are declared once on its kind, as the shared site template declares them. reportsAFailure adds
    // Report, reached along the box's fail wire.
    public static WaitBoxFixture WaitBoxPipeline(bool follows = false, bool namesAState = true, bool wired = true, bool reportsAFailure = false,
        object? waitsAtMostMinutes = null, object? waitsAtMostRealMinutes = null)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var provenBy = fx.Playing("provenBy", PipelineRoles.CompletionRange);
        var awaitsThrough = fx.Playing("awaitsThrough", PipelineRoles.AwaitsThrough);
        var reachedAlong = fx.Playing("reachedAlong", PipelineRoles.ReachedAlong);
        fx.Thing("carries");

        GraphThing Port(GraphThing holder, string name, string direction)
        {
            var port = fx.Thing($"{holder.Name}.{direction}.{name}", ("direction", direction), ("type", "any"), ("portName", name));
            fx.Rel(port, vocabulary.Is, vocabulary.Port);
            fx.Rel(holder, vocabulary.HoldsPort, port);
            return port;
        }

        var waitKind = fx.Playing("PipelineWait", PipelineRoles.PipelineWait);
        fx.Rel(waitKind, vocabulary.Is, vocabulary.PipelineNode);
        var awaited = Port(waitKind, WaitBoxPort, "in");
        Port(waitKind, WaitBoxPort, "out");
        Port(waitKind, ModelNames.Reached, "out");
        var limits = new List<(string Name, object Value)>();
        if (waitsAtMostMinutes is not null) limits.Add((ModelNames.WaitsAtMostMinutes, waitsAtMostMinutes));
        if (waitsAtMostRealMinutes is not null) limits.Add((ModelNames.WaitsAtMostRealMinutes, waitsAtMostRealMinutes));
        var wait = fx.Thing(WaitBox, limits.ToArray());
        fx.Rel(wait, vocabulary.Is, waitKind);
        var decided = fx.Thing("decided");
        if (namesAState) fx.Rel(wait, provenBy, decided);
        fx.Rel(wait, awaitsThrough, awaited);
        var resolvedAs = follows ? fx.Thing("resolvedAs") : null;
        if (resolvedAs is not null) fx.Rel(wait, reachedAlong, resolvedAs);

        var publish = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "PublishProto"), "Publish", "publish");

        var start = fx.Thing("A submission arrives");
        fx.Rel(start, vocabulary.Is, vocabulary.PipelineInput);
        Port(start, "subject", "out");

        var pipe = fx.Thing("Decide a submission");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, start);
        fx.Rel(pipe, vocabulary.HoldsBox, wait);
        fx.Rel(pipe, vocabulary.HoldsBox, publish);
        var subjectWire = wired ? fx.Wire(start, "subject", wait, WaitBoxPort) : null;
        fx.Wire(wait, follows ? ModelNames.Reached : WaitBoxPort, publish, "in");
        if (reportsAFailure)
        {
            var report = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "ReportProto"), "Report", "report");
            fx.Rel(pipe, vocabulary.HoldsBox, report);
            fx.TakeOn(fx.WireBetween(wait, fx.Get("error"), report, fx.PortOf(report, "in", "in")), vocabulary.Fail);
        }

        fx.EndEveryPath(pipe);
        return new WaitBoxFixture(fx, pipe.Id, wait, publish, decided, resolvedAs, subjectWire);
    }

    public sealed record RelateBoxFixture(
        GraphFixture Fixture, Guid PipelineId, GraphThing Relate, GraphThing Predicate, GraphThing Connection, GraphThing Service, GraphThing WorkedOut,
        GraphThing SubjectWire);

    public const string RelateBox = "Balance its energy";

    // A start node hands the run's subject to a relate box standing for the predicate `balancesEnergy`, which names
    // `balancesEnergy connection` along `notifies`, and Publish runs on what the box hands on.
    public static RelateBoxFixture RelateBoxPipeline(bool provesByAState = true, bool predicateNamesTheConnection = true,
        bool standsForTheConnection = false, object? waitsAtMostMinutes = null, bool anotherService = false)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var provenBy = fx.Playing("provenBy", PipelineRoles.CompletionRange);
        var standsFor = fx.Playing("standsFor", PipelineRoles.StandsFor);
        var notifies = fx.Playing("notifies", PipelineRoles.NotifiedConnection);
        fx.Thing("carries");

        GraphThing Port(GraphThing holder, string name, string direction)
        {
            var port = fx.Thing($"{holder.Name}.{direction}.{name}", ("direction", direction), ("type", "any"), ("portName", name));
            fx.Rel(port, vocabulary.Is, vocabulary.Port);
            fx.Rel(holder, vocabulary.HoldsPort, port);
            return port;
        }

        var relateKind = fx.Playing("PipelineRelate", PipelineRoles.PipelineRelate);
        fx.Rel(relateKind, vocabulary.Is, vocabulary.PipelineNode);
        Port(relateKind, ModelNames.Thing, "in");
        Port(relateKind, ModelNames.Thing, "out");
        Port(relateKind, ModelNames.Written, "out");

        var service = fx.Thing("balancesEnergy service");
        fx.Rel(service, vocabulary.Is, vocabulary.Service);
        var connection = fx.Thing("balancesEnergy connection");
        fx.Rel(connection, vocabulary.Is, vocabulary.Connection);
        if (anotherService)
        {
            var display = fx.Thing("balancesEnergy display service");
            fx.Rel(display, vocabulary.Is, vocabulary.Service);
            fx.Rel(connection, fx.Thing("has"), display);
        }
        fx.Rel(connection, vocabulary.RunsOn, service);
        var workedOut = fx.Thing("EnergyWorkedOut");
        if (provesByAState) fx.Rel(connection, provenBy, workedOut);
        var predicate = fx.Thing("balancesEnergy");
        if (predicateNamesTheConnection) fx.Rel(predicate, notifies, connection);

        var relate = waitsAtMostMinutes is null ? fx.Thing(RelateBox) : fx.Thing(RelateBox, (ModelNames.WaitsAtMostMinutes, waitsAtMostMinutes));
        fx.Rel(relate, vocabulary.Is, relateKind);
        fx.Rel(relate, standsFor, standsForTheConnection ? connection : predicate);

        var publish = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "PublishProto"), "Publish", "publish");
        var start = fx.Thing("Discovery finished");
        fx.Rel(start, vocabulary.Is, vocabulary.PipelineInput);
        Port(start, "subject", "out");

        var pipe = fx.Thing("Analyse a study");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, start);
        fx.Rel(pipe, vocabulary.HoldsBox, relate);
        fx.Rel(pipe, vocabulary.HoldsBox, publish);
        var subjectWire = fx.Wire(start, "subject", relate, ModelNames.Thing);
        fx.Wire(relate, ModelNames.Thing, publish, "in");

        fx.EndEveryPath(pipe);
        return new RelateBoxFixture(fx, pipe.Id, relate, predicate, connection, service, workedOut, subjectWire);
    }


    public sealed record ResultPathsFixture(GraphFixture Fixture, Guid PipelineId, GraphThing Check, GraphThing Record, GraphThing Tell, GraphThing End);

    // In → Check reading, whose success wire runs to Record level and whose fail wire runs from its error port to Tell
    // operator; both end at one Output node. failAlsoReachesTheEnd wires Check reading's fail straight to the end too.
    public static ResultPathsFixture ResultPathsPipeline(bool perItem = false, string onItemError = "fail", bool failAlsoReachesTheEnd = false)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var check = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "CheckProto", collectionIn: perItem), "Check reading", "check",
            ("onItemError", onItemError));
        var record = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "RecordProto"), "Record level", "record");
        var tell = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "TellProto"), "Tell operator", "tell");

        var input = fx.Thing("In");
        fx.Rel(input, vocabulary.Is, vocabulary.PipelineInput);
        var readings = fx.Thing("in.readings", ("direction", "out"), ("type", "any"), ("portName", "readings"));
        fx.Rel(readings, vocabulary.Is, vocabulary.Port);
        fx.Rel(input, vocabulary.HoldsPort, readings);

        var pipe = fx.Thing("Reservoir check");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        foreach (var node in new[] { input, check, record, tell })
            fx.Rel(pipe, vocabulary.HoldsBox, node);

        fx.Wire(input, "readings", check, "in");
        fx.Wire(check, "out", record, "in");
        var errorPort = fx.Get("error");
        fx.TakeOn(fx.WireBetween(check, errorPort, tell, fx.PortOf(tell, "in", "in")), vocabulary.Fail);
        var end = fx.EndAt(pipe, (record, "out"), (tell, "out"));
        if (failAlsoReachesTheEnd)
        {
            var failed = fx.Thing("end.failed", ("direction", "in"), ("type", "any"), ("portName", "failed"));
            fx.Rel(failed, vocabulary.Is, vocabulary.Port);
            fx.Rel(end, vocabulary.HoldsPort, failed);
            fx.TakeOn(fx.WireBetween(check, errorPort, end, failed), vocabulary.Fail);
        }
        return new ResultPathsFixture(fx, pipe.Id, check, record, tell, end);
    }

    // Read spring on one path; Read reservoir then Record level on the other. The paths meet at the Output node, or,
    // when Read spring also feeds Record level, at Record level.
    public static (GraphFixture Fixture, Guid PipelineId) TwoPathsPipeline(bool springAlsoFeedsRecordLevel = false)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var spring = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "SpringProto"), "Read spring", "spring");
        var reservoir = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "ReservoirProto"), "Read reservoir", "reservoir");
        var record = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "RecordProto"), "Record level", "record");

        var pipe = fx.Thing("Water readings");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        foreach (var node in new[] { spring, reservoir, record })
            fx.Rel(pipe, vocabulary.HoldsBox, node);

        if (springAlsoFeedsRecordLevel)
        {
            fx.Wire(spring, "out", record, "in", (ModelNames.ToPath, "spring"));
            fx.Wire(reservoir, "out", record, "in", (ModelNames.ToPath, "reservoir"));
            fx.EndAt(pipe, (record, "out"));
        }
        else
        {
            fx.Wire(reservoir, "out", record, "in");
            fx.EndAt(pipe, (spring, "out"), (record, "out"));
        }
        return (fx, pipe.Id);
    }

    public enum AlsoFillingRecordLevel { Nothing, ASecondWire, AParameter, AChoice }

    // In → Check reading, once per reading → Record level, once per reading → Output. Check reading's fail runs from its
    // error port to Tell operator, also once per reading. checkAnswersAList marks Check reading's out port as a collection;
    // springPathBeside adds Read spring → Read level, which shares nothing with the readings.
    public static (GraphFixture Fixture, Guid PipelineId) ItemsGoOnPipeline(string onItemError = "continue", string listTransform = "", string itemTransform = "", string fromPath = "",
        AlsoFillingRecordLevel alsoFilling = AlsoFillingRecordLevel.Nothing, bool checkAnswersAList = false, bool springPathBeside = false,
        bool readingsReachCheck = true, bool checkRetries = false, int? checkItemsAtOnce = null)
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var checkProto = InputOutputPrototype(fx, vocabulary, "CheckProto", collectionIn: true, collectionOut: checkAnswersAList);
        var checkProperties = new List<(string Name, object Value)> { ("onItemError", onItemError) };
        if (checkRetries)
            checkProperties.AddRange([("attempts", 3), ("pauseMinutes", 1)]);
        if (checkItemsAtOnce is { } itemsAtOnce)
            checkProperties.Add((ModelNames.ItemsAtOnce, itemsAtOnce));
        var check = ServiceNode(fx, vocabulary, checkProto, "Check reading", "check", [.. checkProperties]);
        var record = ServiceNode(fx, vocabulary, CollectionInPrototype(fx, vocabulary, "RecordProto"), "Record level", "record",
            alsoFilling == AlsoFillingRecordLevel.AParameter ? [("onItemError", "continue"), ("parameterBindings", "{\"in\":\"spare\"}")] : [("onItemError", "continue")]);
        var tell = ServiceNode(fx, vocabulary, CollectionInPrototype(fx, vocabulary, "TellProto"), "Tell operator", "tell", ("onItemError", "continue"));

        var input = fx.Thing("In");
        fx.Rel(input, vocabulary.Is, vocabulary.PipelineInput);
        var readings = fx.Thing("in.readings", ("direction", "out"), ("type", "any"), ("portName", "readings"));
        fx.Rel(readings, vocabulary.Is, vocabulary.Port);
        fx.Rel(input, vocabulary.HoldsPort, readings);

        var pipe = fx.Thing("Reservoir readings");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        foreach (var node in new[] { check, record, tell })
            fx.Rel(pipe, vocabulary.HoldsBox, node);

        if (readingsReachCheck)
        {
            fx.Rel(pipe, vocabulary.HoldsBox, input);
            fx.Wire(input, "readings", check, "in");
        }
        fx.Wire(check, "out", record, "in", (ModelNames.ListTransform, listTransform), (ModelNames.ItemTransform, itemTransform), (ModelNames.FromPath, fromPath));
        fx.TakeOn(fx.WireBetween(check, fx.Get("error"), tell, fx.PortOf(tell, "in", "in")), vocabulary.Fail);
        if (alsoFilling == AlsoFillingRecordLevel.ASecondWire)
            fx.Wire(input, "readings", record, "in");
        if (alsoFilling == AlsoFillingRecordLevel.AChoice)
        {
            var offers = fx.Playing("offers", PipelineRoles.Choice);
            var spareGauge = fx.Thing("Spare gauge");
            fx.Rel(fx.PortOf(record, "in", "in"), offers, spareGauge);
            fx.Rel(record, offers, spareGauge);
        }

        var ends = new List<(GraphThing, string)> { (record, "out"), (tell, "out") };
        if (springPathBeside)
        {
            var spring = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "SpringProto"), "Read spring", "spring");
            var level = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "LevelProto"), "Read level", "level");
            fx.Rel(pipe, vocabulary.HoldsBox, spring);
            fx.Rel(pipe, vocabulary.HoldsBox, level);
            fx.Wire(spring, "out", level, "in");
            ends.Add((level, "out"));
        }
        fx.EndAt(pipe, ends.ToArray());
        return (fx, pipe.Id);
    }

    // Check reading's success runs straight to the Output node; its fail runs through Tell operator, then Log alarm.
    public static (GraphFixture Fixture, Guid PipelineId) FailPathOfTwoNodesPipeline()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var check = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "CheckProto"), "Check reading", "check");
        var tell = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "TellProto"), "Tell operator", "tell");
        var log = ServiceNode(fx, vocabulary, InputOutputPrototype(fx, vocabulary, "LogProto"), "Log alarm", "log");

        var pipe = fx.Thing("Reservoir check");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        foreach (var node in new[] { check, tell, log })
            fx.Rel(pipe, vocabulary.HoldsBox, node);

        fx.TakeOn(fx.WireBetween(check, fx.Get("error"), tell, fx.PortOf(tell, "in", "in")), vocabulary.Fail);
        fx.Wire(tell, "out", log, "in");
        fx.EndAt(pipe, (check, "out"), (log, "out"));
        return (fx, pipe.Id);
    }

    private static GraphThing CollectionInPrototype(GraphFixture fx, PipelineVocabulary vocabulary, string name) =>
        InputOutputPrototype(fx, vocabulary, name, collectionIn: true);

    private static GraphThing InputOutputPrototype(GraphFixture fx, PipelineVocabulary vocabulary, string name, bool collectionIn = false,
        bool collectionOut = false)
    {
        var proto = fx.Thing(name);
        fx.Rel(proto, vocabulary.Is, vocabulary.Service);
        var portIn = collectionIn
            ? fx.Thing("p.in", ("direction", "in"), ("type", "any"), ("portName", "in"), ("collection", "true"))
            : fx.Thing("p.in", ("direction", "in"), ("type", "any"), ("portName", "in"));
        var portOut = collectionOut
            ? fx.Thing("p.out", ("direction", "out"), ("type", "any"), ("portName", "out"), ("collection", "true"))
            : fx.Thing("p.out", ("direction", "out"), ("type", "any"), ("portName", "out"));
        fx.Rel(portIn, vocabulary.Is, vocabulary.Port);
        fx.Rel(portOut, vocabulary.Is, vocabulary.Port);
        fx.Rel(proto, vocabulary.HoldsPort, portIn);
        fx.Rel(proto, vocabulary.HoldsPort, portOut);
        return proto;
    }

    private static GraphThing ServiceNode(
        GraphFixture fx, PipelineVocabulary vocabulary, GraphThing prototype, string name, string subdomain,
        params (string Name, object Value)[] nodeProperties)
    {
        var service = fx.Thing($"{name}Svc");
        fx.Rel(service, vocabulary.Is, prototype);
        var connection = fx.Thing($"{name}Conn", ("Subdomain", subdomain));
        fx.Rel(connection, vocabulary.Is, vocabulary.Connection);
        fx.Rel(connection, vocabulary.RunsOn, service);
        var node = fx.Thing(name, nodeProperties);
        fx.Rel(node, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(node, vocabulary.CallsThrough, connection);
        return node;
    }

    // The same two nodes as DemoPipeline, wired by wire Things rather than by relationships, and wired twice:
    // two Things between one node pair is the case a relationship cannot express, because the model refuses a
    // second relationship on one subject, predicate and target.
    public static (GraphFixture Fixture, Guid PipelineId) ParallelWirePipeline()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();

        var proto = fx.Thing("RelayProto");
        fx.Rel(proto, vocabulary.Is, vocabulary.Service);
        Port(fx, vocabulary, proto, "message", "in", "string", required: true);
        Port(fx, vocabulary, proto, "context", "in", "string");
        Port(fx, vocabulary, proto, "echo", "out", "string");
        Port(fx, vocabulary, proto, "trace", "out", "string");

        var sourceProto = fx.Thing("SourceProto");
        fx.Rel(sourceProto, vocabulary.Is, vocabulary.Service);
        Port(fx, vocabulary, sourceProto, "echo", "out", "string");
        Port(fx, vocabulary, sourceProto, "trace", "out", "string");

        var genSvc = fx.Thing("genSvc");
        fx.Rel(genSvc, vocabulary.Is, sourceProto);
        var echSvc = fx.Thing("echSvc");
        fx.Rel(echSvc, vocabulary.Is, proto);

        var genConn = fx.Thing("genConn", ("Subdomain", "gen"));
        fx.Rel(genConn, vocabulary.Is, vocabulary.Connection);
        fx.Rel(genConn, vocabulary.RunsOn, genSvc);
        var echConn = fx.Thing("echConn", ("Subdomain", "ech"));
        fx.Rel(echConn, vocabulary.Is, vocabulary.Connection);
        fx.Rel(echConn, vocabulary.RunsOn, echSvc);

        var gen = fx.Thing("Generate");
        fx.Rel(gen, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(gen, vocabulary.CallsThrough, genConn);
        var ech = fx.Thing("Echo");
        fx.Rel(ech, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(ech, vocabulary.CallsThrough, echConn);

        var pipe = fx.Thing("Demo");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, gen);
        fx.Rel(pipe, vocabulary.HoldsBox, ech);

        fx.Wire(gen, "echo", ech, "message");
        fx.Wire(gen, "trace", ech, "context");

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    // Generate (out `text`) → Uppercase → Reverse, the last two sharing a prototype that declares an in port `text` before
    // an out port `text`, as the playground's transform services do.
    public static (GraphFixture Fixture, Guid PipelineId) PassThroughPipeline()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        fx.Thing("carries");

        var transformProto = fx.Thing("TransformProto");
        fx.Rel(transformProto, vocabulary.Is, vocabulary.Service);
        var textIn = fx.Thing("transform.text.in", ("direction", "in"), ("type", "string"), ("portName", "text"), ("required", "true"));
        var textOut = fx.Thing("transform.text.out", ("direction", "out"), ("type", "string"), ("portName", "text"));
        fx.Rel(textIn, vocabulary.Is, vocabulary.Port);
        fx.Rel(textOut, vocabulary.Is, vocabulary.Port);
        fx.Rel(transformProto, vocabulary.HoldsPort, textIn);
        fx.Rel(transformProto, vocabulary.HoldsPort, textOut);

        var sourceProto = fx.Thing("SourceProto");
        fx.Rel(sourceProto, vocabulary.Is, vocabulary.Service);
        Port(fx, vocabulary, sourceProto, "text", "out", "string");

        var generate = ServiceNode(fx, vocabulary, sourceProto, "Generate", "generate");
        var uppercase = ServiceNode(fx, vocabulary, transformProto, "Uppercase", "uppercase");
        var reverse = ServiceNode(fx, vocabulary, transformProto, "Reverse", "reverse");

        var pipe = fx.Thing("Text Studio");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, generate);
        fx.Rel(pipe, vocabulary.HoldsBox, uppercase);
        fx.Rel(pipe, vocabulary.HoldsBox, reverse);

        fx.Wire(generate, "text", uppercase, "text");
        fx.Wire(uppercase, "text", reverse, "text");

        fx.EndEveryPath(pipe);
        return (fx, pipe.Id);
    }

    // FanOutPipeline whose prototype also takes a scalar in port `parts` and answers a collection out port `parts`, the
    // in port declared first.
    public static (GraphFixture Fixture, Guid PipelineId) FanOutWithAnInPortNamedLikeItsCollectionOut()
    {
        var (fx, pipelineId) = FanOutPipeline("continue");
        var partsIn = fx.Thing("p.parts.in", ("direction", "in"), ("type", "any"), ("portName", "parts"));
        var partsOut = fx.Thing("p.parts.out", ("direction", "out"), ("type", "any"), ("portName", "parts"), ("collection", "true"));
        foreach (var port in new[] { partsIn, partsOut })
        {
            fx.Rel(port, fx.Get("is"), fx.Get("Port"));
            fx.Rel(fx.Get("ScoreProto"), fx.Vocabulary.HoldsPort, port);
        }
        return (fx, pipelineId);
    }

    private static void NumberPort(
        GraphFixture fx, PipelineVocabulary vocabulary, GraphThing prototype, string name, string direction, bool required = false)
        => Port(fx, vocabulary, prototype, name, direction, "number", required);

    private static void Port(
        GraphFixture fx, PipelineVocabulary vocabulary, GraphThing prototype,
        string name, string direction, string type, bool required = false)
    {
        var props = required
            ? new (string, object)[] { ("direction", direction), ("type", type), ("portName", name), ("required", "true") }
            : new (string, object)[] { ("direction", direction), ("type", type), ("portName", name) };
        var port = fx.Thing($"p.{name}", props);
        fx.Rel(port, vocabulary.Is, vocabulary.Port);
        fx.Rel(prototype, vocabulary.HoldsPort, port);
    }
}
