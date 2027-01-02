using System.Text.Json;
using FluentAssertions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using Xunit;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;

namespace vos.Service.Phloem.Tests;

// Building the PipelineDag from the loaded graph, and checking it has no cycle and that every wire joins
// matching types.
public class PipelineModelTests
{
    [Fact] // Boundary nodes resolve with a kind + their own declared ports, and no subdomain to call.
    public void Build_BoundaryNodes_ResolveKindAndDeclaredPorts()
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        var input = dag.Node(fx.Get("In").Id)!;
        input.Kind.Should().Be(DagNodeKind.Input);
        input.Subdomain.Should().BeEmpty();
        input.OutputPorts.Select(p => p.PortName).Should().Contain("seed");

        var output = dag.Node(fx.Get("Out").Id)!;
        output.Kind.Should().Be(DagNodeKind.Output);
        output.Subdomain.Should().BeEmpty();
        output.Ports.Where(p => p.IsInput).Select(p => p.PortName).Should().Contain("result");

        // The service node in the same pipeline still resolves as a Service with a subdomain.
        dag.Node(fx.Get("Echo").Id)!.Kind.Should().Be(DagNodeKind.Service);

        // Both boundary wires are present (In.seed → Echo.message, Echo.echo → Out.result).
        dag.Wires.Should().HaveCount(2);
    }

    [Fact]
    public void Build_ATellNode_TellsTheSystemItStandsForAlongThePredicateThatNamesItsConnection_AndCallsNoService()
    {
        var telling = TestGraphs.TellingPipeline();

        var dag = PipelineDagBuilder.Build(telling.Fixture.Build(), telling.PipelineId);

        var tell = dag.Node(telling.Fixture.Get(TestGraphs.TellNode).Id)!;
        tell.Kind.Should().Be(DagNodeKind.Tell);
        tell.Tells.Should().Be(new Telling(telling.SystemId, "Reporting office", telling.PredicateId));
        tell.Subdomain.Should().BeEmpty();
        dag.Problems.Should().BeEmpty();
    }

    [Fact]
    public void Build_ATellNodeStandingForNoSystem_IsRefusedNamingIt()
    {
        var telling = TestGraphs.TellingPipeline();
        telling.Fixture.Unrelate(telling.Fixture.Get(TestGraphs.TellNode), telling.Fixture.Get("standsFor"), telling.Fixture.Get("Reporting office"));

        PipelineDagBuilder.Build(telling.Fixture.Build(), telling.PipelineId).Problems
            .Should().ContainMatch($"*'{TestGraphs.TellNode}' is a tell node but stands for no external system*");
    }

    [Fact]
    public void Build_AFollowOnNodeStandingForNoPipeline_IsRefusedNamingIt()
    {
        var starting = TestGraphs.StartingPipeline();
        starting.Fixture.Unrelate(starting.Fixture.Get(TestGraphs.FollowOnNode), starting.Fixture.Get("standsFor"), starting.Fixture.Get("What follows"));

        PipelineDagBuilder.Build(starting.Fixture.Build(), starting.PipelineId).Problems
            .Should().ContainMatch($"*'{TestGraphs.FollowOnNode}' is a follow-on node but stands for no pipeline*");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Build_AnOutputNodeStandingForASystemOrAPipeline_IsRefusedNamingTheNodeThatDoesItNow(bool forASystem)
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();
        var standsFor = fx.Playing("standsFor", PipelineRoles.StandsFor);
        var stoodFor = fx.Thing(forASystem ? "Reporting office" : "What follows");
        fx.Rel(stoodFor, fx.Get("is"), forASystem ? fx.Playing("Neighbour", PipelineRoles.ExternalSystem) : fx.Get("Pipeline"));
        fx.Rel(fx.Get("Out"), standsFor, stoodFor);

        PipelineDagBuilder.Build(fx.Build(), pipelineId).Problems.Should().ContainMatch(forASystem
            ? "*'Out' is the Output node and stands for 'Reporting office'; a tell node wired on to it tells a system*"
            : "*'Out' is the Output node and stands for 'What follows'; a follow-on node wired on to it starts a pipeline*");
    }

    [Fact]
    public void Build_AnOutputNodeStandingForAKindOfMessage_IsReadWithoutAProblem()
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();
        var answer = fx.Thing("reading batch answer");
        fx.Rel(answer, fx.Get("is"), fx.Playing("MessageKind", PipelineRoles.MessageKind));
        fx.Rel(fx.Get("Out"), fx.Playing("standsFor", PipelineRoles.StandsFor), answer);

        PipelineDagBuilder.Build(fx.Build(), pipelineId).Problems.Should().BeEmpty();
    }

    [Fact]
    public void Build_ATellNodeStandingForASystemToldThroughNoPredicateNamingAConnection_IsRefusedNamingTheSystem()
    {
        var telling = TestGraphs.TellingPipeline(namesItsConnection: false);

        PipelineDagBuilder.Build(telling.Fixture.Build(), telling.PipelineId).Problems
            .Should().ContainMatch("*'Reporting office'*is told through no predicate that names a connection*");
    }

    [Fact] // A boundary pipeline validates: every wire connects real ports and the graph is acyclic.
    public void Validate_BoundaryPipeline_IsValid()
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();
        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        DagValidator.Validate(dag).Should().BeEmpty();
    }

    [Fact]
    public void Build_WiresHeldAsThings_ResolveTheirPorts()
    {
        var (fx, pipelineId) = TestGraphs.ParallelWirePipeline();

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        var generate = dag.Node(fx.Get("Generate").Id)!;
        var echo = dag.Node(fx.Get("Echo").Id)!;
        var intoEcho = dag.WiresInto(echo.NodeId).ToList();
        intoEcho.Should().OnlyContain(w => w.From.Node == generate);
        intoEcho.Select(w => (w.From.Port.PortName, w.To.Port.PortName)).Should()
            .BeEquivalentTo(new[] { ("echo", "message"), ("trace", "context") });
    }

    [Fact] // The model refuses a second relationship on one subject, predicate and target, so only wire Things allow this.
    public void Build_TwoWireThingsBetweenOneNodePair_YieldsBoth()
    {
        var (fx, pipelineId) = TestGraphs.ParallelWirePipeline();

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        dag.WiresInto(fx.Get("Echo").Id).Should().HaveCount(2);
    }

    [Fact]
    public void Validate_ParallelWirePipeline_IsValid()
    {
        var (fx, pipelineId) = TestGraphs.ParallelWirePipeline();
        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        DagValidator.Validate(dag).Should().BeEmpty();
    }

    [Fact]
    public void Build_ResolvesNodesSubdomainsPortsAndWire()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        dag.Nodes.Select(node => node.Name).Should().BeEquivalentTo("Generate", "Echo", "Demo end");
        var generate = dag.Node(fx.Get("Generate").Id)!;
        var echo = dag.Node(fx.Get("Echo").Id)!;
        generate.Subdomain.Should().Be("gen");
        echo.Subdomain.Should().Be("ech");

        // ports resolve from the bound service's is-chain (proto)
        generate.OutPort("echo").Should().NotBeNull();
        InPortOf(echo, "message").Required.Should().BeTrue();

        var wire = dag.WiresOutOf(generate.NodeId).Single();
        wire.From.Should().Be(new WireEnd(generate, generate.OutPort("echo")!));
        wire.To.Should().Be(new WireEnd(echo, InPortOf(echo, "message")));
    }

    // The whole point of role Things: a model may call its archetypes anything, and a deployment that
    // renames them would otherwise leave this orchestrator starting cleanly and finding nothing.
    [Fact]
    public void Build_WhenTheModelNamesEveryArchetypeSomethingElse_ResolvesTheSameDag()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary(namePrefix: "Renamed");
        fx.Thing("carries");

        var prototype = fx.Thing("proto");
        fx.Rel(prototype, vocabulary.Is, vocabulary.Service);
        var portOut = fx.Thing("p.out", ("direction", "out"), ("type", "string"), ("portName", "produced"));
        var portIn = fx.Thing("p.in", ("direction", "in"), ("type", "string"), ("portName", "consumed"));
        fx.Rel(portOut, vocabulary.Is, vocabulary.Port);
        fx.Rel(portIn, vocabulary.Is, vocabulary.Port);
        fx.Rel(prototype, vocabulary.HoldsPort, portOut);
        fx.Rel(prototype, vocabulary.HoldsPort, portIn);

        GraphThing Node(string name, string subdomain)
        {
            var service = fx.Thing($"{name}Service");
            fx.Rel(service, vocabulary.Is, prototype);
            var connection = fx.Thing($"{name}Connection", ("Subdomain", subdomain));
            fx.Rel(connection, vocabulary.Is, vocabulary.Connection);
            fx.Rel(connection, vocabulary.RunsOn, service);
            var node = fx.Thing(name);
            fx.Rel(node, vocabulary.Is, vocabulary.PipelineNode);
            fx.Rel(node, vocabulary.CallsThrough, connection);
            return node;
        }

        var first = Node("First", "one");
        var second = Node("Second", "two");
        var pipe = fx.Thing("Renamed pipeline");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, first);
        fx.Rel(pipe, vocabulary.HoldsBox, second);
        fx.Wire(first, "produced", second, "consumed");
        fx.EndEveryPath(pipe);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipe.Id);

        dag.Nodes.Should().HaveCount(3);
        dag.Node(first.Id)!.Subdomain.Should().Be("one");
        dag.WiresOutOf(first.Id).Should().ContainSingle();
        DagValidator.Validate(dag).Should().BeEmpty();
    }

    // A model that binds nothing answers "no" to every question the orchestrator asks of it, so a pipeline
    // fully described in the model reads as one with nothing in it.
    [Fact]
    public void Build_WhenTheModelBindsNoRoles_SaysWhichRolesAreUnbound()
    {
        var fx = new GraphFixture();
        var isPredicate = fx.Thing("is");
        var pipelineArchetype = fx.Thing("Pipeline");
        var pipe = fx.Thing("P");
        fx.Rel(pipe, isPredicate, pipelineArchetype);

        var act = () => PipelineDagBuilder.Build(fx.Build(), pipe.Id);

        act.Should().Throw<PipelineModelException>()
            .WithMessage("*The model binds no Thing to the roles*")
            .And.Message.Should().Contain(PipelineRoles.Pipeline.Word)
            .And.Contain(PipelineRoles.Port.Word);
    }

    // One role left unbound is refused by name rather than being read as "no node plays that role", which
    // would fail without a word.
    [Fact]
    public void Build_WhenOneRoleIsUnbound_NamesOnlyThatRole()
    {
        var fx = new GraphFixture();
        var isPredicate = fx.Thing("is");
        // Named after the role each plays, because in this test the name is the one thing that cannot matter.
        foreach (var role in PipelineRoles.DagRoles.Where(role => role != PipelineRoles.PipelineWire))
            fx.Playing(role.Word, role);
        var pipe = fx.Thing("P");
        fx.Rel(pipe, isPredicate, fx.Get(PipelineRoles.Pipeline.Word));

        var act = () => PipelineDagBuilder.Build(fx.Build(), pipe.Id);

        act.Should().Throw<PipelineModelException>()
            .WithMessage($"*role {PipelineRoles.PipelineWire.Word}.*")
            .And.Message.Should().NotContain(PipelineRoles.Port.Word + ",");
    }

    private static readonly Role[] RolesAPipelinesPartsAreJoinedAlong =
    [
        PipelineRoles.HoldsBox, PipelineRoles.HoldsPort, PipelineRoles.CallsThrough, PipelineRoles.RunsOn,
        PipelineRoles.HoldsWire, PipelineRoles.HoldsPath,
    ];

    [Theory]
    [InlineData("holdsBox")]
    [InlineData("holdsPort")]
    [InlineData("callsThrough")]
    [InlineData("runsOn")]
    [InlineData("holdsWire")]
    [InlineData("holdsPath")]
    public void Build_WhenARoleAPipelinesPartsAreJoinedAlongIsUnbound_NamesThatRole(string word)
    {
        var unbound = RolesAPipelinesPartsAreJoinedAlong.Single(role => role.Word == word);
        var fx = new GraphFixture();
        var isPredicate = fx.Thing("is");
        foreach (var role in PipelineRoles.DagRoles.Union(RolesAPipelinesPartsAreJoinedAlong).Where(role => role != unbound))
            fx.Playing(role.Word, role);
        var pipe = fx.Thing("P");
        fx.Rel(pipe, isPredicate, fx.Get(PipelineRoles.Pipeline.Word));

        var act = () => PipelineDagBuilder.Build(fx.Build(), pipe.Id);

        act.Should().Throw<PipelineModelException>().WithMessage($"*role {unbound.Word}.*");
    }

    [Fact]
    public void A_service_node_takes_its_ports_from_the_service_its_connection_runs_on_not_another_it_has()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline(anotherService: true);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        dag.Node(fx.Get("Echo").Id)!.Ports.Select(port => port.PortName).Should().Contain("message").And.NotContain("shown");
        DagValidator.Validate(dag).Should().BeEmpty();
    }

    // A role answers which one Thing does a job, so a second binding is a mistake to report, never a list to read.
    [Fact]
    public void Build_WhenARoleBindsTwoThings_RefusesNamingBoth()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var second = fx.Thing("SecondPipelineArchetype");
        fx.Rel(fx.Get($"{PipelineRoles.Pipeline.Word} role"), fx.Get(ModelNames.Binds), second);
        var pipe = fx.Thing("P");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);

        var act = () => PipelineDagBuilder.Build(fx.Build(), pipe.Id);

        act.Should().Throw<PipelineModelException>()
            .WithMessage($"*role {PipelineRoles.Pipeline.Word} binds 2 Things*")
            .And.Message.Should().Contain(vocabulary.Pipeline.Name).And.Contain(second.Name);
    }

    // Every model must derive the same identifier for a role, whatever language its seed is written in.
    [Fact]
    public void Each_role_identifier_is_the_standard_version_5_identifier_of_its_word()
    {
        var roles = typeof(PipelineRoles).GetFields().Where(field => field.FieldType == typeof(Role))
            .Select(field => (Role)field.GetValue(null)!).ToList();

        roles.Should().NotBeEmpty();
        foreach (var role in roles)
            role.Id.Should().Be(StandardVersion5(RoleIdentity.Namespace, role.Word), $"the role {role.Word}");
    }

    private static Guid StandardVersion5(Guid @namespace, string name)
    {
        var hash = System.Security.Cryptography.SHA1.HashData(
            [.. @namespace.ToByteArray(bigEndian: true), .. System.Text.Encoding.UTF8.GetBytes(name)]);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }

    [Fact]
    public void Build_WhenTheThingIsNotAPipeline_Refuses()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var notAPipeline = fx.Thing("Echo");
        fx.Rel(notAPipeline, vocabulary.Is, vocabulary.PipelineNode);

        var act = () => PipelineDagBuilder.Build(fx.Build(), notAPipeline.Id);

        act.Should().Throw<PipelineModelException>().WithMessage("*'Echo') is not a pipeline*");
    }

    [Fact]
    public void Build_WhenThePipelineHasNoNodes_Refuses()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var pipe = fx.Thing("Empty");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);

        var act = () => PipelineDagBuilder.Build(fx.Build(), pipe.Id);

        act.Should().Throw<PipelineModelException>().WithMessage("*'Empty' has no nodes*");
    }

    // Without a subdomain there is no address to call the node at, and a run would fail one node at a
    // time instead of refusing the pipeline.
    [Fact]
    public void Build_WhenTheConnectionCarriesNoSubdomain_Refuses()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var connection = fx.Thing("addressless");
        fx.Rel(connection, vocabulary.Is, vocabulary.Connection);
        var node = fx.Thing("Echo");
        fx.Rel(node, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(node, vocabulary.CallsThrough, connection);
        var pipe = fx.Thing("P");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        fx.Rel(pipe, vocabulary.HoldsBox, node);

        PipelineDagBuilder.Build(fx.Build(), pipe.Id).Problems
            .Should().ContainMatch("*'addressless' for node 'Echo' has no Subdomain*");
    }

    // A node whose bindings are unreadable runs with none rather than failing the whole pipeline: the
    // run-param routing is optional, and a required input left unfilled is caught by validation instead.
    [Fact]
    public void Build_WhenParameterBindingsAreNotReadable_LeavesTheNodeWithNone()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        var broken = fx.Thing("Broken", ("parameterBindings", "{not json"));
        fx.Rel(broken, fx.Get("is"), fx.Get("PipelineNode"));
        fx.Rel(broken, fx.Vocabulary.CallsThrough, fx.Get("echConn"));
        fx.Rel(fx.Get("Demo"), fx.Vocabulary.HoldsBox, broken);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        dag.Node(broken.Id)!.ParameterBindings.Should().BeEmpty();
    }

    // The platform keeps no fallback to a spelling it has moved past: a model still carrying the short form
    // binds nothing, and is reseeded.
    [Fact]
    public void Build_ReadsTheBindingPropertySpelledInFull_AndIgnoresTheShortForm()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        var shortForm = fx.Thing("ShortForm", ("paramBindings", "{\"message\":\"greeting\"}"));
        fx.Rel(shortForm, fx.Get("is"), fx.Get("PipelineNode"));
        fx.Rel(shortForm, fx.Vocabulary.CallsThrough, fx.Get("echConn"));
        fx.Rel(fx.Get("Demo"), fx.Vocabulary.HoldsBox, shortForm);
        var full = fx.Thing("Full", ("parameterBindings", "{\"message\":\"greeting\"}"));
        fx.Rel(full, fx.Get("is"), fx.Get("PipelineNode"));
        fx.Rel(full, fx.Vocabulary.CallsThrough, fx.Get("echConn"));
        fx.Rel(fx.Get("Demo"), fx.Vocabulary.HoldsBox, full);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        dag.Node(shortForm.Id)!.ParameterBindings.Should().BeEmpty();
        dag.Node(full.Id)!.ParameterBindings.Should().Equal(new Dictionary<string, string> { ["message"] = "greeting" });
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData(false, false)]
    [InlineData("false", false)]
    [InlineData("yes", false)]
    [InlineData(1, false)]
    public void Build_ReadsAPortMarkDeclaredAsABooleanOrAsTheWordAlike(object declared, bool expected)
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        var port = fx.Thing("p.marked", ("direction", "in"), ("type", "string"), ("portName", "marked"),
            ("required", declared), ("collection", declared), ("eachItemOnce", declared));
        fx.Rel(port, fx.Get("is"), fx.Get("Port"));
        fx.Rel(fx.Get("EchoProto"), fx.Vocabulary.HoldsPort, port);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        var resolved = InPortOf(dag.Node(fx.Get("Echo").Id)!, "marked");
        resolved.Required.Should().Be(expected);
        resolved.Collection.Should().Be(expected);
        resolved.EachItemOnce.Should().Be(expected);
    }

    [Fact]
    public void Build_ResolvesTheNodesOwnOutPortsBesideItsServices()
    {
        var (fx, pipelineId) = TestGraphs.DecisionPipeline();
        var note = fx.Thing("decide.note", ("direction", "out"), ("type", "any"), ("portName", "note"));
        fx.Rel(note, fx.Get("is"), fx.Get("Port"));
        fx.Rel(fx.Get("Decide"), fx.Vocabulary.HoldsPort, note);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        var decide = dag.Node(fx.Get("Decide").Id)!;
        decide.Ports.Select(p => p.PortName).Should().BeEquivalentTo("note", "in", "out", "error");
        decide.OutPort("note").Should().NotBeNull();
        DagValidator.Validate(dag).Should().BeEmpty();
    }

    [Theory]
    [InlineData("wire", "fromPath")]
    [InlineData("wire", "toPath")]
    [InlineData("wire", "listTransform")]
    [InlineData("wire", "itemTransform")]
    [InlineData("start.subject", "portName")]
    [InlineData("start.subject", "direction")]
    [InlineData("start.subject", "type")]
    [InlineData("Decide", "onItemError")]
    [InlineData("Decide", "parameterBindings")]
    [InlineData("Decide", "attempts")]
    [InlineData("Decide", "pauseMinutes")]
    [InlineData("Decide", "itemsAtOnce")]
    [InlineData("Decide", "waitsAtMostMinutes")]
    [InlineData("Decide", "waitsAtMostRealMinutes")]
    [InlineData("accept", "when")]
    [InlineData("refuse", "when")]
    public void Build_ReadsANameTheModelHoldsAsNullAsIfTheThingDidNotHoldIt(string holder, string name)
    {
        var (absent, absentId) = TestGraphs.DecisionPipeline();
        var (held, heldId) = TestGraphs.DecisionPipeline();
        GraphThing HolderIn(GraphFixture fixture) => holder == "wire"
            ? fixture.Build().OutgoingAlong(fixture.Get("Start"), PipelineRoles.HoldsWire).Single(thing => thing.Name.Contains(" to "))
            : fixture.Get(holder);
        foreach (var fixture in new[] { absent, held })
            ((Dictionary<string, JsonElement>)HolderIn(fixture).Properties).Remove(name);
        held.Hold(HolderIn(held), name, null!);

        Shape(PipelineDagBuilder.Build(held.Build(), heldId)).Should().Equal(Shape(PipelineDagBuilder.Build(absent.Build(), absentId)));
    }

    private static List<string> Shape(PipelineDag dag) =>
    [
        .. dag.Nodes.OrderBy(node => node.Name).Select(node => string.Join("|",
            node.Name, node.Kind, node.Subdomain, node.OnItemError, node.ItemsAtOnce, node.Retries, node.Waits,
            string.Join(",", node.ParameterBindings.OrderBy(binding => binding.Key).Select(binding => $"{binding.Key}={binding.Value}")),
            string.Join(",", node.Ports.OrderBy(port => port.PortName).Select(port => $"{port.PortName}/{port.Direction}/{port.Type}")),
            string.Join(",", node.DecisionPaths.OrderBy(path => path.Name).Select(path => $"{path.Name}:{path.When is not null}")))),
        .. dag.Wires.Select(wire => $"{wire.From.Node.Name}.{wire.From.Port.PortName}>{wire.To.Node.Name}.{wire.To.Port.PortName}"
            + $"|{wire.FromPath}|{wire.ToPath}|{wire.ListTransform}|{wire.ItemTransform}").Order(),
    ];

    [Fact]
    public void Build_NamesAPortWhoseNameTheModelHoldsAsNullByItsThing_AndReadsANullDirectionAsIn()
    {
        var (fx, pipelineId) = TestGraphs.DecisionPipeline();
        var memo = fx.Thing("decide.memo", ("type", "any"));
        fx.Hold(memo, "portName", null!);
        fx.Hold(memo, "direction", null!);
        fx.Rel(memo, fx.Get("is"), fx.Get("Port"));
        fx.Rel(fx.Get("Decide"), fx.Vocabulary.HoldsPort, memo);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        var port = dag.Node(fx.Get("Decide").Id)!.Ports.Single(p => p.Id == memo.Id);
        port.PortName.Should().Be("decide.memo");
        port.IsInput.Should().BeTrue();
    }

    [Fact]
    public void Build_ReadsTheChoicesTheNodeHolds_WithTheThingsEachComparesWith()
    {
        var (fx, pipelineId) = TestGraphs.DecisionPipeline();

        var decide = PipelineDagBuilder.Build(fx.Build(), pipelineId).Node(fx.Get("Decide").Id)!;

        decide.DecisionPaths.Select(path => (path.Id, path.Name, Rule: path.When is not null, Things: path.Things.GetRawText())).Should().BeEquivalentTo(
        [
            (fx.Get("accept").Id, "accept", true, $"[{{\"id\":\"{fx.Get("approved").Id}\",\"name\":\"approved\"}}]"),
            (fx.Get("refuse").Id, "refuse", false, "[]"),
        ]);
    }

    [Fact]
    public void Build_ADecisionPathItsServiceHas_IsNoChoiceOfTheNode()
    {
        var (fx, pipelineId) = TestGraphs.DecisionPipeline();
        var held = fx.Thing("defer");
        fx.Rel(held, fx.Get("is"), fx.Get("DecisionPath"));
        fx.Rel(fx.Get("DecideProto"), fx.Vocabulary.HoldsPath, held);

        var decide = PipelineDagBuilder.Build(fx.Build(), pipelineId).Node(fx.Get("Decide").Id)!;

        decide.DecisionPaths.Select(path => path.Name).Should().BeEquivalentTo("accept", "refuse");
    }

    [Fact]
    public void Build_ReadsWhetherAnOutPortProducesAThing()
    {
        var (fx, pipelineId) = TestGraphs.ProducingPipeline();

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        var maker = dag.Node(fx.Get("Maker").Id)!;
        maker.OutPort("made")!.Produces.Should().BeTrue();
        maker.OutPort("note")!.Produces.Should().BeFalse();
    }

    [Fact]
    public void Build_ReadsTheThingChosenOnTheNode_ForThePortOfferingIt()
    {
        var choice = TestGraphs.ChoicePipeline();
        choice.Fixture.Rel(choice.Node, choice.Offers, choice.Offered[2]);

        var dag = PipelineDagBuilder.Build(choice.Fixture.Build(), choice.PipelineId);

        dag.Node(choice.Node.Id)!.Choices.Should().Equal(new Dictionary<string, ChosenThing>
        {
            ["strategy"] = new(choice.Offered[2].Id, "Soonest first"),
        });
    }

    [Fact]
    public void Build_RefusesAChoiceNoPortOffers_AndTwoChoicesForOnePort()
    {
        var unoffered = TestGraphs.ChoicePipeline();
        unoffered.Fixture.Rel(unoffered.Node, unoffered.Offers, unoffered.Fixture.Thing("At random"));
        var twice = TestGraphs.ChoicePipeline();
        twice.Fixture.Rel(twice.Node, twice.Offers, twice.Offered[0]);
        twice.Fixture.Rel(twice.Node, twice.Offers, twice.Offered[1]);

        PipelineDagBuilder.Build(unoffered.Fixture.Build(), unoffered.PipelineId).Problems
            .Should().ContainMatch("*'Choose' chose 'At random', which no in port of it offers*");
        PipelineDagBuilder.Build(twice.Fixture.Build(), twice.PipelineId).Problems
            .Should().ContainMatch("*'Choose' chose two Things for its port 'strategy'*");
    }

    [Fact]
    public void Build_ReadsTheStateAWaitingNodeWaitsFor_AndTheInPortWhoseThingMustEnterIt()
    {
        var waiting = TestGraphs.WaitingPipeline();

        var dag = PipelineDagBuilder.Build(waiting.Fixture.Build(), waiting.PipelineId);

        dag.Node(waiting.Review.Id)!.Waits.Should().Be(new DagWait(waiting.Decided.Id, "decided", "submission"));
        dag.Node(waiting.Publish.Id)!.Waits.Should().BeNull();
    }

    [Fact]
    public void Build_RefusesAWaitingNodeNamingOnlyTheStateOrOnlyThePort()
    {
        var stateOnly = TestGraphs.WaitingPipeline();
        stateOnly.Fixture.Unrelate(stateOnly.Review, stateOnly.AwaitsThrough, stateOnly.Submission);
        var portOnly = TestGraphs.WaitingPipeline();
        portOnly.Fixture.Unrelate(portOnly.Review, portOnly.ProvenBy, portOnly.Decided);

        PipelineDagBuilder.Build(stateOnly.Fixture.Build(), stateOnly.PipelineId).Problems
            .Should().ContainMatch("*'Review' waits for 'decided' but names no in port whose Thing must enter it*");
        PipelineDagBuilder.Build(portOnly.Fixture.Build(), portOnly.PipelineId).Problems
            .Should().ContainMatch("*'Review' waits through its port 'submission' but names no state for it to enter*");
    }

    [Fact]
    public void Build_ReadsThePipelineAFollowOnNodeStandsFor()
    {
        var starting = TestGraphs.StartingPipeline();

        var dag = PipelineDagBuilder.Build(starting.Fixture.Build(), starting.PipelineId);

        var followOn = dag.Nodes.Single(node => node.Name == TestGraphs.FollowOnNode);
        followOn.Kind.Should().Be(DagNodeKind.FollowOn);
        followOn.Starts.Should().Be(new Starting(starting.NextPipelineId, "What follows"));
        followOn.Tells.Should().BeNull();
        dag.Problems.Should().BeEmpty();
    }

    [Fact]
    public void Build_RefusesAFollowOnNodeStandingForThePipelineItIsIn()
    {
        var itself = TestGraphs.StartingPipeline(itself: true);

        PipelineDagBuilder.Build(itself.Fixture.Build(), itself.PipelineId).Problems
            .Should().ContainMatch($"*'{TestGraphs.FollowOnNode}' stands for 'BoundaryDemo', the pipeline it is in, so a run would start another of itself without end*");
    }

    [Fact]
    public void Build_ReadsANodesRetryPolicyWithTheOtherNumbersDefaulted_AndNoneWithoutAnAttemptsCount()
    {
        var withPolicy = TestGraphs.RetryPipeline(policy: [("attempts", 3), ("pauseMinutes", 2.5), ("pauseGrowth", 2), ("pauseSpread", 0.2), ("tryingMinutes", 90)]);
        var countOnly = TestGraphs.RetryPipeline(policy: [("attempts", 2)]);
        var without = TestGraphs.RetryPipeline();

        PipelineDagBuilder.Build(withPolicy.Fixture.Build(), withPolicy.PipelineId).Node(withPolicy.Echo.Id)!.Retries
            .Should().Be(new RetryPolicy(3, 2.5, 2, 0.2, 90));
        PipelineDagBuilder.Build(countOnly.Fixture.Build(), countOnly.PipelineId).Node(countOnly.Echo.Id)!.Retries
            .Should().Be(new RetryPolicy(2, 1, 1, 0, 24 * 60));
        PipelineDagBuilder.Build(without.Fixture.Build(), without.PipelineId).Node(without.Echo.Id)!.Retries.Should().BeNull();
    }

    [Fact]
    public void Build_ReadsHowManyItemsANodeHoldsAtOnce_AndNoLimitWithoutOne()
    {
        var limited = TestGraphs.RetryPipeline(policy: [(ModelNames.ItemsAtOnce, 2)]);
        var unlimited = TestGraphs.RetryPipeline();

        PipelineDagBuilder.Build(limited.Fixture.Build(), limited.PipelineId).Node(limited.Echo.Id)!.ItemsAtOnce.Should().Be(2);
        PipelineDagBuilder.Build(unlimited.Fixture.Build(), unlimited.PipelineId).Node(unlimited.Echo.Id)!.ItemsAtOnce.Should().BeNull();
    }

    [Fact]
    public void Build_RefusesANodeHoldingFewerThanOneItemAtOnce()
    {
        var none = TestGraphs.RetryPipeline(policy: [(ModelNames.ItemsAtOnce, 0)]);

        PipelineDagBuilder.Build(none.Fixture.Build(), none.PipelineId).Problems.Should().ContainMatch("*'Echo'*holds 0 items at once*");
    }

    private static PipelineDag RetryDemoWith(params (string Name, object Value)[] policy)
    {
        var drawing = TestGraphs.RetryPipeline(policy: policy);
        return PipelineDagBuilder.Build(drawing.Fixture.Build(), drawing.PipelineId);
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData("one")]
    [InlineData(1e12)]
    public void Build_RefusesANodeWhoseItemsAtOnceIsWrittenButIsNotAWholeNumber_NamingTheNodeAndTheValue(object written) =>
        RetryDemoWith((ModelNames.ItemsAtOnce, written)).Problems
            .Should().ContainMatch("Node 'Echo' holds '*' items at once, which is not a whole number of at least one.");

    [Theory]
    [InlineData(2.5)]
    [InlineData("twice")]
    public void Build_RefusesANodeWhoseAttemptsIsWrittenButIsNotAWholeNumber_NamingTheNodeAndTheValue(object written) =>
        RetryDemoWith((ModelNames.Attempts, written)).Problems
            .Should().ContainMatch("Node 'Echo' allows '*' attempts, which is not a whole number of at least one.");

    [Theory]
    [InlineData(ModelNames.PauseMinutes, "soon")]
    [InlineData(ModelNames.PauseGrowth, "double")]
    [InlineData(ModelNames.PauseSpread, "some")]
    [InlineData(ModelNames.TryingMinutes, "a day")]
    public void Build_RefusesANodeWhosePauseSettingIsWrittenButIsNotANumber_NamingTheNodeTheSettingAndTheValue(string setting, string written) =>
        RetryDemoWith((ModelNames.Attempts, 2), (setting, written)).Problems
            .Should().Contain($"Node 'Echo' sets {setting} to '{written}', which is not a number.");

    [Fact]
    public void Build_ReadsABlankItemsAtOnceAttemptsOrPauseSettingAsNoValue()
    {
        var blankItemsAtOnce = RetryDemoWith((ModelNames.ItemsAtOnce, ""));
        var blankAttempts = RetryDemoWith((ModelNames.Attempts, ""));
        var blankPause = RetryDemoWith((ModelNames.Attempts, 2), (ModelNames.PauseMinutes, ""), (ModelNames.PauseGrowth, " "),
            (ModelNames.PauseSpread, ""), (ModelNames.TryingMinutes, ""));

        blankItemsAtOnce.Problems.Should().BeEmpty();
        blankItemsAtOnce.Nodes.Single(node => node.Name == "Echo").ItemsAtOnce.Should().BeNull();
        blankAttempts.Problems.Should().BeEmpty();
        blankAttempts.Nodes.Single(node => node.Name == "Echo").Retries.Should().BeNull();
        blankPause.Problems.Should().BeEmpty();
        blankPause.Nodes.Single(node => node.Name == "Echo").Retries.Should().Be(new RetryPolicy(2, 1, 1, 0, 24 * 60));
    }

    private static PipelineDag DemoStatingRunsAtOnce(object stated)
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        fx.State(fx.Get("Demo"), ModelNames.RunsAtOnce, stated);
        return PipelineDagBuilder.Build(fx.Build(), pipelineId);
    }

    [Fact]
    public void Build_ReadsHowManyRunsAPipelineHoldsAtOnce_AndNoLimitWithoutOne()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();

        PipelineDagBuilder.Build(fx.Build(), pipelineId).RunsAtOnce.Should().BeNull();
        DemoStatingRunsAtOnce("").RunsAtOnce.Should().BeNull();
        DemoStatingRunsAtOnce(5).RunsAtOnce.Should().Be(5);
        DemoStatingRunsAtOnce("5").RunsAtOnce.Should().Be(5);
        DemoStatingRunsAtOnce(5).Problems.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(2.5)]
    [InlineData("a few")]
    [InlineData(1e12)]
    public void Build_RefusesAPipelineWhoseRunsAtOnceIsNotAWholeNumberOfAtLeastOne(object stated) =>
        DemoStatingRunsAtOnce(stated).Problems.Should().ContainMatch("'Demo' holds * runs at once; *whole number of at least one*");

    [Fact]
    public void A_retry_pause_grows_by_its_multiplier_each_attempt_and_its_spread_adds_up_to_that_fraction()
    {
        var policy = new RetryPolicy(Attempts: 4, PauseMinutes: 2, PauseGrowth: 3, PauseSpread: 0.5, TryingMinutes: 60);

        policy.PauseBefore(2, spreadDraw: 0).Should().Be(TimeSpan.FromMinutes(2));
        policy.PauseBefore(3, spreadDraw: 0).Should().Be(TimeSpan.FromMinutes(6));
        policy.PauseBefore(3, spreadDraw: 1).Should().Be(TimeSpan.FromMinutes(9));
    }

    [Theory]
    [InlineData(30.0, 1.0, 2.0, false)]
    [InlineData(300.0, 1.0, 5.0, true)]
    [InlineData(60.0, 10.0, 10.0, true)]
    [InlineData(300.0, 0.0, 5.0, true)]
    [InlineData(120.0, 6000.0, 12000.0, true)]
    public void A_wait_the_step_asks_for_is_taken_in_real_time_when_it_is_longer_than_the_pause(
        double askedSeconds, double clockRate, double expectedModelMinutes, bool countsInRealTime)
    {
        var policy = new RetryPolicy(Attempts: 3, PauseMinutes: 2, PauseGrowth: 1, PauseSpread: 0, TryingMinutes: 60);

        policy.PauseBefore(2, spreadDraw: 0, askedSeconds, clockRate, timeLeft: TimeSpan.FromHours(1))
            .Should().Be(new RetryPause(TimeSpan.FromMinutes(expectedModelMinutes), countsInRealTime));
    }

    [Fact]
    public void A_step_that_asks_for_no_wait_pauses_by_the_policy()
    {
        var policy = new RetryPolicy(Attempts: 3, PauseMinutes: 2, PauseGrowth: 3, PauseSpread: 0, TryingMinutes: 60);

        policy.PauseBefore(3, spreadDraw: 0, askedSeconds: null, clockRate: 10, timeLeft: TimeSpan.FromHours(1))
            .Should().Be(new RetryPause(TimeSpan.FromMinutes(6), CountsInRealTime: false));
    }

    [Theory]
    [InlineData(null, 1.0, 1.0)]
    [InlineData(3700.0, 6000.0, 60.0)]
    [InlineData(1e300, 6000.0, 60.0)]
    [InlineData(1e308, 6000.0, 60.0)]
    [InlineData(30.0, 1.0, -1.0)]
    public void A_pause_that_would_end_past_the_time_left_for_trying_is_none(double? askedSeconds, double clockRate, double minutesLeft)
    {
        var policy = new RetryPolicy(Attempts: 3, PauseMinutes: 2, PauseGrowth: 1, PauseSpread: 0, TryingMinutes: 60);

        policy.PauseBefore(2, spreadDraw: 0, askedSeconds, clockRate, TimeSpan.FromMinutes(minutesLeft)).Should().BeNull();
    }

    [Fact]
    public void A_pause_ending_exactly_as_the_time_for_trying_runs_out_is_taken()
    {
        var policy = new RetryPolicy(Attempts: 3, PauseMinutes: 2, PauseGrowth: 1, PauseSpread: 0, TryingMinutes: 60);

        policy.PauseBefore(2, spreadDraw: 0, askedSeconds: 300, clockRate: 1, timeLeft: TimeSpan.FromMinutes(5))
            .Should().Be(new RetryPause(TimeSpan.FromMinutes(5), CountsInRealTime: true));
    }

    [Theory]
    [InlineData(2, null, 1.0, 1.0)]
    [InlineData(4, null, 1.0, 4.0)]
    [InlineData(4, null, 60.0, 240.0)]
    [InlineData(4, null, 0.0, 4.0)]
    [InlineData(4, 3.0, 60.0, 240.0)]
    [InlineData(4, 7.0, 60.0, 420.0)]
    public void A_failure_rules_pause_is_in_real_seconds_and_gives_way_to_a_longer_wait_the_step_asks_for(
        int attemptNumber, double? askedSeconds, double clockRate, double expectedModelSeconds)
    {
        var rule = new FailureRule(Attempts: 6, PauseSeconds: 1, PauseGrowth: 2);

        rule.PauseBefore(attemptNumber, askedSeconds, clockRate, timeLeft: TimeSpan.FromMinutes(2))
            .Should().Be(new RetryPause(TimeSpan.FromSeconds(expectedModelSeconds), CountsInRealTime: true));
    }

    [Theory]
    [InlineData(null, 0.5)]
    [InlineData(30.0, 20.0)]
    public void A_failure_rules_pause_that_would_end_past_the_time_left_for_trying_is_none(double? askedSeconds, double secondsLeft)
    {
        var rule = new FailureRule(Attempts: 6, PauseSeconds: 1, PauseGrowth: 2);

        rule.PauseBefore(2, askedSeconds, clockRate: 60, TimeSpan.FromSeconds(secondsLeft)).Should().BeNull();
    }

    private static PipelineDag RetryDemoWithARule(Role kind, params (string Name, object Value)[] numbers)
    {
        var drawing = TestGraphs.RetryPipeline(policy: [(ModelNames.TryingMinutes, 2)]);
        drawing.Fixture.TriesAgain(drawing.Echo, kind, numbers);
        return PipelineDagBuilder.Build(drawing.Fixture.Build(), drawing.PipelineId);
    }

    [Fact]
    public void Build_ReadsANodesRuleForAKindOfFailure_WithOneAttemptForEveryOtherFailure()
    {
        var dag = RetryDemoWithARule(PipelineRoles.NotReached, (ModelNames.Attempts, 6), (ModelNames.PauseSeconds, 1), (ModelNames.PauseGrowth, 2));

        dag.Problems.Should().BeEmpty();
        var retries = dag.Nodes.Single(node => node.Name == "Echo").Retries!;
        (retries.Attempts, retries.TryingMinutes).Should().Be((1, 2));
        retries.ByKind.Should().BeEquivalentTo(new Dictionary<string, FailureRule> { [FailureKinds.NotReached] = new(6, 1, 2) });
    }

    [Fact]
    public void Build_ReadsARuleThatNamesOnlyItsAttempts_AsOneWithoutAPause()
    {
        RetryDemoWithARule(PipelineRoles.SomethingChanged, (ModelNames.Attempts, 5)).Nodes.Single(node => node.Name == "Echo").Retries!
            .ByKind[FailureKinds.SomethingChanged].Should().Be(new FailureRule(5, 0, 1));
    }

    [Theory]
    [InlineData(ModelNames.PauseSeconds, 1.0, "*names no number of attempts*")]
    [InlineData(ModelNames.Attempts, 0.0, "*allows 0 attempts*")]
    public void Build_RefusesAFailureRuleWithoutAWholeNumberOfAttempts(string name, double value, string reason) =>
        RetryDemoWithARule(PipelineRoles.NotReached, (name, value)).Problems.Should().ContainMatch(reason);

    [Theory]
    [InlineData(ModelNames.PauseSeconds, -1.0)]
    [InlineData(ModelNames.PauseGrowth, 0.5)]
    public void Build_RefusesAFailureRuleWithANumberOutOfRange(string name, double value) =>
        RetryDemoWithARule(PipelineRoles.NotReached, (ModelNames.Attempts, 2), (name, value)).Problems
            .Should().ContainMatch("*'Echo on notReached'*a number out of range*");

    [Fact]
    public void Build_RefusesTwoRulesForOneKindOfFailure_AndARuleForNoKindThisOrchestratorKnows()
    {
        var twice = TestGraphs.RetryPipeline();
        twice.Fixture.TriesAgain(twice.Echo, PipelineRoles.NotReached, (ModelNames.Attempts, 2));
        twice.Fixture.TriesAgain(twice.Echo, PipelineRoles.NotReached, (ModelNames.Attempts, 3));
        var unknown = TestGraphs.RetryPipeline();
        unknown.Fixture.TriesAgain(unknown.Echo, new Role("flooded", Guid.NewGuid()), (ModelNames.Attempts, 2));

        PipelineDagBuilder.Build(twice.Fixture.Build(), twice.PipelineId).Problems
            .Should().ContainMatch("*'Echo' has more than one rule for notReached*");
        PipelineDagBuilder.Build(unknown.Fixture.Build(), unknown.PipelineId).Problems
            .Should().ContainMatch("*'Echo on flooded' of node 'Echo' names no kind of failure*");
    }

    [Theory]
    [InlineData("attempts", 0, "allows 0 attempts")]
    [InlineData("pauseGrowth", 0.5, "a number out of range")]
    [InlineData("pauseMinutes", -1, "a number out of range")]
    [InlineData("tryingMinutes", 0, "a number out of range")]
    public void Build_RefusesARetryPolicyWithANumberOutOfRange(string name, double value, string reason)
    {
        var policy = name == "attempts"
            ? TestGraphs.RetryPipeline(policy: [("attempts", (int)value)])
            : TestGraphs.RetryPipeline(policy: [("attempts", 2), (name, value)]);

        PipelineDagBuilder.Build(policy.Fixture.Build(), policy.PipelineId).Problems.Should().ContainMatch($"*'Echo'*{reason}*");
    }

    [Fact]
    public void Build_ANodeAModelStillHandsOverAlong_IsReadWithoutAProblem()
    {
        var handsOverToItsOwn = TestGraphs.RetryPipeline(policy: [("attempts", 2)]);
        handsOverToItsOwn.Fixture.Rel(handsOverToItsOwn.Echo, handsOverToItsOwn.Fixture.Playing("handsOverTo", TestGraphs.RemovedHandOver),
            handsOverToItsOwn.Fixture.Get("RetryDemo"));

        var dag = PipelineDagBuilder.Build(handsOverToItsOwn.Fixture.Build(), handsOverToItsOwn.PipelineId);

        dag.Problems.Should().BeEmpty();
        DagValidator.Validate(dag).Should().BeEmpty();
    }

    [Fact]
    public void Build_RefusesAWaitingNodeWaitingThroughTwoPorts()
    {
        var twoPorts = TestGraphs.WaitingPipeline();
        twoPorts.Fixture.Rel(twoPorts.Review, twoPorts.AwaitsThrough, twoPorts.Fixture.Get("p.notice"));

        PipelineDagBuilder.Build(twoPorts.Fixture.Build(), twoPorts.PipelineId).Problems
            .Should().ContainMatch("*'Review' waits through two ports, so no one Thing could be waited for*");
    }

    [Fact]
    public void Build_RefusesAWaitThroughAPortThatIsNotAnInPortOfTheNode()
    {
        var outPort = TestGraphs.WaitingPipeline();
        outPort.Fixture.Unrelate(outPort.Review, outPort.AwaitsThrough, outPort.Submission);
        outPort.Fixture.Rel(outPort.Review, outPort.AwaitsThrough, outPort.Fixture.Get("p.notice"));
        var foreign = TestGraphs.WaitingPipeline();
        foreign.Fixture.Unrelate(foreign.Review, foreign.AwaitsThrough, foreign.Submission);
        foreign.Fixture.Rel(foreign.Review, foreign.AwaitsThrough, foreign.Fixture.Get("p.in"));

        PipelineDagBuilder.Build(outPort.Fixture.Build(), outPort.PipelineId).Problems
            .Should().ContainMatch("*'Review' waits through 'notice', which is not an in port of it*");
        PipelineDagBuilder.Build(foreign.Fixture.Build(), foreign.PipelineId).Problems
            .Should().ContainMatch("*'Review' waits through 'in', which is not an in port of it*");
    }

    [Fact]
    public void Build_RefusesANodeWaitingForTwoStates()
    {
        var waiting = TestGraphs.WaitingPipeline();
        waiting.Fixture.Rel(waiting.Review, waiting.ProvenBy, waiting.Fixture.Thing("withdrawn"));

        PipelineDagBuilder.Build(waiting.Fixture.Build(), waiting.PipelineId).Problems.Should().ContainMatch("*'Review' waits for two states*");
    }

    [Fact]
    public void Validate_ANodeWithAProblemInEachPartItReads_ListsEveryOneAndStillJudgesItsPorts()
    {
        var retry = TestGraphs.RetryPipeline(policy: [("attempts", 0)]);
        var fx = retry.Fixture;
        fx.Rel(retry.Echo, fx.Playing("offers", PipelineRoles.Choice), fx.Thing("At random"));
        fx.Rel(retry.Echo, fx.Playing("provenBy", PipelineRoles.CompletionRange), fx.Thing("decided"));
        RequiredPortNothingFills(fx, "EchoProto");

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), retry.PipelineId)).Should()
            .ContainMatch("*'Echo' chose 'At random'*")
            .And.ContainMatch("*'Echo' waits for 'decided' but names no in port*")
            .And.ContainMatch("*'Echo' allows 0 attempts*")
            .And.ContainMatch("*'Echo' needs its port 'context' filled*");
    }

    [Fact]
    public void Validate_ATellNodeStandingForASystemItCannotTell_IsListedAndItsPortsAreStillJudged()
    {
        var telling = TestGraphs.TellingPipeline(namesItsConnection: false);
        var fx = telling.Fixture;
        var unfilled = fx.Thing("Tell.context", ("direction", "in"), ("type", "string"), ("portName", "context"), ("required", "true"));
        fx.Rel(unfilled, fx.Get("is"), fx.Get("Port"));
        fx.Rel(fx.Get(TestGraphs.TellNode), fx.Vocabulary.HoldsPort, unfilled);

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), telling.PipelineId)).Should()
            .ContainMatch("*'Reporting office'*is told through no predicate that names a connection*")
            .And.ContainMatch($"*'{TestGraphs.TellNode}' needs its port 'context' filled*");
    }

    [Fact]
    public void Validate_RefusesAWaitingNodeWhoseAwaitedPortNothingFills_AndOneRunningOncePerItem()
    {
        var unfilled = TestGraphs.WaitingPipeline(wired: false);
        var perItem = TestGraphs.WaitingPipeline(collection: true);

        var unfilledResult = DagValidator.Validate(PipelineDagBuilder.Build(unfilled.Fixture.Build(), unfilled.PipelineId));
        var perItemResult = DagValidator.Validate(PipelineDagBuilder.Build(perItem.Fixture.Build(), perItem.PipelineId));

        unfilledResult.Should().ContainSingle(error =>
            error == "'Review' waits for the Thing reaching its port 'submission', but nothing fills that port.");
        perItemResult.Should().ContainSingle(error =>
            error == "'Review' waits, but runs once for each item of 'submission'; a node that waits runs once.");
    }

    [Fact]
    public void Validate_AWaitingPipelineWhoseAwaitedPortIsWired_IsValid()
    {
        var waiting = TestGraphs.WaitingPipeline();

        DagValidator.Validate(PipelineDagBuilder.Build(waiting.Fixture.Build(), waiting.PipelineId)).Should().BeEmpty();
    }

    [Fact]
    public void Build_NodeWithoutConnection_IsListedAndLeftOut()
    {
        var fx = new GraphFixture();
        var vocabulary = fx.DeclareVocabulary();
        var pipe = fx.Thing("P");
        fx.Rel(pipe, vocabulary.Is, vocabulary.Pipeline);
        fx.Publish(pipe);
        var node = fx.Thing("Lonely");
        fx.Rel(node, vocabulary.Is, vocabulary.PipelineNode);
        fx.Rel(pipe, vocabulary.HoldsBox, node); // node binds no connection

        var dag = PipelineDagBuilder.Build(fx.Build(), pipe.Id);

        dag.Problems.Should().ContainMatch("*binds no service connection*");
        dag.Nodes.Should().BeEmpty("a node the build cannot read is left out rather than run half-read");
    }

    [Fact]
    public void Validate_DemoPipeline_HasNothingToRefuse()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should().BeEmpty();
    }

    [Fact]
    public void Validate_RequiredInputsNothingFillsOnTwoNodes_NamesBoth()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        RequiredPortNothingFills(fx, "SourceProto");
        RequiredPortNothingFills(fx, "EchoProto");

        var errors = DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId));

        errors.Should().ContainMatch("*'Generate' needs its port 'context' filled*")
            .And.ContainMatch("*'Echo' needs its port 'context' filled*");
    }

    [Fact]
    public void Validate_ARequiredInputFilledByAWireAParameterOrAChoice_IsNotRefused()
    {
        var (wired, wiredId) = TestGraphs.DemoPipeline();
        var (bound, boundId) = TestGraphs.ParamBoundPipeline();
        var chosen = TestGraphs.ChoicePipeline();
        var lane = chosen.Fixture.Thing("p.lane", ("direction", "in"), ("type", "any"), ("portName", "lane"), ("required", "true"));
        chosen.Fixture.Rel(lane, chosen.Fixture.Get("is"), chosen.Fixture.Get("Port"));
        chosen.Fixture.Rel(chosen.Fixture.Get("ChooseProto"), chosen.Fixture.Vocabulary.HoldsPort, lane);
        var leftLane = chosen.Fixture.Thing("Left lane");
        chosen.Fixture.Rel(lane, chosen.Offers, leftLane);
        chosen.Fixture.Rel(chosen.Node, chosen.Offers, leftLane);

        DagValidator.Validate(PipelineDagBuilder.Build(wired.Build(), wiredId)).Should().BeEmpty();
        DagValidator.Validate(PipelineDagBuilder.Build(bound.Build(), boundId)).Should().BeEmpty();
        DagValidator.Validate(PipelineDagBuilder.Build(chosen.Fixture.Build(), chosen.PipelineId)).Should().BeEmpty();
    }

    [Fact]
    public void Validate_ANodesOwnPortOfTheSameName_IsJudgedInPlaceOfItsServicesRequiredOne()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        RequiredPortNothingFills(fx, "EchoProto");
        var own = fx.Thing("Echo.context", ("direction", "in"), ("type", "string"), ("portName", "context"));
        fx.Rel(own, fx.Get("is"), fx.Get("Port"));
        fx.Rel(fx.Get("Echo"), fx.Vocabulary.HoldsPort, own);

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should().BeEmpty();
    }

    [Fact]
    public void Validate_ANodesOwnCollectionPortOfTheSameNameAsItsServicesOne_IsOneCollectionInput()
    {
        var (fx, pipelineId) = TestGraphs.FanOutPipeline();
        var own = fx.Thing("Scorer.item", ("direction", "in"), ("type", "string"), ("portName", "item"), ("collection", "true"));
        fx.Rel(own, fx.Get("is"), fx.Get("Port"));
        fx.Rel(fx.Get("Scorer"), fx.Vocabulary.HoldsPort, own);

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should().BeEmpty();
    }

    [Fact]
    public void Validate_ANodeWithTwoCollectionInputs_IsRefusedNamingBoth()
    {
        var (fx, pipelineId) = TestGraphs.FanOutPipeline();
        var second = fx.Thing("p.batch", ("direction", "in"), ("type", "string"), ("portName", "batch"), ("collection", "true"));
        fx.Rel(second, fx.Get("is"), fx.Get("Port"));
        fx.Rel(fx.Get("ScoreProto"), fx.Vocabulary.HoldsPort, second);

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId))
            .Should().ContainMatch("*'Scorer' has 2 collection inputs ('item', 'batch')*");
    }

    [Fact]
    public void Validate_AProblemOnEachOfTwoNodes_ListsBoth()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        fx.Unrelate(fx.Get("genConn"), fx.Vocabulary.RunsOn, fx.Get("genSvc"));
        var addressless = fx.Thing("addressless");
        fx.Rel(addressless, fx.Get("is"), fx.Get("PlatformServiceConnection"));
        var broken = fx.Thing("Broken");
        fx.Rel(broken, fx.Get("is"), fx.Get("PipelineNode"));
        fx.Rel(broken, fx.Vocabulary.CallsThrough, addressless);
        fx.Rel(fx.Get("Demo"), fx.Vocabulary.HoldsBox, broken);

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId))
            .Should().ContainMatch("*'genConn' binds no service*")
            .And.ContainMatch("*'addressless' for node 'Broken' has no Subdomain*");
    }

    [Fact]
    public void UnfilledByParameters_ARequiredPortBoundToAParameterTheRunWasNotGiven_NamesTheParameter()
    {
        var (fx, pipelineId) = TestGraphs.ParamBoundPipeline();
        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        DagValidator.UnfilledByParameters(dag, JsonSerializer.SerializeToElement(new { farewell = "bye" }))
            .Should().ContainSingle().Which.Should().Contain("'Echo'").And.Contain("'message'").And.Contain("'greeting'");
        DagValidator.UnfilledByParameters(dag, default).Should().ContainSingle();
        DagValidator.UnfilledByParameters(dag, JsonSerializer.SerializeToElement(new { greeting = "hi" })).Should().BeEmpty();
    }

    [Fact]
    public void UnfilledByParameters_ARequiredPortAlsoWiredOrChosen_IsNotJudgedByTheParameter()
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();
        var echo = fx.Get("Echo");
        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);
        InPortOf(dag.Node(echo.Id)!, "message").Required.Should().BeTrue();
        PipelineDag BoundToAnAbsentParameter(IReadOnlyList<DagWire> wires, IReadOnlyDictionary<string, ChosenThing> choices) => new()
        {
            PipelineId = dag.PipelineId,
            Nodes = dag.Nodes.Select(node => node.NodeId != echo.Id ? node : new DagNode
            {
                NodeId = node.NodeId, Name = node.Name, Subdomain = node.Subdomain, Ports = node.Ports,
                ParameterBindings = new Dictionary<string, string> { ["message"] = "absent" },
                Choices = choices,
            }).ToList(),
            Wires = wires,
        };
        var unwired = dag.Wires.Where(wire => wire.To.Node.NodeId != echo.Id).ToList();
        var chosen = new Dictionary<string, ChosenThing> { ["message"] = new(Guid.NewGuid(), "Hello") };

        DagValidator.UnfilledByParameters(BoundToAnAbsentParameter(dag.Wires, new Dictionary<string, ChosenThing>()), default).Should().BeEmpty();
        DagValidator.UnfilledByParameters(BoundToAnAbsentParameter(unwired, chosen), default).Should().BeEmpty();
        DagValidator.UnfilledByParameters(BoundToAnAbsentParameter(unwired, new Dictionary<string, ChosenThing>()), default)
            .Should().ContainSingle("the same port with neither a wire nor a choice is judged by its parameter");
    }

    private static DagPort InPortOf(DagNode node, string portName) => node.Ports.Single(port => port.IsInput && port.IsNamed(portName));

    private static void RequiredPortNothingFills(GraphFixture fx, string prototypeName)
    {
        var port = fx.Thing($"{prototypeName}.context", ("direction", "in"), ("type", "string"), ("portName", "context"), ("required", "true"));
        fx.Rel(port, fx.Get("is"), fx.Get("Port"));
        fx.Rel(fx.Get(prototypeName), fx.Vocabulary.HoldsPort, port);
    }

    [Fact]
    public void Validate_Cycle_IsRejected()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipelineInACycle();
        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        DagValidator.Validate(dag).Should().Contain(e => e.Contains("cycle"));
    }

    [Fact]
    public void Validate_AWireFromAnOutPortWhoseServiceAlsoHasAnInPortOfTheSameName_IsValid()
    {
        var (fx, pipelineId) = TestGraphs.PassThroughPipeline();

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should().BeEmpty();
    }

    [Fact]
    public void Build_AWireIsFoundByThePortsItRelatesTo_SoRenamingBothPortsKeepsTheWire()
    {
        var (fx, pipelineId) = TestGraphs.PassThroughPipeline();
        fx.State(fx.Get("transform.text.out"), ModelNames.PortName, "shouted");
        fx.State(fx.Get("transform.text.in"), ModelNames.PortName, "words");

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        var intoReverse = dag.WiresInto(fx.Get("Reverse").Id).Single();
        (intoReverse.From.Port.PortName, intoReverse.To.Port.PortName).Should().Be(("shouted", "words"));
        DagValidator.Validate(dag).Should().BeEmpty();
    }

    [Fact]
    public void Build_AWireCarryingOnlyPortNames_IsRefusedForTakingItsValueFromNoPort()
    {
        var (fx, pipelineId) = TestGraphs.PassThroughPipeline();
        var reverse = fx.Get("Reverse");
        fx.WireBetween(fx.Get("Uppercase"), null, reverse, fx.Get("transform.text.in"), ("fromPort", "text"), ("toPort", "text"));

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should()
            .Contain("The wire from 'Uppercase' to 'Reverse' takes its value from no port: it relates to none along inputConnector.");
    }

    [Fact]
    public void Build_AWireTakingItsValueFromAnInPortOfItsNode_IsRefusedNamingThePort()
    {
        var (fx, pipelineId) = TestGraphs.PassThroughPipeline();
        fx.WireBetween(fx.Get("Uppercase"), fx.Get("transform.text.in"), fx.Get("Reverse"), fx.Get("transform.text.in"));

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should()
            .Contain("The wire from 'Uppercase' to 'Reverse' takes its value from 'transform.text.in', which is not an out port of 'Uppercase'.");
    }

    [Fact]
    public void Build_AWireDeliveringToAnOutPortOfItsTarget_IsRefusedNamingThePort()
    {
        var (fx, pipelineId) = TestGraphs.PassThroughPipeline();
        fx.WireBetween(fx.Get("Uppercase"), fx.Get("transform.text.out"), fx.Get("Reverse"), fx.Get("transform.text.out"));

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should()
            .Contain("The wire from 'Uppercase' to 'Reverse' delivers its value to 'transform.text.out', which is not an in port of 'Reverse'.");
    }

    [Fact]
    public void Build_AWireDeliveringToAPortOfAnotherNode_IsRefusedNamingThePort()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        var echo = fx.Get("Echo");
        fx.WireBetween(fx.Get("Generate"), fx.PortOf(fx.Get("Generate"), "echo", "out"), echo, fx.Get("s.out"));

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should()
            .Contain("The wire from 'Generate' to 'Echo' delivers its value to 's.out', which is not an in port of 'Echo'.");
    }

    [Fact]
    public void Build_AWireRelatedToNoInPort_IsRefused()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        fx.WireBetween(fx.Get("Generate"), fx.Get("s.out"), fx.Get("Echo"), null);

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should()
            .Contain("The wire from 'Generate' to 'Echo' delivers its value to no port: it relates to none along outputConnector.");
    }

    [Fact]
    public void Build_AWireRelatedToTwoOutPorts_IsRefused()
    {
        var (fx, pipelineId) = TestGraphs.ParallelWirePipeline();
        var generate = fx.Get("Generate");
        var wire = fx.WireBetween(generate, fx.PortOf(generate, "echo", "out"), fx.Get("Echo"), fx.PortOf(fx.Get("Echo"), "context", "in"));
        fx.Rel(wire, fx.Get("inputConnector"), fx.PortOf(generate, "trace", "out"));

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should()
            .Contain("The wire from 'Generate' to 'Echo' relates to 2 ports along inputConnector; a wire takes its value from one.");
    }

    [Fact]
    public void Build_AWireDrawnAsARelationshipBetweenTwoNodes_IsRefused()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        fx.Rel(fx.Get("Echo"), fx.Get("carries"), fx.Get("Generate"));

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should()
            .Contain("The wire from 'Echo' to 'Generate' is drawn as a relationship between the two nodes; a wire is a Thing the node it leaves has, related to the two ports it connects.");
    }

    [Fact]
    public void Build_AWireDrawnAsARelationshipAlongAPredicateTheReadDoesNotHold_IsRefused()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        fx.Rel(fx.Get("Echo"), new GraphThing { Id = Guid.NewGuid(), Name = "a predicate the read never brings" }, fx.Get("Generate"));

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should()
            .Contain("The wire from 'Echo' to 'Generate' is drawn as a relationship between the two nodes; a wire is a Thing the node it leaves has, related to the two ports it connects.");
    }

    [Fact]
    public void Build_ANodeJoinedToAnotherAlongAPredicateNamedHas_IsRefusedAsAWireDrawnAsARelationship()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        fx.Rel(fx.Get("Echo"), fx.Thing("has"), fx.Get("Generate"));

        DagValidator.Validate(PipelineDagBuilder.Build(fx.Build(), pipelineId)).Should()
            .Contain("The wire from 'Echo' to 'Generate' is drawn as a relationship between the two nodes; a wire is a Thing the node it leaves has, related to the two ports it connects.");
    }

    [Fact]
    public void Build_ANodeJoinedToThePipelineAlongAPredicateNamedHasThatNoRoleBinds_IsNotOneOfItsNodes()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        var stray = fx.Thing("Stray");
        fx.Rel(stray, fx.Vocabulary.Is, fx.Vocabulary.PipelineNode);
        fx.Rel(fx.Get("Demo"), fx.Thing("has"), stray);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        dag.Nodes.Select(node => node.Name).Should().Contain(["Generate", "Echo"]).And.NotContain("Stray");
    }

    [Fact]
    public void Build_AServicesCallParameters_AreMergedUnderTheBoxsOwnProperties()
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();
        fx.Hold(fx.Get("echSvc"), "callParameters", """{"step":"fetch","sliceDays":30}""");
        fx.Hold(fx.Get("Echo"), "attempts", 3);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        dag.Problems.Should().BeEmpty();
        dag.Node(fx.Get("Echo").Id)!.Params.ToDictionary(setting => setting.Key, setting => setting.Value.GetRawText())
            .Should().Equal(new Dictionary<string, string> { ["step"] = "\"fetch\"", ["sliceDays"] = "30", ["attempts"] = "3" });
    }

    [Fact]
    public void Build_ABoxSettingAKeyItsServicesCallParametersSet_IsRefusedNamingTheBoxTheKeyAndTheService()
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();
        fx.Hold(fx.Get("echSvc"), "callParameters", """{"step":"fetch"}""");
        fx.Hold(fx.Get("Echo"), "step", "historyChanged");

        PipelineDagBuilder.Build(fx.Build(), pipelineId).Problems.Should()
            .Contain("Node 'Echo' sets 'step', which its service 'echSvc' already sets in callParameters; a box cannot change what its service is called with.");
    }

    [Fact]
    public void Build_AServiceHoldingNoCallParameters_GivesTheBoxOnlyItsOwnProperties()
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();
        fx.Hold(fx.Get("Echo"), "attempts", 3);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        dag.Problems.Should().BeEmpty();
        dag.Node(fx.Get("Echo").Id)!.Params.Keys.Should().Equal("attempts");
    }

    [Fact]
    public void Build_AServiceHoldingCallParametersWithNoValue_GivesTheBoxOnlyItsOwnProperties()
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();
        fx.Hold(fx.Get("echSvc"), "callParameters", null!);
        fx.Hold(fx.Get("Echo"), "attempts", 3);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        dag.Problems.Should().BeEmpty();
        dag.Node(fx.Get("Echo").Id)!.Params.Keys.Should().Equal("attempts");
    }

    [Fact]
    public void Build_CallParametersHeldByTheKindAServiceIs_AreNotRead()
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();
        fx.Hold(fx.Get("EchoProto"), "callParameters", """{"step":"fetch"}""");

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        dag.Problems.Should().BeEmpty();
        dag.Node(fx.Get("Echo").Id)!.Params.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""["step","fetch"]""")]
    [InlineData("fetch")]
    [InlineData("""{"step":""")]
    public void Build_AServicesCallParametersThatAreNotAJsonObject_AreRefusedNamingTheService(string callParameters)
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();
        fx.Hold(fx.Get("echSvc"), "callParameters", callParameters);

        PipelineDagBuilder.Build(fx.Build(), pipelineId).Problems.Should()
            .Contain("Service 'echSvc' of node 'Echo' holds callParameters that are not a JSON object, so the box could not be called with them.");
    }

    [Fact]
    public void Build_AServicesCallParametersHeldAsANumber_AreRefusedNamingTheService()
    {
        var (fx, pipelineId) = TestGraphs.BoundaryPipeline();
        fx.Hold(fx.Get("echSvc"), "callParameters", 3);

        PipelineDagBuilder.Build(fx.Build(), pipelineId).Problems.Should()
            .Contain("Service 'echSvc' of node 'Echo' holds callParameters that are not a JSON object, so the box could not be called with them.");
    }
}
