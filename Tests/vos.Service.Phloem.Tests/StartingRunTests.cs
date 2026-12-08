using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phloem.Tests;

// A follow-on node starts a second run of the pipeline it stands for, about the same subject, carrying what reached
// the node as its parameters, and the first run carries on to its Output node.
public class StartingRunTests
{
    private static readonly RunSubject Plot = new(Guid.NewGuid(), "Plot 7");

    private static readonly JsonElement Seed = JsonSerializer.SerializeToElement(new { seed = "world" });

    private static (TestGraphs.StartingFixture Starting, FakeGateway Gateway, PipelineExecutor Executor) Arrange(
        string? transformIntoTheFollowOn = null, bool nextPublished = true, string nextReads = "result", ILogger<PipelineExecutor>? logger = null)
    {
        var starting = TestGraphs.StartingPipeline(transformIntoTheFollowOn: transformIntoTheFollowOn, nextPublished: nextPublished, nextReads: nextReads);
        var gateway = new FakeGateway(starting.Fixture.Build())
        {
            OnCall = (subdomain, envelope) => subdomain is "ech" or TestGraphs.NextSubdomain
                ? NodeOk(("echo", envelope.GetProperty("inputs").GetProperty("message").GetString()!))
                : NodeFail($"unexpected {subdomain}"),
        };
        return (starting, gateway, new PipelineExecutor(gateway, logger ?? NullLogger<PipelineExecutor>.Instance, new ModelClock()));
    }

    private static async Task<PipelineRunResult> FirstRunAsync(PipelineExecutor executor, TestGraphs.StartingFixture starting)
    {
        var running = executor.RunAsync(starting.PipelineId, Seed, CancellationToken.None);
        await Settle.ForAsync(running, "the first run ends without waiting for the run it started to end");
        return await running;
    }

    private static NodeRunResult FollowOn(PipelineRunResult run) => run.Nodes.Single(node => node.Name == TestGraphs.FollowOnNode);

    private static string NotStarted(string why) => $"'What follows' could not be started from '{TestGraphs.FollowOnNode}': {why}";

    [Fact]
    public async Task A_follow_on_node_leaves_a_second_run_about_the_same_subject_carrying_what_reached_it_and_naming_the_first()
    {
        var (starting, gateway, executor) = Arrange();

        var first = await executor.RunAsync(starting.PipelineId, JsonSerializer.SerializeToElement(new { seed = "world" }), CancellationToken.None, subject: Plot);

        first.Success.Should().BeTrue();
        await Settle.UntilAsync(() => { lock (gateway.RunsCreated) return gateway.RunsCreated.Count == 2; }, "the second run is recorded");
        var second = gateway.RunsCreated.Last();
        second.PipelineId.Should().Be(starting.NextPipelineId);
        second.StartedBy.Should().Be(first.RunId);
        second.Repeats.Should().BeNull("a follow-on run does not repeat the run that started it");
        second.Subject.Should().Be(Plot);
        var parameters = gateway.Runs[second.RunId].Parameters;
        parameters.EnumerateObject().Select(parameter => parameter.Name).Should().Equal("subject", "result");
        parameters.GetProperty("result").GetString().Should().Be("world");
        var followOn = first.Nodes.Single(node => node.Name == TestGraphs.FollowOnNode);
        followOn.Status.Should().Be(RunStatus.Succeeded);
        followOn.Outputs[ModelNames.StartedRun].GetString().Should().Be(second.RunId.ToString());
        first.Result!.Value.GetProperty("result").GetString().Should().Be("world", "the follow-on node passes on what reached it");
    }

    [Fact]
    public async Task A_follow_on_node_whose_inputs_cannot_be_assembled_fails_naming_the_pipeline_it_would_have_started_and_starts_nothing()
    {
        var (starting, gateway, executor) = Arrange(transformIntoTheFollowOn: "$error(\"the wire refuses\")");

        var result = await executor.RunAsync(starting.PipelineId, JsonSerializer.SerializeToElement(new { seed = "world" }), CancellationToken.None);

        result.Success.Should().BeFalse();
        result.Nodes.Single(node => node.Name == TestGraphs.FollowOnNode).Error
            .Should().StartWith($"'What follows' could not be started from '{TestGraphs.FollowOnNode}':");
        gateway.RunsCreated.Should().ContainSingle();
    }

    [Fact]
    public async Task A_run_no_follow_on_node_started_names_no_starting_run()
    {
        var (starting, gateway, executor) = Arrange();

        await executor.RunAsync(starting.PipelineId, JsonSerializer.SerializeToElement(new { seed = "world" }), CancellationToken.None);

        gateway.RunsCreated.First().StartedBy.Should().BeNull();
    }

    [Fact]
    public async Task Bug9701_A_follow_on_node_to_a_pipeline_not_yet_published_fails_naming_that_pipeline_and_the_refusal()
    {
        var (starting, gateway, executor) = Arrange(nextPublished: false);

        var first = await FirstRunAsync(executor, starting);

        first.Success.Should().BeFalse();
        FollowOn(first).Status.Should().Be(RunStatus.Failed);
        FollowOn(first).Error.Should().Be(NotStarted("Pipeline is invalid: 'What follows' is a draft, so it runs only as a rehearsal."));
        gateway.RunStatusOf(gateway.RunsCreated.Last().RunId).Should().Be(RunStatus.Refused);
    }

