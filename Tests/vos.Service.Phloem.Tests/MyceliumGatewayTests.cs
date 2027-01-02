using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Phloem.Services;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Tests.Shared;
using Xunit;
using vos.Service.Shared.Roles;

namespace vos.Service.Phloem.Tests;

// The gateway is Phloem's only path to the broker. The executor tests use a stand-in for it, so
// these cover the real one against a stubbed broker.
public class MyceliumGatewayTests
{
    private const string MyceliumUrl = "http://localhost:7243";
    private static readonly Guid NodeRunArchetypeId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid PipelineRunArchetypeId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid RunSubjectPredicateId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid PredicateId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid SentMessageArchetypeId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid ProducedPredicateId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid AttemptArchetypeId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid StoppedByPredicateId = Guid.Parse("12121212-1212-1212-1212-121212121212");
    private static readonly Guid StopRequestArchetypeId = Guid.Parse("13131313-1313-1313-1313-131313131313");
    private static readonly Guid RequestedByPredicateId = Guid.Parse("14141414-1414-1414-1414-141414141414");
    private static readonly Guid RunStoppingPredicateId = Guid.Parse("15151515-1515-1515-1515-151515151515");
    private static readonly Guid StartingRunPredicateId = Guid.Parse("20202020-2020-2020-2020-202020202020");
    private static readonly Guid RepeatedRunPredicateId = Guid.Parse("21212121-2121-2121-2121-212121212121");
    private static readonly Guid WatchesPredicateId = Guid.Parse("16161616-1616-1616-1616-161616161616");
    private static readonly Guid AwaitsPredicateId = Guid.Parse("19191919-1919-1919-1919-191919191919");
    private static readonly Guid OrchestratorId = Guid.Parse("17171717-1717-1717-1717-171717171717");
    private static readonly Guid HoldsRunPredicateId = Guid.Parse("18181818-1818-1818-1818-181818181818");
    private static readonly Guid HoldsNodeRunPredicateId = Guid.Parse("22222222-1111-2222-1111-222222222222");
    private static readonly Guid NodeRunOfPredicateId = Guid.Parse("26262626-2626-2626-2626-262626262626");
    private static readonly Guid HoldsAttemptPredicateId = Guid.Parse("23232323-2323-2323-2323-232323232323");
    private static readonly Guid OfFailureKindPredicateId = Guid.NewGuid();
    private static readonly Guid RefusedByARuleId = Guid.NewGuid();
    private static readonly Guid HoldsMessagePredicateId = Guid.Parse("24242424-2424-2424-2424-242424242424");
    private static readonly Guid RunOfPredicateId = Guid.Parse("25252525-2525-2525-2525-252525252525");

    private static (MyceliumGateway Gateway, MockHttpMessageHandler Handler) NewGateway(
        Func<HttpRequestMessage, HttpResponseMessage>? respond = null, TimeSpan? cadenceStreamRetry = null, TimeSpan? disposeWait = null,
        TimeProvider? clock = null, ServedModels? served = null, ILogger<MyceliumGateway>? logger = null)
    {
        var handler = new MockHttpMessageHandler(respond ?? new BrokerApplyingItsWriteRules().Respond);
        var gateway = new MyceliumGateway(
            new PerCallHttpClientFactory(handler),
            logger ?? NullLogger<MyceliumGateway>.Instance,
            MyceliumUrl,
            clock ?? new ModelClock(),
            new LaunchToken("svc-token"))
        {
            CadenceStreamRetry = cadenceStreamRetry ?? TimeSpan.FromSeconds(2),
            DisposeWait = disposeWait ?? TimeSpan.FromSeconds(5),
            Served = served ?? new ServedModels(new ModelTokens()),
        };
        return (gateway, handler);
    }

