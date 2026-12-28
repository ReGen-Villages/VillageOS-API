using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Services;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phloem.Tests;

public class StartUpSequenceTests
{
    [Fact]
    public async Task A_registration_refused_for_good_is_one_error_and_the_recovery_still_runs()
    {
        var start = new Start(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));

        await start.Sequence.RunAsync(CancellationToken.None);

        start.Model.Listed.IsCompleted.Should().BeTrue("the recovery runs although the broker will never take the registration");
        start.ErrorLines.Should().ContainSingle().Which.Should().Contain("Forbidden");
    }

    [Fact]
    public async Task Stopping_while_the_broker_is_still_starting_runs_no_recovery_and_logs_no_error()
    {
        using var stopping = new CancellationTokenSource();
        var start = new Start(_ =>
        {
            stopping.Cancel();
            var stillStarting = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            stillStarting.Headers.Add("Retry-After", "5");
            return stillStarting;
        });
        var queued = Guid.NewGuid();
        await start.Model.CreateRunAsync(queued, start.PipelineId, CancellationToken.None, queueNumber: 1);

        await start.Sequence.RunAsync(stopping.Token);

        start.Model.RunStatusOf(queued).Should().Be(RunStatus.Queued, "an orchestrator that is stopping recovers nothing");
        start.ErrorLines.Should().BeEmpty();
    }

    [Fact]
    public async Task A_listing_refused_for_good_is_one_error_and_nothing_is_recovered()
    {
        var start = new Start(_ => new HttpResponseMessage(HttpStatusCode.OK));
        start.Model.ListingHeldUntil = Task.FromException(new IOException("the model could not be read"));

        await start.Sequence.RunAsync(CancellationToken.None);

        start.ErrorLines.Should().ContainSingle().Which.Should().Contain("the model could not be read");
    }

    [Fact]
    public async Task A_recovery_step_that_throws_after_the_listing_is_one_error_and_the_start_up_ends()
    {
        var start = new Start(_ => new HttpResponseMessage(HttpStatusCode.OK));
        start.Model.Records[(Guid.NewGuid(), Guid.NewGuid())] = new NodeRecord(RunStatus.Running, new Dictionary<string, JsonElement>());
        start.Model.RecordReadFailure = new IOException("the run record could not be read");

        await start.Sequence.RunAsync(CancellationToken.None);

        start.ErrorLines.Should().ContainSingle().Which.Should().Contain("the run record could not be read");
    }

    [Fact]
    public async Task Each_report_still_owed_and_each_run_still_queued_is_counted_in_the_log()
    {
        var start = new Start(_ => new HttpResponseMessage(HttpStatusCode.OK));
        start.Model.Owed.Add(new OwedReport(Guid.NewGuid(), Guid.NewGuid(), RunStatus.Succeeded, null));
        await start.Model.CreateRunAsync(Guid.NewGuid(), start.PipelineId, CancellationToken.None, queueNumber: 1);

        await start.Sequence.RunAsync(CancellationToken.None);

        start.SequenceLines.Should().Contain(line => line.Contains("Sending again the reports 1 run(s)"))
            .And.Contain(line => line.Contains("Queued 1 run(s) again"));
    }

    [Theory]
    [MemberData(nameof(CausesThatMayPass))]
    public async Task A_listing_that_fails_for_a_cause_that_may_pass_is_asked_again_and_its_answer_is_recovered_from(
        string cause, Exception failure)
    {
        var start = new Start(_ => new HttpResponseMessage(HttpStatusCode.OK));
        start.Model.ListingFailures.Enqueue(failure);
        await start.Model.CreateRunAsync(Guid.NewGuid(), start.PipelineId, CancellationToken.None, queueNumber: 1);

        await start.Sequence.RunAsync(CancellationToken.None);

        start.Model.ListingsRead.Should().Be(2, $"a listing that failed on {cause} is asked for again");
        start.SequenceLines.Should().Contain(line => line.Contains("Queued 1 run(s) again"));
        start.ErrorLines.Should().BeEmpty();
    }

    public static TheoryData<string, Exception> CausesThatMayPass() => new()
    {
        { "service unavailable", new HttpRequestException("the broker is starting", null, HttpStatusCode.ServiceUnavailable) },
        { "request timeout", new HttpRequestException("the broker answered late", null, HttpStatusCode.RequestTimeout) },
        { "too many requests", new HttpRequestException("the broker is busy", null, HttpStatusCode.TooManyRequests) },
        { "a refused connection", new HttpRequestException("the connection was refused") },
        { "a timeout", new TaskCanceledException("the listing timed out") },
    };

    [Fact]
    public async Task Only_the_first_failed_listing_logs_a_warning_and_it_names_why()
    {
        var start = new Start(_ => new HttpResponseMessage(HttpStatusCode.OK));
        foreach (var ask in new[] { "first", "second", "third" })
            start.Model.ListingFailures.Enqueue(
                new HttpRequestException($"the {ask} ask found the broker starting", null, HttpStatusCode.ServiceUnavailable));

        await start.Sequence.RunAsync(CancellationToken.None);

        start.SequenceLines.Where(line => line.Contains("could not list the runs this orchestrator holds yet"))
            .Should().ContainSingle().Which.Should().Contain("the first ask found the broker starting");
    }

    [Fact]
    public async Task Each_failed_listing_pauses_longer_before_the_next_ask()
    {
        var start = new Start(_ => new HttpResponseMessage(HttpStatusCode.OK));
        start.Model.ListingFailures.Enqueue(new HttpRequestException("the broker is starting", null, HttpStatusCode.ServiceUnavailable));
        start.Model.ListingFailures.Enqueue(new HttpRequestException("the broker is starting", null, HttpStatusCode.ServiceUnavailable));

        await start.Sequence.RunAsync(CancellationToken.None);

        start.Pauses.Should().Equal(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Stopping_during_a_pause_between_listings_ends_the_start_up_with_no_error_and_no_recovery()
    {
        using var stopping = new CancellationTokenSource();
        var start = new Start(_ => new HttpResponseMessage(HttpStatusCode.OK), whilePausing: stopping.Cancel);
        start.Model.ListingFailures.Enqueue(new HttpRequestException("the broker is starting", null, HttpStatusCode.ServiceUnavailable));
        await start.Model.CreateRunAsync(Guid.NewGuid(), start.PipelineId, CancellationToken.None, queueNumber: 1);

        await start.Sequence.RunAsync(stopping.Token);

        start.Model.ListingsRead.Should().Be(1, "an orchestrator stopped during the pause does not ask again");
        start.SequenceLines.Should().NotContain(line => line.Contains("Queued 1 run(s) again"));
        start.ErrorLines.Should().BeEmpty();
    }

    private sealed class Start
    {
        private readonly CapturingLogger<MyceliumGateway> _gatewayLog = new();
        private readonly CapturingLogger<StartUpSequence> _sequenceLog = new();

        private readonly List<TimeSpan> _pauses = [];

        public Start(Func<HttpRequestMessage, HttpResponseMessage> answerRegistration, Action? whilePausing = null)
        {
            var (drawing, pipelineId) = TestGraphs.DemoPipeline();
            Model = new FakeGateway(drawing.Build());
            PipelineId = pipelineId;
            var broker = new MyceliumGateway(
                new PerCallHttpClientFactory(new MockHttpMessageHandler(answerRegistration)),
                _gatewayLog, "http://localhost:7243", new ModelClock(), new LaunchToken("svc-token"));
            Sequence = new StartUpSequence(
                broker, new PipelineExecutor(Model, NullLogger<PipelineExecutor>.Instance, new ModelClock(),
                    served: new ServedModels(new ModelTokens(), launchBeginnings: Beginnings)), Beginnings,
                _sequenceLog, port: 7300,
                pause: (length, stopping) =>
                {
                    _pauses.Add(length);
                    whilePausing?.Invoke();
                    return stopping.IsCancellationRequested ? Task.FromCanceled(stopping) : Task.CompletedTask;
                });
        }

        public IReadOnlyList<TimeSpan> Pauses => _pauses;

        public FakeGateway Model { get; }
        public BeginningGate Beginnings { get; } = new();
        public Guid PipelineId { get; }
        public StartUpSequence Sequence { get; }
        public IReadOnlyList<string> SequenceLines => _sequenceLog.Lines;
        public IEnumerable<string> ErrorLines => _gatewayLog.ErrorLines.Concat(_sequenceLog.ErrorLines);
    }
}
