using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phloem.Tests;

// Without the failure answer, a box whose call failed for good would wait out its time limit.
public class FailedCallAnswerTests
{
    private static readonly RunSubject Submission = new(Guid.NewGuid(), "Submission 12");
    private const string CallError = "Service call failed for connection 'balancesEnergy connection' (HTTP 500): no weather source";

    private static (FakeGateway Gateway, PipelineExecutor Executor) Arrange(GraphFixture fixture)
    {
        var gateway = new FakeGateway(fixture.Build())
        {
            OnCall = (_, envelope) => new NodeCallResult(200, JsonSerializer.Serialize(
                new { result = "success", outputs = new { @out = envelope.GetProperty("inputs").GetProperty("in") } })),
        };
        return (gateway, new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, new ModelClock()));
    }

    [Fact]
    public async Task A_wait_answered_with_a_failed_call_fails_with_the_calls_error_and_the_run_follows_its_fail_wire()
    {
        var box = TestGraphs.WaitBoxPipeline(reportsAFailure: true);
        var (gateway, executor) = Arrange(box.Fixture);
        var runId = (await executor.RunAsync(box.PipelineId, default, CancellationToken.None, subject: Submission)).RunId;

        var taken = await executor.TakesAsAnAnswerAsync(gateway.NodeRunIdOf(runId, box.Wait.Id), CallError, new AnswerTimings(), CancellationToken.None);

        taken.Should().BeTrue();
        await Settle.UntilAsync(() => gateway.Called.Contains("report"), "the failed wait follows its fail wire");
        gateway.Records[(runId, box.Wait.Id)].Status.Should().Be(RunStatus.Failed);
        gateway.Records[(runId, box.Wait.Id)].Error.Should().Be(CallError);
        gateway.ResumesWritten.Should().BeEmpty();
        gateway.Called.Should().NotContain("publish");
    }

    [Fact]
    public async Task A_relate_box_answered_with_a_failed_call_and_no_fail_wire_fails_its_run()
    {
        var box = TestGraphs.RelateBoxPipeline();
        var (gateway, executor) = Arrange(box.Fixture);
        var runId = (await executor.RunAsync(box.PipelineId, default, CancellationToken.None, subject: Submission)).RunId;

        await executor.TakesAsAnAnswerAsync(gateway.NodeRunIdOf(runId, box.Relate.Id), CallError, new AnswerTimings(), CancellationToken.None);

        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) == RunStatus.Failed, "the failed call fails the run");
        gateway.Records[(runId, box.Relate.Id)].Error.Should().Be(CallError);
        gateway.Envelopes.Should().NotContain(sent => sent.Subdomain == "publish");
    }

    [Fact]
    public async Task A_wait_answered_with_a_failed_call_that_follows_a_predicate_reads_nothing_along_it()
    {
        var box = TestGraphs.WaitBoxPipeline(follows: true, reportsAFailure: true);
        var (gateway, executor) = Arrange(box.Fixture);
        var runId = (await executor.RunAsync(box.PipelineId, default, CancellationToken.None, subject: Submission)).RunId;
        gateway.ReachedAlongFailure = new InvalidOperationException("the model was read along the followed predicate");

        await executor.TakesAsAnAnswerAsync(gateway.NodeRunIdOf(runId, box.Wait.Id), CallError, new AnswerTimings(), CancellationToken.None);

        await Settle.UntilAsync(() => gateway.Called.Contains("report"), "the failed wait follows its fail wire");
        gateway.Records[(runId, box.Wait.Id)].Error.Should().Be(CallError);
    }

    [Fact]
    public async Task A_restarted_orchestrator_fails_a_wait_the_platform_answered_with_a_failed_call_while_it_was_away()
    {
        var box = TestGraphs.WaitBoxPipeline(reportsAFailure: true);
        var (gateway, executor) = Arrange(box.Fixture);
        var runId = (await executor.RunAsync(box.PipelineId, default, CancellationToken.None, subject: Submission)).RunId;
        gateway.Answers[(runId, box.Wait.Id)] = WaitAnswer.Done;
        gateway.CallsFailedWith[(runId, box.Wait.Id)] = CallError;

        var recovered = await new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, new ModelClock()).RecoverWaitsAsync();

        recovered.Resumed.Should().Be(1);
        gateway.Records[(runId, box.Wait.Id)].Status.Should().Be(RunStatus.Failed);
        gateway.Records[(runId, box.Wait.Id)].Error.Should().Be(CallError);
        gateway.Called.Should().Equal("report");
    }
}