    // A broker holding a model that binds its run roles and answers every predicate name, so the calls
    // under test get past resolution; everything else succeeds. A Thing is answered PascalCase, which is the
    // naming policy the broker shares with the seed files and not the camelCase of the bodies sent to it.
    private static HttpResponseMessage RespondLikeAModelThatBindsItsRoles(HttpRequestMessage request)
    {
        var uri = request.RequestUri!;
        if (uri.AbsolutePath == "/api/things" && uri.Query.Contains("name="))
        {
            var name = Uri.UnescapeDataString(uri.Query.Split("name=")[1]);
            return Json(HttpStatusCode.OK,
                $$$"""{"Id":"{{{PredicateId}}}","Name":"{{{name}}}","IsArchetype":false,"Properties":{}}""");
        }

        if (uri.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post)
        {
            var selector = request.Content!.ReadAsStringAsync().Result;
            foreach (var (role, boundId) in BoundByTheModel)
                if (selector.Contains(role.Id.ToString()))
                    return BoundSnapshot(role, boundId);
            return Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""");
        }

        return new HttpResponseMessage(HttpStatusCode.OK);
    }

    private static readonly (Role Role, Guid BoundId)[] BoundByTheModel =
    [
        (PipelineRoles.PipelineRun, PipelineRunArchetypeId),
        (PipelineRoles.NodeRun, NodeRunArchetypeId),
        (PipelineRoles.RunSubject, RunSubjectPredicateId),
        (PipelineRoles.SentMessage, SentMessageArchetypeId),
        (PipelineRoles.ProducedThing, ProducedPredicateId),
        (PipelineRoles.Attempt, AttemptArchetypeId),
        (PipelineRoles.StoppedBy, StoppedByPredicateId),
        (PipelineRoles.StopRequest, StopRequestArchetypeId),
        (PipelineRoles.RequestedBy, RequestedByPredicateId),
        (PipelineRoles.RunStopping, RunStoppingPredicateId),
        (PipelineRoles.AwaitedThing, AwaitsPredicateId),
        (PipelineRoles.StateWatch, WatchesPredicateId),
        (PipelineRoles.Orchestrator, OrchestratorId),
        (PipelineRoles.StartingRun, StartingRunPredicateId),
        (PipelineRoles.RepeatedRun, RepeatedRunPredicateId),
        (PipelineRoles.HoldsRun, HoldsRunPredicateId),
        (PipelineRoles.HoldsNodeRun, HoldsNodeRunPredicateId),
        (PipelineRoles.HoldsAttempt, HoldsAttemptPredicateId),
        (PipelineRoles.HoldsMessage, HoldsMessagePredicateId),
        (PipelineRoles.RunOf, RunOfPredicateId),
        (PipelineRoles.NodeRunOf, NodeRunOfPredicateId),
        (PipelineRoles.OfFailureKind, OfFailureKindPredicateId),
        (PipelineRoles.RefusedByARule, RefusedByARuleId),
    ];

    private static async Task<JsonElement> TheOnlyRequestAfter(MockHttpMessageHandler handler, int requestsBefore)
    {
        var request = handler.Requests.Skip(requestsBefore).Should().ContainSingle().Subject;
        request.RequestUri!.AbsolutePath.Should().Be("/api/model/fragment");
        return await ReadJson(request);
    }

    private static List<HttpRequestMessage> WritesTo(MockHttpMessageHandler handler) =>
        handler.Requests.Where(request => request.Method != HttpMethod.Get && request.RequestUri!.AbsolutePath != "/api/snapshots").ToList();

    [Fact]
    public async Task WriteStopRequestAsync_WritesTheRequestWithItsReason_TheRunAndTheThing_InOneFragment()
    {
        var run = Guid.NewGuid();
        var thing = Guid.NewGuid();
        var (gateway, handler) = NewGateway(RespondLikeAModelThatBindsItsRoles);

        await gateway.WriteStopRequestAsync(run, thing, "the site is retired", CancellationToken.None);

        var fragment = await ReadJson(WritesTo(handler).Should().ContainSingle().Subject);
        var created = fragment.GetProperty("things").EnumerateArray().Single();
        var request = created.GetProperty("id").GetGuid();
        created.GetProperty("properties").GetProperty(ModelNames.Reason).GetProperty("value").GetString().Should().Be("the site is retired");
        Ends(fragment, "relationships").Should().BeEquivalentTo(
            [(request, PredicateId, StopRequestArchetypeId), (request, RequestedByPredicateId, run), (request, RunStoppingPredicateId, thing)]);
    }

    [Fact]
    public async Task RelateStoppedByAsync_WhenTheBrokerCannotFindAnEnd_FailsWithTheBrokersReason()
    {
        var request = Guid.NewGuid();
        var (gateway, _) = NewGateway(message => message.RequestUri!.AbsolutePath == "/api/relationships" && message.Method == HttpMethod.Post
            ? Json(HttpStatusCode.NotFound, $$"""{"error":"Target not found: {{request}}"}""")
            : RespondLikeAModelThatBindsItsRoles(message));

        var relating = () => gateway.RelateStoppedByAsync(Guid.NewGuid(), request, CancellationToken.None);

        var refused = await relating.Should().ThrowAsync<HttpRequestException>();
        refused.WithMessage($"*Target not found: {request}*");
        refused.Which.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RelateStoppedByAsync_RelatesTheRunToTheRequestAlongThePredicateTheRoleBinds()
    {
        var run = Guid.NewGuid();
        var request = Guid.NewGuid();
        var (gateway, handler) = NewGateway(RespondLikeAModelThatBindsItsRoles);

        await gateway.RelateStoppedByAsync(run, request, CancellationToken.None);

        var related = await ReadJson(RequestsTo(handler, "/api/relationships", HttpMethod.Post).Single());
        related.GetProperty("subjectId").GetGuid().Should().Be(run);
        related.GetProperty("predicateId").GetGuid().Should().Be(StoppedByPredicateId);
        related.GetProperty("targetId").GetGuid().Should().Be(request);
    }

    [Fact]
    public async Task RecordAttemptAsync_WritesTheAttemptAsAThingTheNodeRunHolds_AndMovesTheNodeRunsCountToItsNumber()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var noon = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);

        await gateway.RecordAttemptAsync(runId, nodeId, null, new AttemptRecord(2, noon, noon.AddSeconds(1), RunStatus.Failed, "the service was away"), CancellationToken.None);

        var created = await CreatedThings(handler);
        var nodeRunId = created[1].GetProperty("id").GetGuid();
        var attempt = created[2];
        var attemptId = attempt.GetProperty("id").GetGuid();
        var properties = attempt.GetProperty("properties");
        properties.GetProperty(ModelNames.Number).GetProperty("value").GetString().Should().Be("2");
        properties.GetProperty(ModelNames.StartedUtc).GetProperty("value").GetString().Should().Be(noon.ToString("o"));
        properties.GetProperty(ModelNames.FinishedUtc).GetProperty("value").GetString().Should().Be(noon.AddSeconds(1).ToString("o"));
        properties.GetProperty(ModelNames.Status).GetProperty("value").GetString().Should().Be(RunStatus.Failed);
        properties.GetProperty(ModelNames.Error).GetProperty("value").GetString().Should().Be("the service was away");
        var edges = await CreatedRelationships(handler);
        edges.Should().Contain(edge => edge.Subject == attemptId && edge.Target == AttemptArchetypeId);
        edges.Should().Contain(edge => edge.Subject == nodeRunId && edge.Target == attemptId);
        (await PropertiesWrittenSinceCreation(handler, nodeRunId)).Should().Contain((ModelNames.Attempts, "2"));
    }

    [Fact]
    public async Task RecordAttemptAsync_WritesTheAttemptItsKindTheNodeRunHoldingItAndTheCountInOneFragment()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var noon = new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        var nodeRunId = (await CreatedThings(handler))[1].GetProperty("id").GetGuid();
        var writesBefore = WritesTo(handler).Count;

        await gateway.RecordAttemptAsync(runId, nodeId, null, new AttemptRecord(1, noon, noon.AddSeconds(1), RunStatus.Failed, null), CancellationToken.None);

        var fragment = await ReadJson(WritesTo(handler).Skip(writesBefore).Should().ContainSingle().Subject);
        var things = fragment.GetProperty("things").EnumerateArray().ToDictionary(thing => thing.GetProperty("id").GetGuid(), thing => thing.GetProperty("properties"));
        things[nodeRunId].EnumerateObject().Select(property => (property.Name, property.Value.GetProperty("value").GetString()))
            .Should().Equal((ModelNames.Attempts, "1"));
        var attemptId = things.Keys.Single(id => id != nodeRunId);
        Ends(fragment, "relationships").Should().Equal((attemptId, PredicateId, AttemptArchetypeId), (nodeRunId, HoldsAttemptPredicateId, attemptId));
    }

    [Fact]
    public async Task RecordCalculatingAgainAsync_WritesTheSavesAttemptAndEveryStepAndItemTakenBackInOneFragment()
    {
        var (runId, save, level, draw) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var noon = new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, level, "Level", RunStatus.Succeeded, null, CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, draw, "Draw", RunStatus.Succeeded, null, CancellationToken.None);
        foreach (var index in new[] { 0, 1 }) await gateway.SetNodeRunStatusAsync(runId, draw, "Draw", RunStatus.Succeeded, null, CancellationToken.None, index, 2);
        await gateway.SetNodeRunStatusAsync(runId, save, "Save", RunStatus.Running, null, CancellationToken.None);
        var nodeRuns = (await CreatedThings(handler)).Skip(1).Select(thing => thing.GetProperty("id").GetGuid()).ToList();
        var writesBefore = WritesTo(handler).Count;

        await gateway.RecordCalculatingAgainAsync(runId, save, new AttemptRecord(1, noon, noon.AddSeconds(1), RunStatus.Failed, "a level changed", FailureKinds.RefusedByARule),
            [new StepTakenBack(level, "Level", []), new StepTakenBack(draw, "Draw", [0, 1])], CancellationToken.None);

        var fragment = await ReadJson(WritesTo(handler).Skip(writesBefore).Should().ContainSingle().Subject);
        var things = fragment.GetProperty("things").EnumerateArray().ToDictionary(thing => thing.GetProperty("id").GetGuid(), thing => thing.GetProperty("properties"));
        var attemptId = things.Keys.Should().ContainSingle(id => !nodeRuns.Contains(id)).Subject;
        things[attemptId].GetProperty(ModelNames.Error).GetProperty("value").GetString().Should().Be("a level changed");
        nodeRuns.Should().HaveCount(5).And.OnlyContain(id => things[id].GetProperty(ModelNames.Status).GetProperty("value").GetString() == RunStatus.Trying);
        things[nodeRuns[^1]].GetProperty(ModelNames.Attempts).GetProperty("value").GetString().Should().Be("1");
        Ends(fragment, "relationships").Should().Contain((nodeRuns[^1], HoldsAttemptPredicateId, attemptId)).And.HaveCount(3);
    }

    [Fact]
    public async Task RecordCalculatingAgainAsync_ThrowsWhenTheModelRefusesTheWrite()
    {
        var (gateway, _) = NewGateway(message => message.RequestUri!.AbsolutePath == "/api/model/fragment"
            ? Json(HttpStatusCode.BadRequest, """{"error":"no such kind"}""")
            : RespondLikeAModelThatBindsItsRoles(message));
        var noon = new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

        var recording = () => gateway.RecordCalculatingAgainAsync(Guid.NewGuid(), Guid.NewGuid(), new AttemptRecord(1, noon, noon.AddSeconds(1), RunStatus.Failed, null),
            [new StepTakenBack(Guid.NewGuid(), "Level", [])], CancellationToken.None);

        await recording.Should().ThrowAsync<RefusedByTheModelException>();
    }

    [Fact]
    public async Task An_item_that_runs_again_is_recorded_with_the_number_of_items_it_is_one_of_then()
    {
        var (runId, nodeId) = (Guid.NewGuid(), Guid.NewGuid());
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Draw", RunStatus.Running, null, CancellationToken.None, index: 0, total: 3);

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Draw", RunStatus.Running, null, CancellationToken.None, index: 0, total: 2);

        var itemRun = (await CreatedThings(handler))[1].GetProperty("id").GetGuid();
        (await PropertiesWrittenSinceCreation(handler, itemRun)).Should().Contain((ModelNames.Total, "2"));
    }

    [Fact]
    public async Task RecordAttemptAsync_RelatesAnAttemptThatFailedAsAKind_ToTheThingPlayingThatKind()
    {
        var (runId, nodeId) = (Guid.NewGuid(), Guid.NewGuid());
        var noon = new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);

        await gateway.RecordAttemptAsync(runId, nodeId, null,
            new AttemptRecord(1, noon, noon.AddSeconds(1), RunStatus.Failed, "a rule forbids it", FailureKinds.RefusedByARule), CancellationToken.None);

        var fragment = await ReadJson(WritesTo(handler).Last());
        Ends(fragment, "relationships").Select(edge => (edge.Item2, edge.Item3)).Should().Contain((OfFailureKindPredicateId, RefusedByARuleId));
    }

    [Fact]
    public async Task ReadRunRecordAsync_ReadsTheKindEachAttemptFailedAs()
    {
        var model = new GraphFixture();
        var holdsNodeRun = model.Playing("keepsNodeRun", PipelineRoles.HoldsNodeRun);
        var holdsAttempt = model.Playing("keepsAttempt", PipelineRoles.HoldsAttempt);
        var nodeRunOf = model.Playing("recordsStep", PipelineRoles.NodeRunOf);
        model.Playing("recordsPipeline", PipelineRoles.RunOf);
        var ofFailureKind = model.Playing("onKind", PipelineRoles.OfFailureKind);
        var notReached = model.Playing("The far side is silent", PipelineRoles.NotReached);
        var (run, node) = (model.Thing("PipelineRun", (ModelNames.Status, RunStatus.Running)), model.Thing("Save"));
        var nodeRun = model.Thing("NodeRun Save", (ModelNames.Status, RunStatus.Trying), (ModelNames.Attempts, "2"));
        GraphThing Attempt(int number) => model.Thing($"Attempt {number}", (ModelNames.Number, $"{number}"),
            (ModelNames.StartedUtc, "2026-10-30T12:00:00Z"), (ModelNames.FinishedUtc, "2026-10-30T12:00:01Z"), (ModelNames.Status, RunStatus.Failed));
        var (first, second) = (Attempt(1), Attempt(2));
        model.Rel(run, holdsNodeRun, nodeRun);
        model.Rel(nodeRun, nodeRunOf, node);
        model.Rel(nodeRun, holdsAttempt, first);
        model.Rel(nodeRun, holdsAttempt, second);
        model.Rel(second, ofFailureKind, notReached);
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, model.AsSnapshot()));

        var record = await gateway.ReadRunRecordAsync(run.Id, CancellationToken.None);

        record!.Nodes[node.Id].AttemptsMade.Select(attempt => attempt.Kind).Should().Equal(null, FailureKinds.NotReached);
        record.Nodes[node.Id].TimesAsked.Should().Be(2);
    }

    [Fact]
    public async Task SetNodeRunStatusAsync_WritesHowOftenAStepWasAsked_WithItsFirstRecordAndWithEachLaterOne()
    {
        var (runId, nodeId) = (Guid.NewGuid(), Guid.NewGuid());
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Level", RunStatus.Running, null, CancellationToken.None, timesAsked: 1);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Level", RunStatus.Running, null, CancellationToken.None, timesAsked: 2);

        var nodeRun = (await CreatedThings(handler))[1];
        nodeRun.GetProperty("properties").GetProperty(ModelNames.Attempts).GetProperty("value").GetString().Should().Be("1");
        (await PropertiesWrittenSinceCreation(handler, nodeRun.GetProperty("id").GetGuid())).Should().Contain((ModelNames.Attempts, "2"));
    }

    private static readonly Guid BindsPredicateId = Guid.Parse("77777777-7777-7777-7777-777777777777");

    private static (object[] Things, object[] Relationships) RunRecordRoles(Guid holdsNodeRun, Guid holdsAttempt, Guid runOf)
    {
        (Role Role, Guid Predicate)[] bound =
            [(PipelineRoles.HoldsNodeRun, holdsNodeRun), (PipelineRoles.HoldsAttempt, holdsAttempt), (PipelineRoles.RunOf, runOf),
             (PipelineRoles.NodeRunOf, NodeRunOfPredicateId)];
        return (
            bound.Select(binding => (object)new { id = binding.Role.Id, name = $"{binding.Role.Word} role", properties = new { } })
                .Append(new { id = NodeRunOfPredicateId, name = "recordsStep", properties = new { } })
                .Append(new { id = BindsPredicateId, name = ModelNames.Binds, properties = new { } }).ToArray(),
            bound.Select(binding => (object)new
                {
                    id = Guid.NewGuid(), subjectId = binding.Role.Id, predicateId = BindsPredicateId, targetId = binding.Predicate, properties = new { },
                })
                .ToArray());
    }

    private static string JsonItems(IEnumerable<object> items) => string.Join(",", items.Select(item => JsonSerializer.Serialize(item)));

    private static HttpResponseMessage BoundSnapshot(Role role, Guid boundId) =>
        Json(HttpStatusCode.OK, JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new[]
                {
                    new { id = role.Id, name = $"{role.Word} role" },
                    new { id = BindsPredicateId, name = ModelNames.Binds },
                    new { id = boundId, name = "whatever this model calls it" },
                },
                relationships = new[]
                {
                    new { id = Guid.NewGuid(), subjectId = role.Id, predicateId = BindsPredicateId, targetId = boundId },
                },
            },
        }));

    // The stand-in above answers a write with 200 whatever its body. Two rules the real broker applies are
    // applied here as well, because a stand-in that accepts anything would let the writer's shape stop
    // matching the route's and leave every run unrecorded: a property is written as a typed envelope,
    // and a property is set only on a Thing that already carries it.
    private sealed class BrokerApplyingItsWriteRules
    {
        private readonly Dictionary<Guid, HashSet<string>> _propertiesByThing = new();

        public HttpResponseMessage Respond(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;

            if (path == "/api/model/fragment" && request.Method == HttpMethod.Post)
                return ReadJson(request).Result.GetProperty("things").EnumerateArray()
                    .Select(Create)
                    .FirstOrDefault(answer => !answer.IsSuccessStatusCode) ?? new HttpResponseMessage(HttpStatusCode.OK);

            if (path.EndsWith("/properties", StringComparison.Ordinal) && request.Method == HttpMethod.Put)
                return SetProperty(request, path);

            return RespondLikeAModelThatBindsItsRoles(request);
        }

        private HttpResponseMessage Create(JsonElement body)
        {
            var carried = new HashSet<string>(StringComparer.Ordinal);

            if (body.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in properties.EnumerateObject())
                {
                    if (property.Value.ValueKind != JsonValueKind.Object
                        || !property.Value.TryGetProperty("typeInfo", out _))
                        return new HttpResponseMessage(HttpStatusCode.BadRequest);
                    carried.Add(property.Name);
                }
            }

            var id = body.GetProperty("id").GetGuid();
            if (_propertiesByThing.TryGetValue(id, out var already)) already.UnionWith(carried);
            else _propertiesByThing[id] = carried;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        private HttpResponseMessage SetProperty(HttpRequestMessage request, string path)
        {
            var thingId = Guid.Parse(path.Split('/')[3]);
            var name = ReadJson(request).Result.GetProperty("name").GetString()!;

            return _propertiesByThing.TryGetValue(thingId, out var carried) && carried.Contains(name)
                ? new HttpResponseMessage(HttpStatusCode.OK)
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

    private static IReadOnlyList<HttpRequestMessage> RequestsTo(
        MockHttpMessageHandler handler, string path, HttpMethod? method = null) =>
        handler.Requests
            .Where(request => request.RequestUri!.AbsolutePath == path
                && (method is null || request.Method == method))
            .ToList();

    // A later fragment naming the same Thing changes it, so only a Thing's first fragment creates it.
    private static async Task<IReadOnlyList<JsonElement>> CreatedThings(MockHttpMessageHandler handler)
    {
        var created = new List<JsonElement>();
        var seen = new HashSet<Guid>();
        foreach (var request in RequestsTo(handler, "/api/model/fragment", HttpMethod.Post))
        {
            var named = (await ReadJson(request)).GetProperty("things").EnumerateArray();
            created.AddRange(named.Where(thing => seen.Add(thing.GetProperty("id").GetGuid())));
        }
        return created;
    }

    private static async Task<IReadOnlyList<(Guid Subject, Guid Predicate, Guid Target)>> CreatedRelationships(MockHttpMessageHandler handler)
    {
        var created = new List<(Guid, Guid, Guid)>();
        foreach (var request in handler.Requests.Where(request => request.Method == HttpMethod.Post))
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/relationships")
            {
                var edge = await ReadJson(request);
                created.Add((edge.GetProperty("subjectId").GetGuid(), edge.GetProperty("predicateId").GetGuid(), edge.GetProperty("targetId").GetGuid()));
            }
            if (path == "/api/model/fragment")
                created.AddRange((await ReadJson(request)).GetProperty("relationships").EnumerateArray().Select(edge =>
                    (edge.GetProperty("subject").GetGuid(), edge.GetProperty("predicate").GetGuid(), edge.GetProperty("target").GetGuid())));
        }
        return created;
    }

    [Fact]
    public async Task RegisterUntilSettledAsync_DeclaresPhloemToTheBroker()
    {
        var (gateway, handler) = NewGateway();

        var registered = await gateway.RegisterUntilSettledAsync(port: 7300, CancellationToken.None);

        registered.Should().BeTrue();
        var body = await ReadJson(RequestsTo(handler, "/api/mycelium/register").Single());
        body.GetProperty("serviceName").GetString().Should().Be("Phloem");
    }

    [Fact]
    public async Task LoadPipelineSubgraphAsync_AsksForTheWholePipelineClosureInOneSnapshot()
    {
        var pipelineId = Guid.NewGuid();
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.OK));

        await gateway.LoadPipelineSubgraphAsync(pipelineId, CancellationToken.None);

        var selector = await ReadJson(RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Single());
        selector.GetProperty("includeRelationships").GetBoolean().Should().BeTrue();
        selector.GetProperty("includeIsAncestors").GetBoolean().Should().BeTrue();
        var onlyRule = selector.GetProperty("relationships").EnumerateArray().Should().ContainSingle().Which;
        onlyRule.GetProperty("direction").GetString().Should().Be("outgoing");
        onlyRule.TryGetProperty("predicate", out _).Should().BeFalse("a rule naming no predicate takes every predicate");
        onlyRule.TryGetProperty("predicateRole", out _).Should().BeFalse();
        // The only names on the selector are the built-in predicates: an archetype name asked for here
        // would stop finding anything the moment a model renamed one.
        selector.GetProperty("names").EnumerateArray().Select(name => name.GetString())
            .Should().BeEquivalentTo(["is", "binds"]);
        selector.TryGetProperty("types", out _).Should().BeFalse();

        selector.TryGetProperty("boundTypes", out _).Should().BeFalse("every port and wire in the model is not this pipeline's");

        // The pipeline, and the Thing for every role, so one missing from the snapshot means the model binds it
        // to nothing rather than that this pipeline has no node playing it, beside the roles a tell or follow-on
        // node is read through.
        selector.GetProperty("ids").EnumerateArray().Select(id => id.GetGuid())
            .Should().BeEquivalentTo(PipelineRoles.DagRoles.Select(role => role.Id).Append(pipelineId).Concat(
                [PipelineRoles.ExternalSystem.Id, PipelineRoles.StandsFor.Id, PipelineRoles.ToldThrough.Id, PipelineRoles.Choice.Id,
                 PipelineRoles.CompletionRange.Id, PipelineRoles.AwaitsThrough.Id, PipelineRoles.PipelineTell.Id, PipelineRoles.PipelineFollowOn.Id,
                 PipelineRoles.PipelineStop.Id, PipelineRoles.RequestedBy.Id, PipelineRoles.PipelineWait.Id, PipelineRoles.ReachedAlong.Id, PipelineRoles.PipelineRelate.Id,
                 PipelineRoles.NotifiedConnection.Id, PipelineRoles.HoldsFailureRule.Id, PipelineRoles.OfFailureKind.Id,
                 .. PipelineRoles.KindsOfFailure.Select(role => role.Id)]));

        var rules = selector.GetProperty("traverse").EnumerateArray().ToList();
        rules.Select(rule => rule.TryGetProperty("predicateRole", out var role) ? role.GetString() : rule.GetProperty("predicate").GetString())
            .Should().Equal(PipelineRoles.HoldsBox.Id.ToString(), PipelineRoles.CallsThrough.Id.ToString(), PipelineRoles.RunsOn.Id.ToString(),
                PipelineRoles.HoldsWire.Id.ToString(), PipelineRoles.HoldsPath.Id.ToString(), PipelineRoles.HoldsFailureRule.Id.ToString(),
                PlatformPredicates.Is, PipelineRoles.HoldsPort.Id.ToString(), ModelNames.Binds,
                PipelineRoles.InputConnector.Id.ToString(), PipelineRoles.OutputConnector.Id.ToString(), PipelineRoles.StandsFor.Id.ToString(),
                PipelineRoles.ToldThrough.Id.ToString(), PipelineRoles.NotifiedConnection.Id.ToString(),
                PipelineRoles.Choice.Id.ToString(), PipelineRoles.CompletionRange.Id.ToString(),
                PipelineRoles.ComparesWith.Id.ToString(), PipelineRoles.ReachedAlong.Id.ToString(), PipelineRoles.RunsOn.Id.ToString());
        rules.Should().OnlyContain(rule => rule.GetProperty("depth").GetInt32() == 1);
        rules.Should().OnlyContain(rule => rule.GetProperty("direction").GetString() == "outgoing");
    }

    [Fact]
    public async Task LoadPipelineSubgraphAsync_ReturnsTheParsedGraph()
    {
        var pipelineId = Guid.NewGuid();
        var archetypeId = Guid.NewGuid();
        var isPredicateId = Guid.NewGuid();
        var snapshot = $$"""
        {
          "snapshot": {
            "things": [
              { "id": "{{pipelineId}}", "name": "Demo", "properties": {} },
              { "id": "{{archetypeId}}", "name": "Pipeline", "properties": {} },
              { "id": "{{isPredicateId}}", "name": "is", "properties": {} }
            ],
            "relationships": [
              { "id": "{{Guid.NewGuid()}}", "subjectId": "{{pipelineId}}",
                "predicateId": "{{isPredicateId}}", "targetId": "{{archetypeId}}", "properties": {} }
            ]
          }
        }
        """;
        var (gateway, _) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, snapshot)
                : new HttpResponseMessage(HttpStatusCode.OK));

        var graph = await gateway.LoadPipelineSubgraphAsync(pipelineId, CancellationToken.None);

        graph.Things.Should().HaveCount(3);
        graph.Thing(pipelineId)!.Name.Should().Be("Demo");
    }

    // Every subscription the broker holds is checked on every write, so a read that opens one costs every writer.
    [Fact]
    public async Task LoadPipelineSubgraphAsync_ReadsWithOneCallAndOpensNoSubscription()
    {
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post
                ? Json(HttpStatusCode.OK, JsonSerializer.Serialize(new
                {
                    watermark = 7,
                    snapshot = new { things = Array.Empty<object>(), relationships = Array.Empty<object>() },
                }))
                : new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await gateway.LoadPipelineSubgraphAsync(Guid.NewGuid(), CancellationToken.None);

        handler.Requests.Select(request => $"{request.Method} {request.RequestUri!.AbsolutePath}")
            .Should().Equal("POST /api/snapshots");
    }

    [Fact]
    public async Task NodeRunAsync_ANodeRunARunHolds_NamesTheRunAndTheNode()
    {
        var nodeRunArchetype = Guid.NewGuid();
        var run = Guid.NewGuid();
        var node = Guid.NewGuid();
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, ThingOfType(nodeRunArchetype, nodeRunArchetype, heldBy: run, nodeId: node)));

        (await gateway.NodeRunAsync(Target, CancellationToken.None)).Should().Be(new HeldNodeRun(run, node));
    }

    [Fact]
    public async Task NodeRunAsync_ANodeRunWhoseNodeIsDeleted_NamesTheRunAndNoNode()
    {
        var nodeRunArchetype = Guid.NewGuid();
        var run = Guid.NewGuid();
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, ThingOfType(nodeRunArchetype, nodeRunArchetype, heldBy: run, nodeId: null)));

        (await gateway.NodeRunAsync(Target, CancellationToken.None)).Should().Be(new HeldNodeRun(run, null));
    }

    [Fact]
    public async Task NodeRunAsync_AThingOfAnotherType_IsNoNodeRun()
    {
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, ThingOfType(Guid.NewGuid(), Guid.NewGuid(), heldBy: Guid.NewGuid(), nodeId: Guid.NewGuid())));

        (await gateway.NodeRunAsync(Target, CancellationToken.None)).Should().BeNull();
    }

    private static readonly Guid Target = Guid.NewGuid();

    private static string ThingOfType(Guid type, Guid boundByTheNodeRunRole, Guid heldBy, Guid? nodeId)
    {
        var isPredicate = Guid.NewGuid();
        var binds = Guid.NewGuid();
        var keepsNodeRun = Guid.NewGuid();
        return JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new object[]
                {
                    new { id = Target, name = "NodeRun Review", properties = new Dictionary<string, object>() },
                    new { id = PipelineRoles.NodeRunOf.Id, name = "nodeRunOf role", properties = new Dictionary<string, object>() },
                    new { id = NodeRunOfPredicateId, name = "recordsStep", properties = new Dictionary<string, object>() },
                    new { id = type, name = "A type", properties = new Dictionary<string, object>() },
                    new { id = boundByTheNodeRunRole, name = "NodeRun", properties = new Dictionary<string, object>() },
                    new { id = PipelineRoles.NodeRun.Id, name = "nodeRun role", properties = new Dictionary<string, object>() },
                    new { id = isPredicate, name = "is", properties = new Dictionary<string, object>() },
                    new { id = binds, name = "binds", properties = new Dictionary<string, object>() },
                    new { id = PipelineRoles.HoldsNodeRun.Id, name = "holdsNodeRun role", properties = new Dictionary<string, object>() },
                    new { id = keepsNodeRun, name = "keepsNodeRun", properties = new Dictionary<string, object>() },
                    new { id = heldBy, name = "PipelineRun", properties = new Dictionary<string, object>() },
                },
                relationships = new[]
                {
                    new { id = Guid.NewGuid(), subjectId = PipelineRoles.NodeRun.Id, predicateId = binds, targetId = boundByTheNodeRunRole },
                    new { id = Guid.NewGuid(), subjectId = PipelineRoles.HoldsNodeRun.Id, predicateId = binds, targetId = keepsNodeRun },
                    new { id = Guid.NewGuid(), subjectId = PipelineRoles.NodeRunOf.Id, predicateId = binds, targetId = NodeRunOfPredicateId },
                    new { id = Guid.NewGuid(), subjectId = Target, predicateId = isPredicate, targetId = type },
                    new { id = Guid.NewGuid(), subjectId = heldBy, predicateId = keepsNodeRun, targetId = Target },
                }.Concat(nodeId is { } node
                    ? [new { id = Guid.NewGuid(), subjectId = Target, predicateId = NodeRunOfPredicateId, targetId = node }]
                    : []),
            },
        });
    }

    [Fact]
    public async Task LoadPipelineSubgraphAsync_WhenTheBrokerRefuses_SurfacesTheFailure()
    {
        var (gateway, _) = NewGateway(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var loading = () => gateway.LoadPipelineSubgraphAsync(Guid.NewGuid(), CancellationToken.None);

        await loading.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task CreateRunAsync_RecordsTheRunAsStartedAndTiesItToItsPipeline()
    {
        var runId = Guid.NewGuid();
        var pipelineId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(runId, pipelineId, CancellationToken.None);

        var created = (await CreatedThings(handler)).Single();
        created.GetProperty("id").GetString().Should().Be(runId.ToString());
        created.GetProperty("properties").GetProperty("status").GetProperty("value").GetString()
            .Should().Be(RunStatus.Running);
        created.GetProperty("properties").TryGetProperty("pipelineId", out _).Should().BeFalse("the relationship to the pipeline names it");

        RequestsTo(handler, "/api/model/fragment", HttpMethod.Post).Should().ContainSingle("the run and its relationships are taken or refused together");
        RequestsTo(handler, "/api/things", HttpMethod.Post).Should().BeEmpty();
        RequestsTo(handler, "/api/relationships", HttpMethod.Post).Should().BeEmpty();
        (await CreatedRelationships(handler)).Should().BeEquivalentTo(new[]
        {
            (runId, PredicateId, PipelineRunArchetypeId),
            (runId, RunOfPredicateId, pipelineId),
            (OrchestratorId, HoldsRunPredicateId, runId),
        });
    }

    [Fact]
    public async Task CreateRunAsync_HoldsTheRunUnderTheOrchestratorInTheSameFragment()
    {
        var runId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);

        var fragment = await ReadJson(RequestsTo(handler, "/api/model/fragment", HttpMethod.Post).Single());
        fragment.GetProperty("relationships").EnumerateArray()
            .Select(edge => (edge.GetProperty("subject").GetGuid(), edge.GetProperty("target").GetGuid()))
            .Should().Contain((OrchestratorId, runId));
        RequestsTo(handler, "/api/relationships", HttpMethod.Post).Should().BeEmpty();
    }

    [Fact]
    public async Task CreateRunAsync_WhenTheModelBindsNoOrchestrator_RecordsTheRunUnheld()
    {
        var broker = new BrokerApplyingItsWriteRules();
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post
            && request.Content!.ReadAsStringAsync().Result.Contains(PipelineRoles.Orchestrator.Id.ToString())
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : broker.Respond(request));

        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        (await CreatedRelationships(handler)).Should().HaveCount(2);
    }

    [Fact]
    public async Task CreateRunAsync_WhenTheModelBindsNothingToHoldRunsAlong_RecordsTheRunUnheld()
    {
        var runId = Guid.NewGuid();
        var broker = new BrokerApplyingItsWriteRules();
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post
            && request.Content!.ReadAsStringAsync().Result.Contains(PipelineRoles.HoldsRun.Id.ToString())
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : broker.Respond(request));

        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);

        (await CreatedRelationships(handler)).Should().NotContain(edge => edge.Subject == OrchestratorId && edge.Target == runId);
        (await CreatedThings(handler)).Should().ContainSingle();
    }

    [Fact]
    public async Task SetRunStatusAsync_Finished_WritesTheStatusAndReleasesTheRunInOneRequest_AndReadsNothing()
    {
        var runId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        var requestsBefore = handler.Requests.Count;

        await gateway.SetRunStatusAsync(runId, RunStatus.Succeeded, CancellationToken.None);

        var change = await TheOnlyRequestAfter(handler, requestsBefore);
        change.GetProperty("things").EnumerateArray().Single().GetProperty("id").GetGuid().Should().Be(runId);
        Ends(change, "retractions").Should().Equal((OrchestratorId, HoldsRunPredicateId, runId));
        Ends(change, "relationships").Should().BeEmpty();
    }

    [Fact]
    public async Task ReleaseRunAsync_RetractsTheRelationshipThatHoldsTheRunInOneRequest_AndReadsNothing()
    {
        var runId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        var requestsBefore = handler.Requests.Count;

        await gateway.ReleaseRunAsync(runId, CancellationToken.None);

        var release = await TheOnlyRequestAfter(handler, requestsBefore);
        Ends(release, "retractions").Should().Equal((OrchestratorId, HoldsRunPredicateId, runId));
        Ends(release, "relationships").Should().BeEmpty();
        release.GetProperty("things").EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public async Task ReleaseRunAsync_WhenTheModelBindsNoOrchestrator_WritesNothing()
    {
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.OK));

        await gateway.ReleaseRunAsync(Guid.NewGuid(), CancellationToken.None);

        WritesTo(handler).Should().BeEmpty();
    }

    [Fact]
    public async Task CreateRunAsync_RelatesTheRunToWhatStartedItWhatItRepeatsAndItsSubjectInItsOwnFragment()
    {
        var (runId, starter, repeated, subject) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None, new RunSubject(subject, "Reservoir 7"),
            startedBy: starter, repeats: repeated);

        var fragment = await ReadJson(WritesTo(handler).Should().ContainSingle().Subject);
        Ends(fragment, "relationships").Should().Contain(
            [(runId, StartingRunPredicateId, starter), (runId, RepeatedRunPredicateId, repeated), (runId, RunSubjectPredicateId, subject)]);
    }

    [Fact]
    public async Task CreateRunAsync_WhenTheRelationshipToTheSubjectIsRefused_LeavesNoRunInTheModel()
    {
        var subject = Guid.NewGuid();
        var broker = new BrokerApplyingItsWriteRules();
        var taken = new List<HttpRequestMessage>();
        var (gateway, _) = NewGateway(request =>
        {
            if (request.Method != HttpMethod.Post || request.RequestUri!.AbsolutePath is not ("/api/model/fragment" or "/api/relationships"))
                return broker.Respond(request);
            if (request.Content!.ReadAsStringAsync().Result.Contains(subject.ToString()))
                return Json(HttpStatusCode.BadRequest, """{"error":"the subject takes no more runs"}""");
            taken.Add(request);
            return broker.Respond(request);
        });

        var creating = () => gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None, new RunSubject(subject, "Reservoir 7"));

        (await creating.Should().ThrowAsync<Exception>()).WithMessage("*the subject takes no more runs*");
        taken.Should().BeEmpty();
    }

    [Fact]
    public async Task SetRunStatusAsync_Running_HoldsTheRunAgainInTheStatusFragment()
    {
        var runId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        var writtenBefore = handler.Requests.Count;

        await gateway.SetRunStatusAsync(runId, RunStatus.Running, CancellationToken.None, error: string.Empty);

        var change = handler.Requests.Skip(writtenBefore).Should().ContainSingle().Subject;
        change.RequestUri!.AbsolutePath.Should().Be("/api/model/fragment");
        (await ReadJson(change)).GetProperty("relationships").EnumerateArray()
            .Select(edge => (edge.GetProperty("subject").GetGuid(), edge.GetProperty("predicate").GetGuid(), edge.GetProperty("target").GetGuid()))
            .Should().Equal((OrchestratorId, HoldsRunPredicateId, runId));
    }

    [Fact]
    public async Task CreateRunAsync_StartedByAStateEntry_CarriesTheCallRecord_AndIsHeldEvenWhenRefused()
    {
        var callRecord = Guid.NewGuid();
        var refusedRun = Guid.NewGuid();
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None, callRecordId: callRecord);
        await gateway.CreateRunAsync(refusedRun, Guid.NewGuid(), CancellationToken.None, refusal: "Pipeline is invalid: it has no Output node.",
            callRecordId: callRecord);
        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        var created = (await CreatedThings(handler)).Select(run => run.GetProperty("properties")).ToList();
        created[0].GetProperty(ModelNames.CallRecordId).GetProperty("value").GetString().Should().Be(callRecord.ToString());
        created[2].TryGetProperty(ModelNames.CallRecordId, out _).Should().BeFalse();
        (await CreatedRelationships(handler)).Should().Contain((OrchestratorId, HoldsRunPredicateId, refusedRun));
    }

    [Fact]
    public async Task SetRunStatusAsync_FinishedWhileOwingAReport_StaysHeld()
    {
        var runId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None, callRecordId: Guid.NewGuid());
        var writtenBefore = handler.Requests.Count;

        await gateway.SetRunStatusAsync(runId, RunStatus.Succeeded, CancellationToken.None, heldUntilReported: true);

        var change = handler.Requests.Skip(writtenBefore).Should().ContainSingle("nothing is released").Subject;
        (await ReadJson(change)).GetProperty("relationships").EnumerateArray()
            .Select(edge => (edge.GetProperty("subject").GetGuid(), edge.GetProperty("predicate").GetGuid(), edge.GetProperty("target").GetGuid()))
            .Should().Equal((OrchestratorId, HoldsRunPredicateId, runId));
    }

    [Fact]
    public async Task ListHeldRunsAsync_ListsAReportOwedByEachHeldRunCarryingACallRecord_WithItsStatusAndError()
    {
        var binds = Guid.NewGuid();
        var has = Guid.NewGuid();
        var keepsRun = Guid.NewGuid();
        var stateEntryRun = Guid.NewGuid();
        var personsRun = Guid.NewGuid();
        var notHeldRun = Guid.NewGuid();
        var callRecord = Guid.NewGuid();
        object Thing(Guid id, string name, object properties) => new { id, name, isArchetype = false, properties, states = Array.Empty<string>() };
        object Text(string value) => new { value, typeInfo = "vos.String" };
        object Edge(Guid subject, Guid predicate, Guid target) => new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target, properties = new { } };
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new[]
                {
                    Thing(PipelineRoles.Orchestrator.Id, "orchestrator role", new { }),
                    Thing(binds, ModelNames.Binds, new { }),
                    Thing(PipelineRoles.HoldsRun.Id, "holdsRun role", new { }),
                    Thing(keepsRun, "keepsRun", new { }),
                    Thing(has, "has", new { }),
                    Thing(OrchestratorId, "Phloem", new { }),
                    Thing(stateEntryRun, "PipelineRun", new { status = Text(RunStatus.Failed), error = Text("'Estimate' failed, and no fail wire leaves it."),
                        callRecordId = Text(callRecord.ToString()) }),
                    Thing(personsRun, "PipelineRun", new { status = Text(RunStatus.Running) }),
                    Thing(notHeldRun, "PipelineRun", new { status = Text(RunStatus.Failed), callRecordId = Text(Guid.NewGuid().ToString()) }),
                },
                relationships = new[]
                {
                    Edge(PipelineRoles.Orchestrator.Id, binds, OrchestratorId),
                    Edge(PipelineRoles.HoldsRun.Id, binds, keepsRun),
                    Edge(OrchestratorId, keepsRun, stateEntryRun),
                    Edge(OrchestratorId, keepsRun, personsRun),
                    Edge(OrchestratorId, has, notHeldRun),
                },
            },
        });
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, snapshot));

        var owed = (await gateway.ListHeldRunsAsync(CancellationToken.None)).Owed;

        owed.Should().Equal(new OwedReport(stateEntryRun, callRecord, RunStatus.Failed, "'Estimate' failed, and no fail wire leaves it."));
    }

    [Fact]
    public async Task CreateRunAsync_GivenAQueueNumber_RecordsTheRunQueuedWithIt_AndHeldByTheOrchestrator()
    {
        var runId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None, queueNumber: 42);

        var properties = (await CreatedThings(handler)).Single().GetProperty("properties");
        properties.GetProperty(ModelNames.Status).GetProperty("value").GetString().Should().Be(RunStatus.Queued);
        properties.GetProperty(ModelNames.QueueNumber).GetProperty("value").GetString().Should().Be("42");
        (await CreatedRelationships(handler)).Should().Contain((OrchestratorId, HoldsRunPredicateId, runId));
    }

    [Fact]
    public async Task CreateRunAsync_GivenNoQueueNumber_WritesNone()
    {
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        (await CreatedThings(handler)).Single().GetProperty("properties").TryGetProperty(ModelNames.QueueNumber, out _).Should().BeFalse();
    }

    [Fact]
    public async Task BeginQueuedRunAsync_MarksTheRunRunning_AndStartedAtTheModelsTime()
    {
        var runId = Guid.NewGuid();
        var began = new DateTimeOffset(2030, 6, 1, 12, 0, 0, TimeSpan.Zero);
        var (gateway, handler) = NewGateway(clock: new Microsoft.Extensions.Time.Testing.FakeTimeProvider(began));

        await gateway.BeginQueuedRunAsync(runId, CancellationToken.None);

        var written = (await CreatedThings(handler)).Single();
        written.GetProperty("id").GetGuid().Should().Be(runId);
        written.GetProperty("properties").EnumerateObject().Select(property => (property.Name, property.Value.GetProperty("value").GetString()))
            .Should().BeEquivalentTo([(ModelNames.Status, RunStatus.Running), (ModelNames.StartedUtc, began.ToString("o"))]);
    }

    [Fact]
    public async Task BeginQueuedRunAsync_InAModelHandedOverLater_IsStartedAtThatModelsTime_NotTheLaunchingModels()
    {
        var handedOver = TestTokens.For(Guid.NewGuid());
        var tokens = new ModelTokens();
        tokens.Hold(ModelScopedBearer.Read(handedOver)!);
        var served = new ServedModels(tokens);
        var launchingModelsTime = new DateTimeOffset(2030, 6, 1, 12, 0, 0, TimeSpan.Zero);
        var itsTime = launchingModelsTime.AddYears(1);
        var (gateway, handler) = NewGateway(clock: new Microsoft.Extensions.Time.Testing.FakeTimeProvider(launchingModelsTime), served: served);

        await MyceliumModelToken.ActingForAsync(handedOver, async () =>
        {
            served.ClockOfTheWorkInHand(new ModelClock()).AnchorTo(itsTime, 0);
            await gateway.BeginQueuedRunAsync(Guid.NewGuid(), CancellationToken.None);
        });

        var written = (await CreatedThings(handler)).Single();
        written.GetProperty("properties").GetProperty(ModelNames.StartedUtc).GetProperty("value").GetString()
            .Should().Be(itsTime.ToString("o"));
    }

    [Fact]
    public async Task ListHeldRunsAsync_ListsEachQueuedRunTheOrchestratorHolds_WithItsNumberAndItsPipeline_AndNoneWhenThatIsDeleted()
    {
        var binds = Guid.NewGuid();
        var keepsRun = Guid.NewGuid();
        var queuedRun = Guid.NewGuid();
        var queuedRunOfADeletedPipeline = Guid.NewGuid();
        var runningRun = Guid.NewGuid();
        var pipelineId = Guid.NewGuid();
        var callRecord = Guid.NewGuid();
        object Thing(Guid id, string name, object properties) => new { id, name, isArchetype = false, properties, states = Array.Empty<string>() };
        object Text(string value) => new { value, typeInfo = "vos.String" };
        object Edge(Guid subject, Guid predicate, Guid target) => new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target, properties = new { } };
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new[]
                {
                    Thing(PipelineRoles.Orchestrator.Id, "orchestrator role", new { }),
                    Thing(binds, ModelNames.Binds, new { }),
                    Thing(PipelineRoles.HoldsRun.Id, "holdsRun role", new { }),
                    Thing(keepsRun, "keepsRun", new { }),
                    Thing(OrchestratorId, "Phloem", new { }),
                    Thing(PipelineRoles.RunOf.Id, "runOf role", new { }),
                    Thing(RunOfPredicateId, "runFor", new { }),
                    Thing(queuedRun, "PipelineRun", new { status = Text(RunStatus.Queued), queueNumber = Text("42"), callRecordId = Text(callRecord.ToString()) }),
                    Thing(queuedRunOfADeletedPipeline, "PipelineRun", new { status = Text(RunStatus.Queued), queueNumber = Text("43") }),
                    Thing(runningRun, "PipelineRun", new { status = Text(RunStatus.Running) }),
                },
                relationships = new[]
                {
                    Edge(PipelineRoles.Orchestrator.Id, binds, OrchestratorId),
                    Edge(PipelineRoles.HoldsRun.Id, binds, keepsRun),
                    Edge(PipelineRoles.RunOf.Id, binds, RunOfPredicateId),
                    Edge(OrchestratorId, keepsRun, queuedRun),
                    Edge(OrchestratorId, keepsRun, queuedRunOfADeletedPipeline),
                    Edge(OrchestratorId, keepsRun, runningRun),
                    Edge(queuedRun, RunOfPredicateId, pipelineId),
                    Edge(runningRun, RunOfPredicateId, pipelineId),
                },
            },
        });
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, snapshot));

        (await gateway.ListHeldRunsAsync(CancellationToken.None)).Queued.Should().Equal(
            new QueuedRun(queuedRun, pipelineId, 42, callRecord), new QueuedRun(queuedRunOfADeletedPipeline, null, 43));
    }

    [Fact]
    public async Task ListHeldRunsAsync_WhereNoRoleSaysWhichPipelineARunIsOf_Fails_AndTakesNoPipelineForDeleted()
    {
        var (binds, keepsRun, queuedRun) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        object Thing(Guid id, string name, object properties) => new { id, name, properties };
        object Text(string value) => new { value, typeInfo = "vos.String" };
        object Edge(Guid subject, Guid predicate, Guid target) => new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target, properties = new { } };
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new[]
                {
                    Thing(PipelineRoles.Orchestrator.Id, "orchestrator role", new { }), Thing(binds, ModelNames.Binds, new { }),
                    Thing(PipelineRoles.HoldsRun.Id, "holdsRun role", new { }), Thing(keepsRun, "keepsRun", new { }),
                    Thing(PipelineRoles.RunOf.Id, "runOf role", new { }), Thing(OrchestratorId, "Phloem", new { }),
                    Thing(queuedRun, "PipelineRun", new { status = Text(RunStatus.Queued), queueNumber = Text("42") }),
                },
                relationships = new[]
                {
                    Edge(PipelineRoles.Orchestrator.Id, binds, OrchestratorId), Edge(PipelineRoles.HoldsRun.Id, binds, keepsRun),
                    Edge(OrchestratorId, keepsRun, queuedRun),
                },
            },
        });
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, snapshot));

        var listing = () => gateway.ListHeldRunsAsync(CancellationToken.None);

        (await listing.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*runOf*");
    }

    [Fact]
    public async Task ListHeldRunsAsync_WhereTheModelBindsNoOrchestrator_ListsNoQueuedRun()
    {
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}"""));

