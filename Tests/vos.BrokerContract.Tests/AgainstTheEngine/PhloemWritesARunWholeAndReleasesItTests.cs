using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Phloem.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class PhloemWritesARunWholeAndReleasesItTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public PhloemWritesARunWholeAndReleasesItTests(TheEngine engine) => _engine = engine;

    private MyceliumGateway Gateway() => new(
        _engine.ClientFactory, NullLogger<MyceliumGateway>.Instance, TheEngine.Url, new ModelClock(), new LaunchToken(_engine.AdminToken));

    private async Task<Guid> APipelineInAModelThatBindsItsRunRolesAsync()
    {
        foreach (var predicate in new[] { PlatformPredicates.Is, ModelNames.Binds })
            await _engine.DeclareOnceAsync(predicate);
        await _engine.BindTheRunRecordRolesAsync();
        await _engine.PlayingAsync(PipelineRoles.PipelineRun, "PipelineRun", isArchetype: true);
        await _engine.PlayingAsync(PipelineRoles.NodeRun, "NodeRun", isArchetype: true);
        await _engine.PlayingAsync(PipelineRoles.Orchestrator, "PhloemPrototype", isArchetype: true);
        await _engine.PlayingAsync(PipelineRoles.RunSubject, "about");
        return await _engine.DeclareAsync($"Pipeline {Guid.NewGuid():N}");
    }

    private async Task<IEnumerable<Guid>> RunsOwingAReportAsync() =>
        (await Gateway().ListHeldRunsAsync(CancellationToken.None)).Owed.Select(owed => owed.RunId);

    [FactAgainstTheEngine]
    public async Task A_run_whose_subject_the_model_does_not_hold_is_not_recorded_at_all()
    {
        var pipelineId = await APipelineInAModelThatBindsItsRunRolesAsync();
        var runId = Guid.NewGuid();

        var creating = () => Gateway().CreateRunAsync(runId, pipelineId, CancellationToken.None, new RunSubject(Guid.NewGuid(), "a deleted site"));

        await creating.Should().ThrowAsync<Exception>();
        (await Gateway().ReadRunRecordAsync(runId, CancellationToken.None)).Should().BeNull();
    }

    [FactAgainstTheEngine]
    public async Task A_finished_run_is_held_until_its_report_is_sent_and_releasing_it_twice_succeeds()
    {
        var pipelineId = await APipelineInAModelThatBindsItsRunRolesAsync();
        var runId = Guid.NewGuid();
        var gateway = Gateway();
        await gateway.CreateRunAsync(runId, pipelineId, CancellationToken.None, callRecordId: Guid.NewGuid());
        await gateway.SetRunStatusAsync(runId, RunStatus.Succeeded, CancellationToken.None, heldUntilReported: true);
        var owingBeforeTheRelease = await RunsOwingAReportAsync();

        await gateway.ReleaseRunAsync(runId, CancellationToken.None);
        await gateway.ReleaseRunAsync(runId, CancellationToken.None);

        owingBeforeTheRelease.Should().Contain(runId);
        (await RunsOwingAReportAsync()).Should().NotContain(runId);
    }

    [FactAgainstTheEngine]
    public async Task A_run_that_finishes_owing_no_report_is_released_with_its_status()
    {
        var pipelineId = await APipelineInAModelThatBindsItsRunRolesAsync();
        var runId = Guid.NewGuid();
        var gateway = Gateway();
        await gateway.CreateRunAsync(runId, pipelineId, CancellationToken.None, callRecordId: Guid.NewGuid());

        await gateway.SetRunStatusAsync(runId, RunStatus.Succeeded, CancellationToken.None);

        (await RunsOwingAReportAsync()).Should().NotContain(runId);
        (await Gateway().ReadRunRecordAsync(runId, CancellationToken.None))!.Status.Should().Be(RunStatus.Succeeded);
    }

    [FactAgainstTheEngine]
    public async Task Bug10789_a_node_run_whose_first_write_arrived_although_its_answer_was_lost_is_one_node_run_and_keeps_its_attempts()
    {
        var pipelineId = await APipelineInAModelThatBindsItsRunRolesAsync();
        await _engine.PlayingAsync(PipelineRoles.Attempt, "Attempt", isArchetype: true);
        var (runId, nodeId, started) = (Guid.NewGuid(), await _engine.DeclareANodeAsync(), DateTimeOffset.UtcNow);
        var transport = new LosingAnswers(_engine.Transport);
        var gateway = new MyceliumGateway(
            new PerCallHttpClientFactory(transport), NullLogger<MyceliumGateway>.Instance, TheEngine.Url, new ModelClock(), new LaunchToken(_engine.AdminToken));
        await gateway.CreateRunAsync(runId, pipelineId, CancellationToken.None);
        transport.Losing = true;
        var starting = () => gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        await starting.Should().ThrowAsync<HttpRequestException>();
        transport.Losing = false;
        var arrived = await NodeRunsOfAsync(runId);
        await gateway.RecordAttemptAsync(runId, nodeId, null, new AttemptRecord(1, started, started.AddSeconds(1), RunStatus.Failed, null), CancellationToken.None);

        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Trying, null, CancellationToken.None);

        var nodeRun = (await NodeRunsOfAsync(runId)).Should().ContainSingle().Subject;
        nodeRun.Id.Should().Be(arrived.Should().ContainSingle().Subject.Id);
        nodeRun.PropertyString(ModelNames.Status).Should().Be(RunStatus.Trying);
        nodeRun.PropertyString(ModelNames.Attempts).Should().Be("1");
        nodeRun.PropertyString(ModelNames.StartedUtc).Should().Be(arrived[0].PropertyString(ModelNames.StartedUtc));
        (await Gateway().ReadRunRecordAsync(runId, CancellationToken.None))!.Nodes[nodeId].Attempts.Should().ContainSingle();
    }

    private async Task<IReadOnlyList<GraphThing>> NodeRunsOfAsync(Guid runId)
    {
        var read = await _engine.Admin.PostAsJsonAsync("/api/snapshots", new
        {
            ids = new[] { runId, PipelineRoles.HoldsNodeRun.Id },
            names = new[] { ModelNames.Binds },
            traverse = new object[]
            {
                new { predicate = ModelNames.Binds, direction = "outgoing", depth = 1 },
                new { predicateRole = PipelineRoles.HoldsNodeRun.Id, direction = "outgoing", depth = 1 },
            },
            includeIsAncestors = false,
            includeRelationships = true,
            relationships = new object[]
            {
                new { predicate = ModelNames.Binds, direction = "outgoing" },
                new { predicateRole = PipelineRoles.HoldsNodeRun.Id, direction = "outgoing" },
            },
        });
        read.EnsureSuccessStatusCode();
        var graph = SnapshotParser.Parse(await read.Content.ReadFromJsonAsync<JsonElement>());
        return graph.OutgoingAlong(graph.Thing(runId)!, PipelineRoles.HoldsNodeRun).ToList();
    }

    private sealed class LosingAnswers(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        public bool Losing { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var answer = await base.SendAsync(request, cancellationToken);
            if (Losing && request.RequestUri!.AbsolutePath == "/api/model/fragment") throw new HttpRequestException("the answer was lost");
            return answer;
        }
    }
}