    [Fact]
    public async Task Bug9701_A_follow_on_node_whose_parameters_leave_a_required_input_of_the_started_pipeline_empty_fails_with_that_refusal()
    {
        var (starting, gateway, executor) = Arrange(nextReads: "greeting");

        var first = await FirstRunAsync(executor, starting);

        FollowOn(first).Status.Should().Be(RunStatus.Failed);
        FollowOn(first).Error.Should().Be(NotStarted(
            $"Pipeline is invalid: '{TestGraphs.NextNode}' needs its port 'message' filled from the run parameter 'greeting', which the run was not given."));
        gateway.RunStatusOf(gateway.RunsCreated.Last().RunId).Should().Be(RunStatus.Refused);
    }

    [Fact]
    public async Task Bug9701_A_follow_on_node_to_a_published_pipeline_succeeds_naming_the_started_run_while_that_run_still_goes_on()
    {
        var (starting, gateway, executor) = Arrange();
        var nextAnswer = new TaskCompletionSource<NodeCallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        gateway.OnCallAsync = (subdomain, envelope) =>
            subdomain == TestGraphs.NextSubdomain ? nextAnswer.Task : Task.FromResult(gateway.OnCall(subdomain, envelope));

        var first = await FirstRunAsync(executor, starting);

        FollowOn(first).Status.Should().Be(RunStatus.Succeeded);
        var started = Guid.Parse(FollowOn(first).Outputs[ModelNames.StartedRun].GetString()!);
        gateway.RunStatusOf(started).Should().Be(RunStatus.Running);
        nextAnswer.SetResult(NodeOk(("echo", "world")));
        await Settle.UntilAsync(() => gateway.RunStatusOf(started) == RunStatus.Succeeded, "the started run ends once its call is answered");
    }

    [Fact]
    public async Task Bug9701_A_run_cancelled_while_its_follow_on_node_waits_for_the_started_run_to_be_recorded_ends_without_waiting_further()
    {
        var (starting, gateway, executor) = Arrange();
        var recording = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var echo = gateway.OnCall;
        gateway.OnCall = (subdomain, envelope) =>
        {
            gateway.RunCreationHeldUntil = recording.Task;
            return echo(subdomain, envelope);
        };
        using var caller = new CancellationTokenSource();

        var running = executor.RunAsync(starting.PipelineId, Seed, caller.Token);
        await Settle.UntilAsync(() => gateway.WrittenUnder.Select(write => write.RunId).Distinct().Count() == 2, "the started run is being recorded");
        caller.Cancel();

        await Settle.ForAsync(running.ContinueWith(_ => { }, TaskScheduler.Default), "the cancelled run ends while the started run is still being recorded");
        recording.SetResult();
    }

    [Fact]
    public async Task Bug9701_A_follow_on_node_whose_started_run_cannot_be_recorded_fails_saying_why()
    {
        var (starting, gateway, executor) = Arrange();
        var echo = gateway.OnCall;
        gateway.OnCall = (subdomain, envelope) =>
        {
            gateway.RunCreationFailure = new InvalidOperationException("The model refused the write.");
            return echo(subdomain, envelope);
        };

        var first = await FirstRunAsync(executor, starting);

        FollowOn(first).Status.Should().Be(RunStatus.Failed);
        FollowOn(first).Error.Should().Be(NotStarted("The model refused the write."));
    }

    [Fact]
    public async Task Bug9701_A_follow_on_node_whose_started_run_throws_before_it_is_recorded_fails_saying_why()
    {
        var (starting, gateway, executor) = Arrange(logger: new ThrowingFromItsFirstError());
        var echo = gateway.OnCall;
        gateway.OnCall = (subdomain, envelope) =>
        {
            gateway.LoadFailure = new InvalidOperationException("The model did not answer.");
            return echo(subdomain, envelope);
        };

        var first = await FirstRunAsync(executor, starting);

        FollowOn(first).Status.Should().Be(RunStatus.Failed);
        FollowOn(first).Error.Should().Be(NotStarted(ThrowingFromItsFirstError.Thrown));
    }

    // Nothing else throws out of a run before it is recorded, so a failing log stands in for whatever might.
    private sealed class ThrowingFromItsFirstError : ILogger<PipelineExecutor>
    {
        public const string Thrown = "The log could not be written.";
        private int _errors;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error && Interlocked.Increment(ref _errors) == 1) throw new InvalidOperationException(Thrown);
        }
    }

    private static NodeCallResult NodeOk(params (string Port, string Value)[] outputs) =>
        new(200, JsonSerializer.Serialize(new { result = "success", outputs = outputs.ToDictionary(o => o.Port, o => o.Value) }));

    private static NodeCallResult NodeFail(string error) =>
        new(200, JsonSerializer.Serialize(new { result = "fail", error }));
}