        (await gateway.ListHeldRunsAsync(CancellationToken.None)).Queued.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("next")]
    public async Task ListHeldRunsAsync_LeavesOutAQueuedRunWithNoNumber(string? written)
    {
        var (binds, keepsRun, queuedRun) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        static object Text(string value) => new { value, typeInfo = "vos.String" };
        var properties = new Dictionary<string, object> { [ModelNames.Status] = Text(RunStatus.Queued) };
        if (written is not null) properties[ModelNames.QueueNumber] = Text(written);
        object Thing(Guid id, string named, object held) => new { id, name = named, properties = held };
        object Edge(Guid subject, Guid predicate, Guid target) => new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target, properties = new { } };
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new[]
                {
                    Thing(PipelineRoles.Orchestrator.Id, "orchestrator role", new { }), Thing(binds, ModelNames.Binds, new { }),
                    Thing(PipelineRoles.HoldsRun.Id, "holdsRun role", new { }), Thing(keepsRun, "keepsRun", new { }),
                    Thing(PipelineRoles.RunOf.Id, "runOf role", new { }), Thing(RunOfPredicateId, "runFor", new { }),
                    Thing(OrchestratorId, "Phloem", new { }), Thing(queuedRun, "PipelineRun", properties),
                },
                relationships = new[]
                {
                    Edge(PipelineRoles.Orchestrator.Id, binds, OrchestratorId), Edge(PipelineRoles.HoldsRun.Id, binds, keepsRun),
                    Edge(PipelineRoles.RunOf.Id, binds, RunOfPredicateId),
                    Edge(OrchestratorId, keepsRun, queuedRun), Edge(queuedRun, RunOfPredicateId, Guid.NewGuid()),
                },
            },
        });
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, snapshot));

        (await gateway.ListHeldRunsAsync(CancellationToken.None)).Queued.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadRunRecordAsync_OfARunWhosePipelineAndANodeAreDeleted_NamesNoPipeline_AndHoldsThatNodesRunApart()
    {
        var (runId, nodeRunId, itemRunId, keepsNodeRunId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var roles = RunRecordRoles(keepsNodeRunId, HoldsAttemptPredicateId, RunOfPredicateId);
        static object Text(string value) => new { value, typeInfo = "vos.String" };
        object Holds(Guid nodeRun) => new { id = Guid.NewGuid(), subjectId = runId, predicateId = keepsNodeRunId, targetId = nodeRun };
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new object[]
                {
                    new { id = runId, name = "PipelineRun", properties = new { status = Text(RunStatus.Failed) } },
                    new { id = nodeRunId, name = "NodeRun Check", properties = new { status = Text(RunStatus.Interrupted) } },
                    new { id = itemRunId, name = "NodeRun Check #0", properties = new { status = Text(RunStatus.Running), index = Text("0"), total = Text("1") } },
                    new { id = keepsNodeRunId, name = "keepsNodeRun", properties = new { } },
                    new { id = RunOfPredicateId, name = "runFor", properties = new { } },
                    new { id = HoldsAttemptPredicateId, name = "keepsAttempt", properties = new { } },
                }.Concat(roles.Things),
                relationships = roles.Relationships.Append(Holds(nodeRunId)).Append(Holds(itemRunId)),
            },
        });
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, snapshot));

        var record = await gateway.ReadRunRecordAsync(runId, CancellationToken.None);

        (record!.PipelineId, record.Status).Should().Be(((Guid?)null, RunStatus.Failed));
        record.Nodes.Should().BeEmpty();
        record.OfDeletedNodes.Select(nodeRun => (nodeRun.NodeRunId, nodeRun.Record.Status))
            .Should().BeEquivalentTo([(nodeRunId, RunStatus.Interrupted), (itemRunId, RunStatus.Running)]);
        record.HasAnInterruptedNodeRun.Should().BeTrue();
    }

    [Fact]
    public async Task SetStatusOfADeletedNodesRunAsync_WritesTheStatusAndTheReason_AndRetractsTheWatch()
    {
        var (nodeRunId, plot, decided) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (gateway, handler) = NewGateway();

        await gateway.SetStatusOfADeletedNodesRunAsync(nodeRunId, RunStatus.Cancelled, "withdrawn", new Watch(plot, decided), CancellationToken.None);

        var change = await ReadJson(WritesTo(handler).Should().ContainSingle().Subject);
        var written = change.GetProperty("things").EnumerateArray().Should().ContainSingle().Subject;
        written.GetProperty("id").GetGuid().Should().Be(nodeRunId);
        written.GetProperty("properties").EnumerateObject().Select(property => property.Name)
            .Should().BeEquivalentTo([ModelNames.Status, ModelNames.Error, ModelNames.FinishedUtc]);
        Ends(change, "relationships").Should().BeEmpty();
        Ends(change, "retractions").Should().BeEquivalentTo([(nodeRunId, AwaitsPredicateId, plot), (nodeRunId, WatchesPredicateId, decided)]);
    }

    [Fact]
    public async Task WhereOnePredicateHoldsRunsNodeRunsAndMessages_NeitherARunNorAMessageIsReadAsADeletedNodesRun()
    {
        var (run, message, binds, keeps) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        object Thing(Guid id, string name, object properties) => new { id, name, properties };
        object Text(string value) => new { value, typeInfo = "vos.String" };
        object Edge(Guid subject, Guid predicate, Guid target) => new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target, properties = new { } };
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new[]
                {
                    Thing(binds, ModelNames.Binds, new { }), Thing(keeps, "keeps", new { }),
                    Thing(PipelineRoles.Orchestrator.Id, "orchestrator role", new { }), Thing(OrchestratorId, "Phloem", new { }),
                    Thing(PipelineRoles.HoldsRun.Id, "holdsRun role", new { }), Thing(PipelineRoles.HoldsNodeRun.Id, "holdsNodeRun role", new { }),
                    Thing(PipelineRoles.HoldsAttempt.Id, "holdsAttempt role", new { }),
                    Thing(PipelineRoles.NodeRunOf.Id, "nodeRunOf role", new { }), Thing(NodeRunOfPredicateId, "recordsStep", new { }),
                    Thing(PipelineRoles.RunOf.Id, "runOf role", new { }), Thing(RunOfPredicateId, "runFor", new { }),
                    Thing(run, "PipelineRun", new { status = Text(RunStatus.Running) }),
                    Thing(message, "Message to the pump", new { payload = Text("{}") }),
                },
                relationships = new[]
                {
                    Edge(PipelineRoles.Orchestrator.Id, binds, OrchestratorId), Edge(PipelineRoles.HoldsRun.Id, binds, keeps),
                    Edge(PipelineRoles.HoldsNodeRun.Id, binds, keeps), Edge(PipelineRoles.HoldsAttempt.Id, binds, keeps),
                    Edge(PipelineRoles.NodeRunOf.Id, binds, NodeRunOfPredicateId), Edge(PipelineRoles.RunOf.Id, binds, RunOfPredicateId),
                    Edge(OrchestratorId, keeps, run), Edge(run, keeps, message),
                },
            },
        });
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, snapshot));

        (await gateway.ListHeldRunsAsync(CancellationToken.None)).Unfinished.Should().BeEmpty();
        (await gateway.ReadRunRecordAsync(run, CancellationToken.None))!.OfDeletedNodes.Should().BeEmpty();
    }

    [Fact]
    public async Task ListHeldRunsAsync_ListsAWaitAndACaughtCallOfADeletedNode_WithTheirNodeRunsAndNoNode()
    {
        var (run, waiting, caught, binds, keepsNodeRun) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        object Thing(Guid id, string name, object properties) => new { id, name, properties };
        object Text(string value) => new { value, typeInfo = "vos.String" };
        object Edge(Guid subject, Guid predicate, Guid target) => new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target, properties = new { } };
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new[]
                {
                    Thing(binds, ModelNames.Binds, new { }),
                    Thing(PipelineRoles.HoldsNodeRun.Id, "holdsNodeRun role", new { }), Thing(keepsNodeRun, "keepsNodeRun", new { }),
                    Thing(PipelineRoles.NodeRunOf.Id, "nodeRunOf role", new { }), Thing(NodeRunOfPredicateId, "recordsStep", new { }),
                    Thing(run, "PipelineRun", new { status = Text(RunStatus.Running) }),
                    Thing(waiting, "NodeRun Review", new { status = Text(RunStatus.Waiting) }),
                    Thing(caught, "NodeRun Check", new { status = Text(RunStatus.Running) }),
                },
                relationships = new[]
                {
                    Edge(PipelineRoles.HoldsNodeRun.Id, binds, keepsNodeRun), Edge(PipelineRoles.NodeRunOf.Id, binds, NodeRunOfPredicateId),
                    Edge(run, keepsNodeRun, waiting), Edge(run, keepsNodeRun, caught),
                },
            },
        });
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, snapshot));

        var listing = await gateway.ListHeldRunsAsync(CancellationToken.None);

        listing.Waits.Should().Equal(new HeldWait(run, null, new Watch(null, null)));
        listing.Unfinished.Should().Equal(new UnfinishedNodeRun(run, null));
    }

    [Fact]
    public async Task TheHeldRunsAreListedInOneReadOfWhatTheOrchestratorHolds()
    {
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.OK));

        await gateway.ListHeldRunsAsync(CancellationToken.None);

        var selectors = await Task.WhenAll(RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Select(ReadJson));
        selectors.Should().ContainSingle();
        foreach (var selector in selectors)
        {
            selector.TryGetProperty("boundTypes", out _).Should().BeFalse("every node run ever recorded is not what a restart needs");
            selector.GetProperty("ids").EnumerateArray().Select(id => id.GetGuid())
                .Should().BeEquivalentTo([PipelineRoles.Orchestrator.Id, PipelineRoles.AwaitedThing.Id, PipelineRoles.StateWatch.Id, PlatformRoles.CallRecord.Id,
                    PipelineRoles.HoldsRun.Id, PipelineRoles.HoldsNodeRun.Id, PipelineRoles.RunOf.Id, PipelineRoles.NodeRunOf.Id]);
            selector.GetProperty("traverse").EnumerateArray()
                .Select(rule => (rule.TryGetProperty("predicateRole", out var role) ? role.GetString() : rule.GetProperty("predicate").GetString(),
                    rule.GetProperty("direction").GetString(), rule.GetProperty("depth").GetInt32()))
                .Should().Equal((ModelNames.Binds, "outgoing", 1), (PipelineRoles.HoldsRun.Id.ToString(), "outgoing", 1),
                    (PipelineRoles.HoldsNodeRun.Id.ToString(), "outgoing", 1));
            selector.GetProperty("names").EnumerateArray().Select(name => name.GetString()).Should().Equal(ModelNames.Binds);
            selector.GetProperty("includeIsAncestors").GetBoolean().Should().BeFalse();
        }
    }

    [Fact]
    public async Task CreateRunAsync_WhenTheBrokerRefusesTheRun_FailsWithTheBrokersReason()
    {
        var broker = new BrokerApplyingItsWriteRules();
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath == "/api/model/fragment"
            ? Json(HttpStatusCode.BadRequest, """{"error":"the run kind is not a type"}""")
            : broker.Respond(request));

        var creating = () => gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        (await creating.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*the run kind is not a type*");
    }

    [Fact]
    public async Task CreateRunAsync_RecordsWhetherTheRunIsARehearsal()
    {
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None, rehearsal: true);
        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        var written = (await CreatedThings(handler))
            .Select(run => run.GetProperty("properties").GetProperty(ModelNames.Rehearsal).GetProperty("value").GetString());
        written.Should().Equal("true", "false");
    }

    [Fact]
    public async Task CreateRunAsync_WithARefusal_RecordsTheRunRefusedAndFinishedWithItsReasons()
    {
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None, refusal: "Pipeline is invalid: 'Echo' needs its port 'message' filled.");

        var properties = (await CreatedThings(handler)).Single().GetProperty("properties");
        properties.GetProperty(ModelNames.Status).GetProperty("value").GetString().Should().Be(RunStatus.Refused);
        properties.GetProperty(ModelNames.Error).GetProperty("value").GetString().Should().Contain("'Echo' needs its port 'message'");
        properties.GetProperty(ModelNames.FinishedUtc).GetProperty("value").GetString().Should().NotBeNullOrEmpty();
    }

    // The broker reads each property as { typeInfo, value } and refuses a bare one with a 400 carrying no
    // body, so a run would answer its caller and leave nothing behind.
    [Fact]
    public async Task CreateRunAsync_WritesEveryPropertyAsATypedEnvelope()
    {
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        var written = (await CreatedThings(handler)).Single()
            .GetProperty("properties").EnumerateObject().ToList();
        written.Should().NotBeEmpty();
        foreach (var property in written)
            property.Value.GetProperty("typeInfo").GetString().Should().Be("vos.String");
    }

    [Fact]
    public async Task SendMessageAsync_WritesTheMessageHoldsItOnTheRunAndRelatesItToTheSystemAlongItsConnectionInOneFragment()
    {
        var runId = Guid.NewGuid();
        var telling = new Telling(Guid.NewGuid(), "Reporting office", Guid.NewGuid());
        var (gateway, handler) = NewGateway();

        await gateway.SendMessageAsync(runId, telling, JsonDocument.Parse("""{"result":"world"}""").RootElement, CancellationToken.None);

        var fragment = await ReadJson(WritesTo(handler).Should().ContainSingle().Subject);
        var message = fragment.GetProperty("things").EnumerateArray().Single();
        var messageId = message.GetProperty("id").GetGuid();
        JsonDocument.Parse(message.GetProperty("properties").GetProperty("payload").GetProperty("value").GetString()!)
            .RootElement.GetProperty("result").GetString().Should().Be("world");
        Ends(fragment, "relationships").Should().BeEquivalentTo(
            [(messageId, PredicateId, SentMessageArchetypeId), (runId, HoldsMessagePredicateId, messageId), (messageId, telling.PredicateId, telling.SystemId)]);
    }

    [Fact]
    public async Task Nothing_the_gateway_writes_into_the_model_holds_a_signed_part()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var part = JsonSerializer.SerializeToElement(new { proposal = SignedPartsTests.APart() });
        var outputs = new Dictionary<string, JsonElement> { ["proposal"] = part.GetProperty("proposal") };
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None, parameters: part);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Gauge", RunStatus.Succeeded, null, CancellationToken.None, outputs: outputs);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Gauge", RunStatus.Succeeded, null, CancellationToken.None, outputs: outputs);
        await gateway.ResumeFromWaitAsync(runId, nodeId, "Gauge", outputs, null, new Watch(Guid.NewGuid(), Guid.NewGuid()), CancellationToken.None);
        await gateway.SendMessageAsync(runId, new Telling(Guid.NewGuid(), "Reporting office", Guid.NewGuid()), part, CancellationToken.None);
        await gateway.SetRunResultAsync(runId, part, CancellationToken.None);

        var written = await Task.WhenAll(handler.Requests.Where(request => request.Content is not null)
            .Select(request => request.Content!.ReadAsStringAsync()));
        written.Should().NotContain(body => body.Contains(outputs["proposal"].GetString()!));
        written.Count(body => body.Contains("proposedThings")).Should().Be(6);
    }

    [Fact]
    public async Task No_error_and_no_reason_the_gateway_writes_quotes_a_signed_part()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var part = SignedPartsTests.APart();
        var error = $"Its rule answered \"{part}\", and a rule answers true or false.";
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None, refusal: error);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Gauge", RunStatus.Failed, error, CancellationToken.None);
        await gateway.RecordAttemptAsync(runId, nodeId, null,
            new AttemptRecord(1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, RunStatus.Failed, error), CancellationToken.None);
        await gateway.SetRunStatusAsync(runId, RunStatus.Failed, CancellationToken.None, error);
        await gateway.WriteStopRequestAsync(runId, Guid.NewGuid(), part, CancellationToken.None);

        var written = await Task.WhenAll(handler.Requests.Where(request => request.Content is not null)
            .Select(request => request.Content!.ReadAsStringAsync()));
        written.Should().NotContain(body => body.Contains(part));
        written.Count(body => body.Contains("(a signed part)")).Should().Be(5);
    }

    // The result is known only once the run ends, and the property route sets a property the Thing already
    // carries — so a run that does not declare it at creation can never be given one.
    [Fact]
    public async Task ARunIsCreatedCarryingTheResultItLaterPublishes()
    {
        var runId = Guid.NewGuid();
        var (gateway, _) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);

        var publishing = () => gateway.SetRunResultAsync(
            runId, JsonDocument.Parse("""{"total":3}""").RootElement, CancellationToken.None);

        await publishing.Should().NotThrowAsync();
    }

    // Read in the wrong casing the predicate is not found at all, so the run is created and then left with
    // no relationships — reaching neither the archetype that makes it a run nor the pipeline it ran.
    [Fact]
    public async Task CreateRunAsync_WritesEachEdgeAgainstThePredicateIdentifierTheBrokerNamed()
    {
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        (await CreatedRelationships(handler)).Select(edge => edge.Predicate).Should().BeEquivalentTo([PredicateId, RunOfPredicateId, HoldsRunPredicateId]);
    }

    // The subject is a Thing the model holds, so the run reaches it by a relationship along the predicate
    // the model marks for it — never by its identifier copied into a word.
    [Fact]
    public async Task CreateRunAsync_WithASubject_RelatesTheRunToItAlongTheMarkedPredicate()
    {
        var runId = Guid.NewGuid();
        var subject = new RunSubject(Guid.NewGuid(), "Submission 42");
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None, subject);

        var edges = await CreatedRelationships(handler);
        edges.Should().HaveCount(4);
        edges.Single(edge => edge.Predicate == RunSubjectPredicateId).Should().Be((runId, RunSubjectPredicateId, subject.Id));
    }

    // What the identifier names is outside the model, so the run carries it as a plain property.
    [Fact]
    public async Task CreateRunAsync_WithTheRequestThatStartedIt_CarriesItsIdentifier_AndWithoutOneCarriesNone()
    {
        var requestId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None, requestId: requestId);
        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        var created = (await CreatedThings(handler)).Select(run => run.GetProperty("properties")).ToList();
        created[0].GetProperty("requestId").GetProperty("value").GetString().Should().Be(requestId.ToString());
        created[1].TryGetProperty("requestId", out _).Should().BeFalse();
    }

    // A model binding no such predicate still records the run; it only loses what it cannot say.
    [Fact]
    public async Task CreateRunAsync_WhenTheModelBindsNoSubjectPredicate_RecordsTheRunWithoutIt()
    {
        var broker = new BrokerApplyingItsWriteRules();
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post
            && request.Content!.ReadAsStringAsync().Result.Contains(PipelineRoles.RunSubject.Id.ToString())
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : broker.Respond(request));

        var creating = () => gateway.CreateRunAsync(
            Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None, new RunSubject(Guid.NewGuid(), "orphan"));

        await creating.Should().NotThrowAsync();
        (await CreatedRelationships(handler)).Should().HaveCount(3);
    }

    [Fact]
    public async Task LoadStartSubgraphAsync_AsksForTheTargetWhatStandsForItAndWhatItStarts()
    {
        var targetId = Guid.NewGuid();
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.OK));

        await gateway.LoadStartSubgraphAsync(targetId, [], CancellationToken.None);

        var selector = await ReadJson(RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Single());
        selector.GetProperty("ids")[0].GetString().Should().Be(targetId.ToString());
        selector.GetProperty("includeIsAncestors").GetBoolean().Should().BeTrue();
        selector.TryGetProperty("types", out _).Should().BeFalse();

        // The role Things are asked for by identifier, so what each binds can be read off the snapshot.
        selector.GetProperty("ids").EnumerateArray().Select(id => id.GetGuid())
            .Should().Contain([PipelineRoles.StateWatch.Id, PipelineRoles.StandsFor.Id, PipelineRoles.PipelineStart.Id,
                PipelineRoles.Pipeline.Id, PipelineRoles.PipelineInput.Id, PipelineRoles.Connection.Id, PipelineRoles.NotifiedConnection.Id]);

        var traversals = selector.GetProperty("traverse").EnumerateArray()
            .Select(rule => (Role: rule.TryGetProperty("predicateRole", out var r) ? r.GetString() : null,
                             Name: rule.TryGetProperty("predicate", out var n) ? n.GetString() : null,
                             Direction: rule.GetProperty("direction").GetString()))
            .ToList();
        traversals.Should().Contain((null, ModelNames.Binds, "outgoing"));
        traversals.Should().Contain((PipelineRoles.StateWatch.Id.ToString(), null, "outgoing"));
        traversals.Should().NotContain(rule => rule.Name == "has");
        selector.GetProperty("ids").EnumerateArray().Select(id => id.GetGuid()).Should().Contain(PipelineRoles.HoldsBox.Id);
        traversals.Should().Contain((PipelineRoles.PipelineStart.Id.ToString(), null, "outgoing"));
        traversals.Should().Contain((PipelineRoles.NotifiedConnection.Id.ToString(), null, "outgoing"),
            "a predicate's start is read only when the predicate names a connection, so that connection comes with it");
        traversals.Should().OnlyContain(rule => rule.Direction == "outgoing",
            "a walk inwards brings every Thing that shares one the arriving Thing relates to");
        selector.GetProperty("relationships").EnumerateArray()
            .Where(rule => rule.GetProperty("direction").GetString() == "incoming")
            .Should().ContainSingle("only a pipeline that has a start node is looked for inwards")
            .Which.GetProperty("farEndRole").EnumerateArray().Select(role => role.GetGuid()).Should().Equal(PipelineRoles.Pipeline.Id);

        // Relationship rules keep the read to those edges: a state connection accumulates one service call
        // record per entry, and the wider reading would carry every one on every start.
        selector.GetProperty("includeRelationships").GetBoolean().Should().BeTrue();
        selector.GetProperty("relationships").EnumerateArray().Should().HaveCountGreaterThan(0);
        Rules(selector).Should().Contain((PipelineRoles.StandsFor.Id.ToString(), "outgoing"))
            .And.Contain((PipelineRoles.NotifiedConnection.Id.ToString(), "outgoing"))
            .And.Contain((PipelineRoles.HoldsBox.Id.ToString(), "incoming"))
            .And.NotContain((null, "outgoing"), "every relationship out of a Thing in the read would carry each one it ever gained");
    }

    [Fact]
    public async Task Each_read_that_finds_what_a_role_binds_sends_the_binds_rules_as_the_broker_reads_them()
    {
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.OK));

        await gateway.LoadPipelineSubgraphAsync(Guid.NewGuid(), CancellationToken.None);
        await gateway.LoadStartSubgraphAsync(Guid.NewGuid(), [], CancellationToken.None);
        await gateway.NodeRunAsync(Guid.NewGuid(), CancellationToken.None);

        var selectors = await Task.WhenAll(RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Select(ReadJson));
        string[] BindsRules(JsonElement selector, string list) =>
        [
            .. selector.GetProperty(list).EnumerateArray()
                .Where(rule => rule.TryGetProperty("predicate", out var predicate) && predicate.GetString() == "binds")
                .Select(rule => rule.GetRawText()),
        ];

        selectors.Should().HaveCount(3);
        selectors.Select(selector => BindsRules(selector, "traverse")).Should().AllSatisfy(rules =>
            rules.Should().Equal("""{"predicate":"binds","direction":"outgoing","depth":1}"""));
        selectors.Skip(1).Select(selector => BindsRules(selector, "relationships")).Should().AllSatisfy(rules =>
            rules.Should().Equal("""{"predicate":"binds","direction":"outgoing"}"""));
    }

    private static List<(string? Role, string Direction)> Rules(JsonElement selector) =>
        selector.GetProperty("relationships").EnumerateArray()
            .Where(rule => !rule.TryGetProperty("predicate", out _))
            .Select(rule => (rule.TryGetProperty("predicateRole", out var role) ? role.GetString() : null, rule.GetProperty("direction").GetString()!))
            .ToList();

    [Fact]
    public async Task LoadStartSubgraphAsync_AsksForEachThingTheArrivingThingRelatesToAndTheRolesThatSayWhatItIs()
    {
        var targetId = Guid.NewGuid();
        var kindId = Guid.NewGuid();
        var systemId = Guid.NewGuid();
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.OK));

        await gateway.LoadStartSubgraphAsync(targetId, [kindId, systemId], CancellationToken.None);

        var selector = await ReadJson(RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Single());
        selector.GetProperty("ids").EnumerateArray().Select(id => id.GetGuid())
            .Should().Contain([targetId, kindId, systemId, PipelineRoles.MessageKind.Id, PipelineRoles.ExternalSystem.Id]);
        selector.GetProperty("boundTypes").EnumerateArray().Select(id => id.GetGuid())
            .Should().BeEquivalentTo([PipelineRoles.PipelineInput.Id, PipelineRoles.Pipeline.Id],
                "the drawings are read whole, and every message kind and system in the model is not what this start offered");
    }

    [Fact]
    public async Task RelatedFromAsync_ReadsOnlyTheRelationshipsOutOfTheThing_AndAnswersWhereEachGoes()
    {
        var arrivingId = Guid.NewGuid();
        var kindId = Guid.NewGuid();
        var systemId = Guid.NewGuid();
        var snapshot = $$"""
        {
          "snapshot": {
            "things": [ { "id": "{{arrivingId}}", "name": "an arriving document", "properties": {} } ],
            "relationships": [
              { "id": "{{Guid.NewGuid()}}", "subjectId": "{{arrivingId}}", "predicateId": "{{Guid.NewGuid()}}", "targetId": "{{kindId}}", "properties": {} },
              { "id": "{{Guid.NewGuid()}}", "subjectId": "{{arrivingId}}", "predicateId": "{{Guid.NewGuid()}}", "targetId": "{{systemId}}", "properties": {} }
            ]
          }
        }
        """;
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, snapshot)
                : new HttpResponseMessage(HttpStatusCode.OK));

        var related = await gateway.RelatedFromAsync(arrivingId, CancellationToken.None);

        related.Should().BeEquivalentTo([kindId, systemId]);
        var selector = await ReadJson(RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Single());
        selector.GetProperty("ids").EnumerateArray().Select(id => id.GetGuid()).Should().Equal(arrivingId);
        selector.GetProperty("includeIsAncestors").GetBoolean().Should().BeFalse();
        selector.GetProperty("includeRelationships").GetBoolean().Should().BeTrue();
        Rules(selector).Should().Equal([(null, "outgoing")], "relationships into the Thing are what piles up on it after it arrives");
    }

    [Fact]
    public async Task ReachedAlongAsync_AnswersTheThingsReachedAlongThePredicate_AndNoneAlongAnother()
    {
        var submissionId = Guid.NewGuid();
        var resolvedAsId = Guid.NewGuid();
        var promotedId = Guid.NewGuid();
        var unreadId = Guid.NewGuid();
        var from = $$"""
        {
          "snapshot": {
            "things": [ { "id": "{{submissionId}}", "name": "Submission 12", "properties": {} } ],
            "relationships": [
              { "id": "{{Guid.NewGuid()}}", "subjectId": "{{submissionId}}", "predicateId": "{{resolvedAsId}}", "targetId": "{{promotedId}}", "properties": {} },
              { "id": "{{Guid.NewGuid()}}", "subjectId": "{{submissionId}}", "predicateId": "{{resolvedAsId}}", "targetId": "{{unreadId}}", "properties": {} },
              { "id": "{{Guid.NewGuid()}}", "subjectId": "{{submissionId}}", "predicateId": "{{Guid.NewGuid()}}", "targetId": "{{Guid.NewGuid()}}", "properties": {} }
            ]
          }
        }
        """;
        var reached = $$"""
        { "snapshot": { "things": [ { "id": "{{promotedId}}", "name": "promoted", "properties": {} } ], "relationships": [] } }
        """;
        var answers = new Queue<string>([from, reached]);
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, answers.Dequeue())
                : new HttpResponseMessage(HttpStatusCode.OK));

        var things = await gateway.ReachedAlongAsync(submissionId, resolvedAsId, CancellationToken.None);

        things.Should().Equal([new RunSubject(promotedId, "promoted"), new RunSubject(unreadId, string.Empty)],
            "a Thing the second read does not answer is still reached, and is handed on by its identifier alone");
        var selectors = RequestsTo(handler, "/api/snapshots", HttpMethod.Post).ToList();
        Rules(await ReadJson(selectors[0])).Should().Equal([(null, "outgoing")]);
        (await ReadJson(selectors[1])).GetProperty("ids").EnumerateArray().Select(id => id.GetGuid()).Should().Equal(promotedId, unreadId);
    }

    [Fact]
    public async Task ReachedAlongAsync_AThingReachingNothingAlongThePredicate_AnswersNoneInOneRead()
    {
        var submissionId = Guid.NewGuid();
        var alone = $$"""
        { "snapshot": { "things": [ { "id": "{{submissionId}}", "name": "Submission 12", "properties": {} } ], "relationships": [] } }
        """;
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, alone)
                : new HttpResponseMessage(HttpStatusCode.OK));

        (await gateway.ReachedAlongAsync(submissionId, Guid.NewGuid(), CancellationToken.None)).Should().BeEmpty();
        RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Should().ContainSingle();
    }

    [Fact]
    public async Task ReachedAlongAsync_AThingTheModelDoesNotHold_IsAFailureAndNotAnEmptyAnswer()
    {
        var (gateway, _) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.OK));
        var missing = Guid.NewGuid();

        var read = () => gateway.ReachedAlongAsync(missing, Guid.NewGuid(), CancellationToken.None);

        (await read.Should().ThrowAsync<InvalidOperationException>()).WithMessage($"the model holds no Thing {missing}");
    }

    [Fact]
    public async Task RelatedFromAsync_AThingTheModelDoesNotHold_RelatesToNothing()
    {
        var (gateway, _) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.OK));

        (await gateway.RelatedFromAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeEmpty();
    }

    // The name route answers one Thing, so an answer that is not one is an answer the gateway cannot use.
    // Resolving the first entry of a list would tie the run to whatever the model happened to return first.
    [Theory]
    [InlineData("""{"Name":"is"}""")]
    [InlineData("""[{"Id":"33333333-3333-3333-3333-333333333333","Name":"is"}]""")]
    public async Task CreateRunAsync_WhenTheAnswerNamesNoIdentifier_TheFailureNamesThePredicate(string answer)
    {
        var (gateway, _) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/things" && request.RequestUri.Query.Contains("name=")
                ? Json(HttpStatusCode.OK, answer)
                : RespondLikeAModelThatBindsItsRoles(request));

        var creating = () => gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        (await creating.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage($"*{PlatformPredicates.Is}*");
    }

    [Fact]
    public async Task Bug10354_a_refused_lookup_by_name_fails_the_run_with_the_brokers_refusal_words_and_status()
    {
        var (gateway, _) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/things" && request.RequestUri.Query.Contains("name=")
                ? Json(HttpStatusCode.ServiceUnavailable, """{ "error": "the platform is starting" }""")
                : RespondLikeAModelThatBindsItsRoles(request));

        var creating = () => gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        (await creating.Should().ThrowAsync<HttpRequestException>()
                .WithMessage("The platform refused the lookup of 'is': the platform is starting"))
            .Which.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    private static async Task<Guid> AStartedRunAsync(MyceliumGateway gateway)
    {
        var runId = Guid.NewGuid();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        return runId;
    }

    private static async Task<IReadOnlyList<JsonElement>> CreatedNodeRuns(MockHttpMessageHandler handler) =>
        (await CreatedThings(handler)).Where(thing => thing.GetProperty("name").GetString()!.StartsWith("NodeRun ", StringComparison.Ordinal)).ToList();

    [Fact]
    public async Task SetNodeRunStatusAsync_FirstTime_CreatesTheNodeRunAndAttachesItToTheRun()
    {
        var (gateway, handler) = NewGateway();
        var runId = await AStartedRunAsync(gateway);
        var writesBefore = WritesTo(handler).Count;

        await gateway.SetNodeRunStatusAsync(
            runId, Target, "Echo", RunStatus.Running, error: null, CancellationToken.None);

        var created = (await CreatedNodeRuns(handler)).Single();
        var nodeRunId = created.GetProperty("id").GetGuid();
        created.GetProperty("name").GetString().Should().Be("NodeRun Echo");
        created.GetProperty("properties").GetProperty("status").GetProperty("value").GetString()
            .Should().Be(RunStatus.Running);
        var fragment = WritesTo(handler).Skip(writesBefore).Should().ContainSingle("the node run and its relationships are taken or refused together").Subject;
        Ends(await ReadJson(fragment), "relationships").Should().BeEquivalentTo(
            [(nodeRunId, PredicateId, NodeRunArchetypeId), (runId, HoldsNodeRunPredicateId, nodeRunId), (nodeRunId, NodeRunOfPredicateId, Target)]);
    }

    // A NodeRun is created before its first status is known to be its last, and an error arrives only on a
    // failure — so the Thing declares both, or the transition that fails has nowhere to write.
    [Fact]
    public async Task SetNodeRunStatusAsync_WritesEveryPropertyAsATypedEnvelope()
    {
        var (gateway, handler) = NewGateway();

        await gateway.SetNodeRunStatusAsync(
            await AStartedRunAsync(gateway), Guid.NewGuid(), "Echo", RunStatus.Running, error: null, CancellationToken.None,
            index: 0, total: 2);

        var written = (await CreatedNodeRuns(handler)).Single()
            .GetProperty("properties").EnumerateObject().ToList();
        written.Select(property => property.Name)
            .Should().BeEquivalentTo(["status", "error", "index", "total",
                ModelNames.StartedUtc, ModelNames.FinishedUtc, ModelNames.Outputs, ModelNames.Attempts, ModelNames.Decision]);
        foreach (var property in written)
            property.Value.GetProperty("typeInfo").GetString().Should().Be("vos.String");
    }

    private static (MyceliumGateway Gateway, MockHttpMessageHandler Handler, Action<bool> SetAway) AGatewayWhoseBrokerCanBeAway(TimeProvider? clock = null)
    {
        var broker = new BrokerApplyingItsWriteRules();
        var away = false;
        var (gateway, handler) = NewGateway(request => away && request.RequestUri!.AbsolutePath == "/api/model/fragment"
            ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
            : broker.Respond(request), clock: clock);
        return (gateway, handler, value => away = value);
    }

    [Fact]
    public async Task Bug10789_a_node_run_whose_first_write_failed_is_written_whole_with_its_next_status_and_the_time_it_started()
    {
        var nodeId = Guid.NewGuid();
        var clock = AnchoredAtTheStartOf2030();
        var (gateway, handler, setAway) = AGatewayWhoseBrokerCanBeAway(clock);
        var runId = await AStartedRunAsync(gateway);
        setAway(true);
        var starting = () => gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        await starting.Should().ThrowAsync<Exception>();
        setAway(false);
        clock.AnchorTo(new DateTimeOffset(2031, 1, 1, 0, 0, 0, TimeSpan.Zero), rate: 1.0);

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Succeeded, null, CancellationToken.None);

        var fragment = await ReadJson(WritesTo(handler).Last());
        var written = fragment.GetProperty("things").EnumerateArray().Single();
        var nodeRunId = written.GetProperty("id").GetGuid();
        Ends(fragment, "relationships").Select(edge => (edge.Item1, edge.Item3)).Should().Contain([(runId, nodeRunId), (nodeRunId, nodeId)]).And.HaveCount(3);
        Stamp(written, ModelNames.StartedUtc).Should().StartWith("2030-01-01");
        Stamp(written, ModelNames.FinishedUtc).Should().StartWith("2031-01-01");
    }

    [Fact]
    public async Task Bug10789_once_a_later_status_wrote_the_node_run_whole_the_next_one_is_a_change()
    {
        var nodeId = Guid.NewGuid();
        var (gateway, handler, setAway) = AGatewayWhoseBrokerCanBeAway();
        var runId = await AStartedRunAsync(gateway);
        setAway(true);
        var starting = () => gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        await starting.Should().ThrowAsync<Exception>();
        setAway(false);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Trying, null, CancellationToken.None);

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Succeeded, null, CancellationToken.None);

        Ends(await ReadJson(WritesTo(handler).Last()), "relationships").Should().BeEmpty();
    }

    [Fact]
    public async Task Bug10789_an_attempt_recorded_before_the_node_run_was_written_names_the_node_run_and_its_count_is_not_blanked()
    {
        var nodeId = Guid.NewGuid();
        var noon = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var (gateway, handler, setAway) = AGatewayWhoseBrokerCanBeAway();
        var runId = await AStartedRunAsync(gateway);
        setAway(true);
        var starting = () => gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        await starting.Should().ThrowAsync<Exception>();
        setAway(false);

        await gateway.RecordAttemptAsync(runId, nodeId, null, new AttemptRecord(1, noon, noon.AddSeconds(1), RunStatus.Failed, null), CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Trying, null, CancellationToken.None);

        var attempted = await ReadJson(WritesTo(handler)[^2]);
        attempted.GetProperty("things").EnumerateArray().Select(thing => thing.GetProperty("name").GetString()).Should().Contain("NodeRun Echo");
        var whole = await ReadJson(WritesTo(handler).Last());
        whole.GetProperty("things").EnumerateArray().Single().GetProperty("properties").TryGetProperty(ModelNames.Attempts, out _).Should().BeFalse();
    }

    [Fact]
    public async Task A_step_that_reports_after_its_run_was_released_changes_its_node_run_and_the_run_is_not_remembered_again()
    {
        var nodeId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        var runId = await AStartedRunAsync(gateway);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        var goingOnBeforeTheEnd = gateway.RunsGoingOn;
        await gateway.SetRunStatusAsync(runId, RunStatus.Cancelled, CancellationToken.None);

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Succeeded, null, CancellationToken.None);

        goingOnBeforeTheEnd.Should().Be(1);
        gateway.RunsGoingOn.Should().Be(0);
        var late = await ReadJson(WritesTo(handler).Last());
        Ends(late, "relationships").Should().BeEmpty();
        late.GetProperty("things").EnumerateArray().Single().GetProperty("properties").EnumerateObject().Select(property => property.Name)
            .Should().BeEquivalentTo([ModelNames.Status, ModelNames.FinishedUtc]);
    }

    [Fact]
    public async Task A_run_owing_a_report_is_remembered_until_it_is_released_and_a_refused_one_never()
    {
        var (gateway, _) = NewGateway();
        var runId = Guid.NewGuid();
        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None, refusal: "Pipeline is invalid.");
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None, callRecordId: Guid.NewGuid());
        await gateway.SetRunStatusAsync(runId, RunStatus.Succeeded, CancellationToken.None, heldUntilReported: true);
        var goingOnWhileTheReportIsOwed = gateway.RunsGoingOn;

        await gateway.ReleaseRunAsync(runId, CancellationToken.None);

        goingOnWhileTheReportIsOwed.Should().Be(1);
        gateway.RunsGoingOn.Should().Be(0);
    }

    [Theory]
    [InlineData(RunStatus.Running, RunStatus.Running, 1)]
    [InlineData(RunStatus.Failed, RunStatus.Interrupted, 1)]
    [InlineData(RunStatus.Succeeded, RunStatus.Succeeded, 0)]
    public async Task A_run_read_back_is_remembered_with_its_node_runs_only_while_it_can_go_on(string status, string nodeStatus, int remembered)
    {
        var (runId, pipelineId, nodeId, keepsNodeRunId, runForId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var roles = RunRecordRoles(keepsNodeRunId, HoldsAttemptPredicateId, runForId);
        var (before, writing) = NewGateway();
        await before.CreateRunAsync(runId, pipelineId, CancellationToken.None);
        await before.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        var nodeRunId = (await CreatedNodeRuns(writing)).Single().GetProperty("id").GetGuid();
        static object Text(string value) => new { typeInfo = "vos.String", value };
        object Relates(Guid subject, Guid predicate, Guid target) => new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target };
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new object[]
                {
                    new { id = runId, name = "PipelineRun", properties = new { status = Text(status) } },
                    new { id = pipelineId, name = "Reservoir check", properties = new { } },
                    new { id = nodeRunId, name = "NodeRun Echo", properties = new { status = Text(nodeStatus) } },
                    new { id = keepsNodeRunId, name = "keepsNodeRun", properties = new { } },
                    new { id = runForId, name = "runFor", properties = new { } },
                }.Concat(roles.Things),
                relationships = new[]
                {
                    Relates(runId, keepsNodeRunId, nodeRunId), Relates(runId, runForId, pipelineId), Relates(nodeRunId, NodeRunOfPredicateId, nodeId),
                }.Concat(roles.Relationships),
            },
        });
        var (restarted, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Content!.ReadAsStringAsync().Result.Contains(runId.ToString())
                ? Json(HttpStatusCode.OK, snapshot)
                : RespondLikeAModelThatBindsItsRoles(request));

        await restarted.ReadRunRecordAsync(runId, CancellationToken.None);
        await restarted.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Succeeded, null, CancellationToken.None);

        restarted.RunsGoingOn.Should().Be(remembered);
        Ends(await ReadJson(WritesTo(handler).Single()), "relationships").Should().BeEmpty("the node run is already in the model");
    }

    // The animation in the browser watches one Thing change status; a second create would show as a
    // separate node rather than the same one moving on.
    [Fact]
    public async Task SetNodeRunStatusAsync_SecondTime_ChangesTheSameNodeRunRatherThanCreatingAnother()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Succeeded, null, CancellationToken.None);

        var nodeRunId = (await CreatedThings(handler)).Select(thing => thing.GetProperty("id").GetGuid()).Distinct()
            .Should().ContainSingle("the change names the node run it created").Subject;
        (await PropertiesWrittenSinceCreation(handler, nodeRunId)).Should().Contain(("status", RunStatus.Succeeded));
    }

    [Fact]
    public async Task SetNodeRunStatusAsync_WhenItFails_RecordsTheErrorAlongsideTheStatus()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Failed, "boom", CancellationToken.None);

        var nodeRunId = (await CreatedThings(handler)).First().GetProperty("id").GetGuid();
        (await PropertiesWrittenSinceCreation(handler, nodeRunId)).Should()
            .Contain((ModelNames.Status, RunStatus.Failed)).And.Contain((ModelNames.Error, "boom"));
    }

    // The broker commits each request on its own, and a caller holds its connection open while a run writes its state changes.
    [Fact]
    public async Task SetNodeRunStatusAsync_SecondTime_WritesTheWholeChangeInOneRequest()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Assess", RunStatus.Running, null, CancellationToken.None);
        var writtenBefore = handler.Requests.Count;
        var outputs = new Dictionary<string, JsonElement> { ["chosen"] = JsonSerializer.SerializeToElement("left") };

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Assess", RunStatus.Failed, "boom", CancellationToken.None,
            outputs: outputs, decision: Guid.NewGuid());

        var change = handler.Requests.Skip(writtenBefore).Should().ContainSingle().Subject;
        change.RequestUri!.AbsolutePath.Should().Be("/api/model/fragment");
        (await ReadJson(change)).GetProperty("relationships").EnumerateArray().Should().BeEmpty();
        var nodeRunId = (await CreatedThings(handler)).First().GetProperty("id").GetGuid();
        (await PropertiesWrittenSinceCreation(handler, nodeRunId)).Select(written => written.Name).Should().BeEquivalentTo(
            [ModelNames.Status, ModelNames.Error, ModelNames.FinishedUtc, ModelNames.Outputs, ModelNames.Decision]);
    }

    [Fact]
    public async Task SetRunStatusAsync_WritesTheWholeChangeInOneRequest()
    {
        var runId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        var writtenBefore = handler.Requests.Count;

        await gateway.SetRunStatusAsync(runId, RunStatus.Failed, CancellationToken.None, "boom");

        await TheOnlyRequestAfter(handler, writtenBefore);
        (await PropertiesWrittenSinceCreation(handler, runId)).Select(written => written.Name).Should().BeEquivalentTo(
            [ModelNames.Status, ModelNames.Error, ModelNames.FinishedUtc]);
    }

    // A fan-out gives each item its own NodeRun, so the browser shows one per item rather than one
    // that keeps changing.
    [Fact]
    public async Task SetNodeRunStatusAsync_ForAFanOut_KeepsEachItemSeparate()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None, index: 0, total: 2);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None, index: 1, total: 2);

        (await CreatedThings(handler)).Select(nodeRun => nodeRun.GetProperty("name").GetString())
            .Should().BeEquivalentTo(["NodeRun Echo #0", "NodeRun Echo #1"]);
    }

    private static ModelClock AnchoredAtTheStartOf2030()
    {
        var clock = new ModelClock();
        clock.AnchorTo(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero), rate: 1.0);
        return clock;
    }

    [Fact]
    public async Task A_run_and_its_node_run_are_stamped_from_the_model_clock_when_they_start_and_finish()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var (gateway, handler) = NewGateway(clock: AnchoredAtTheStartOf2030());

        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Succeeded, null, CancellationToken.None);
        await gateway.SetRunStatusAsync(runId, RunStatus.Succeeded, CancellationToken.None);

        var created = await CreatedThings(handler);
        var nodeRunId = created[1].GetProperty("id").GetGuid();
        var stamps = new[]
        {
            Stamp(created[0], ModelNames.StartedUtc),
            Stamp(created[1], ModelNames.StartedUtc),
            (await PropertiesWrittenSinceCreation(handler, nodeRunId)).Single(written => written.Name == ModelNames.FinishedUtc).Value,
            (await PropertiesWrittenSinceCreation(handler, runId)).Single(written => written.Name == ModelNames.FinishedUtc).Value,
        };
        stamps.Should().AllSatisfy(stamp => stamp.Should().StartWith("2030-01-01"));
    }

    [Fact]
    public async Task A_run_refused_at_its_start_and_a_node_run_finished_at_its_first_status_are_stamped_from_the_model_clock()
    {
        var (gateway, handler) = NewGateway(clock: AnchoredAtTheStartOf2030());

        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None, refusal: "Pipeline is invalid.");
        await gateway.SetNodeRunStatusAsync(await AStartedRunAsync(gateway), Guid.NewGuid(), "Echo", RunStatus.Failed, "the service was away", CancellationToken.None);

        var refused = (await CreatedThings(handler))[0];
        var failed = (await CreatedNodeRuns(handler)).Single();
        new[] { Stamp(refused, ModelNames.FinishedUtc), Stamp(failed, ModelNames.StartedUtc), Stamp(failed, ModelNames.FinishedUtc) }
            .Should().AllSatisfy(stamp => stamp.Should().StartWith("2030-01-01"));
    }

    private static string? Stamp(JsonElement created, string property) =>
        created.GetProperty("properties").GetProperty(property).GetProperty("value").GetString();

    [Fact]
    public async Task SetRunStatusAsync_WritesTheStatusOnTheRun()
    {
        var runId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);

        await gateway.SetRunStatusAsync(runId, RunStatus.Succeeded, CancellationToken.None);

        var written = await PropertiesWrittenSinceCreation(handler, runId);
        written.Should().Contain(("status", RunStatus.Succeeded));
        written.Select(w => w.Name).Should().Contain(ModelNames.FinishedUtc);
    }

    // A record read back by a trace or a resumed run needs what the run was asked and when it ended; both
    // are declared at creation, because the property route sets only what a Thing already carries.
    [Fact]
    public async Task CreateRunAsync_KeepsTheParameters_AndDeclaresTheFinish()
    {
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None,
            parameters: JsonSerializer.SerializeToElement(new { greeting = "hello" }));

        var properties = (await CreatedThings(handler)).Single().GetProperty("properties");
        properties.GetProperty(ModelNames.Parameters).GetProperty("value").GetString().Should().Be("""{"greeting":"hello"}""");
        properties.GetProperty(ModelNames.FinishedUtc).GetProperty("value").ValueKind.Should().Be(JsonValueKind.Null);
        properties.GetProperty(ModelNames.StartedUtc).GetProperty("value").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Waiting_is_written_with_the_outputs_but_is_not_a_finish_for_a_node_run_or_a_run()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        var outputs = new Dictionary<string, JsonElement> { ["notice"] = JsonSerializer.SerializeToElement("sent") };

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Review", RunStatus.Running, null, CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Review", RunStatus.Waiting, null, CancellationToken.None, outputs: outputs);
        await gateway.SetRunStatusAsync(runId, RunStatus.Waiting, CancellationToken.None);

        var nodeRunId = (await CreatedThings(handler))
            .Select(body => body.GetProperty("id").GetGuid()).Single(id => id != runId);
        var nodeRunWritten = await PropertiesWrittenSinceCreation(handler, nodeRunId);
        nodeRunWritten.Should().Contain((ModelNames.Outputs, """{"notice":"sent"}"""));
        nodeRunWritten.Select(w => w.Name).Should().NotContain(ModelNames.FinishedUtc);
        (await PropertiesWrittenSinceCreation(handler, runId)).Select(w => w.Name).Should().NotContain(ModelNames.FinishedUtc);
    }

    [Fact]
    public async Task Trying_between_attempts_is_not_a_finish_for_a_node_run()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Trying, "the service was away", CancellationToken.None);

        var nodeRunId = (await CreatedThings(handler))
            .Select(body => body.GetProperty("id").GetGuid()).Single(id => id != runId);
        var nodeRunWritten = await PropertiesWrittenSinceCreation(handler, nodeRunId);
        nodeRunWritten.Should().Contain((ModelNames.Status, RunStatus.Trying));
        nodeRunWritten.Select(w => w.Name).Should().NotContain(ModelNames.FinishedUtc);
    }

    [Fact]
    public async Task ReadStopDeliveryAsync_IsAStopOnlyForARelationshipWrittenAlongTheConnectionTheRunStoppingRoleBinds()
    {
        var stopsConnection = Guid.NewGuid();
        var alongStops = Guid.NewGuid();
        var alongAnother = Guid.NewGuid();
        var (gateway, _) = NewGateway(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith(alongStops.ToString(), StringComparison.Ordinal))
                return Json(HttpStatusCode.OK, $$"""{"Id":"{{alongStops}}","PredicateId":"{{stopsConnection}}"}""");
            if (path.EndsWith(alongAnother.ToString(), StringComparison.Ordinal))
                return Json(HttpStatusCode.OK, $$"""{"Id":"{{alongAnother}}","PredicateId":"{{Guid.NewGuid()}}"}""");
            if (path == "/api/snapshots" && request.Method == HttpMethod.Post)
                return BoundSnapshot(PipelineRoles.RunStopping, stopsConnection);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        (await gateway.ReadStopDeliveryAsync(alongStops, CancellationToken.None)).Should().Be(StopDelivery.NotYetAnswered);
        (await gateway.ReadStopDeliveryAsync(alongAnother, CancellationToken.None)).Should().Be(StopDelivery.NotAStop);
        (await gateway.ReadStopDeliveryAsync(Guid.NewGuid(), CancellationToken.None)).Should().Be(StopDelivery.NotAStop);
    }

    [Fact]
    public async Task ReadStopDeliveryAsync_IsAnsweredForAStopCarryingTheAnsweredMark()
    {
        var stopsConnection = Guid.NewGuid();
        var answeredStop = Guid.NewGuid();
        var (gateway, _) = NewGateway(request =>
        {
            if (request.RequestUri!.AbsolutePath == $"/api/relationships/{answeredStop}")
                return Json(HttpStatusCode.OK,
                    $$$"""{"Id":"{{{answeredStop}}}","PredicateId":"{{{stopsConnection}}}","Properties":{"{{{ModelNames.AnsweredUtc}}}":"2030-01-01T00:00:00Z"}}""");
            if (request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post)
                return BoundSnapshot(PipelineRoles.RunStopping, stopsConnection);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        (await gateway.ReadStopDeliveryAsync(answeredStop, CancellationToken.None)).Should().Be(StopDelivery.Answered);
    }

    [Fact]
    public async Task MarkStopAnsweredAsync_WritesTheInstantOntoTheStopRelationshipAsADateTime()
    {
        var stop = Guid.NewGuid();
        var answered = new DateTimeOffset(2030, 1, 1, 9, 30, 0, TimeSpan.Zero);
        var (gateway, handler) = NewGateway(_ => new HttpResponseMessage(HttpStatusCode.OK),
            clock: new Microsoft.Extensions.Time.Testing.FakeTimeProvider(answered));

        await gateway.MarkStopAnsweredAsync(stop, CancellationToken.None);

        var body = await ReadJson(RequestsTo(handler, $"/api/relationships/{stop}/properties", HttpMethod.Put).Single());
        body.GetProperty("name").GetString().Should().Be(ModelNames.AnsweredUtc);
        body.GetProperty("type").GetString().Should().Be("vos.DateTime");
        DateTimeOffset.Parse(body.GetProperty("value").GetString()!).Should().Be(answered);
    }

    [Fact]
    public async Task ReadStopDeliveryAsync_ReadsTheRunStoppingRoleOfTheModelTheWorkInHandIsFor()
    {
        var (firstStops, secondStops) = (Guid.NewGuid(), Guid.NewGuid());
        var (alongFirst, alongSecond) = (Guid.NewGuid(), Guid.NewGuid());
        var (firstModel, secondModel) = (TestTokens.For(Guid.NewGuid()), TestTokens.For(Guid.NewGuid()));
        var (gateway, _) = NewGateway(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith(alongFirst.ToString(), StringComparison.Ordinal))
                return Json(HttpStatusCode.OK, $$"""{"Id":"{{alongFirst}}","PredicateId":"{{firstStops}}"}""");
            if (path.EndsWith(alongSecond.ToString(), StringComparison.Ordinal))
                return Json(HttpStatusCode.OK, $$"""{"Id":"{{alongSecond}}","PredicateId":"{{secondStops}}"}""");
            if (path == "/api/snapshots" && request.Method == HttpMethod.Post)
                return BoundSnapshot(PipelineRoles.RunStopping, request.Headers.Authorization?.Parameter == secondModel ? secondStops : firstStops);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var (stopInFirst, stopInSecond) = (StopDelivery.NotAStop, StopDelivery.NotAStop);
        await MyceliumModelToken.ActingForAsync(firstModel, async () => stopInFirst = await gateway.ReadStopDeliveryAsync(alongFirst, CancellationToken.None));
        await MyceliumModelToken.ActingForAsync(secondModel, async () => stopInSecond = await gateway.ReadStopDeliveryAsync(alongSecond, CancellationToken.None));

        stopInFirst.Should().Be(StopDelivery.NotYetAnswered);
        stopInSecond.Should().Be(StopDelivery.NotYetAnswered, "the second model binds the role to its own predicate");
    }

    [Fact]
    public async Task SetRunStatusAsync_HoldsEachModelsRunAlongThePredicateThatModelBindsToHoldRunsAlong()
    {
        var (firstHas, secondHas) = (Guid.NewGuid(), Guid.NewGuid());
        var (firstRun, secondRun) = (Guid.NewGuid(), Guid.NewGuid());
        var (firstModel, secondModel) = (TestTokens.For(Guid.NewGuid()), TestTokens.For(Guid.NewGuid()));
        var (gateway, handler) = NewGateway(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post)
            {
                var selector = request.Content!.ReadAsStringAsync().Result;
                if (selector.Contains(PipelineRoles.Orchestrator.Id.ToString())) return BoundSnapshot(PipelineRoles.Orchestrator, OrchestratorId);
                if (selector.Contains(PipelineRoles.HoldsRun.Id.ToString()))
                    return BoundSnapshot(PipelineRoles.HoldsRun, request.Headers.Authorization?.Parameter == secondModel ? secondHas : firstHas);
            }
            return RespondLikeAModelThatBindsItsRoles(request);
        });

        await MyceliumModelToken.ActingForAsync(firstModel, () => gateway.SetRunStatusAsync(firstRun, RunStatus.Running, CancellationToken.None));
        await MyceliumModelToken.ActingForAsync(secondModel, () => gateway.SetRunStatusAsync(secondRun, RunStatus.Running, CancellationToken.None));

        var held = new List<(Guid, Guid, Guid)>();
        foreach (var fragment in RequestsTo(handler, "/api/model/fragment", HttpMethod.Post))
            held.AddRange((await ReadJson(fragment)).GetProperty("relationships").EnumerateArray()
                .Select(edge => (edge.GetProperty("subject").GetGuid(), edge.GetProperty("predicate").GetGuid(), edge.GetProperty("target").GetGuid())));
        held.Should().Equal((OrchestratorId, firstHas, firstRun), (OrchestratorId, secondHas, secondRun));
    }

    [Theory]
    [InlineData(RunStatus.Queued)]
    [InlineData(RunStatus.Running)]
    [InlineData(RunStatus.Waiting)]
    [InlineData(RunStatus.Trying)]
    public async Task StopRequestedAsync_ReadsTheReasonAndTheRunsNotYetFinishedAboutTheTarget(string unfinished)
    {
        var request = Guid.NewGuid();
        var plot = Guid.NewGuid();
        var unfinishedRun = Guid.NewGuid();
        var finishedRun = Guid.NewGuid();
        var runWithNoStatus = Guid.NewGuid();
        var runThatAsked = Guid.NewGuid();
        var requestedBy = Guid.NewGuid();
        var runArchetype = Guid.NewGuid();
        var about = Guid.NewGuid();
        var binds = Guid.NewGuid();
        var stopKind = Guid.NewGuid();
        var isPredicate = Guid.NewGuid();
        object Thing(Guid id, string name, object properties, object? overrides = null) =>
            new { id, name, isArchetype = false, properties, inheritedOverrides = overrides, states = Array.Empty<string>() };
        object Edge(Guid subject, Guid predicate, Guid target) =>
            new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target, properties = new { } };
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new[]
                {
                    Thing(request, "Stop request", new { }, new Dictionary<string, object>
                    {
                        [stopKind.ToString()] = new { sourceName = "StopRequest", properties = new { reason = new { value = "site withdrawn", typeInfo = "vos.String" } } },
                    }),
                    Thing(plot, "Plot 7", new { }),
                    Thing(unfinishedRun, "PipelineRun a", new { status = new { value = unfinished, typeInfo = "vos.String" } }),
                    Thing(finishedRun, "PipelineRun b", new { status = new { value = RunStatus.Succeeded, typeInfo = "vos.String" } }),
                    Thing(runWithNoStatus, "PipelineRun c", new { }),
                    Thing(runThatAsked, "PipelineRun d", new { status = new { value = unfinished, typeInfo = "vos.String" } }),
                    Thing(PipelineRoles.RequestedBy.Id, "requestedBy role", new { }),
                    Thing(requestedBy, "requestedBy", new { }),
                    Thing(binds, ModelNames.Binds, new { }),
                    Thing(PipelineRoles.RunSubject.Id, "runSubject role", new { }),
                    Thing(PipelineRoles.PipelineRun.Id, "pipelineRun role", new { }),
                    Thing(about, "about", new { }),
                    Thing(runArchetype, "PipelineRun", new { }),
                    Thing(isPredicate, PlatformPredicates.Is, new { }),
                },
                relationships = new[]
                {
                    Edge(PipelineRoles.RunSubject.Id, binds, about),
                    Edge(PipelineRoles.PipelineRun.Id, binds, runArchetype),
                    Edge(unfinishedRun, about, plot),
                    Edge(finishedRun, about, plot),
                    Edge(runWithNoStatus, about, plot),
                    Edge(runThatAsked, about, plot),
                    Edge(PipelineRoles.RequestedBy.Id, binds, requestedBy),
                    Edge(request, requestedBy, runThatAsked),
                    Edge(unfinishedRun, isPredicate, runArchetype),
                },
            },
        });
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, snapshot));

        var stop = await gateway.StopRequestedAsync(request, plot, CancellationToken.None);

        stop.Should().BeEquivalentTo(new StopRequested(request, "site withdrawn", [unfinishedRun]));
        (await gateway.StopRequestedAsync(request, unfinishedRun, CancellationToken.None)).Runs.Should().Equal(unfinishedRun);
    }

    [Theory]
    [InlineData("""{"error":"Range 'decided' does not judge 'Plot 7'"}""", "Range 'decided' does not judge 'Plot 7'")]
    [InlineData("not a reason", "HTTP 400")]
    public async Task SetNodeRunStatusAsync_AWatchThePlatformRefuses_FailsWithItsReasonOrItsStatus(string body, string reason)
    {
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath == "/api/model/fragment"
            ? new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(body) }
            : RespondLikeAModelThatBindsItsRoles(request));

        var waiting = () => gateway.SetNodeRunStatusAsync(Guid.NewGuid(), Guid.NewGuid(), "Review", RunStatus.Waiting, null, CancellationToken.None,
            watch: new Watch(Guid.NewGuid(), Guid.NewGuid()));

        (await waiting.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().EndWith(reason);
    }

    private static async Task<IReadOnlyList<JsonElement>> Fragments(MockHttpMessageHandler handler) =>
        await Task.WhenAll(RequestsTo(handler, "/api/model/fragment", HttpMethod.Post).Select(ReadJson));

    private static IEnumerable<(Guid, Guid, Guid)> Ends(JsonElement fragment, string list) =>
        fragment.TryGetProperty(list, out var edges) && edges.ValueKind == JsonValueKind.Array
            ? edges.EnumerateArray().Select(edge => (edge.GetProperty("subject").GetGuid(), edge.GetProperty("predicate").GetGuid(), edge.GetProperty("target").GetGuid()))
            : [];

    [Fact]
    public async Task SetNodeRunStatusAsync_Waiting_WritesBothRelationshipsOfTheWatchInTheStatusFragment()
    {
        var plot = Guid.NewGuid();
        var decided = Guid.NewGuid();
        var (gateway, handler) = NewGateway(RespondLikeAModelThatBindsItsRoles);
        await gateway.SetNodeRunStatusAsync(Guid.NewGuid(), Guid.NewGuid(), "Review", RunStatus.Running, null, CancellationToken.None);

        await gateway.SetNodeRunStatusAsync(Guid.NewGuid(), Guid.NewGuid(), "Review", RunStatus.Waiting, null, CancellationToken.None, watch: new Watch(plot, decided));

        var waiting = (await Fragments(handler)).Last();
        var nodeRun = waiting.GetProperty("things").EnumerateArray().Single().GetProperty("id").GetGuid();
        Ends(waiting, "relationships").Should().Contain([(nodeRun, AwaitsPredicateId, plot), (nodeRun, WatchesPredicateId, decided)]);
        Ends(waiting, "retractions").Should().BeEmpty();
    }

    [Fact]
    public async Task SetNodeRunStatusAsync_Waiting_WritesTheInstantTheWaitFailsAtWithItsWatch()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var until = new DateTimeOffset(2030, 6, 1, 13, 30, 0, TimeSpan.Zero);
        var (gateway, handler) = NewGateway(RespondLikeAModelThatBindsItsRoles);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Review", RunStatus.Running, null, CancellationToken.None);

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Review", RunStatus.Waiting, null, CancellationToken.None,
            watch: new Watch(Guid.NewGuid(), Guid.NewGuid(), until));

        var waiting = (await Fragments(handler)).Last();
        var properties = waiting.GetProperty("things").EnumerateArray().Single().GetProperty("properties");
        properties.GetProperty(ModelNames.WaitsUntil).GetProperty("value").GetString().Should().Be(until.ToString("o"));
        Ends(waiting, "relationships").Should().HaveCount(2, "the deadline travels in the write that places the watch");
    }

    [Fact]
    public async Task Bug10353_SetNodeRunStatusAsync_Waiting_WritesARealTimeDeadlineUnderItsOwnName()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var until = new DateTimeOffset(2026, 12, 14, 9, 30, 0, TimeSpan.Zero);
        var (gateway, handler) = NewGateway(RespondLikeAModelThatBindsItsRoles);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Review", RunStatus.Running, null, CancellationToken.None);

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Review", RunStatus.Waiting, null, CancellationToken.None,
            watch: new Watch(Guid.NewGuid(), Guid.NewGuid(), RealUntil: until));

        var waiting = (await Fragments(handler)).Last();
        var properties = waiting.GetProperty("things").EnumerateArray().Single().GetProperty("properties");
        properties.TryGetProperty(ModelNames.WaitsUntilRealTime, out var written).Should().BeTrue("a real instant is not a model instant");
        written.GetProperty("value").GetString().Should().Be(until.ToString("o"));
        properties.TryGetProperty(ModelNames.WaitsUntil, out _).Should().BeFalse();
    }

    [Fact]
    public async Task SetNodeRunStatusAsync_AnyOtherStatus_RetractsTheWatchInTheSameFragment()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var plot = Guid.NewGuid();
        var decided = Guid.NewGuid();
        var (gateway, handler) = NewGateway(RespondLikeAModelThatBindsItsRoles);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Review", RunStatus.Running, null, CancellationToken.None);

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Review", RunStatus.Cancelled, "withdrawn", CancellationToken.None, watch: new Watch(plot, decided));

        var cancelled = (await Fragments(handler)).Last();
        var nodeRun = cancelled.GetProperty("things").EnumerateArray().Single().GetProperty("id").GetGuid();
        Ends(cancelled, "retractions").Should().Equal((nodeRun, AwaitsPredicateId, plot), (nodeRun, WatchesPredicateId, decided));
        Ends(cancelled, "relationships").Should().BeEmpty();
    }

    [Theory]
    [InlineData("Completed", null, WaitAnswer.Done)]
    [InlineData("Completed", "the service answered HTTP 500", WaitAnswer.Done)]
    [InlineData("Pending", null, WaitAnswer.Underway)]
    [InlineData("Failed", null, WaitAnswer.Underway)]
    [InlineData(null, null, WaitAnswer.None)]
    [InlineData(null, null, WaitAnswer.None, true)]
    public async Task ListHeldRunsAsync_ListsEachWaitingNodeRunsWatchAndHowFarThePlatformsAnswerGot(string? callState, string? callFailedWith,
        WaitAnswer answer, bool realTime = false)
    {
        var until = new DateTimeOffset(2030, 6, 1, 13, 30, 0, TimeSpan.Zero);
        var run = Guid.NewGuid();
        var nodeRun = Guid.NewGuid();
        var node = Guid.NewGuid();
        var plot = Guid.NewGuid();
        var decided = Guid.NewGuid();
        var binds = Guid.NewGuid();
        var keepsRun = Guid.NewGuid();
        var keepsNodeRun = Guid.NewGuid();
        var handledBy = Guid.NewGuid();
        object Thing(Guid id, string name, object properties) => new { id, name, isArchetype = false, properties, states = Array.Empty<string>() };
        object Edge(Guid subject, Guid predicate, Guid target, object? properties = null) =>
            new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target, properties = properties ?? new { } };
        var edges = new List<object>
        {
            Edge(PipelineRoles.Orchestrator.Id, binds, OrchestratorId),
            Edge(PipelineRoles.AwaitedThing.Id, binds, AwaitsPredicateId),
            Edge(PipelineRoles.StateWatch.Id, binds, WatchesPredicateId),
            Edge(PlatformRoles.CallRecord.Id, binds, handledBy),
            Edge(PipelineRoles.HoldsRun.Id, binds, keepsRun),
            Edge(PipelineRoles.HoldsNodeRun.Id, binds, keepsNodeRun),
            Edge(PipelineRoles.NodeRunOf.Id, binds, NodeRunOfPredicateId),
            Edge(OrchestratorId, keepsRun, run),
            Edge(run, keepsNodeRun, nodeRun),
            Edge(nodeRun, NodeRunOfPredicateId, node),
            Edge(nodeRun, AwaitsPredicateId, plot),
            Edge(nodeRun, WatchesPredicateId, decided),
        };
        var recordProperties = new Dictionary<string, object>();
        if (callState is not null) recordProperties["__CallState"] = new { value = callState, typeInfo = "vos.String" };
        if (callFailedWith is not null) recordProperties[ModelNames.CallFailedWith] = new { value = callFailedWith, typeInfo = "vos.String" };
        if (callState is not null)
            edges.Add(Edge(plot, handledBy, nodeRun, recordProperties));
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new[]
                {
                    Thing(PipelineRoles.Orchestrator.Id, "orchestrator role", new { }),
                    Thing(PipelineRoles.AwaitedThing.Id, "awaitedThing role", new { }),
                    Thing(PipelineRoles.StateWatch.Id, "stateWatch role", new { }),
                    Thing(PlatformRoles.CallRecord.Id, "callRecord role", new { }),
                    Thing(PipelineRoles.HoldsRun.Id, "holdsRun role", new { }),
                    Thing(PipelineRoles.HoldsNodeRun.Id, "holdsNodeRun role", new { }),
                    Thing(PipelineRoles.NodeRunOf.Id, "nodeRunOf role", new { }),
                    Thing(NodeRunOfPredicateId, "recordsStep", new { }),
                    Thing(binds, ModelNames.Binds, new { }),
                    Thing(keepsRun, "keepsRun", new { }),
                    Thing(keepsNodeRun, "keepsNodeRun", new { }),
                    Thing(OrchestratorId, "Phloem", new { }),
                    Thing(AwaitsPredicateId, "awaits", new { }),
                    Thing(WatchesPredicateId, "watches", new { }),
                    Thing(handledBy, "handledBy", new { }),
                    Thing(run, "PipelineRun", new { status = new { value = RunStatus.Waiting, typeInfo = "vos.String" } }),
                    Thing(nodeRun, "NodeRun Review", new Dictionary<string, object>
                    {
                        ["status"] = new { value = RunStatus.Waiting, typeInfo = "vos.String" },
                        [realTime ? ModelNames.WaitsUntilRealTime : ModelNames.WaitsUntil] = new { value = until.ToString("o"), typeInfo = "vos.String" },
                    }),
                },
                relationships = edges,
            },
        });
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.OK, snapshot));

        var waits = (await gateway.ListHeldRunsAsync(CancellationToken.None)).Waits;

        var watch = realTime ? new Watch(plot, decided, RealUntil: until) : new Watch(plot, decided, until);
        waits.Should().Equal(new HeldWait(run, node, watch, answer, callFailedWith));
    }

    [Fact]
    public async Task ResumeFromWaitAsync_EndsTheWaitAndSetsTheRunRunningInOneFragment()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var plot = Guid.NewGuid();
        var decided = Guid.NewGuid();
        var (gateway, handler) = NewGateway(RespondLikeAModelThatBindsItsRoles);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Review", RunStatus.Running, null, CancellationToken.None);
        var before = (await Fragments(handler)).Count;
        var outputs = new Dictionary<string, JsonElement> { ["notice"] = JsonSerializer.SerializeToElement("sent for review") };

        await gateway.ResumeFromWaitAsync(runId, nodeId, "Review", outputs, null, new Watch(plot, decided), CancellationToken.None);

        var fragments = await Fragments(handler);
        fragments.Should().HaveCount(before + 1);
        var resumed = fragments.Last();
        var things = resumed.GetProperty("things").EnumerateArray().ToDictionary(thing => thing.GetProperty("id").GetGuid(), thing => thing.GetProperty("properties"));
        var nodeRun = things.Keys.Single(id => id != runId);
        things[nodeRun].GetProperty(ModelNames.Status).GetProperty("value").GetString().Should().Be(RunStatus.Succeeded);
        things[nodeRun].GetProperty(ModelNames.Outputs).GetProperty("value").GetString().Should().Be("""{"notice":"sent for review"}""");
        things[runId].GetProperty(ModelNames.Status).GetProperty("value").GetString().Should().Be(RunStatus.Running);
        Ends(resumed, "retractions").Should().Equal((nodeRun, AwaitsPredicateId, plot), (nodeRun, WatchesPredicateId, decided));
        Ends(resumed, "relationships").Should().Contain((OrchestratorId, HoldsRunPredicateId, runId));
    }

    [Fact]
    public async Task ReadRunRecordAsync_FollowsTheRolesARunsRecordsAreJoinedAlong_AndNamesNoPredicateForThem()
    {
        var runId = Guid.NewGuid();
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.OK));

        await gateway.ReadRunRecordAsync(runId, CancellationToken.None);

        var selector = await ReadJson(RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Single());
        selector.GetProperty("names").EnumerateArray().Select(name => name.GetString()).Should().Equal(ModelNames.Binds);
        selector.GetProperty("ids").EnumerateArray().Select(id => id.GetGuid())
            .Should().Contain([runId, PipelineRoles.HoldsNodeRun.Id, PipelineRoles.HoldsAttempt.Id, PipelineRoles.RunOf.Id, PipelineRoles.NodeRunOf.Id]);
        List<string?> Along(string rules) => selector.GetProperty(rules).EnumerateArray()
            .Select(rule => rule.TryGetProperty("predicateRole", out var role) ? role.GetString() : rule.GetProperty("predicate").GetString()).ToList();
        Along("traverse").Should().ContainInOrder(PipelineRoles.HoldsNodeRun.Id.ToString(), PipelineRoles.HoldsAttempt.Id.ToString());
        Along("traverse").Should().NotContain([PipelineRoles.RunOf.Id.ToString(), PipelineRoles.NodeRunOf.Id.ToString()],
            "the relationship alone names the pipeline and the node");
        Along("relationships").Should().Contain([PipelineRoles.RunOf.Id.ToString(), PipelineRoles.NodeRunOf.Id.ToString()]);
    }

    [Fact]
    public async Task ReadRunRecordAsync_ReadsANodeRunWhoseOutputsAreNotJsonAsOneWithNone_AndTakesOnlyNumberedAttemptsFromWhatItHolds()
    {
        var runId = Guid.NewGuid();
        var pipelineId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var nodeRunId = Guid.NewGuid();
        var (keepsNodeRunId, keepsAttemptId, runForId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var roles = RunRecordRoles(keepsNodeRunId, keepsAttemptId, runForId);
        var attemptId = Guid.NewGuid();
        var notAnAttemptId = Guid.NewGuid();
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post
            ? Json(HttpStatusCode.OK, $$$"""
                {"snapshot":{"things":[
                  {"id":"{{{runId}}}","name":"PipelineRun","properties":{"parameters":{"typeInfo":"vos.String","value":"{}"} } },
                  {"id":"{{{pipelineId}}}","name":"Review a submission","properties":{}},
                  {"id":"{{{nodeRunId}}}","name":"NodeRun Review","properties":{
                    "status":{"typeInfo":"vos.String","value":"succeeded"},
                    "outputs":{"typeInfo":"vos.String","value":"not an object"} } },
                  {"id":"{{{attemptId}}}","name":"Attempt 1","properties":{
                    "number":{"typeInfo":"vos.String","value":"1"},
                    "startedUtc":{"typeInfo":"vos.String","value":"2026-10-15T12:00:00.0000000+00:00"},
                    "finishedUtc":{"typeInfo":"vos.String","value":"2026-10-15T12:00:01.0000000+00:00"},
                    "status":{"typeInfo":"vos.String","value":"succeeded"} } },
                  {"id":"{{{notAnAttemptId}}}","name":"a note","properties":{} },
                  {"id":"{{{keepsNodeRunId}}}","name":"keepsNodeRun","properties":{}},
                  {"id":"{{{keepsAttemptId}}}","name":"keepsAttempt","properties":{}},
                  {"id":"{{{runForId}}}","name":"runFor","properties":{}},
                  {{{JsonItems(roles.Things)}}}],
                 "relationships":[
                  {"id":"{{{Guid.NewGuid()}}}","subjectId":"{{{runId}}}","predicateId":"{{{keepsNodeRunId}}}","targetId":"{{{nodeRunId}}}","properties":{}},
                  {"id":"{{{Guid.NewGuid()}}}","subjectId":"{{{nodeRunId}}}","predicateId":"{{{keepsAttemptId}}}","targetId":"{{{attemptId}}}","properties":{}},
                  {"id":"{{{Guid.NewGuid()}}}","subjectId":"{{{nodeRunId}}}","predicateId":"{{{keepsAttemptId}}}","targetId":"{{{notAnAttemptId}}}","properties":{}},
                  {"id":"{{{Guid.NewGuid()}}}","subjectId":"{{{nodeRunId}}}","predicateId":"{{{NodeRunOfPredicateId}}}","targetId":"{{{nodeId}}}","properties":{}},
                  {"id":"{{{Guid.NewGuid()}}}","subjectId":"{{{runId}}}","predicateId":"{{{runForId}}}","targetId":"{{{pipelineId}}}","properties":{}},
                  {{{JsonItems(roles.Relationships)}}}]}}
                """)
            : RespondLikeAModelThatBindsItsRoles(request));

        var record = await gateway.ReadRunRecordAsync(runId, CancellationToken.None);

        record!.PipelineId.Should().Be(pipelineId);
        record.Nodes[nodeId].Status.Should().Be("succeeded");
        record.Nodes[nodeId].Outputs.Should().BeEmpty();
        record.Nodes[nodeId].AttemptsMade.Should().ContainSingle().Which.Number.Should().Be(1);
    }

    [Fact]
    public async Task A_node_run_and_an_attempt_whose_error_the_model_holds_as_null_read_back_with_no_error()
    {
        var runId = Guid.NewGuid();
        var pipelineId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var nodeRunId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var (keepsNodeRunId, keepsAttemptId, runForId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var roles = RunRecordRoles(keepsNodeRunId, keepsAttemptId, runForId);
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post
            ? Json(HttpStatusCode.OK, $$$"""
                {"snapshot":{"things":[
                  {"id":"{{{runId}}}","name":"PipelineRun","properties":{"error":{"typeInfo":"vos.String","value":null} } },
                  {"id":"{{{pipelineId}}}","name":"Review a submission","properties":{}},
                  {"id":"{{{nodeRunId}}}","name":"NodeRun Review","properties":{
                    "status":{"typeInfo":"vos.String","value":"succeeded"},
                    "error":{"typeInfo":"vos.String","value":null} } },
                  {"id":"{{{attemptId}}}","name":"Attempt 1","properties":{
                    "number":{"typeInfo":"vos.String","value":"1"},
                    "startedUtc":{"typeInfo":"vos.String","value":"2026-10-15T12:00:00.0000000+00:00"},
                    "finishedUtc":{"typeInfo":"vos.String","value":"2026-10-15T12:00:01.0000000+00:00"},
                    "status":{"typeInfo":"vos.String","value":"succeeded"},
                    "error":{"typeInfo":"vos.String","value":null} } },
                  {"id":"{{{keepsNodeRunId}}}","name":"keepsNodeRun","properties":{}},
                  {"id":"{{{keepsAttemptId}}}","name":"keepsAttempt","properties":{}},
                  {"id":"{{{runForId}}}","name":"runFor","properties":{}},
                  {{{JsonItems(roles.Things)}}}],
                 "relationships":[
                  {"id":"{{{Guid.NewGuid()}}}","subjectId":"{{{runId}}}","predicateId":"{{{keepsNodeRunId}}}","targetId":"{{{nodeRunId}}}","properties":{}},
                  {"id":"{{{Guid.NewGuid()}}}","subjectId":"{{{nodeRunId}}}","predicateId":"{{{keepsAttemptId}}}","targetId":"{{{attemptId}}}","properties":{}},
                  {"id":"{{{Guid.NewGuid()}}}","subjectId":"{{{nodeRunId}}}","predicateId":"{{{NodeRunOfPredicateId}}}","targetId":"{{{nodeId}}}","properties":{}},
                  {"id":"{{{Guid.NewGuid()}}}","subjectId":"{{{runId}}}","predicateId":"{{{runForId}}}","targetId":"{{{pipelineId}}}","properties":{}},
                  {{{JsonItems(roles.Relationships)}}}]}}
                """)
            : RespondLikeAModelThatBindsItsRoles(request));

        var record = await gateway.ReadRunRecordAsync(runId, CancellationToken.None);

        record!.Nodes[nodeId].Error.Should().BeNull();
        record.Nodes[nodeId].AttemptsMade.Should().ContainSingle().Which.Error.Should().BeNull();
    }

    [Theory]
    [InlineData("run", "parameters")]
    [InlineData("run", "status")]
    [InlineData("run", "callRecordId")]
    [InlineData("nodeRun", "status")]
    [InlineData("nodeRun", "outputs")]
    [InlineData("nodeRun", "error")]
    [InlineData("nodeRun", "decision")]
    [InlineData("nodeRun", "index")]
    [InlineData("nodeRun", "total")]
    [InlineData("attempt", "number")]
    [InlineData("attempt", "startedUtc")]
    [InlineData("attempt", "finishedUtc")]
    [InlineData("attempt", "status")]
    [InlineData("attempt", "error")]
    public async Task A_run_record_reads_a_name_the_model_holds_as_null_as_if_the_Thing_did_not_hold_it(string holder, string name)
    {
        var (runId, pipelineId, nodeId, nodeRunId, attemptId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (keepsNodeRunId, keepsAttemptId, runForId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var roles = RunRecordRoles(keepsNodeRunId, keepsAttemptId, runForId);
        static object Text(string? value) => new { typeInfo = "vos.String", value };
        Dictionary<string, object> Held(string thing, Dictionary<string, object> properties, bool asNull)
        {
            if (thing == holder)
            {
                properties.Remove(name);
                if (asNull) properties[name] = Text(null);
            }
            return properties;
        }
        string Snapshot(bool asNull) => JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new object[]
                {
                    new { id = runId, name = "PipelineRun", properties = Held("run", new()
                    {
                        ["parameters"] = Text("{\"site\":7}"), ["status"] = Text("succeeded"), ["callRecordId"] = Text(Guid.NewGuid().ToString()),
                    }, asNull) },
                    new { id = pipelineId, name = "Review a submission", properties = new { } },
                    new { id = nodeRunId, name = "NodeRun Review", properties = Held("nodeRun", new()
                    {
                        ["status"] = Text("failed"), ["outputs"] = Text("{\"out\":1}"),
                        ["error"] = Text("east is dry"), ["decision"] = Text(Guid.NewGuid().ToString()),
                    }, asNull) },
                    new { id = attemptId, name = "Attempt 1", properties = Held("attempt", new()
                    {
                        ["number"] = Text("1"), ["startedUtc"] = Text("2026-10-15T12:00:00.0000000+00:00"),
                        ["finishedUtc"] = Text("2026-10-15T12:00:01.0000000+00:00"), ["status"] = Text("failed"), ["error"] = Text("east is dry"),
                    }, asNull) },
                    new { id = keepsNodeRunId, name = "keepsNodeRun", properties = new { } },
                    new { id = keepsAttemptId, name = "keepsAttempt", properties = new { } },
                    new { id = runForId, name = "runFor", properties = new { } },
                }.Concat(roles.Things),
                relationships = new object[]
                {
                    new { id = Guid.NewGuid(), subjectId = runId, predicateId = keepsNodeRunId, targetId = nodeRunId, properties = new { } },
                    new { id = Guid.NewGuid(), subjectId = nodeRunId, predicateId = keepsAttemptId, targetId = attemptId, properties = new { } },
                    new { id = Guid.NewGuid(), subjectId = runId, predicateId = runForId, targetId = pipelineId, properties = new { } },
                    new { id = Guid.NewGuid(), subjectId = nodeRunId, predicateId = NodeRunOfPredicateId, targetId = nodeId, properties = new { } },
                }.Concat(roles.Relationships),
            },
        });
        async Task<string> ReadAsync(bool asNull)
        {
            var snapshot = Snapshot(asNull);
            var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post
                ? Json(HttpStatusCode.OK, snapshot)
                : RespondLikeAModelThatBindsItsRoles(request));
            var record = await gateway.ReadRunRecordAsync(runId, CancellationToken.None);
            return string.Join("|", record!.Status, record.Parameters.ValueKind, record.CallRecordId is not null,
                string.Join(";", record.Nodes.Values.Select(node => $"{node.Status},{node.Error ?? "<none>"},{node.Decision is not null},{node.Number},{node.Outputs.Count}," +
                    string.Join("+", node.AttemptsMade.Select(attempt => $"{attempt.Number}/{attempt.Status}/{attempt.Error ?? "<none>"}")))));
        }

        (await ReadAsync(asNull: true)).Should().Be(await ReadAsync(asNull: false));
    }

    [Fact]
    public async Task A_run_record_holds_each_nodes_error_and_decision_and_each_items_own_record_with_its_number_and_the_first_count()
    {
        var runId = Guid.NewGuid();
        var pipelineId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var (aggregate, first, second) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var accept = Guid.NewGuid();
        var (keepsNodeRunId, keepsAttemptId, runForId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var roles = RunRecordRoles(keepsNodeRunId, keepsAttemptId, runForId);
        static object Text(string value) => new { typeInfo = "vos.String", value };
        object NodeRun(Guid id, string status, string? index, string? error, string? decision = null)
        {
            var properties = new Dictionary<string, object> { ["status"] = Text(status) };
            if (index is not null) (properties["index"], properties["total"]) = (Text(index), Text("3"));
            if (error is not null) properties["error"] = Text(error);
            if (decision is not null) properties["decision"] = Text(decision);
            return new { id, name = "NodeRun Check", properties };
        }
        object Relates(Guid subject, Guid predicate, Guid target) =>
            new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target, properties = new { } };
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new[]
                {
                    new { id = runId, name = "PipelineRun", properties = (object)new { parameters = Text("{}") } },
                    new { id = pipelineId, name = "Reservoir check", properties = (object)new { } },
                    new { id = keepsNodeRunId, name = "keepsNodeRun", properties = (object)new { } },
                    new { id = keepsAttemptId, name = "keepsAttempt", properties = (object)new { } },
                    new { id = runForId, name = "runFor", properties = (object)new { } },
                }.Cast<object>().Concat([NodeRun(aggregate, "partial", null, "1/2 items failed"), NodeRun(second, "failed", "2", "east is dry"), NodeRun(first, "succeeded", "0", null, accept.ToString())])
                    .Concat(roles.Things),
                relationships = new[]
                {
                    Relates(runId, keepsNodeRunId, aggregate), Relates(runId, keepsNodeRunId, second), Relates(runId, keepsNodeRunId, first),
                    Relates(runId, runForId, pipelineId),
                    Relates(aggregate, NodeRunOfPredicateId, nodeId), Relates(second, NodeRunOfPredicateId, nodeId), Relates(first, NodeRunOfPredicateId, nodeId),
                }.Concat(roles.Relationships),
            },
        });
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post
            ? Json(HttpStatusCode.OK, snapshot)
            : RespondLikeAModelThatBindsItsRoles(request));

        var record = await gateway.ReadRunRecordAsync(runId, CancellationToken.None);

        var check = record!.Nodes.Should().ContainSingle().Which.Value;
        check.Error.Should().Be("1/2 items failed");
        check.Items!.Select(item => (item.Status, item.Error, item.Decision, item.Number))
            .Should().Equal(("succeeded", null, (Guid?)accept, new ItemNumber(0, 3)), ("failed", "east is dry", null, new ItemNumber(2, 3)));
    }

    [Fact]
    public async Task SetNodeRunStatusAsync_Terminal_WritesTheOutputsAndTheFinish()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        var outputs = new Dictionary<string, JsonElement> { ["echo"] = JsonSerializer.SerializeToElement("hi") };

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Succeeded, null, CancellationToken.None, outputs: outputs);

        var nodeRunId = (await CreatedThings(handler)).Single().GetProperty("id").GetGuid();
        var written = await PropertiesWrittenSinceCreation(handler, nodeRunId);
        written.Should().Contain(("status", RunStatus.Succeeded));
        written.Should().Contain((ModelNames.Outputs, """{"echo":"hi"}"""));
        written.Select(w => w.Name).Should().Contain(ModelNames.FinishedUtc);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetNodeRunStatusAsync_OfANodeThatRanOverNoItems_StatesATotalOfNone(bool writtenBefore)
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        if (writtenBefore) await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Succeeded, null, CancellationToken.None, ranOverNoItems: true);

        var created = (await CreatedNodeRuns(handler)).Single();
        if (writtenBefore)
            (await PropertiesWrittenSinceCreation(handler, created.GetProperty("id").GetGuid())).Should().Contain((ModelNames.Total, "0"));
        else
            created.GetProperty("properties").GetProperty(ModelNames.Total).GetProperty("value").GetString().Should().Be("0");
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData(null, false)]
    public async Task A_run_record_tells_a_node_that_ran_over_no_items_from_one_that_ran_once(string? total, bool ranOverNoItems)
    {
        var (runId, pipelineId, nodeId, nodeRunId, keepsNodeRunId, runForId) =
            (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var roles = RunRecordRoles(keepsNodeRunId, HoldsAttemptPredicateId, runForId);
        static object Text(string value) => new { typeInfo = "vos.String", value };
        object Relates(Guid subject, Guid predicate, Guid target) =>
            new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target, properties = new { } };
        var nodeRun = new Dictionary<string, object>
        {
            ["status"] = Text(RunStatus.Succeeded), ["outputs"] = Text("""{"out":[]}"""),
        };
        if (total is not null) nodeRun["total"] = Text(total);
        var snapshot = JsonSerializer.Serialize(new
        {
            snapshot = new
            {
                things = new object[]
                {
                    new { id = runId, name = "PipelineRun", properties = new { parameters = Text("{}") } },
                    new { id = pipelineId, name = "Reservoir check", properties = new { } },
                    new { id = nodeRunId, name = "NodeRun Check", properties = nodeRun },
                    new { id = keepsNodeRunId, name = "keepsNodeRun", properties = new { } },
                    new { id = runForId, name = "runFor", properties = new { } },
                }.Concat(roles.Things),
                relationships = new[]
                {
                    Relates(runId, keepsNodeRunId, nodeRunId), Relates(runId, runForId, pipelineId), Relates(nodeRunId, NodeRunOfPredicateId, nodeId),
                }.Concat(roles.Relationships),
            },
        });
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post
            ? Json(HttpStatusCode.OK, snapshot)
            : RespondLikeAModelThatBindsItsRoles(request));

        var record = await gateway.ReadRunRecordAsync(runId, CancellationToken.None);

        (record!.Nodes[nodeId].Items is { Count: 0 }).Should().Be(ranOverNoItems);
    }

    // A branch not taken, or a node whose first write is its last, is created already finished.
    [Fact]
    public async Task SetNodeRunStatusAsync_CreatedAlreadyTerminal_CarriesItsFinishAndOutputsFromTheStart()
    {
        var (gateway, handler) = NewGateway();
        var outputs = new Dictionary<string, JsonElement> { ["echo"] = JsonSerializer.SerializeToElement("hi") };

        await gateway.SetNodeRunStatusAsync(await AStartedRunAsync(gateway), Guid.NewGuid(), "Echo", RunStatus.NotTaken, null, CancellationToken.None, outputs: outputs);

        var properties = (await CreatedNodeRuns(handler)).Single().GetProperty("properties");
        properties.GetProperty(ModelNames.StartedUtc).GetProperty("value").GetString().Should().NotBeNullOrEmpty();
        properties.GetProperty(ModelNames.FinishedUtc).GetProperty("value").GetString().Should().NotBeNullOrEmpty();
        properties.GetProperty(ModelNames.Outputs).GetProperty("value").GetString().Should().Be("""{"echo":"hi"}""");
        handler.Requests.Where(request => request.Method == HttpMethod.Put).Should().BeEmpty();
    }

    // A restarted orchestrator's first write of a held wait creates the node run already waiting.
    [Fact]
    public async Task SetNodeRunStatusAsync_CreatedAlreadyWaiting_CarriesItsRealTimeDeadlineFromTheStart()
    {
        var until = new DateTimeOffset(2026, 12, 14, 9, 30, 0, TimeSpan.Zero);
        var (gateway, handler) = NewGateway(RespondLikeAModelThatBindsItsRoles);

        await gateway.SetNodeRunStatusAsync(await AStartedRunAsync(gateway), Guid.NewGuid(), "Review", RunStatus.Waiting, null, CancellationToken.None,
            watch: new Watch(Guid.NewGuid(), Guid.NewGuid(), RealUntil: until));

        var properties = (await CreatedNodeRuns(handler)).Single().GetProperty("properties");
        properties.TryGetProperty(ModelNames.WaitsUntilRealTime, out var written).Should().BeTrue("the first write of a held wait carries its deadline");
        written.GetProperty("value").GetString().Should().Be(until.ToString("o"));
        properties.TryGetProperty(ModelNames.WaitsUntil, out _).Should().BeFalse();
    }

    [Fact]
    public async Task RelateProducedAsync_RelatesTheNodeRunToEachThingAlongTheMarkedPredicate()
    {
        var runId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var one = Guid.NewGuid();
        var two = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Maker", RunStatus.Running, null, CancellationToken.None);
        var nodeRunId = (await CreatedThings(handler)).Single().GetProperty("id").GetGuid();
        var writesBefore = WritesTo(handler).Count;

        await gateway.RelateProducedAsync(runId, nodeId, null, [one, two, one], CancellationToken.None);

        var fragment = await ReadJson(WritesTo(handler).Skip(writesBefore).Should().ContainSingle().Subject);
        Ends(fragment, "relationships").Should().Equal((nodeRunId, ProducedPredicateId, one), (nodeRunId, ProducedPredicateId, two));
    }

    [Fact]
    public async Task RelateProducedAsync_WhenTheModelMarksNoPredicate_WritesNothing()
    {
        var (gateway, handler) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.OK));

        var relating = () => gateway.RelateProducedAsync(Guid.NewGuid(), Guid.NewGuid(), null, [Guid.NewGuid()], CancellationToken.None);

        await relating.Should().NotThrowAsync();
        WritesTo(handler).Should().BeEmpty();
    }

    private static readonly DateTimeOffset Nine = new(2026, 10, 15, 9, 0, 0, TimeSpan.Zero);

    private static string SubscriptionAnswer(Guid subscriptionId, params object[] things) =>
        JsonSerializer.Serialize(new { subscriptionId, watermark = 12, snapshot = new { things, relationships = Array.Empty<object>() } });

    private static object ACadenceStatingItsOwnValues(Guid id, string name, object? interval, string? lastDue = null) => new
    {
        id, name, isArchetype = false, states = Array.Empty<string>(),
        properties = new Dictionary<string, object>
        {
            [ModelNames.IntervalMinutes] = new { value = interval, typeInfo = "vos.Double" },
            [ModelNames.LastDue] = new { value = lastDue, typeInfo = "vos.DateTime" },
        },
    };

    private sealed class StreamThatNeverAnswers : Stream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            new(new TaskCompletionSource<int>().Task);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            new TaskCompletionSource<int>().Task;
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // A stream the stand-in broker keeps open: the test sends each frame, and ends it when the case is about a drop.
    private sealed class OpenStream
    {
        private readonly System.IO.Pipelines.Pipe _pipe = new();

        public HttpResponseMessage Response()
        {
            var content = new StreamContent(_pipe.Reader.AsStream());
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/event-stream");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }

        public async Task SendAsync(string frame)
        {
            await _pipe.Writer.WriteAsync(System.Text.Encoding.UTF8.GetBytes(frame));
            await _pipe.Writer.FlushAsync();
        }

        public Task EndAsync() => _pipe.Writer.CompleteAsync().AsTask();
    }

    private static string PropertyChangedFrame(Guid cadenceId, string property, object? value) =>
        $"id: 13\nevent: PropertyChanged\ndata: {JsonSerializer.Serialize(new { Kind = "PropertyChanged", EntityId = cadenceId, PropertyName = property, Value = value })}\n\n";

    private static string ThingMovedFrame(string kind, Guid thingId, object? thing = null) =>
        $"event: {kind}\ndata: {JsonSerializer.Serialize(new { Kind = kind, EntityId = thingId, Thing = thing })}\n\n";

    private static IReadOnlyList<Cadence> Held(MyceliumGateway gateway) =>
        gateway.CadencesAsync(CancellationToken.None).GetAwaiter().GetResult();

    private static (MyceliumGateway Gateway, MockHttpMessageHandler Handler) ABrokerHoldingCadences(
        OpenStream stream, params object[] cadences)
    {
        var subscriptionId = Guid.NewGuid();
        return NewGateway(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/subscriptions" when request.Method == HttpMethod.Post => Json(HttpStatusCode.OK, SubscriptionAnswer(subscriptionId, cadences)),
            var path when path == $"/api/subscriptions/{subscriptionId}/stream" => stream.Response(),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }, cadenceStreamRetry: TimeSpan.FromMilliseconds(10));
    }

    [Fact]
    public async Task CadencesAsync_FollowsEachModelsCadencesUnderThatModelsToken_AndAnswersEachModelItsOwn()
    {
        var (firstModel, secondModel) = (TestTokens.For(Guid.NewGuid()), TestTokens.For(Guid.NewGuid()));
        var (firstSubscription, secondSubscription) = (Guid.NewGuid(), Guid.NewGuid());
        var (hourly, daily) = (Guid.NewGuid(), Guid.NewGuid());
        var (firstStream, secondStream) = (new OpenStream(), new OpenStream());
        var (gateway, handler) = NewGateway(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/subscriptions" when request.Method == HttpMethod.Post => Json(HttpStatusCode.OK,
                request.Headers.Authorization?.Parameter == secondModel
                    ? SubscriptionAnswer(secondSubscription, ACadenceStatingItsOwnValues(daily, "Every day", 1440))
                    : SubscriptionAnswer(firstSubscription, ACadenceStatingItsOwnValues(hourly, "Every hour", 60))),
            var path when path == $"/api/subscriptions/{firstSubscription}/stream" => firstStream.Response(),
            var path when path == $"/api/subscriptions/{secondSubscription}/stream" => secondStream.Response(),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }, cadenceStreamRetry: TimeSpan.FromMilliseconds(10));
        await using var _ = gateway;

        IReadOnlyList<Cadence> first = [], second = [];
        await MyceliumModelToken.ActingForAsync(firstModel, async () => first = await gateway.CadencesAsync(CancellationToken.None));
        await MyceliumModelToken.ActingForAsync(secondModel, async () => second = await gateway.CadencesAsync(CancellationToken.None));

        first.Select(cadence => cadence.Id).Should().Equal(hourly);
        second.Select(cadence => cadence.Id).Should().Equal(daily);
        RequestsTo(handler, "/api/subscriptions", HttpMethod.Post).Select(request => request.Headers.Authorization?.Parameter)
            .Should().Equal(firstModel, secondModel);
    }

    [Fact]
    public async Task CadencesAsync_SubscribesAgainUnderTheModelsRenewedToken_NotTheOneItStartedWith()
    {
        var model = Guid.NewGuid();
        var handedOver = TestTokens.For(model, DateTimeOffset.UtcNow.AddHours(1));
        var renewed = TestTokens.For(model, DateTimeOffset.UtcNow.AddHours(24));
        var tokens = new ModelTokens();
        tokens.Hold(ModelScopedBearer.Read(handedOver)!);
        var (subscription, hourly) = (Guid.NewGuid(), Guid.NewGuid());
        var (first, later) = (new OpenStream(), new OpenStream());
        var streamsOpened = 0;
        var (gateway, handler) = NewGateway(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/subscriptions" when request.Method == HttpMethod.Post => Json(HttpStatusCode.OK,
                SubscriptionAnswer(subscription, ACadenceStatingItsOwnValues(hourly, "Every hour", 60))),
            var path when path == $"/api/subscriptions/{subscription}/stream" =>
                Interlocked.Increment(ref streamsOpened) == 1 ? first.Response() : later.Response(),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }, cadenceStreamRetry: TimeSpan.FromMilliseconds(10), served: new ServedModels(tokens));
        await using var _ = gateway;

        await MyceliumModelToken.ActingForAsync(handedOver, () => gateway.CadencesAsync(CancellationToken.None));
        tokens.Hold(ModelScopedBearer.Read(renewed)!);
        await first.EndAsync();
        await Settle.UntilAsync(() => RequestsTo(handler, "/api/subscriptions", HttpMethod.Post).Count >= 2,
            "the gateway subscribes again once the stream ends");

        RequestsTo(handler, "/api/subscriptions", HttpMethod.Post).Select(request => request.Headers.Authorization?.Parameter)
            .Should().Equal(handedOver, renewed);
    }

    [Fact]
    public async Task CadencesAsync_OfAModelDropped_DeletesItsSubscription_AndSubscribesNoMore()
    {
        var handedOver = TestTokens.For(Guid.NewGuid());
        var bearer = ModelScopedBearer.Read(handedOver)!;
        var tokens = new ModelTokens();
        tokens.Hold(bearer);
        var (subscription, hourly) = (Guid.NewGuid(), Guid.NewGuid());
        var stream = new OpenStream();
        var (gateway, handler) = NewGateway(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/subscriptions" when request.Method == HttpMethod.Post => Json(HttpStatusCode.OK,
                SubscriptionAnswer(subscription, ACadenceStatingItsOwnValues(hourly, "Every hour", 60))),
            var path when path == $"/api/subscriptions/{subscription}/stream" => stream.Response(),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }, cadenceStreamRetry: TimeSpan.FromMilliseconds(10), served: new ServedModels(tokens));
        await using var _ = gateway;

        await MyceliumModelToken.ActingForAsync(handedOver, () => gateway.CadencesAsync(CancellationToken.None));
        tokens.Drop(bearer);

        await Settle.UntilAsync(() => RequestsTo(handler, $"/api/subscriptions/{subscription}", HttpMethod.Delete).Count == 1,
            "the dropped model's subscription is deleted");
        RequestsTo(handler, "/api/subscriptions", HttpMethod.Post).Should().ContainSingle("a dropped model is not subscribed again");
    }

    [Fact]
    public async Task CadencesAsync_OpensOneSubscriptionOnTheCadenceKindWithLaterMatches_AndReadsEachCadenceButNotItsKind()
    {
        var kind = Guid.NewGuid();
        var hourly = Guid.NewGuid();
        var daily = Guid.NewGuid();
        var unset = Guid.NewGuid();
        var stream = new OpenStream();
        var (gateway, handler) = ABrokerHoldingCadences(stream,
            new { id = kind, name = "Cadence", isArchetype = true, properties = new Dictionary<string, object>(), states = Array.Empty<string>() },
            new
            {
                id = hourly, name = "Every hour", isArchetype = false, states = Array.Empty<string>(),
                properties = new Dictionary<string, object>(),
                inheritedOverrides = new Dictionary<string, object>
                {
                    [kind.ToString()] = new
                    {
                        sourceName = "Cadence",
                        properties = new Dictionary<string, object>
                        {
                            [ModelNames.IntervalMinutes] = new { value = 60, typeInfo = "vos.Double" },
                            [ModelNames.LastDue] = new { value = "2026-10-15T09:00:00.0000000+00:00", typeInfo = "vos.DateTime" },
                        },
                    },
                },
            },
            new
            {
                id = daily, name = "Every day", isArchetype = false, states = Array.Empty<string>(),
                properties = new Dictionary<string, object> { [ModelNames.IntervalMinutes] = new { value = "1440", typeInfo = "vos.String" } },
            },
            ACadenceStatingItsOwnValues(unset, "Not yet set", null));
        await using var _ = gateway;

        var cadences = await gateway.CadencesAsync(CancellationToken.None);
        var again = await gateway.CadencesAsync(CancellationToken.None);

        cadences.Should().BeEquivalentTo(new[]
        {
            new Cadence(hourly, "Every hour", 60, Nine),
            new Cadence(daily, "Every day", 1440, null),
            new Cadence(unset, "Not yet set", 0, null),
        });
        again.Should().BeEquivalentTo(cadences);
        var opened = await ReadJson(RequestsTo(handler, "/api/subscriptions", HttpMethod.Post).Single());
        opened.GetProperty("boundTypes").EnumerateArray().Single().GetGuid().Should().Be(PipelineRoles.Cadence.Id);
        opened.GetProperty("includeLaterMatches").GetBoolean().Should().BeTrue("a cadence made after the subscription opened is a cadence too");
        opened.GetProperty("includeIsAncestors").GetBoolean().Should().BeFalse();
        opened.GetProperty("ids").EnumerateArray().Select(id => id.GetGuid()).Should().Contain(PipelineRoles.RunStopping.Id);
        opened.GetProperty("includeRelationships").GetBoolean().Should().BeTrue();
        var rule = opened.GetProperty("relationships").EnumerateArray().Single();
        rule.GetProperty("predicate").GetString().Should().Be(ModelNames.Binds);
        rule.GetProperty("direction").GetString().Should().Be("outgoing");
        RequestsTo(handler, "/api/snapshots").Should().BeEmpty("a look reads nothing from the broker");
    }

    [Fact]
    public async Task A_cadence_edited_on_the_stream_is_due_at_its_new_interval_without_a_read()
    {
        var hourly = Guid.NewGuid();
        var stream = new OpenStream();
        var (gateway, handler) = ABrokerHoldingCadences(stream, ACadenceStatingItsOwnValues(hourly, "Every hour", 60, Nine.ToString("o")));
        await using var _ = gateway;
        (await gateway.CadencesAsync(CancellationToken.None)).Single().IntervalMinutes.Should().Be(60);

        await stream.SendAsync(PropertyChangedFrame(hourly, ModelNames.IntervalMinutes, 30));
        await Settle.UntilAsync(() => Held(gateway).Single().IntervalMinutes == 30, "the edited interval reaches the held cadence");

        CadenceSchedule.DueAt(Held(gateway).Single(), Nine.AddMinutes(31), Nine.AddMinutes(29)).Should().Equal(Nine.AddMinutes(30));
        handler.Requests.Select(request => $"{request.Method} {request.RequestUri!.AbsolutePath}")
            .Should().OnlyContain(call => call.StartsWith("POST /api/subscriptions") || call.StartsWith("GET /api/subscriptions/"));
        RequestsTo(handler, "/api/subscriptions", HttpMethod.Post).Should().ContainSingle();
    }

    [Fact]
    public async Task A_relationship_change_on_the_cadence_stream_makes_the_next_write_read_its_roles_again()
    {
        var hourly = Guid.NewGuid();
        var subscription = Guid.NewGuid();
        var stream = new OpenStream();
        var (gateway, handler) = NewGateway(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/subscriptions" when request.Method == HttpMethod.Post => Json(HttpStatusCode.OK,
                SubscriptionAnswer(subscription, ACadenceStatingItsOwnValues(hourly, "Every hour", 60))),
            var path when path == $"/api/subscriptions/{subscription}/stream" => stream.Response(),
            _ => RespondLikeAModelThatBindsItsRoles(request),
        }, cadenceStreamRetry: TimeSpan.FromMilliseconds(10));
        await using var _ = gateway;
        await gateway.CadencesAsync(CancellationToken.None);
        var write = () => gateway.WriteStopRequestAsync(Guid.NewGuid(), Guid.NewGuid(), "the site is retired", CancellationToken.None);
        await write();
        var readsOfTheRoles = RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Count;
        await write();
        RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Should().HaveCount(readsOfTheRoles, "the roles are kept between writes");

        await stream.SendAsync(ThingMovedFrame("RelationshipCreated", Guid.NewGuid()));
        await stream.SendAsync(PropertyChangedFrame(hourly, ModelNames.IntervalMinutes, 30));
        await Settle.UntilAsync(() => Held(gateway).Single().IntervalMinutes == 30, "the stream is read past the relationship change");
        await write();

        RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Should().HaveCount(2 * readsOfTheRoles);
    }

    [Fact]
    public async Task CadencesAsync_OfAModelAlreadyDropped_AnswersNone_AndSubscribesNothing()
    {
        var handedOver = TestTokens.For(Guid.NewGuid());
        var bearer = ModelScopedBearer.Read(handedOver)!;
        var tokens = new ModelTokens();
        tokens.Hold(bearer);
        tokens.Drop(bearer);
        var (gateway, handler) = NewGateway(served: new ServedModels(tokens));
        await using var _ = gateway;
        IReadOnlyList<Cadence>? cadences = null;

        await Settle.ForAsync(MyceliumModelToken.ActingForAsync(handedOver, async () => cadences = await gateway.CadencesAsync(CancellationToken.None)),
            "a dropped model's cadences are answered at once");

        cadences.Should().BeEmpty();
        RequestsTo(handler, "/api/subscriptions", HttpMethod.Post).Should().BeEmpty();
    }

    [Fact]
    public async Task A_cadence_typed_into_the_kind_later_is_held_and_one_typed_out_or_deleted_is_let_go()
    {
        var hourly = Guid.NewGuid();
        var daily = Guid.NewGuid();
        var stream = new OpenStream();
        var (gateway, _) = ABrokerHoldingCadences(stream, ACadenceStatingItsOwnValues(hourly, "Every hour", 60));
        await using var _ = gateway;
        (await gateway.CadencesAsync(CancellationToken.None)).Should().ContainSingle();

        await stream.SendAsync(ThingMovedFrame("ThingEntered", daily, ACadenceStatingItsOwnValues(daily, "Every day", 1440)));
        await Settle.UntilAsync(() => Held(gateway).Count == 2, "the cadence typed in later is held");
        Held(gateway).Should().Contain(new Cadence(daily, "Every day", 1440, null));

        await stream.SendAsync(ThingMovedFrame("ThingLeft", daily));
        await Settle.UntilAsync(() => Held(gateway).Count == 1, "the cadence typed out is let go");
        await stream.SendAsync(ThingMovedFrame("ThingDeleted", hourly));
        await Settle.UntilAsync(() => Held(gateway).Count == 0, "the deleted cadence is let go");
    }

    [Fact]
    public async Task A_dropped_cadence_stream_is_subscribed_again_and_the_cadences_read_again()
    {
        var hourly = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var firstStream = new OpenStream();
        var secondStream = new OpenStream();
        var opened = 0;
        var (gateway, handler) = NewGateway(request => (request.RequestUri!.AbsolutePath, request.Method.Method) switch
        {
            ("/api/subscriptions", "POST") => Json(HttpStatusCode.OK, ++opened == 1
                ? SubscriptionAnswer(first, ACadenceStatingItsOwnValues(hourly, "Every hour", 60))
                : SubscriptionAnswer(second, ACadenceStatingItsOwnValues(hourly, "Every hour", 30))),
            (var path, "GET") when path == $"/api/subscriptions/{first}/stream" => firstStream.Response(),
            (var path, "GET") when path == $"/api/subscriptions/{second}/stream" => secondStream.Response(),
            (_, "DELETE") => throw new HttpRequestException("the broker that held the subscription is gone"),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }, cadenceStreamRetry: TimeSpan.FromMilliseconds(10));
        await using var _ = gateway;
        (await gateway.CadencesAsync(CancellationToken.None)).Single().IntervalMinutes.Should().Be(60);

        await firstStream.EndAsync();
        await Settle.UntilAsync(() => Held(gateway).Single().IntervalMinutes == 30, "the second subscription's snapshot replaces the first");

        RequestsTo(handler, "/api/subscriptions", HttpMethod.Post).Should().HaveCount(2);
        handler.Requests.Where(request => request.Method == HttpMethod.Delete).Select(request => request.RequestUri!.AbsolutePath)
            .Should().Equal($"/api/subscriptions/{first}");
    }

    [Fact]
    public async Task A_frame_that_is_not_a_change_is_passed_over_and_the_next_one_applied()
    {
        var hourly = Guid.NewGuid();
        var stream = new OpenStream();
        var (gateway, _) = ABrokerHoldingCadences(stream, ACadenceStatingItsOwnValues(hourly, "Every hour", 60));
        await using var _ = gateway;
        (await gateway.CadencesAsync(CancellationToken.None)).Should().ContainSingle();

        await stream.SendAsync("event: PropertyChanged\ndata: not a change\n\n");
        await stream.SendAsync("data: {\"EntityId\":\"" + hourly + "\"}\n\n");
        await stream.SendAsync(PropertyChangedFrame(hourly, ModelNames.IntervalMinutes, 15));

        await Settle.UntilAsync(() => Held(gateway).Single().IntervalMinutes == 15, "the change after the unreadable frames is applied");
    }

    [Fact]
    public async Task Disposing_the_gateway_while_no_subscription_can_be_opened_stops_the_following()
    {
        var (gateway, handler) = NewGateway(request => request.RequestUri!.AbsolutePath == "/api/subscriptions"
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : new HttpResponseMessage(HttpStatusCode.NotFound), cadenceStreamRetry: TimeSpan.FromMilliseconds(10));
        var looking = () => gateway.CadencesAsync(CancellationToken.None);
        await looking.Should().ThrowAsync<HttpRequestException>();

        await Settle.ForAsync(gateway.DisposeAsync().AsTask(), "disposing waits for the following to stop");
        var asked = handler.Requests.Count;
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200));

        handler.Requests.Count.Should().Be(asked, "nothing subscribes after the gateway is disposed");
    }

    [Fact]
    public async Task Disposing_the_gateway_while_the_cadence_stream_ignores_the_stop_gives_up_after_its_wait()
    {
        var subscriptionId = Guid.NewGuid();
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/subscriptions" when request.Method == HttpMethod.Post => Json(HttpStatusCode.OK, SubscriptionAnswer(subscriptionId)),
            var path when path == $"/api/subscriptions/{subscriptionId}/stream" =>
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StreamThatNeverAnswers()) },
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }, disposeWait: TimeSpan.FromMilliseconds(50));
        (await gateway.CadencesAsync(CancellationToken.None)).Should().BeEmpty();

        await Settle.ForAsync(gateway.DisposeAsync().AsTask(), "disposing gives up on a stream that never answers the stop");
    }

    [Fact]
    public async Task The_instant_a_cadence_is_marked_due_moves_the_held_cadence_before_the_stream_carries_it()
    {
        var hourly = Guid.NewGuid();
        var noon = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);
        var stream = new OpenStream();
        var subscriptionId = Guid.NewGuid();
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/subscriptions" when request.Method == HttpMethod.Post =>
                Json(HttpStatusCode.OK, SubscriptionAnswer(subscriptionId, ACadenceStatingItsOwnValues(hourly, "Every hour", 60))),
            var path when path == $"/api/subscriptions/{subscriptionId}/stream" => stream.Response(),
            var path when path == $"/api/things/{hourly}/properties" => new HttpResponseMessage(HttpStatusCode.OK),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        await using var _ = gateway;
        (await gateway.CadencesAsync(CancellationToken.None)).Single().LastDue.Should().BeNull();

        await gateway.SetLastDueAsync(hourly, noon, CancellationToken.None);

        (await gateway.CadencesAsync(CancellationToken.None)).Single().LastDue.Should().Be(noon);
    }

    [Fact]
    public async Task CadencesAsync_WhileNoSubscriptionCanBeOpened_Fails_AndAnswersOnceOneOpens()
    {
        var hourly = Guid.NewGuid();
        var subscriptionId = Guid.NewGuid();
        var stream = new OpenStream();
        var brokerIsAway = true;
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/subscriptions" when request.Method == HttpMethod.Post => brokerIsAway
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : Json(HttpStatusCode.OK, SubscriptionAnswer(subscriptionId, ACadenceStatingItsOwnValues(hourly, "Every hour", 60))),
            var path when path == $"/api/subscriptions/{subscriptionId}/stream" => stream.Response(),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }, cadenceStreamRetry: TimeSpan.FromMilliseconds(10));
        await using var _ = gateway;

        var looking = () => gateway.CadencesAsync(CancellationToken.None);
        await looking.Should().ThrowAsync<HttpRequestException>();
        await looking.Should().ThrowAsync<HttpRequestException>("the failure stands until a subscription opens");

        brokerIsAway = false;
        await Settle.UntilAsync(() => gateway.CadencesAsync(CancellationToken.None).IsCompletedSuccessfully, "the next attempt opens a subscription");
        (await gateway.CadencesAsync(CancellationToken.None)).Should().ContainSingle();
    }

    [Fact]
    public async Task SetLastDueAsync_WritesTheInstantAsADateTime()
    {
        var cadenceId = Guid.NewGuid();
        var (gateway, handler) = NewGateway(_ => new HttpResponseMessage(HttpStatusCode.OK));

        await gateway.SetLastDueAsync(cadenceId, new DateTimeOffset(2026, 10, 15, 10, 0, 0, TimeSpan.Zero), CancellationToken.None);

        var body = await ReadJson(RequestsTo(handler, $"/api/things/{cadenceId}/properties", HttpMethod.Put).Single());
        body.GetProperty("name").GetString().Should().Be(ModelNames.LastDue);
        body.GetProperty("type").GetString().Should().Be("vos.DateTime");
        DateTimeOffset.Parse(body.GetProperty("value").GetString()!).Should().Be(new DateTimeOffset(2026, 10, 15, 10, 0, 0, TimeSpan.Zero));
    }

    private static async Task<List<(string Name, string? Value)>> PropertiesWrittenSinceCreation(MockHttpMessageHandler handler, Guid thingId)
    {
        var written = new List<(string Name, string? Value)>();
        var created = false;
        foreach (var request in handler.Requests)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Put && path == $"/api/things/{thingId}/properties")
            {
                var body = await ReadJson(request);
                written.Add((body.GetProperty("name").GetString()!, body.GetProperty("value").GetString()));
            }
            if (request.Method != HttpMethod.Post || path != "/api/model/fragment") continue;

            var things = (await ReadJson(request)).GetProperty("things").EnumerateArray();
            foreach (var thing in things.Where(thing => thing.GetProperty("id").GetGuid() == thingId))
            {
                if (created)
                    written.AddRange(thing.GetProperty("properties").EnumerateObject()
                        .Select(property => (property.Name, property.Value.GetProperty("value").GetString())));
                created = true;
            }
        }
        return written;
    }

    // A run started by a state entry is awaited by nobody, so the reason it failed has to be on the run
    // itself — and the property route sets only what a Thing already carries, so the run is created
    // carrying it, as it is created carrying its result.
    [Fact]
    public async Task SetRunStatusAsync_WithAReason_WritesTheReasonOnTheRunItWasCreatedCarrying()
    {
        var runId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);

        var failing = () => gateway.SetRunStatusAsync(runId, RunStatus.Failed, CancellationToken.None, "'subject' is not an output port");

        await failing.Should().NotThrowAsync();
        var written = await PropertiesWrittenSinceCreation(handler, runId);
        written.Should().Contain(("status", RunStatus.Failed));
        written.Should().Contain(("error", "'subject' is not an output port"));
    }

    [Fact]
    public async Task SetRunResultAsync_PublishesThePipelineResultOnTheRun()
    {
        var runId = Guid.NewGuid();
        var (gateway, handler) = NewGateway();
        await gateway.CreateRunAsync(runId, Guid.NewGuid(), CancellationToken.None);
        var result = JsonDocument.Parse("""{"total":3}""").RootElement;

        await gateway.SetRunResultAsync(runId, result, CancellationToken.None);

        var body = await ReadJson(RequestsTo(handler, $"/api/things/{runId}/properties", HttpMethod.Put).Single());
        body.GetProperty("name").GetString().Should().Be("result");
        body.GetProperty("value").GetString().Should().Contain("\"total\":3");
    }


    [Fact]
    public async Task PredicateOfAsync_ReadsTheRelationshipAndAnswersItsPredicate()
    {
        var relationshipId = Guid.NewGuid();
        var (gateway, handler) = NewGateway(_ => Json(HttpStatusCode.OK,
            $$$"""{"Id":"{{{relationshipId}}}","SubjectId":"{{{Guid.NewGuid()}}}","PredicateId":"{{{PredicateId}}}","TargetId":"{{{Guid.NewGuid()}}}","Properties":{}}"""));

        (await gateway.PredicateOfAsync(relationshipId, CancellationToken.None)).Should().Be(PredicateId);
        handler.Requests.Single().RequestUri!.AbsolutePath.Should().Be($"/api/relationships/{relationshipId}");
    }

    [Fact]
    public async Task PredicateOfAsync_WhenTheModelDoesNotHoldTheRelationship_AnswersNone()
    {
        var (gateway, _) = NewGateway(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        (await gateway.PredicateOfAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task SubjectAsync_ReadsTheThingAndAnswersItsIdentifierAndName()
    {
        var thingId = Guid.NewGuid();
        var (gateway, handler) = NewGateway(_ => Json(HttpStatusCode.OK,
            $$$"""{"Id":"{{{thingId}}}","Name":"Reservoir 7","Properties":{}}"""));

        (await gateway.SubjectAsync(thingId, CancellationToken.None)).Should().Be(new RunSubject(thingId, "Reservoir 7"));
        handler.Requests.Single().RequestUri!.AbsolutePath.Should().Be($"/api/things/{thingId}");
    }

    [Fact]
    public async Task SubjectAsync_WhenTheModelDoesNotHoldTheThing_AnswersNone()
    {
        var (gateway, _) = NewGateway(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        (await gateway.SubjectAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
    }

    // A broker that cannot answer has not said the Thing is missing, so the start is not refused as naming nothing.
    [Fact]
    public async Task SubjectAsync_WhenTheBrokerFails_Throws()
    {
        var (gateway, _) = NewGateway(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await gateway.Invoking(g => g.SubjectAsync(Guid.NewGuid(), CancellationToken.None))
            .Should().ThrowAsync<HttpRequestException>();
    }

    private static bool AsksForTheStateHistory(HttpRequestMessage request) =>
        request.RequestUri!.AbsolutePath.EndsWith("/state-transitions", StringComparison.Ordinal);

    [Fact]
    public async Task Bug10814_a_thing_phloem_may_not_read_is_not_taken_for_deleted()
    {
        var (gateway, _) = NewGateway(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        (await gateway.IsDeletedAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeFalse();
    }

    [Fact]
    public async Task A_thing_that_is_gone_and_whose_state_history_is_answered_is_deleted()
    {
        var thingId = Guid.NewGuid();
        var (gateway, handler) = NewGateway(request => AsksForTheStateHistory(request)
            ? Json(HttpStatusCode.OK, """{"Transitions":[]}""")
            : new HttpResponseMessage(HttpStatusCode.NotFound));

        (await gateway.IsDeletedAsync(thingId, CancellationToken.None)).Should().BeTrue();
        handler.Requests.Select(request => request.RequestUri!.PathAndQuery)
            .Should().Equal($"/api/things/{thingId}", $"/api/things/{thingId}/state-transitions");
    }

    [Fact]
    public async Task A_thing_that_stands_is_not_deleted_and_its_state_history_is_not_read()
    {
        var thingId = Guid.NewGuid();
        var (gateway, handler) = NewGateway(_ => Json(HttpStatusCode.OK, $$"""{"Id":"{{thingId}}","Name":"Reservoir 7"}"""));

        (await gateway.IsDeletedAsync(thingId, CancellationToken.None)).Should().BeFalse();
        handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task Bug10814_a_state_history_the_broker_fails_to_answer_proves_no_deletion_and_throws()
    {
        var (gateway, _) = NewGateway(request => new HttpResponseMessage(
            AsksForTheStateHistory(request) ? HttpStatusCode.InternalServerError : HttpStatusCode.NotFound));

        await gateway.Invoking(g => g.IsDeletedAsync(Guid.NewGuid(), CancellationToken.None))
            .Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task ServiceCallAsync_SendsTheEnvelopeToTheNamedEndpointAndReturnsWhatItSaid()
    {
        var (gateway, handler) = NewGateway(_ => Json(HttpStatusCode.Accepted, """{"outputs":{"sum":3}}"""));
        var envelope = JsonDocument.Parse("""{"runId":"r","nodeId":"n"}""").RootElement;

        var result = await gateway.CallAsync("energy balance", envelope, CancellationToken.None);

        result.StatusCode.Should().Be((int)HttpStatusCode.Accepted);
        result.Body.Should().Contain("\"sum\":3");
        handler.Requests.Single().RequestUri!.AbsolutePath.Should().Be("/api/endpoints/energy%20balance");
    }

    [Fact]
    public async Task ServiceCallAsync_WhenTheEndpointFails_ReportsTheStatusRatherThanThrowing()
    {
        var (gateway, _) = NewGateway(_ => Json(HttpStatusCode.BadGateway, "upstream is down"));
        var envelope = JsonDocument.Parse("{}").RootElement;

        var result = await gateway.CallAsync("echo", envelope, CancellationToken.None);

        result.StatusCode.Should().Be((int)HttpStatusCode.BadGateway);
        result.Body.Should().Be("upstream is down");
    }

    // An archetype cannot change role while the process lives, so asking the broker twice is wasted work —
    // and this runs once per node run.
    [Fact]
    public async Task TheGatewayResolvesARoleArchetypeOnceAndReusesIt()
    {
        var (gateway, handler) = NewGateway();
        var runId = await AStartedRunAsync(gateway);

        await gateway.SetNodeRunStatusAsync(runId, Guid.NewGuid(), "First", RunStatus.Running, null, CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, Guid.NewGuid(), "Second", RunStatus.Running, null, CancellationToken.None);

        var nodeRunLookups = 0;
        foreach (var request in RequestsTo(handler, "/api/snapshots", HttpMethod.Post))
            if ((await request.Content!.ReadAsStringAsync()).Contains(PipelineRoles.NodeRun.Id.ToString()))
                nodeRunLookups++;
        nodeRunLookups.Should().Be(1);
    }

    // The run archetype is asked for on its own, with only the binding that reaches it. Through boundTypes, or
    // with every relationship touching it, the answer would have carried every run the model has ever recorded.
    [Fact]
    public async Task ResolvingARoleArchetype_AsksForTheArchetypeWithoutItsMembers()
    {
        var (gateway, handler) = NewGateway();

        await gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        var lookups = await Task.WhenAll(RequestsTo(handler, "/api/snapshots", HttpMethod.Post).Select(ReadJson));
        lookups.Where(asked => asked.TryGetProperty("boundTypes", out _)).Should().BeEmpty();
        var lookup = lookups.Single(asked => asked.GetProperty("ids").EnumerateArray().Any(id => id.GetGuid() == PipelineRoles.PipelineRun.Id));
        lookup.GetProperty("ids").EnumerateArray().Select(id => id.GetGuid())
            .Should().BeEquivalentTo([PipelineRoles.PipelineRun.Id]);
        lookup.TryGetProperty("boundTypes", out _).Should().BeFalse();
        lookup.GetProperty("includeIsAncestors").GetBoolean().Should().BeFalse();
        lookup.GetProperty("relationships").EnumerateArray()
            .Select(rule => rule.GetProperty("predicate").GetString()).Should().Equal(ModelNames.Binds);
    }

    [Fact]
    public async Task WhenTheModelBindsNoRunArchetype_TheFailureNamesTheRole()
    {
        var (gateway, _) = NewGateway(request =>
            request.RequestUri!.AbsolutePath == "/api/snapshots"
                ? Json(HttpStatusCode.OK, """{"snapshot":{"things":[],"relationships":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.OK));

        var creating = () => gateway.CreateRunAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        (await creating.Should().ThrowAsync<RefusedByTheModelException>())
            .WithMessage($"*role {PipelineRoles.PipelineRun.Word}*");
    }

    private const string WriteRuleRefusal = "The service Phloem may not write lastDue on Every hour, of kinds Cadence.";

    private static HttpResponseMessage Refusing(HttpStatusCode status, string body, string mediaType = "application/json") =>
        new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, mediaType) };

    [Fact]
    public async Task Bug10354_a_refused_property_write_carries_the_brokers_refusal_words()
    {
        var cadence = Guid.NewGuid();
        var (gateway, _) = NewGateway(_ => Refusing(HttpStatusCode.Forbidden, $$"""{"error":"{{WriteRuleRefusal}}"}"""));

        var marking = () => gateway.SetLastDueAsync(cadence, DateTimeOffset.UnixEpoch, CancellationToken.None);

        var refused = (await marking.Should().ThrowAsync<HttpRequestException>()).Which;
        refused.Message.Should().Contain(WriteRuleRefusal).And.Contain(ModelNames.LastDue);
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Bug10354_a_refused_property_write_whose_answer_holds_no_error_words_gives_its_status()
    {
        var (gateway, _) = NewGateway(_ => Refusing(HttpStatusCode.Forbidden, "<html><body><h1>403 Forbidden</h1></body></html>", "text/html"));

        var marking = () => gateway.SetLastDueAsync(Guid.NewGuid(), DateTimeOffset.UnixEpoch, CancellationToken.None);

        var refused = (await marking.Should().ThrowAsync<HttpRequestException>()).Which;
        refused.Message.Should().EndWith("HTTP 403").And.NotContain("<html>");
    }

    [Fact]
    public async Task Bug10354_a_refused_read_of_a_subject_carries_the_brokers_refusal_words()
    {
        var (gateway, _) = NewGateway(_ => Refusing(HttpStatusCode.Forbidden, """{"error":"This model's token does not reach that Thing."}"""));

        var reading = () => gateway.SubjectAsync(Guid.NewGuid(), CancellationToken.None);

        (await reading.Should().ThrowAsync<HttpRequestException>()).Which.Message
            .Should().Contain("This model's token does not reach that Thing.");
    }

    [Fact]
    public async Task Bug10354_a_refused_snapshot_carries_the_brokers_refusal_words()
    {
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath == "/api/snapshots"
            ? Refusing(HttpStatusCode.BadRequest, """{"error":"The selector names no Thing."}""")
            : RespondLikeAModelThatBindsItsRoles(request));

        var reading = () => gateway.ReadRunRecordAsync(Guid.NewGuid(), CancellationToken.None);

        (await reading.Should().ThrowAsync<HttpRequestException>()).Which.Message
            .Should().Contain("The selector names no Thing.");
    }

    [Fact]
    public async Task Bug10354_a_refused_subscription_to_the_cadences_carries_the_brokers_refusal_words()
    {
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath == "/api/subscriptions"
            ? Refusing(HttpStatusCode.Forbidden, """{"error":"This model's token may not subscribe."}""")
            : new HttpResponseMessage(HttpStatusCode.NotFound), cadenceStreamRetry: TimeSpan.FromMilliseconds(10));
        await using var _ = gateway;

        var looking = () => gateway.CadencesAsync(CancellationToken.None);

        (await looking.Should().ThrowAsync<HttpRequestException>()).Which.Message
            .Should().Contain("This model's token may not subscribe.");
    }

    [Fact]
    public async Task Bug10354_a_refused_cadence_stream_is_logged_with_the_brokers_refusal_words()
    {
        var subscriptionId = Guid.NewGuid();
        var logged = new CapturingLogger<MyceliumGateway>();
        var (gateway, _) = NewGateway(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/subscriptions" when request.Method == HttpMethod.Post => Json(HttpStatusCode.OK, SubscriptionAnswer(subscriptionId)),
            var path when path == $"/api/subscriptions/{subscriptionId}/stream" =>
                Refusing(HttpStatusCode.Forbidden, """{"error":"The subscription belongs to another model."}"""),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }, cadenceStreamRetry: TimeSpan.FromMilliseconds(10), logger: logged);
        await using var _ = gateway;

        await gateway.CadencesAsync(CancellationToken.None);

        await Settle.UntilAsync(() => logged.Lines.Any(line => line.Contains("The subscription belongs to another model.")),
            "the stream's refusal is logged with the broker's words");
    }

    [Fact]
    public async Task Bug10415_a_refused_read_of_a_relationship_fails_and_never_reads_as_no_relationship()
    {
        var (gateway, _) = NewGateway(_ => Refusing(HttpStatusCode.InternalServerError, """{"error":"The commit log is not readable."}"""));

        var reading = () => gateway.PredicateOfAsync(Guid.NewGuid(), CancellationToken.None);

        var refused = (await reading.Should().ThrowAsync<HttpRequestException>()).Which;
        refused.Message.Should().Contain("The commit log is not readable.");
        refused.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task A_relationship_the_broker_does_not_hold_names_no_predicate()
    {
        var (gateway, _) = NewGateway(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        (await gateway.PredicateOfAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
    }

    private static async Task<JsonElement> ReadJson(HttpRequestMessage request) =>
        JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync());
}
