using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Phloem.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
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
        foreach (var predicate in new[] { PlatformPredicates.Is, ModelNames.Has, ModelNames.Of, ModelNames.Binds })
            await _engine.DeclareOnceAsync(predicate);
        await _engine.BindOnceAsync(PlatformRoles.Holding, await _engine.TheOnlyThingNamedAsync(ModelNames.Has));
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
}
