using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Phloem.Services;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phloem.Tests;

// A node with a retry policy keeps calling a service it cannot reach, writes each attempt as it happens, and hands its
// subject to another drawing when trying ends without an answer.
public class RetryTests
{
    private static readonly RunSubject Plot = new(Guid.NewGuid(), "Plot 7");

    // By default one model minute passes in ten real milliseconds, so a pause is taken without a test that waits long.
    private static ModelClock FastClock(double rate = 6000, TimeProvider? real = null)
    {
        var clock = new ModelClock(real);
        clock.AnchorTo(new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero), rate);
        return clock;
    }

    private sealed class ClockBehindTheTimer : TimeProvider
    {
        private readonly DateTimeOffset _started = System.GetUtcNow();

        public override DateTimeOffset GetUtcNow() => _started + (System.GetUtcNow() - _started) / 2;
    }

    private sealed class ClockMovedByHand : TimeProvider
    {
        private long _aheadTicks;

        public void Move(TimeSpan by) => Interlocked.Add(ref _aheadTicks, by.Ticks);

        public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + TimeSpan.FromTicks(Interlocked.Read(ref _aheadTicks));
    }

    private static (TestGraphs.RetryFixture Retry, FakeGateway Gateway, PipelineExecutor Executor) Arrange(
        Func<int, NodeCallResult> answerToCall, bool bindsHandOver = false, double clockRate = 6000, TimeProvider? real = null, bool perItem = false,
        params (string Name, object Value)[] policy)
    {
        var retry = TestGraphs.RetryPipeline(bindsHandOver, perItem: perItem, policy: policy);
        var calls = 0;
        var gateway = new FakeGateway(retry.Fixture.Build())
        {
            OnCall = (_, _) => answerToCall(Interlocked.Increment(ref calls)),
        };
        return (retry, gateway, new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, FastClock(clockRate, real), real: real));
    }

    private static NodeCallResult Answer() => new(200, JsonSerializer.Serialize(new { result = "success", outputs = new { @out = "echoed" } }));

    private static NodeCallResult Unreachable() => throw new HttpRequestException("the service is away");

    private static JsonElement Seed() => JsonSerializer.SerializeToElement(new { seed = "world" });

    [Fact]
    public async Task A_node_whose_service_fails_twice_and_then_answers_completes_with_three_attempts_recorded()
    {
        var (retry, gateway, executor) = Arrange(call => call < 3 ? Unreachable() : Answer(), policy: [("attempts", 3), ("pauseMinutes", 1)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Called.Should().HaveCount(3);
        var attempts = gateway.AttemptsRecorded.Select(recorded => recorded.Attempt).ToList();
        attempts.Select(attempt => attempt.Number).Should().Equal(1, 2, 3);
        attempts.Select(attempt => attempt.Status).Should().Equal(RunStatus.Failed, RunStatus.Failed, RunStatus.Succeeded);
        attempts[0].Error.Should().Contain("the service is away");
        gateway.NodeStatuses.Count(status => status == ("Echo", RunStatus.Trying)).Should().Be(2);
        gateway.Records[(result.RunId, retry.Echo.Id)].AttemptsMade.Should().HaveCount(3);
        gateway.NodeErrorsWritten.Should().NotContain(written => written.Name == "Echo", "each attempt holds its own error, and the node run that answered has none");
    }

    // A model minute is a tenth of a real second here, well above the scheduling noise of a loaded machine, and only
    // lower bounds are asserted, since a busy machine can only lengthen a pause.
    [Fact]
    public async Task The_pause_before_each_attempt_grows_and_is_measured_on_the_model_clock()
    {
        var (retry, gateway, executor) = Arrange(call => call < 3 ? Unreachable() : Answer(), clockRate: 600,
            policy: [("attempts", 3), ("pauseMinutes", 1), ("pauseGrowth", 3)]);

        await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        var started = gateway.AttemptsRecorded.Select(recorded => recorded.Attempt.StartedUtc).ToList();
        (started[1] - started[0]).Should().BeGreaterThanOrEqualTo(TimeSpan.FromMinutes(1));
        (started[2] - started[1]).Should().BeGreaterThanOrEqualTo(TimeSpan.FromMinutes(3));
    }

    [Fact]
    public async Task A_pause_ends_when_the_model_clock_reaches_its_end_even_where_the_timer_fires_early()
    {
        var (retry, gateway, executor) = Arrange(call => call < 2 ? Unreachable() : Answer(), real: new ClockBehindTheTimer(),
            policy: [("attempts", 2), ("pauseMinutes", 1)]);

        await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        var attempts = gateway.AttemptsRecorded.Select(recorded => recorded.Attempt).ToList();
        (attempts[1].StartedUtc - attempts[0].FinishedUtc).Should().BeGreaterThanOrEqualTo(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task A_cancelled_run_leaves_its_pause_at_once()
    {
        var (retry, gateway, executor) = Arrange(call => call < 2 ? Unreachable() : Answer(), clockRate: 600,
            policy: [("attempts", 2), ("pauseMinutes", 600)]);
        using var cancelling = new CancellationTokenSource();

        var running = executor.RunAsync(retry.PipelineId, Seed(), cancelling.Token);
        await Settle.UntilAsync(() => gateway.NodeStatuses.Contains(("Echo", RunStatus.Trying)), "the node pauses before its second attempt");
        cancelling.Cancel();

        await Settle.UntilAsync(() => running.IsCompleted, "the pause ends when the run is cancelled");
    }

    [Fact]
    public async Task A_clock_that_stands_still_takes_the_pause_once_in_real_time()
    {
        var (retry, gateway, executor) = Arrange(call => call < 2 ? Unreachable() : Answer(), clockRate: 0,
            policy: [("attempts", 2), ("pauseMinutes", 0.001)]);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Called.Should().HaveCount(2);
        watch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(50),
            "the 60-millisecond pause was taken, and its timer can end a fraction of a millisecond before a stopwatch reaches 60");
    }

    [Fact]
    public async Task A_refusal_is_never_retried()
    {
        var (retry, gateway, executor) = Arrange(_ => new NodeCallResult(400, "{\"error\":\"no\"}"), policy: [("attempts", 3), ("pauseMinutes", 0)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.Called.Should().HaveCount(1);
        gateway.AttemptsRecorded.Should().ContainSingle().Which.Attempt.Status.Should().Be(RunStatus.Failed);
        gateway.NodeStatuses.Should().NotContain(("Echo", RunStatus.Trying));
    }

    [Fact]
    public async Task A_refusal_on_the_last_attempt_fails_the_node()
    {
        var (retry, gateway, executor) = Arrange(call => call < 2 ? Unreachable() : new NodeCallResult(400, "{\"error\":\"no\"}"),
            policy: [("attempts", 2), ("pauseMinutes", 0)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Nodes.Single(node => node.Name == "Echo").Status.Should().Be(RunStatus.Failed);
        result.Error.Should().Be("'Echo' failed, and no fail wire leaves it.");
        gateway.RunsCreated.Should().ContainSingle();
    }

    [Fact]
    public async Task An_answer_that_says_the_work_failed_is_final()
    {
        var (retry, gateway, executor) = Arrange(_ => new NodeCallResult(200, JsonSerializer.Serialize(new { result = "fail", error = "could not" })),
            policy: [("attempts", 3), ("pauseMinutes", 0)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.Called.Should().HaveCount(1);
        result.Nodes.Single(node => node.Name == "Echo").Error.Should().Be("could not");
    }

    private static NodeCallResult FailureThatCanBeTriedAgain(double? afterSeconds = null) =>
        new(200, JsonSerializer.Serialize(new
        {
            result = "fail",
            error = "the provider is down",
            retry = afterSeconds is { } seconds ? (object)new { afterSeconds = seconds } : new { },
        }));

    [Fact]
    public async Task A_step_answering_that_its_failure_can_be_tried_again_is_called_again_and_each_attempt_is_recorded()
    {
        var (retry, gateway, executor) = Arrange(call => call < 3 ? FailureThatCanBeTriedAgain() : Answer(), policy: [("attempts", 3), ("pauseMinutes", 1)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Called.Should().HaveCount(3);
        var attempts = gateway.AttemptsRecorded.Select(recorded => recorded.Attempt).ToList();
        attempts.Select(attempt => attempt.Status).Should().Equal(RunStatus.Failed, RunStatus.Failed, RunStatus.Succeeded);
        attempts[0].Error.Should().Be("the provider is down");
        gateway.NodeStatuses.Count(status => status == ("Echo", RunStatus.Trying)).Should().Be(2);
    }

    [Fact]
    public async Task A_step_answering_that_it_can_be_tried_again_every_time_fails_with_its_last_words_once_its_attempts_run_out()
    {
        var (retry, gateway, executor) = Arrange(_ => FailureThatCanBeTriedAgain(), policy: [("attempts", 3), ("pauseMinutes", 0)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.Called.Should().HaveCount(3);
        result.Nodes.Single(node => node.Name == "Echo").Error.Should().Be("the provider is down");
    }

    // A model minute is a tenth of a real second here; only a lower bound is asserted, since a busy machine can only lengthen a pause.
    [Fact]
    public async Task A_wait_the_step_asks_for_is_taken_when_it_is_longer_than_the_policy_pause()
    {
        var (retry, gateway, executor) = Arrange(call => call < 2 ? FailureThatCanBeTriedAgain(afterSeconds: 0.3) : Answer(), clockRate: 600,
            policy: [("attempts", 2), ("pauseMinutes", 1)]);

        await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        var attempts = gateway.AttemptsRecorded.Select(recorded => recorded.Attempt).ToList();
        (attempts[1].StartedUtc - attempts[0].FinishedUtc).Should().BeGreaterThanOrEqualTo(TimeSpan.FromMinutes(3));
    }

    [Theory]
    [InlineData("""{"afterSeconds":-5}""")]
    [InlineData("""{"afterSeconds":"soon"}""")]
    public async Task A_wait_that_is_not_a_number_of_seconds_is_ignored_and_the_step_is_still_tried_again(string retryAnswer)
    {
        var (retry, gateway, executor) = Arrange(
            call => call < 2 ? new NodeCallResult(200, $$"""{"result":"fail","error":"down","retry":{{retryAnswer}}}""") : Answer(),
            policy: [("attempts", 2), ("pauseMinutes", 0)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Called.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_wait_the_step_asks_for_that_runs_past_the_trying_time_ends_the_trying()
    {
        var (retry, gateway, executor) = Arrange(_ => FailureThatCanBeTriedAgain(afterSeconds: 3700), policy: [("attempts", 5), ("pauseMinutes", 0), ("tryingMinutes", 60)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.Called.Should().HaveCount(1, "3700 real seconds are past the hour of trying");
    }

    [Theory]
    [InlineData("""{"afterSeconds":0.7,"nothingSent":true}""")]
    [InlineData("""{"afterSeconds":0.7}""")]
    public async Task Bug10578_A_wait_the_step_asks_for_counts_in_real_time_against_the_trying_time(string retryAnswer)
    {
        var (retry, gateway, executor) = Arrange(call => call < 3 ? FailureAnswering(retryAnswer) : Answer(),
            policy: [("attempts", 3), ("pauseMinutes", 0), ("tryingMinutes", 60)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue("0.7 real seconds are far within an hour, though the model clock runs 70 minutes in them");
        gateway.Called.Should().HaveCount(3);
    }

    [Fact]
    public async Task Bug10578_A_call_that_was_held_and_sent_nothing_counts_in_real_time_against_the_trying_time()
    {
        var real = new ClockMovedByHand();
        var (retry, gateway, executor) = Arrange(
            call =>
            {
                if (call > 1) return Answer();
                real.Move(TimeSpan.FromSeconds(20));
                return FailureAnswering("""{"afterSeconds":0.01,"nothingSent":true}""");
            },
            real: real, policy: [("attempts", 2), ("pauseMinutes", 1), ("tryingMinutes", 60)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue("the call was held for 20 real seconds, in which the model clock runs 2000 minutes");
        gateway.Called.Should().HaveCount(2);
    }

    [Fact]
    public async Task Bug10578_An_item_kept_from_its_place_after_a_wait_it_asked_for_counts_that_time_in_real_time()
    {
        var real = new ClockMovedByHand();
        var (retry, gateway, executor) = Arrange(_ => Answer(), real: real, perItem: true,
            policy: [("attempts", 2), ("pauseMinutes", 1), ("tryingMinutes", 60), (ModelNames.ItemsAtOnce, 1)]);
        var northCalls = 0;
        gateway.OnCall = (_, envelope) =>
        {
            if (ReadingOf(envelope) == "North")
                return Interlocked.Increment(ref northCalls) < 3 ? FailureAnswering("""{"afterSeconds":0.01,"nothingSent":true}""") : Answer();
            real.Move(TimeSpan.FromSeconds(20));
            return Answer();
        };

        var result = await executor.RunAsync(retry.PipelineId,
            JsonSerializer.SerializeToElement(new { seed = new[] { "North", "South" } }), CancellationToken.None);

        result.Success.Should().BeTrue("the other item's call took 20 real seconds, in which the model clock runs 2000 minutes");
        ReadingsCalled(gateway).Count(reading => reading == "North").Should().Be(3);
    }

    [Fact]
    public async Task A_sent_call_that_outlasts_the_trying_time_on_the_model_clock_ends_the_trying()
    {
        var real = new ClockMovedByHand();
        var (retry, gateway, executor) = Arrange(
            _ =>
            {
                real.Move(TimeSpan.FromSeconds(20));
                return FailureThatCanBeTriedAgain();
            },
            real: real, policy: [("attempts", 3), ("pauseMinutes", 0), ("tryingMinutes", 60)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.Called.Should().HaveCount(1);
    }

    private static JsonElement ThreeReadings() => JsonSerializer.SerializeToElement(new { seed = new[] { "North", "South", "East" } });

    private static readonly (string, object)[] OneItemAtOnceGoingOnAfterAFailure =
        [("attempts", 3), ("pauseMinutes", 0), (ModelNames.ItemsAtOnce, 1), (ModelNames.OnItemError, ModelNames.OnItemErrorContinue)];

    private static NodeCallResult Refused() => new(200, """{"result":"fail","error":"the model refused the write"}""");

    [Fact]
    public async Task Bug10579_A_run_whose_subject_was_deleted_ends_at_its_first_failed_item_and_calls_nothing_more()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), perItem: true, policy: OneItemAtOnceGoingOnAfterAFailure);
        gateway.OnCall = (_, _) =>
        {
            lock (gateway.DeletedThings) gateway.DeletedThings.Add(Plot.Id);
            return Refused();
        };

        var result = await executor.RunAsync(retry.PipelineId, ThreeReadings(), CancellationToken.None, subject: Plot);

        gateway.Called.Should().HaveCount(1);
        gateway.RunStatusOf(result.RunId).Should().Be(RunStatus.Cancelled);
        gateway.RunError.Should().Contain("Plot 7").And.Contain("deleted");
        gateway.StoppedBy.Should().BeEmpty("no stop request ended it");
        gateway.NodeErrorsWritten.Should().Contain(written => written.Name == "Echo" && written.Error.Contains("the model refused the write"),
            "the item that failed keeps why it failed");
    }

    [Fact]
    public async Task Bug10579_A_failure_that_could_be_tried_again_is_not_when_the_runs_subject_was_deleted()
    {
        var (retry, gateway, executor) = Arrange(_ => FailureThatCanBeTriedAgain(), policy: [("attempts", 3), ("pauseMinutes", 0)]);
        gateway.DeletedThings.Add(Plot.Id);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None, subject: Plot);

        gateway.Called.Should().HaveCount(1);
        gateway.RunStatusOf(result.RunId).Should().Be(RunStatus.Cancelled);
    }

    [Fact]
    public async Task Bug10579_A_step_with_no_retry_policy_that_fails_after_the_runs_subject_was_deleted_ends_the_run_as_cancelled()
    {
        var (retry, gateway, executor) = Arrange(_ => Refused());
        gateway.DeletedThings.Add(Plot.Id);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None, subject: Plot);

        gateway.RunStatusOf(result.RunId).Should().Be(RunStatus.Cancelled);
    }

    [Fact]
    public async Task A_failed_item_of_a_run_whose_subject_stands_leaves_the_others_going()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), perItem: true, policy: OneItemAtOnceGoingOnAfterAFailure);
        gateway.OnCall = (_, envelope) => ReadingOf(envelope) == "North" ? Refused() : Answer();

        await executor.RunAsync(retry.PipelineId, ThreeReadings(), CancellationToken.None, subject: Plot);

        ReadingsCalled(gateway).Should().BeEquivalentTo("North", "South", "East");
    }

    [Fact]
    public async Task A_run_whose_calls_succeed_never_reads_its_subject_again()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), perItem: true, policy: OneItemAtOnceGoingOnAfterAFailure);

        await executor.RunAsync(retry.PipelineId, ThreeReadings(), CancellationToken.None, subject: Plot);

        gateway.SubjectsRead.Should().BeEmpty();
    }

    [Fact]
    public async Task A_subject_that_cannot_be_read_does_not_end_the_run()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), perItem: true, policy: OneItemAtOnceGoingOnAfterAFailure);
        gateway.OnCall = (_, envelope) => ReadingOf(envelope) == "North" ? Refused() : Answer();
        gateway.SubjectReadFailure = new HttpRequestException("the broker is away");

        await executor.RunAsync(retry.PipelineId, ThreeReadings(), CancellationToken.None, subject: Plot);

        gateway.Called.Should().HaveCount(3);
    }

    private static NodeCallResult FailureAnswering(string retryAnswer) =>
        new(200, $$"""{"result":"fail","error":"no turn yet","retry":{{retryAnswer}}}""");

    [Fact]
    public async Task A_step_that_sent_nothing_is_called_again_and_uses_no_attempt()
    {
        var (retry, gateway, executor) = Arrange(
            call => call < 5 ? FailureAnswering("""{"afterSeconds":0.01,"nothingSent":true}""") : Answer(),
            policy: [("attempts", 2), ("pauseMinutes", 1)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Called.Should().HaveCount(5);
        var attempts = gateway.AttemptsRecorded.Select(recorded => recorded.Attempt).ToList();
        attempts.Select(attempt => (attempt.Number, attempt.Status)).Should().Equal((1, RunStatus.Succeeded));
        gateway.NodeStatuses.Count(status => status == ("Echo", RunStatus.Trying)).Should().Be(4);
    }

    [Fact]
    public async Task A_step_that_sent_nothing_keeps_the_attempts_it_has_used()
    {
        var (retry, gateway, executor) = Arrange(
            call => call == 2 ? FailureAnswering("""{"afterSeconds":0.01,"nothingSent":true}""") : FailureThatCanBeTriedAgain(),
            policy: [("attempts", 2), ("pauseMinutes", 1)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.Called.Should().HaveCount(3);
        gateway.AttemptsRecorded.Select(recorded => recorded.Attempt.Number).Should().Equal(1, 2);
    }

    [Fact]
    public async Task A_step_that_sent_nothing_waits_only_as_long_as_it_asks_for_though_the_policy_pause_is_longer()
    {
        var (retry, _, executor) = Arrange(
            call => call < 2 ? FailureAnswering("""{"afterSeconds":0.01,"nothingSent":true}""") : Answer(),
            policy: [("attempts", 2), ("pauseMinutes", 120), ("tryingMinutes", 60)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue("the policy's pause would have run past the hour of trying");
    }

    [Theory]
    [InlineData("""{"nothingSent":true}""")]
    [InlineData("""{"afterSeconds":0,"nothingSent":true}""")]
    public async Task A_step_that_sent_nothing_and_asks_for_no_wait_takes_the_policys_first_pause(string retryAnswer)
    {
        var (retry, gateway, executor) = Arrange(
            call => call < 2 ? FailureAnswering(retryAnswer) : Answer(),
            policy: [("attempts", 2), ("pauseMinutes", 120), ("tryingMinutes", 60)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse("the first pause runs past the hour of trying");
        gateway.Called.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_step_that_never_sends_anything_fails_with_its_last_words_when_the_trying_time_runs_out()
    {
        var (retry, gateway, executor) = Arrange(
            _ => FailureAnswering("""{"afterSeconds":0.05,"nothingSent":true}"""),
            policy: [("attempts", 2), ("pauseMinutes", 1), ("tryingMinutes", 0.005)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        result.Nodes.Single(node => node.Name == "Echo").Error.Should().Be("no turn yet");
        gateway.AttemptsRecorded.Should().BeEmpty();
    }

    [Fact]
    public async Task An_answer_that_does_not_say_plainly_that_nothing_was_sent_uses_an_attempt()
    {
        var (retry, gateway, executor) = Arrange(
            _ => FailureAnswering("""{"nothingSent":"yes"}"""), policy: [("attempts", 2), ("pauseMinutes", 0)]);

        await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        gateway.AttemptsRecorded.Should().HaveCount(2);
    }

    // Each row is too long for a different step: making the wait, turning it into model time, or adding it to the time
    // the attempt finished.
    [Theory]
    [InlineData(1e300, 6000.0)]
    [InlineData(1e10, 6000.0)]
    [InlineData(3e11, 1.0)]
    public async Task A_wait_the_step_asks_for_that_is_too_long_to_hold_ends_the_trying_with_its_answer(double afterSeconds, double clockRate)
    {
        var (retry, gateway, executor) = Arrange(_ => FailureThatCanBeTriedAgain(afterSeconds), clockRate: clockRate,
            policy: [("attempts", 5), ("pauseMinutes", 0), ("tryingMinutes", 60)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.Called.Should().HaveCount(1);
        result.Nodes.Single(node => node.Name == "Echo").Error.Should().Be("the provider is down");
    }

    [Fact]
    public async Task A_step_with_no_retry_policy_answering_that_it_can_be_tried_again_fails_at_once()
    {
        var (retry, gateway, executor) = Arrange(_ => FailureThatCanBeTriedAgain());

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.Called.Should().HaveCount(1);
        result.Nodes.Single(node => node.Name == "Echo").Error.Should().Be("the provider is down");
    }

    [Fact]
    public async Task A_step_run_once_per_item_calls_again_only_the_item_whose_failure_can_be_tried_again()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), perItem: true, policy: [("attempts", 3), ("pauseMinutes", 0)]);
        var southCalls = 0;
        gateway.OnCall = (_, envelope) => envelope.GetProperty("inputs").GetProperty("in").GetString() == "South" && Interlocked.Increment(ref southCalls) == 1
            ? FailureThatCanBeTriedAgain()
            : Answer();

        var result = await executor.RunAsync(retry.PipelineId,
            JsonSerializer.SerializeToElement(new { seed = new[] { "North", "South", "East" } }), CancellationToken.None);

        result.Success.Should().BeTrue();
        ReadingsCalled(gateway).Should().BeEquivalentTo("North", "South", "South", "East");
        gateway.AttemptsRecorded.Where(made => made.Index == 1).Select(made => made.Attempt.Status).Should().Equal(RunStatus.Failed, RunStatus.Succeeded);
    }

    private static string ReadingOf(JsonElement envelope) => envelope.GetProperty("inputs").GetProperty("in").GetString()!;

    [Fact]
    public async Task With_one_item_at_once_the_other_items_are_called_while_the_first_waits_to_be_tried_again()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), perItem: true,
            policy: [("attempts", 2), ("pauseMinutes", 1), (ModelNames.ItemsAtOnce, 1)]);
        var northCalls = 0;
        gateway.OnCall = (_, envelope) => ReadingOf(envelope) == "North" && Interlocked.Increment(ref northCalls) == 1
            ? FailureThatCanBeTriedAgain()
            : Answer();

        var result = await executor.RunAsync(retry.PipelineId,
            JsonSerializer.SerializeToElement(new { seed = new[] { "North", "South", "East" } }), CancellationToken.None);

        result.Success.Should().BeTrue();
        ReadingsCalled(gateway).Should().Equal(new[] { "North", "South", "East", "North" },
            "an item that waits to be tried again gives its place up, so its pause holds up no other item");
    }

    [Fact]
    public async Task With_one_item_at_once_an_item_whose_pause_is_over_is_not_called_while_another_item_is_being_called()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), perItem: true,
            policy: [("attempts", 2), ("pauseMinutes", 1), (ModelNames.ItemsAtOnce, 1)]);
        var southAnswer = new TaskCompletionSource<NodeCallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var northCalls = 0;
        gateway.OnCallAsync = async (_, envelope) =>
        {
            if (ReadingOf(envelope) == "South") return await southAnswer.Task;
            return Interlocked.Increment(ref northCalls) == 1 ? FailureThatCanBeTriedAgain() : Answer();
        };

        var running = executor.RunAsync(retry.PipelineId,
            JsonSerializer.SerializeToElement(new { seed = new[] { "North", "South" } }), CancellationToken.None);
        await Settle.UntilAsync(() => ReadingsCalled(gateway).Contains("South"), "the second item is called");
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(100));
        var calledWhileSouthWasUnanswered = ReadingsCalled(gateway).ToArray();
        southAnswer.SetResult(Answer());
        var result = await running;

        calledWhileSouthWasUnanswered.Should().Equal(new[] { "North", "South" },
            "the first item takes a place again before its second attempt, and the second item holds the only place");
        result.Success.Should().BeTrue();
        ReadingsCalled(gateway).Count(reading => reading == "North").Should().Be(2);
    }

    [Fact]
    public async Task A_run_cancelled_while_an_item_waits_to_be_tried_again_ends_as_cancelled()
    {
        var (retry, gateway, executor) = Arrange(call => call < 2 ? Unreachable() : Answer(), clockRate: 600, perItem: true,
            policy: [("attempts", 2), ("pauseMinutes", 600), (ModelNames.ItemsAtOnce, 1)]);
        using var cancelling = new CancellationTokenSource();

        var running = executor.RunAsync(retry.PipelineId, JsonSerializer.SerializeToElement(new { seed = new[] { "North" } }), cancelling.Token);
        await Settle.UntilAsync(() => gateway.NodeStatuses.Contains(("Echo", RunStatus.Trying)), "the item pauses before its second attempt");
        cancelling.Cancel();

        var ending = () => running;
        await ending.Should().ThrowAsync<OperationCanceledException>("the item gave its place up for the pause and holds none to give up again");
    }

    [Fact]
    public async Task An_item_recovered_in_the_middle_of_its_pause_waits_it_out_without_holding_a_place()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), perItem: true,
            policy: [("attempts", 3), ("pauseMinutes", 10), (ModelNames.ItemsAtOnce, 1)]);
        var runId = Guid.NewGuid();
        var readings = JsonSerializer.SerializeToElement(new[] { "North", "South", "East" });
        var noon = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);
        gateway.Runs[runId] = (retry.PipelineId, JsonSerializer.SerializeToElement(new { seed = readings }));
        gateway.Records[(runId, retry.In.Id)] = new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["seed"] = readings });
        gateway.Records[(runId, retry.Echo.Id)] = new NodeRecord(RunStatus.Running, new Dictionary<string, JsonElement>());
        gateway.RecordItem(runId, retry.Echo.Id, new NodeRecord(RunStatus.Trying, new Dictionary<string, JsonElement>(),
            [new AttemptRecord(1, noon.AddSeconds(-1), noon, RunStatus.Failed, "the service was away")], Number: new ItemNumber(0, 3)));

        await executor.RecoverUnfinishedAsync();

        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        (gateway.RunStatusOf(runId), gateway.RunError).Should().Be((RunStatus.Succeeded, (string?)null));
        ReadingsCalled(gateway).Should().Equal(new[] { "South", "East", "North" },
            "the recovered item gives its place up for the rest of its pause");
        gateway.AttemptsRecorded.Where(made => made.Index == 0).Select(made => made.Attempt.Number).Should().Equal(2);
    }

    [Fact]
    public async Task The_broker_answering_for_a_service_it_cannot_reach_is_retried()
    {
        var (retry, gateway, executor) = Arrange(call => call < 2 ? new NodeCallResult(503, "") : Answer(), policy: [("attempts", 2), ("pauseMinutes", 0)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Called.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_node_whose_attempts_run_out_fails_and_starts_nothing_where_the_model_still_binds_hand_over()
    {
        var (retry, gateway, executor) = Arrange(_ => Unreachable(), bindsHandOver: true, policy: [("attempts", 2), ("pauseMinutes", 0)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None, subject: Plot);

        result.Success.Should().BeFalse();
        result.Error.Should().Be("'Echo' failed, and no fail wire leaves it.");
        result.Nodes.Single(node => node.Name == "Echo").Status.Should().Be(RunStatus.Failed);
        gateway.Called.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_node_whose_trying_time_runs_out_fails_before_its_attempts_do()
    {
        var (retry, gateway, executor) = Arrange(_ => Unreachable(), policy: [("attempts", 5), ("pauseMinutes", 2), ("tryingMinutes", 1)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Nodes.Single(node => node.Name == "Echo").Status.Should().Be(RunStatus.Failed);
        gateway.Called.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_node_naming_no_drawing_fails_when_its_attempts_run_out()
    {
        var (retry, gateway, executor) = Arrange(_ => Unreachable(), policy: [("attempts", 2), ("pauseMinutes", 0)]);

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        result.Error.Should().Be("'Echo' failed, and no fail wire leaves it.");
        result.Nodes.Single(node => node.Name == "Echo").Status.Should().Be(RunStatus.Failed);
        gateway.Called.Should().HaveCount(2);
        gateway.RunsCreated.Should().ContainSingle();
    }

    [Fact]
    public async Task A_node_that_runs_once_per_item_runs_where_the_model_still_binds_hand_over()
    {
        var retry = TestGraphs.RetryPipeline(bindsHandOver: true, perItem: true, policy: [("attempts", 2)]);
        var gateway = new FakeGateway(retry.Fixture.Build())
        {
            OnCall = (_, _) => Answer(),
        };
        var executor = new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, FastClock());

        var result = await executor.RunAsync(retry.PipelineId, JsonSerializer.SerializeToElement(new { seed = new[] { "a", "b" } }), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Called.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_node_without_a_policy_is_called_once_and_records_no_attempt()
    {
        var (retry, gateway, executor) = Arrange(_ => Unreachable());

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.Called.Should().HaveCount(1);
        gateway.AttemptsRecorded.Should().BeEmpty();
    }

    [Fact]
    public async Task A_restarted_orchestrator_carries_a_trying_node_on_from_its_record_numbering_the_next_attempt_after_the_last()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), policy: [("attempts", 3), ("pauseMinutes", 1)]);
        var runId = Guid.NewGuid();
        var anHourAgo = new DateTimeOffset(2026, 10, 15, 11, 0, 0, TimeSpan.Zero);
        gateway.Runs[runId] = (retry.PipelineId, Seed());
        gateway.Records[(runId, retry.In.Id)] = new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["seed"] = JsonSerializer.SerializeToElement("world") });
        gateway.Records[(runId, retry.Echo.Id)] = new NodeRecord(RunStatus.Trying, new Dictionary<string, JsonElement>(),
            [new AttemptRecord(1, anHourAgo, anHourAgo.AddSeconds(1), RunStatus.Failed, "the service was away")]);

        var carriedOn = await executor.RecoverUnfinishedAsync();

        carriedOn.Should().Be(1);
        await Settle.UntilAsync(() => gateway.StatusUpdates.Contains(RunStatus.Succeeded), "the run carries on to its end");
        gateway.Called.Should().ContainSingle();
        gateway.AttemptsRecorded.Should().ContainSingle().Which.Attempt.Number.Should().Be(2);
        gateway.Records[(runId, retry.Echo.Id)].Status.Should().Be(RunStatus.Succeeded);
    }

    [Fact]
    public async Task A_rehearsal_carried_on_after_a_restart_is_still_a_rehearsal()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), policy: [("attempts", 3), ("pauseMinutes", 0)]);
        retry.Fixture.State(retry.Fixture.Get("Service"), ModelNames.Rehearses, true);
        gateway.Graph = retry.Fixture.Build();
        var runId = Guid.NewGuid();
        var anHourAgo = new DateTimeOffset(2026, 10, 15, 11, 0, 0, TimeSpan.Zero);
        await gateway.CreateRunAsync(runId, retry.PipelineId, CancellationToken.None, parameters: Seed(), rehearsal: true);
        gateway.Records[(runId, retry.In.Id)] = new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["seed"] = JsonSerializer.SerializeToElement("world") });
        gateway.Records[(runId, retry.Echo.Id)] = new NodeRecord(RunStatus.Trying, new Dictionary<string, JsonElement>(),
            [new AttemptRecord(1, anHourAgo, anHourAgo.AddSeconds(1), RunStatus.Failed, "the service was away")]);

        await executor.RecoverUnfinishedAsync();

        await Settle.UntilAsync(() => gateway.StatusUpdates.Contains(RunStatus.Rehearsed), "the rehearsal carries on to its end");
        gateway.Envelopes.Single().Envelope.GetProperty(ModelNames.Rehearsal).GetBoolean().Should().BeTrue();
    }

    private static (TestGraphs.RetryFixture Retry, FakeGateway Gateway, PipelineExecutor Executor, Guid RunId) ArrangeARunStoppedPartWayThroughItsItems(
        string secondItemStatus)
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), perItem: true, policy: [("attempts", 3), ("pauseMinutes", 1)]);
        var runId = Guid.NewGuid();
        var readings = JsonSerializer.SerializeToElement(new[] { "North", "South", "East" });
        var anHourAgo = new DateTimeOffset(2026, 10, 15, 11, 0, 0, TimeSpan.Zero);
        gateway.Runs[runId] = (retry.PipelineId, JsonSerializer.SerializeToElement(new { seed = readings }));
        gateway.Records[(runId, retry.In.Id)] = new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["seed"] = readings });
        gateway.Records[(runId, retry.Echo.Id)] = new NodeRecord(RunStatus.Running, new Dictionary<string, JsonElement>());
        gateway.RecordItem(runId, retry.Echo.Id, new NodeRecord(RunStatus.Succeeded,
            new Dictionary<string, JsonElement> { ["out"] = JsonSerializer.SerializeToElement("North as answered before") }, Number: new ItemNumber(0, 3)));
        gateway.RecordItem(runId, retry.Echo.Id, new NodeRecord(secondItemStatus, new Dictionary<string, JsonElement>(),
            [new AttemptRecord(1, anHourAgo, anHourAgo.AddSeconds(1), RunStatus.Failed, "the service was away")], Number: new ItemNumber(1, 3)));
        return (retry, gateway, executor, runId);
    }

    [Fact]
    public async Task A_restarted_orchestrator_fails_a_fan_out_whose_item_had_failed_with_that_items_own_error()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer(), perItem: true, policy: [("attempts", 3), ("pauseMinutes", 1)]);
        var runId = Guid.NewGuid();
        var readings = JsonSerializer.SerializeToElement(new[] { "North", "South", "East" });
        var anHourAgo = new DateTimeOffset(2026, 10, 15, 11, 0, 0, TimeSpan.Zero);
        gateway.Runs[runId] = (retry.PipelineId, JsonSerializer.SerializeToElement(new { seed = readings }));
        gateway.Records[(runId, retry.In.Id)] = new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["seed"] = readings });
        gateway.Records[(runId, retry.Echo.Id)] = new NodeRecord(RunStatus.Running, new Dictionary<string, JsonElement>());
        gateway.RecordItem(runId, retry.Echo.Id, new NodeRecord(RunStatus.Failed, new Dictionary<string, JsonElement>(), Error: "north is dry",
            Number: new ItemNumber(0, 3)));
        gateway.RecordItem(runId, retry.Echo.Id, new NodeRecord(RunStatus.Trying, new Dictionary<string, JsonElement>(),
            [new AttemptRecord(1, anHourAgo, anHourAgo.AddSeconds(1), RunStatus.Failed, "the service was away")], Number: new ItemNumber(1, 3)));

        await executor.RecoverUnfinishedAsync();

        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        gateway.Records[(runId, retry.Echo.Id)].Error.Should().Be("Fan-out failed: north is dry");
    }

    private static List<string> ReadingsCalled(FakeGateway gateway)
    {
        lock (gateway.Called)
            return gateway.Envelopes.Select(call => call.Envelope.GetProperty("inputs").GetProperty("in").GetString()!).ToList();
    }

    [Fact]
    public async Task A_restarted_orchestrator_carries_on_a_run_whose_item_was_trying_calling_only_the_items_not_yet_answered()
    {
        var (retry, gateway, executor, runId) = ArrangeARunStoppedPartWayThroughItsItems(RunStatus.Trying);

        var carriedOn = await executor.RecoverUnfinishedAsync();

        carriedOn.Should().Be(1);
        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        (gateway.RunStatusOf(runId), gateway.RunError).Should().Be((RunStatus.Succeeded, (string?)null));
        ReadingsCalled(gateway).Should().BeEquivalentTo("South", "East");
        gateway.AttemptsRecorded.Where(made => made.Index == 1).Select(made => made.Attempt.Number).Should().Equal(2);
        gateway.RunResult!.Value.GetProperty("result").EnumerateArray().Select(answer => answer.GetString())
            .Should().Equal("North as answered before", "echoed", "echoed");
    }

    [Fact]
    public async Task An_item_answered_before_the_restart_still_goes_on_to_the_next_node()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(checkRetries: true);
        var model = drawing.Fixture.Build();
        var gateway = new FakeGateway(model)
        {
            OnCall = (_, envelope) => new NodeCallResult(200,
                $"{{\"result\":\"success\",\"outputs\":{{\"out\":{envelope.GetProperty("inputs").GetProperty("in").GetRawText()}}}}}"),
        };
        var executor = new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, FastClock());
        var (runId, input, check) = (Guid.NewGuid(), model.Things.Single(thing => thing.Name == "In").Id, model.Things.Single(thing => thing.Name == "Check reading").Id);
        var readings = JsonSerializer.SerializeToElement(new[] { "North", "South", "East" });
        var anHourAgo = new DateTimeOffset(2026, 10, 15, 11, 0, 0, TimeSpan.Zero);
        gateway.Runs[runId] = (drawing.PipelineId, JsonSerializer.SerializeToElement(new { readings }));
        gateway.Records[(runId, input)] = new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["readings"] = readings });
        gateway.Records[(runId, check)] = new NodeRecord(RunStatus.Running, new Dictionary<string, JsonElement>());
        gateway.RecordItem(runId, check, new NodeRecord(RunStatus.Succeeded,
            new Dictionary<string, JsonElement> { ["out"] = JsonSerializer.SerializeToElement("North") }, Number: new ItemNumber(0, 3)));
        gateway.RecordItem(runId, check, new NodeRecord(RunStatus.Trying, new Dictionary<string, JsonElement>(),
            [new AttemptRecord(1, anHourAgo, anHourAgo.AddSeconds(1), RunStatus.Failed, "the service was away")], Number: new ItemNumber(1, 3)));

        await executor.RecoverUnfinishedAsync();

        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        List<string> Called(string subdomain)
        {
            lock (gateway.Called)
                return gateway.Envelopes.Where(call => call.Subdomain == subdomain).Select(call => call.Envelope.GetProperty("inputs").GetProperty("in").GetString()!).ToList();
        }
        Called("check").Should().BeEquivalentTo("South", "East");
        Called("record").Should().BeEquivalentTo("North", "South", "East");
    }

    [Fact]
    public async Task A_restarted_orchestrator_does_not_carry_on_a_run_whose_item_was_in_the_middle_of_a_call()
    {
        var (retry, gateway, executor, runId) = ArrangeARunStoppedPartWayThroughItsItems(RunStatus.Running);
        gateway.RecordItem(runId, retry.Echo.Id, new NodeRecord(RunStatus.Trying, new Dictionary<string, JsonElement>(), Number: new ItemNumber(2, 3)));

        var carriedOn = await executor.RecoverUnfinishedAsync();

        carriedOn.Should().Be(0);
        gateway.Called.Should().BeEmpty();
        gateway.RunError.Should().Be("'Echo' was calling for item 2 of 3 when the orchestrator stopped, and that call may have reached its service, " +
                                     "which does not say it may be called again, so the run cannot be carried on without calling it again.");
    }

    [Fact]
    public async Task A_restarted_orchestrator_calls_an_item_caught_in_the_middle_of_a_call_again_when_its_service_may_be_called_again()
    {
        var (retry, gateway, executor, runId) = ArrangeARunStoppedPartWayThroughItsItems(RunStatus.Running);
        MayBeCalledAgain(retry, gateway);

        var carriedOn = await executor.RecoverUnfinishedAsync();

        carriedOn.Should().Be(1);
        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        (gateway.RunStatusOf(runId), gateway.RunError).Should().Be((RunStatus.Succeeded, (string?)null));
        ReadingsCalled(gateway).Should().BeEquivalentTo("South", "East");
    }

    private static (TestGraphs.RetryFixture Retry, FakeGateway Gateway, PipelineExecutor Executor, Guid RunId) ArrangeARunCaughtInTheMiddleOfACall()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer());
        var runId = Guid.NewGuid();
        gateway.Runs[runId] = (retry.PipelineId, Seed());
        gateway.Records[(runId, retry.In.Id)] = new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["seed"] = JsonSerializer.SerializeToElement("world") });
        gateway.Records[(runId, retry.Echo.Id)] = new NodeRecord(RunStatus.Running, new Dictionary<string, JsonElement>());
        return (retry, gateway, executor, runId);
    }

    private static void MayBeCalledAgain(TestGraphs.RetryFixture retry, FakeGateway gateway)
    {
        retry.Fixture.State(retry.Fixture.Get("Service"), ModelNames.MayBeCalledAgain, true);
        gateway.Graph = retry.Fixture.Build();
    }

    [Fact]
    public async Task A_restarted_orchestrator_fails_a_run_whose_node_was_in_the_middle_of_a_call_with_nothing_paused_instead_of_leaving_it_running()
    {
        var (_, gateway, executor, runId) = ArrangeARunCaughtInTheMiddleOfACall();

        var carriedOn = await executor.RecoverUnfinishedAsync();

        carriedOn.Should().Be(0);
        gateway.Called.Should().BeEmpty();
        gateway.RunStatusOf(runId).Should().Be(RunStatus.Failed);
        gateway.RunError.Should().Be("'Echo' was calling its service when the orchestrator stopped, and that call may have reached its service, " +
                                     "which does not say it may be called again, so the run cannot be carried on without calling it again.");
    }

    [Fact]
    public async Task A_restarted_orchestrator_calls_a_node_caught_in_the_middle_of_a_call_again_when_its_service_may_be_called_again()
    {
        var (retry, gateway, executor, runId) = ArrangeARunCaughtInTheMiddleOfACall();
        MayBeCalledAgain(retry, gateway);

        var carriedOn = await executor.RecoverUnfinishedAsync();

        carriedOn.Should().Be(1);
        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        (gateway.RunStatusOf(runId), gateway.RunError).Should().Be((RunStatus.Succeeded, (string?)null));
        gateway.Called.Should().ContainSingle();
    }

    [Fact]
    public async Task A_restarted_orchestrator_leaves_a_finished_run_alone_though_one_of_its_node_runs_still_says_running()
    {
        var (retry, gateway, executor, runId) = ArrangeARunCaughtInTheMiddleOfACall();
        MayBeCalledAgain(retry, gateway);
        gateway.RunStatuses[runId] = RunStatus.Succeeded;

        var carriedOn = await executor.RecoverUnfinishedAsync();

        carriedOn.Should().Be(0);
        gateway.Called.Should().BeEmpty();
        (gateway.RunStatusOf(runId), gateway.RunError).Should().Be((RunStatus.Succeeded, (string?)null));
    }

    [Fact]
    public async Task A_restarted_orchestrator_runs_a_start_node_caught_in_the_middle_of_its_step_again_since_it_calls_nothing()
    {
        var (retry, gateway, executor) = Arrange(_ => Answer());
        var runId = Guid.NewGuid();
        gateway.Runs[runId] = (retry.PipelineId, Seed());
        gateway.Records[(runId, retry.In.Id)] = new NodeRecord(RunStatus.Running, new Dictionary<string, JsonElement>());

        var carriedOn = await executor.RecoverUnfinishedAsync();

        carriedOn.Should().Be(1);
        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        (gateway.RunStatusOf(runId), gateway.RunError).Should().Be((RunStatus.Succeeded, (string?)null));
        gateway.Called.Should().ContainSingle();
    }

    [Fact]
    public async Task A_restarted_orchestrator_fails_a_run_whose_tell_node_was_in_the_middle_of_its_step_since_the_message_may_be_sent()
    {
        var telling = TestGraphs.TellingPipeline();
        var model = telling.Fixture.Build();
        var gateway = new FakeGateway(model);
        var executor = new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, FastClock());
        var runId = Guid.NewGuid();
        Guid Named(string name) => model.Things.Single(thing => thing.Name == name).Id;
        var world = new Dictionary<string, JsonElement> { ["seed"] = JsonSerializer.SerializeToElement("world") };
        gateway.Runs[runId] = (telling.PipelineId, Seed());
        gateway.Records[(runId, Named("In"))] = new NodeRecord(RunStatus.Succeeded, world);
        gateway.Records[(runId, Named("Echo"))] = new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["echo"] = world["seed"] });
        gateway.Records[(runId, Named(TestGraphs.TellNode))] = new NodeRecord(RunStatus.Running, new Dictionary<string, JsonElement>());

        var carriedOn = await executor.RecoverUnfinishedAsync();

        carriedOn.Should().Be(0);
        gateway.MessagesSent.Should().BeEmpty();
        gateway.RunError.Should().Be("'Tell the office' was running when the orchestrator stopped, and what it does may already be done, " +
                                     "so the run cannot be carried on without doing it again.");
    }

    [Fact]
    public void A_service_may_be_called_again_when_it_or_a_kind_above_it_says_so()
    {
        var (fx, pipelineId) = TestGraphs.DemoPipeline();
        fx.State(fx.Get("EchoProto"), ModelNames.MayBeCalledAgain, true);

        var dag = PipelineDagBuilder.Build(fx.Build(), pipelineId);

        dag.Node(fx.Get("Echo").Id)!.MayBeCalledAgain.Should().BeTrue();
        dag.Node(fx.Get("Generate").Id)!.MayBeCalledAgain.Should().BeFalse();
    }

    private static async Task<(TestGraphs.RetryFixture Retry, FakeGateway Gateway, PipelineExecutor Executor, Guid RunId)> ARunARestartStoppedAsync()
    {
        var (retry, gateway, executor, runId) = ArrangeARunCaughtInTheMiddleOfACall();
        await executor.RecoverUnfinishedAsync();
        return (retry, gateway, executor, runId);
    }

    [Fact]
    public async Task A_restart_that_cannot_carry_a_run_on_marks_the_node_it_caught_interrupted()
    {
        var (retry, gateway, _, runId) = await ARunARestartStoppedAsync();

        gateway.RunStatusOf(runId).Should().Be(RunStatus.Failed);
        gateway.Records[(runId, retry.Echo.Id)].Status.Should().Be(RunStatus.Interrupted);
    }

    [Fact]
    public async Task A_restarted_orchestrator_ends_a_run_whose_caught_node_is_deleted_and_marks_that_nodes_run_interrupted()
    {
        var (retry, gateway, executor, runId) = ArrangeARunCaughtInTheMiddleOfACall();
        gateway.DeletedNodes.Add(retry.Echo.Id);

        (await executor.RecoverUnfinishedAsync()).Should().Be(0);

        gateway.Called.Should().BeEmpty();
        gateway.RunStatusOf(runId).Should().Be(RunStatus.Failed);
        gateway.RunError.Should().Be("The node the run was at when the orchestrator stopped is deleted, so the run cannot be carried on.");
        gateway.Records[(runId, retry.Echo.Id)].Status.Should().Be(RunStatus.Interrupted);
        gateway.WrittenOfDeletedNodes.Should().ContainSingle();
    }

    [Fact]
    public async Task A_restarted_orchestrator_ends_a_run_whose_pipeline_is_deleted_with_that_reason()
    {
        var (retry, gateway, executor, runId) = ArrangeARunCaughtInTheMiddleOfACall();
        gateway.DeletedPipelines.Add(retry.PipelineId);

        (await executor.RecoverUnfinishedAsync()).Should().Be(0);

        gateway.RunStatusOf(runId).Should().Be(RunStatus.Failed);
        gateway.RunError.Should().Be("The run's pipeline is deleted.");
        gateway.Records[(runId, retry.Echo.Id)].Status.Should().Be(RunStatus.Interrupted);
    }

    [Fact]
    public async Task A_run_a_restart_stopped_is_still_started_again_when_its_interrupted_node_is_deleted_since()
    {
        var (retry, gateway, executor, runId) = await ARunARestartStoppedAsync();
        gateway.DeletedNodes.Add(retry.Echo.Id);

        var (startedAgain, refusal) = await executor.StartAgainAsync(runId, CancellationToken.None);

        refusal.Should().BeNull();
        await Settle.UntilAsync(() => gateway.RunStatusOf(startedAgain!.Value) == RunStatus.Succeeded, "the fresh run runs to its end");
    }

    [Fact]
    public async Task A_run_a_restart_stopped_is_neither_carried_on_nor_started_again_when_its_pipeline_is_deleted()
    {
        var (retry, gateway, executor, runId) = await ARunARestartStoppedAsync();
        gateway.DeletedPipelines.Add(retry.PipelineId);

        (await executor.CarryOnAsync(runId, CancellationToken.None)).Should().Be("The run's pipeline is deleted.");
        (await executor.StartAgainAsync(runId, CancellationToken.None)).Should().Be(((Guid?)null, "The run's pipeline is deleted."));

        gateway.RunsCreated.Should().NotContain(run => run.Repeats == runId);
    }

    [Fact]
    public async Task A_person_carrying_on_a_run_a_restart_stopped_calls_the_interrupted_node_again_and_the_run_finishes()
    {
        var (_, gateway, executor, runId) = await ARunARestartStoppedAsync();

        var refusal = await executor.CarryOnAsync(runId, CancellationToken.None);

        refusal.Should().BeNull();
        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        gateway.RunStatusOf(runId).Should().Be(RunStatus.Succeeded);
        gateway.RunError.Should().BeEmpty("the reason the restart gave no longer holds");
        gateway.Called.Should().ContainSingle();
    }

    [Fact]
    public async Task A_person_carrying_on_a_run_a_restart_stopped_part_way_through_its_items_calls_only_the_items_not_answered()
    {
        var (_, gateway, executor, runId) = ArrangeARunStoppedPartWayThroughItsItems(RunStatus.Running);
        await executor.RecoverUnfinishedAsync();

        (await executor.CarryOnAsync(runId, CancellationToken.None)).Should().BeNull();

        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        gateway.RunStatusOf(runId).Should().Be(RunStatus.Succeeded);
        ReadingsCalled(gateway).Should().BeEquivalentTo("South", "East");
    }

    [Theory]
    [InlineData(RunStatus.Succeeded)]
    [InlineData(RunStatus.Failed)]
    public async Task A_run_no_restart_stopped_is_neither_carried_on_nor_started_again(string status)
    {
        var (retry, gateway, executor) = Arrange(_ => Answer());
        var runId = Guid.NewGuid();
        gateway.Runs[runId] = (retry.PipelineId, Seed());
        gateway.RunStatuses[runId] = status;
        gateway.Records[(runId, retry.In.Id)] = new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["seed"] = JsonSerializer.SerializeToElement("world") });
        gateway.Records[(runId, retry.Echo.Id)] = new NodeRecord(status, new Dictionary<string, JsonElement>());

        var carryOn = await executor.CarryOnAsync(runId, CancellationToken.None);
        var (startedAgain, startAgain) = await executor.StartAgainAsync(runId, CancellationToken.None);

        var refused = $"Run {runId} is not one a restart of the orchestrator stopped part way through a call.";
        (carryOn, startAgain, startedAgain).Should().Be((refused, refused, (Guid?)null));
        gateway.Called.Should().BeEmpty();
    }

    [Fact]
    public async Task A_run_a_restart_stopped_is_neither_carried_on_nor_started_again_once_the_orchestrator_is_stopping()
    {
        var (_, gateway, _, runId) = await ARunARestartStoppedAsync();
        var stopping = new BeginningGate();
        stopping.Stop();
        var executor = new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, new ModelClock(),
            served: new ServedModels(new ModelTokens(), launchBeginnings: stopping));

        var carryOn = await executor.CarryOnAsync(runId, CancellationToken.None);
        var (startedAgain, startAgain) = await executor.StartAgainAsync(runId, CancellationToken.None);

        carryOn.Should().Contain("stopping");
        startAgain.Should().Contain("stopping");
        startedAgain.Should().BeNull();
        gateway.RunStatusOf(runId).Should().Be(RunStatus.Failed);
        gateway.Called.Should().BeEmpty();
    }

    [Fact]
    public async Task A_run_whose_record_has_lost_a_node_is_not_carried_on_and_the_person_is_told_why()
    {
        var (retry, gateway, executor, runId) = await ARunARestartStoppedAsync();
        gateway.Records.Remove((runId, retry.In.Id));

        var refusal = await executor.CarryOnAsync(runId, CancellationToken.None);

        refusal.Should().Be("The record of 'In' is missing, so the run cannot be carried on without running it again.");
        gateway.RunStatusOf(runId).Should().Be(RunStatus.Failed);
        gateway.Called.Should().BeEmpty();
    }

    [Fact]
    public async Task A_run_whose_pipeline_can_no_longer_be_read_is_not_carried_on_and_the_person_is_told_why()
    {
        var (retry, gateway, executor, runId) = await ARunARestartStoppedAsync();
        gateway.Graph = TestGraphs.DemoPipeline().Fixture.Build();

        var refusal = await executor.CarryOnAsync(runId, CancellationToken.None);

        refusal.Should().Be($"Pipeline {retry.PipelineId} not found in the loaded subgraph.");
        gateway.RunStatusOf(runId).Should().Be(RunStatus.Failed);
        gateway.Called.Should().BeEmpty();
    }

    [Fact]
    public async Task A_run_already_being_carried_on_is_not_carried_on_a_second_time_while_its_interrupted_node_is_still_to_be_called()
    {
        var (retry, gateway, executor, runId) = await ARunARestartStoppedAsync();
        gateway.RunStatuses[runId] = RunStatus.Running;

        var refusal = await executor.CarryOnAsync(runId, CancellationToken.None);

        refusal.Should().Be($"Run {runId} is not one a restart of the orchestrator stopped part way through a call.");
        gateway.Records[(runId, retry.Echo.Id)].Status.Should().Be(RunStatus.Interrupted);
        gateway.Called.Should().BeEmpty();
    }

    [Fact]
    public async Task A_person_starting_a_run_a_restart_stopped_again_gets_a_fresh_run_of_its_pipeline_with_its_parameters_naming_the_run_it_repeats()
    {
        var (retry, gateway, executor, runId) = await ARunARestartStoppedAsync();

        var (startedAgain, refusal) = await executor.StartAgainAsync(runId, CancellationToken.None);

        refusal.Should().BeNull();
        startedAgain.Should().NotBe(runId);
        await Settle.UntilAsync(() => gateway.RunStatusOf(startedAgain!.Value) is RunStatus.Succeeded or RunStatus.Failed, "the fresh run runs to its end");
        gateway.RunStatusOf(startedAgain!.Value).Should().Be(RunStatus.Succeeded);
        gateway.Runs[startedAgain.Value].PipelineId.Should().Be(retry.PipelineId);
        gateway.Runs[startedAgain.Value].Parameters.GetProperty("seed").GetString().Should().Be("world");
        var fresh = gateway.RunsCreated.Single(run => run.RunId == startedAgain.Value);
        (fresh.Repeats, fresh.StartedBy).Should().Be(((Guid?)runId, (Guid?)null), "a run started again is no follow-on of the run it repeats");
        gateway.RunStatusOf(runId).Should().Be(RunStatus.Failed, "the run it repeats is left as it was");
    }

    [Fact]
    public async Task A_run_a_person_started_again_is_neither_started_again_nor_carried_on_and_the_person_is_told_which_run_repeats_it()
    {
        var (_, gateway, executor, runId) = await ARunARestartStoppedAsync();
        var (startedAgain, _) = await executor.StartAgainAsync(runId, CancellationToken.None);
        await Settle.UntilAsync(() => gateway.RunStatusOf(startedAgain!.Value) is RunStatus.Succeeded or RunStatus.Failed, "the fresh run runs to its end");

        var (secondStart, startAgain) = await executor.StartAgainAsync(runId, CancellationToken.None);
        var carryOn = await executor.CarryOnAsync(runId, CancellationToken.None);

        var refused = $"Run {runId} was started again as run {startedAgain}.";
        (startAgain, carryOn, secondStart).Should().Be((refused, refused, (Guid?)null));
        gateway.RunsCreated.Should().ContainSingle(run => run.Repeats == runId);
        gateway.Called.Should().ContainSingle("only the fresh run called its service");
    }

    [Fact]
    public async Task A_person_starting_a_run_again_is_answered_only_once_the_fresh_run_is_recorded_as_repeating_it()
    {
        var (_, gateway, executor, runId) = await ARunARestartStoppedAsync();
        var recording = new TaskCompletionSource();
        gateway.RunCreationHeldUntil = recording.Task;

        var asked = executor.StartAgainAsync(runId, CancellationToken.None);
        await Settle.UntilAsync(() => gateway.RunCreationStarted, "the fresh run is being recorded");
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(100));
        var answeredBeforeRecorded = asked.IsCompleted;
        recording.SetResult();
        var (startedAgain, _) = await asked;

        answeredBeforeRecorded.Should().BeFalse();
        gateway.RunsCreated.Should().Contain(run => run.RunId == startedAgain && run.Repeats == runId);
    }

    [Fact]
    public async Task A_run_whose_pipeline_can_no_longer_be_read_is_not_started_again_and_nothing_is_recorded_as_repeating_it()
    {
        var (retry, gateway, executor, runId) = await ARunARestartStoppedAsync();
        gateway.Graph = TestGraphs.DemoPipeline().Fixture.Build();

        var (startedAgain, refusal) = await executor.StartAgainAsync(runId, CancellationToken.None);

        (startedAgain, refusal).Should().Be(((Guid?)null, $"Pipeline {retry.PipelineId} not found in the loaded subgraph."));
        gateway.RunsCreated.Should().NotContain(run => run.Repeats == runId, "the run stays listed, to be started again once its pipeline reads");
    }

    [Fact]
    public async Task A_run_whose_fresh_run_cannot_be_recorded_is_not_started_again_and_the_person_is_told_why()
    {
        var (_, gateway, executor, runId) = await ARunARestartStoppedAsync();
        gateway.RunCreationFailure = new InvalidOperationException("The platform refused the fresh run.");

        var (startedAgain, refusal) = await executor.StartAgainAsync(runId, CancellationToken.None);
        gateway.RunCreationFailure = null;
        var (later, _) = await executor.StartAgainAsync(runId, CancellationToken.None);

        (startedAgain, refusal).Should().Be(((Guid?)null, "The platform refused the fresh run."));
        later.Should().NotBeNull("a refused ask leaves the run to be started again");
    }

    [Fact]
    public async Task A_run_whose_fresh_run_the_broker_records_too_slowly_is_not_started_again_and_the_person_is_told_why()
    {
        var (_, gateway, executor, runId) = await ARunARestartStoppedAsync();
        gateway.RunCreationFailure = ElapsedClientTimeout.New();

        var (startedAgain, refusal) = await executor.StartAgainAsync(runId, CancellationToken.None);

        startedAgain.Should().BeNull();
        refusal.Should().Contain("HttpClient.Timeout");
    }

    [Fact]
    public async Task Two_people_asking_at_once_to_start_a_run_again_or_carry_it_on_get_one_run_going_and_the_rest_refused()
    {
        var (_, gateway, executor, runId) = await ARunARestartStoppedAsync();
        var recording = new TaskCompletionSource();
        gateway.RunCreationHeldUntil = recording.Task;

        var first = executor.StartAgainAsync(runId, CancellationToken.None).ContinueWith(ask => ask.Result.Refusal);
        await Settle.UntilAsync(() => gateway.RunCreationStarted, "the first ask is recording its fresh run");
        var second = executor.StartAgainAsync(runId, CancellationToken.None).ContinueWith(ask => ask.Result.Refusal);
        var carryOn = executor.CarryOnAsync(runId, CancellationToken.None);
        recording.SetResult();
        var asks = await Task.WhenAll(first, second, carryOn);

        asks.Count(refusal => refusal is null).Should().Be(1);
        await Settle.UntilAsync(() => gateway.Called.Count == 1, "the one run going calls the interrupted node's service");
        var going = gateway.RunsCreated.Count(run => run.Repeats == runId) + (gateway.RunStatusOf(runId) == RunStatus.Failed ? 0 : 1);
        going.Should().Be(1);
    }

    private static (TestGraphs.RetryFixture Retry, FakeGateway Gateway, PipelineExecutor Executor) ArrangeWithRules(
        Func<int, NodeCallResult> answerToCall, (string Name, object Value)[] policy, params (Role Kind, (string Name, object Value)[] Numbers)[] rules)
    {
        var (retry, gateway, executor) = Arrange(answerToCall, policy: policy);
        foreach (var (kind, numbers) in rules) retry.Fixture.TriesAgain(retry.Echo, kind, numbers);
        gateway.Graph = retry.Fixture.Build();
        return (retry, gateway, executor);
    }

    private static (string Name, object Value)[] Attempts(int attempts) => [(ModelNames.Attempts, attempts)];

    private static NodeCallResult FailureOfKind(string kind) =>
        new(200, JsonSerializer.Serialize(new { result = "fail", error = $"failed as {kind}", kind }));

    [Fact]
    public async Task Each_kind_of_failure_counts_its_own_attempts_against_its_own_rule()
    {
        string[] answers = [FailureKinds.NotReached, FailureKinds.RefusedByARule, FailureKinds.NotReached, FailureKinds.RefusedByARule, FailureKinds.NotReached];
        var (retry, gateway, executor) = ArrangeWithRules(call => FailureOfKind(answers[call - 1]), policy: [],
            (PipelineRoles.NotReached, Attempts(3)), (PipelineRoles.RefusedByARule, Attempts(3)));

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.AttemptsRecorded.Select(recorded => recorded.Attempt.Kind).Should().Equal(answers);
        gateway.AttemptsRecorded.Select(recorded => recorded.Attempt.Number).Should().Equal(1, 2, 3, 4, 5);
    }

    [Theory]
    [InlineData(FailureKinds.NoRight)]
    [InlineData("flooded")]
    public async Task A_failure_of_a_kind_the_node_has_no_rule_for_is_treated_as_one_that_names_no_kind(string kind)
    {
        var (retry, gateway, executor) = ArrangeWithRules(_ => FailureOfKind(kind), policy: Attempts(4), (PipelineRoles.NotReached, Attempts(3)));

        await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        gateway.AttemptsRecorded.Select(recorded => recorded.Attempt.Kind).Should().Equal((string?)null);
    }

    [Fact]
    public async Task A_node_without_rules_records_no_kind_though_its_service_names_one()
    {
        var (retry, gateway, executor) = Arrange(call => call < 2 ? Unreachable() : FailureOfKind(FailureKinds.NoRight), policy: [("attempts", 3), ("pauseMinutes", 0)]);

        await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        gateway.AttemptsRecorded.Select(recorded => recorded.Attempt.Kind).Should().Equal(null, null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_call_that_reached_no_service_is_tried_by_the_rule_for_what_is_not_reached(bool thrown)
    {
        var (retry, gateway, executor) = ArrangeWithRules(call => call == 3 ? Answer() : thrown ? Unreachable() : new NodeCallResult(503, ""), policy: [],
            (PipelineRoles.NotReached, Attempts(3)));

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.AttemptsRecorded.Select(recorded => recorded.Attempt.Kind).Should().Equal(FailureKinds.NotReached, FailureKinds.NotReached, null);
    }

    // A model hour passes in six tenths of a real second here, so two pauses counted on the model clock would end the trying.
    [Fact]
    public async Task The_pause_of_a_rule_takes_real_seconds_on_a_fast_model_clock_and_counts_as_such_against_the_trying_time()
    {
        var (retry, gateway, executor) = ArrangeWithRules(call => call < 3 ? FailureOfKind(FailureKinds.NotReached) : Answer(), policy: [(ModelNames.TryingMinutes, 60)],
            (PipelineRoles.NotReached, [(ModelNames.Attempts, 3), (ModelNames.PauseSeconds, 0.5)]));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var result = await executor.RunAsync(retry.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Called.Should().HaveCount(3);
        watch.Elapsed.Should().BeGreaterThan(TimeSpan.FromMilliseconds(980));
    }

    [Fact]
    public async Task A_restarted_orchestrator_goes_on_counting_the_attempts_of_each_kind()
    {
        var (retry, gateway, executor) = ArrangeWithRules(_ => FailureOfKind(FailureKinds.NotReached), policy: [],
            (PipelineRoles.NotReached, Attempts(3)), (PipelineRoles.RefusedByARule, Attempts(5)));
        var runId = Guid.NewGuid();
        var anHourAgo = new DateTimeOffset(2026, 10, 15, 11, 0, 0, TimeSpan.Zero);
        AttemptRecord Failed(int number, string kind) =>
            new(number, anHourAgo.AddSeconds(number), anHourAgo.AddSeconds(number), RunStatus.Failed, "failed", kind);
        gateway.Runs[runId] = (retry.PipelineId, Seed());
        gateway.Records[(runId, retry.In.Id)] = new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["seed"] = JsonSerializer.SerializeToElement("world") });
        gateway.Records[(runId, retry.Echo.Id)] = new NodeRecord(RunStatus.Trying, new Dictionary<string, JsonElement>(),
            [Failed(1, FailureKinds.RefusedByARule), Failed(2, FailureKinds.NotReached), Failed(3, FailureKinds.RefusedByARule)]);

        await executor.RecoverUnfinishedAsync();

        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        gateway.AttemptsRecorded.Select(recorded => recorded.Attempt.Number).Should().Equal(4, 5);
    }
}
