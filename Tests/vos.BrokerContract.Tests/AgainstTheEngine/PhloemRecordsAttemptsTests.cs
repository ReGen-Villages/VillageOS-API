using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Phloem.Services;
using vos.Service.Shared.Roles;
using Xunit;
using vos.Service.Shared;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

// The attempts a node run makes, as the engine holds them: written one by one, read back in order with the run's
// record, and the node run found again while it stands between attempts or in the middle of a call.
public class PhloemRecordsAttemptsTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public PhloemRecordsAttemptsTests(TheEngine engine) => _engine = engine;

    private static readonly DateTimeOffset Noon = new(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);

    private async Task<(MyceliumGateway Gateway, Guid RunId, Guid NodeId)> ANodeRunThatTriedAsync()
    {
        foreach (var predicate in new[] { PlatformPredicates.Is, ModelNames.Binds })
            await _engine.DeclareOnceAsync(predicate);
        await _engine.BindTheRunRecordRolesAsync();
        await _engine.PlayingAsync(PipelineRoles.PipelineRun, "PipelineRun", isArchetype: true);
        await _engine.PlayingAsync(PipelineRoles.NodeRun, "NodeRun", isArchetype: true);
        await _engine.PlayingAsync(PipelineRoles.Attempt, "Attempt", isArchetype: true);
        await _engine.PlayingAsync(PipelineRoles.Orchestrator, "PhloemPrototype", isArchetype: true);
        var gateway = new MyceliumGateway(_engine.ClientFactory, NullLogger<MyceliumGateway>.Instance, TheEngine.Url, new ModelClock(), new LaunchToken(_engine.AdminToken));
        var runId = Guid.NewGuid();
        var nodeId = await _engine.DeclareANodeAsync();
        await gateway.CreateRunAsync(runId, await _engine.DeclareAsync($"Pipeline {Guid.NewGuid():N}"), CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Running, null, CancellationToken.None);
        await gateway.RecordAttemptAsync(runId, nodeId, null, new AttemptRecord(1, Noon, Noon.AddSeconds(1), RunStatus.Failed, "the service was away"), CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, nodeId, "Echo", RunStatus.Trying, "the service was away", CancellationToken.None);
        await gateway.RecordAttemptAsync(runId, nodeId, null, new AttemptRecord(2, Noon.AddMinutes(1), Noon.AddMinutes(1).AddSeconds(1), RunStatus.Failed, "still away"), CancellationToken.None);
        return (gateway, runId, nodeId);
    }

    [FactAgainstTheEngine]
    public async Task Each_attempt_is_read_back_in_order_with_its_instants_and_the_node_run_counts_them()
    {
        var (gateway, runId, nodeId) = await ANodeRunThatTriedAsync();

        var record = await gateway.ReadRunRecordAsync(runId, CancellationToken.None);

        var attempts = record!.Nodes[nodeId].AttemptsMade;
        attempts.Select(attempt => attempt.Number).Should().Equal(1, 2);
        attempts[1].Should().Be(new AttemptRecord(2, Noon.AddMinutes(1), Noon.AddMinutes(1).AddSeconds(1), RunStatus.Failed, "still away"));
        record.Nodes[nodeId].Status.Should().Be(RunStatus.Trying);
    }

    [FactAgainstTheEngine]
    public async Task The_steps_that_calculate_again_are_read_back_as_trying_beside_the_saves_attempt()
    {
        var (gateway, runId, save) = await ANodeRunThatTriedAsync();
        var draw = await _engine.DeclareANodeAsync();
        await gateway.SetNodeRunStatusAsync(runId, draw, "Draw", RunStatus.Succeeded, null, CancellationToken.None);
        foreach (var index in new[] { 0, 1 }) await gateway.SetNodeRunStatusAsync(runId, draw, "Draw", RunStatus.Succeeded, null, CancellationToken.None, index, total: 2);

        await gateway.RecordCalculatingAgainAsync(runId, save, new AttemptRecord(3, Noon.AddMinutes(2), Noon.AddMinutes(2).AddSeconds(1), RunStatus.Failed, "a level changed"),
            [new StepTakenBack(draw, "Draw", [0, 1])], CancellationToken.None);

        var nodes = (await gateway.ReadRunRecordAsync(runId, CancellationToken.None))!.Nodes;
        nodes[save].Status.Should().Be(RunStatus.Trying);
        nodes[save].AttemptsMade.Select(attempt => attempt.Number).Should().Equal(1, 2, 3);
        nodes[draw].Status.Should().Be(RunStatus.Trying);
        nodes[draw].Items!.Select(item => item.Status).Should().Equal(RunStatus.Trying, RunStatus.Trying);
    }

    [FactAgainstTheEngine]
    public async Task A_node_run_standing_between_attempts_is_found_on_start()
    {
        var (gateway, runId, nodeId) = await ANodeRunThatTriedAsync();

        var unfinished = (await gateway.ListHeldRunsAsync(CancellationToken.None)).Unfinished;

        unfinished.Should().Contain(new UnfinishedNodeRun(runId, nodeId));
    }

    [FactAgainstTheEngine]
    public async Task A_node_run_left_in_the_middle_of_a_call_is_found_on_start_and_a_finished_one_is_not()
    {
        var (gateway, runId, _) = await ANodeRunThatTriedAsync();
        var (calling, finished) = (await _engine.DeclareANodeAsync(), await _engine.DeclareANodeAsync());
        await gateway.SetNodeRunStatusAsync(runId, calling, "Check", RunStatus.Running, null, CancellationToken.None);
        await gateway.SetNodeRunStatusAsync(runId, finished, "Record", RunStatus.Succeeded, null, CancellationToken.None);

        var unfinished = (await gateway.ListHeldRunsAsync(CancellationToken.None)).Unfinished;

        unfinished.Should().Contain(new UnfinishedNodeRun(runId, calling));
        unfinished.Should().NotContain(new UnfinishedNodeRun(runId, finished));
    }

    [FactAgainstTheEngine]
    public async Task A_node_run_whose_node_is_deleted_in_the_middle_of_a_call_is_found_on_start_and_can_be_ended()
    {
        var (gateway, runId, tried) = await ANodeRunThatTriedAsync();
        var deleted = await _engine.DeclareANodeAsync();
        await gateway.SetNodeRunStatusAsync(runId, deleted, "Check", RunStatus.Running, null, CancellationToken.None);
        (await _engine.Admin.DeleteAsync($"/api/things/{deleted}")).EnsureSuccessStatusCode();

        var unfinished = (await gateway.ListHeldRunsAsync(CancellationToken.None)).Unfinished;
        var left = (await gateway.ReadRunRecordAsync(runId, CancellationToken.None))!;
        var nodeRun = left.OfDeletedNodes.Should().ContainSingle().Subject;
        await gateway.SetStatusOfADeletedNodesRunAsync(nodeRun.NodeRunId, RunStatus.Interrupted, "its node is deleted", null, CancellationToken.None);

        unfinished.Should().Contain(new UnfinishedNodeRun(runId, null));
        left.Nodes.Keys.Should().Equal(tried);
        nodeRun.Record.Status.Should().Be(RunStatus.Running);
        var ended = (await gateway.ReadRunRecordAsync(runId, CancellationToken.None))!;
        ended.HasAnInterruptedNodeRun.Should().BeTrue();
        ended.OfDeletedNodes.Should().ContainSingle().Which.Record.Error.Should().Be("its node is deleted");
    }
}
