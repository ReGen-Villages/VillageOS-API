using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Shared;
using vos.Service.Shared.ServiceCalls;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phloem.Tests;

public class OneRunPerRelationshipTests
{
    private static readonly RunSubject Plot = new(Guid.NewGuid(), "Plot 7");

    private static NodeCallResult Answer(string port, string value) =>
        new(200, JsonSerializer.Serialize(new { result = "success", outputs = new Dictionary<string, string> { [port] = value } }));

    private static (FakeGateway Gateway, PipelineExecutor Executor, Guid PipelineId) ArrangeDemo()
    {
        var (fixture, pipelineId) = TestGraphs.DemoPipeline();
        var gateway = new FakeGateway(fixture.Build()) { OnCall = (_, _) => Answer("echo", "x") };
        return (gateway, new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, new ModelClock()), pipelineId);
    }

    private static (TestGraphs.WaitingFixture Waiting, FakeGateway Gateway) ArrangeWaiting()
    {
        var waiting = TestGraphs.WaitingPipeline();
        var gateway = new FakeGateway(waiting.Fixture.Build())
        {
            OnCall = (subdomain, _) => subdomain == "review" ? Answer("notice", "sent for review") : Answer("out", "published"),
        };
        return (waiting, gateway);
    }

    private static Task<PipelineRunResult> StartedByAsync(PipelineExecutor executor, Guid pipelineId, Guid relationship, Guid? callRecordId = null) =>
        executor.RunAsync(pipelineId, default, CancellationToken.None, PipelineExecutor.RunStartedBy(relationship), subject: Plot,
            callRecordId: callRecordId, startsOnce: true);

    private static List<Guid> RunsCreated(FakeGateway gateway)
    {
        lock (gateway.RunsCreated) return gateway.RunsCreated.Select(run => run.RunId).ToList();
    }

    [Fact]
    public void A_run_started_by_a_relationship_takes_an_identifier_derived_from_that_relationship_and_apart_from_it()
    {
        var relationship = Guid.NewGuid();

        PipelineExecutor.RunStartedBy(relationship).Should().Be(PipelineExecutor.RunStartedBy(relationship));
        PipelineExecutor.RunStartedBy(relationship).Should().NotBe(PipelineExecutor.RunStartedBy(Guid.NewGuid()));
        PipelineExecutor.RunStartedBy(relationship).Should().NotBe(relationship);
    }

    [Fact]
    public async Task A_relationship_sent_again_starts_no_second_run_and_its_run_is_found_by_the_relationship()
    {
        var (gateway, executor, pipelineId) = ArrangeDemo();
        var relationship = Guid.NewGuid();

        await StartedByAsync(executor, pipelineId, relationship);
        await StartedByAsync(executor, pipelineId, relationship);

        RunsCreated(gateway).Should().Equal(PipelineExecutor.RunStartedBy(relationship));
        (await executor.RunStartedByAsync(relationship, CancellationToken.None)).Should().Be(PipelineExecutor.RunStartedBy(relationship));
        (await executor.RunStartedByAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Two_deliveries_of_one_relationship_arriving_together_record_one_run()
    {
        var (gateway, executor, pipelineId) = ArrangeDemo();
        var creation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gateway.RunCreationHeldUntil = creation.Task;
        var relationship = Guid.NewGuid();

        var first = StartedByAsync(executor, pipelineId, relationship);
        await Settle.UntilAsync(() => gateway.RunCreationStarted, "the first delivery is recording its run");
        var second = StartedByAsync(executor, pipelineId, relationship);
        creation.SetResult();
        await Task.WhenAll(first, second);

        RunsCreated(gateway).Should().Equal(PipelineExecutor.RunStartedBy(relationship));
    }

    [Fact]
    public async Task A_state_entrys_call_record_sent_again_makes_one_run_and_one_received_report()
    {
        var (gateway, executor, pipelineId) = ArrangeDemo();
        var callRecord = Guid.NewGuid();

        var first = await StartedByAsync(executor, pipelineId, callRecord, callRecordId: callRecord);
        await Settle.UntilAsync(() => { lock (gateway.Released) return gateway.Released.Contains(first.RunId); }, "the run's last report reaches the broker");
        await StartedByAsync(executor, pipelineId, callRecord, callRecordId: callRecord);
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200));

        RunsCreated(gateway).Should().ContainSingle();
        gateway.ReportsSentSoFar().Should().Equal((callRecord, CallReport.Received), (callRecord, CallReport.Completed));
    }

    [Fact]
    public async Task A_stop_marks_its_relationship_answered_once_the_runs_it_names_are_ended()
    {
        var (waiting, gateway) = ArrangeWaiting();
        var executor = new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, new ModelClock());
        var run = await executor.RunAsync(waiting.PipelineId, default, CancellationToken.None, subject: Plot);
        var stop = Guid.NewGuid();

        await executor.StopAsync(Guid.NewGuid(), Plot.Id, stop, CancellationToken.None);

        gateway.RunStatusOf(run.RunId).Should().Be(RunStatus.Cancelled);
        gateway.StopMarkedAnswered(stop).Should().BeTrue();
    }

    [Fact]
    public async Task A_stop_whose_run_could_not_be_ended_is_not_marked_answered_and_is_done_on_its_next_delivery()
    {
        var (waiting, gateway) = ArrangeWaiting();
        var executor = new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, new ModelClock());
        var run = await executor.RunAsync(waiting.PipelineId, default, CancellationToken.None, subject: Plot);
        var stop = Guid.NewGuid();
        gateway.RecordReadFailureOf = runId => runId == run.RunId ? new HttpRequestException("the broker is away") : null;

        var stopping = () => executor.StopAsync(Guid.NewGuid(), Plot.Id, stop, CancellationToken.None);
        await stopping.Should().ThrowAsync<HttpRequestException>();
        gateway.StopMarkedAnswered(stop).Should().BeFalse();

        gateway.RecordReadFailureOf = _ => null;
        await executor.StopAsync(Guid.NewGuid(), Plot.Id, stop, CancellationToken.None);

        gateway.RunStatusOf(run.RunId).Should().Be(RunStatus.Cancelled);
        gateway.StopMarkedAnswered(stop).Should().BeTrue();
    }

    [Fact]
    public async Task Handle_ARelationshipSentAgain_IsAnsweredWithTheRunItAlreadyStarted_AndStartsNoSecond()
    {
        var (gateway, _, pipelineId) = ArrangeDemo();
        await using var factory = new FactoryOver(gateway);
        var client = factory.CreateClient();
        var relationship = Guid.NewGuid();

        var first = await (await client.PostAsync("/handle", Delivery(pipelineId, relationship, Plot.Id))).Content.ReadFromJsonAsync<JsonElement>();
        await Settle.UntilAsync(() => RunsCreated(gateway).Count == 1, "the first delivery's run is recorded");
        var again = await client.PostAsync("/handle", Delivery(pipelineId, relationship, Plot.Id));

        again.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await again.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("alreadyStarted").GetBoolean().Should().BeTrue();
        body.GetProperty("runId").GetGuid().Should().Be(first.GetProperty("runId").GetGuid());
        RunsCreated(gateway).Should().Equal(PipelineExecutor.RunStartedBy(relationship));
    }

    [Fact]
    public async Task Bug10807_Handle_ARelationshipWhoseRunCannotBeRecorded_IsAnsweredWithTheReason_AndStartsItsRunWhenSentAgain()
    {
        var (gateway, _, pipelineId) = ArrangeDemo();
        gateway.RunCreationFailure = new HttpRequestException("The broker takes no writes now");
        await using var factory = new FactoryOver(gateway);
        var client = factory.CreateClient();
        var relationship = Guid.NewGuid();

        var first = await client.PostAsync("/handle", Delivery(pipelineId, relationship, Plot.Id));
        gateway.RunCreationFailure = null;
        var again = await client.PostAsync("/handle", Delivery(pipelineId, relationship, Plot.Id));

        first.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var body = await first.Content.ReadFromJsonAsync<JsonElement>();
        body.TryGetProperty("accepted", out _).Should().BeFalse();
        body.GetProperty("error").GetString().Should().Contain("The broker takes no writes now");
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        RunsCreated(gateway).Should().Equal(PipelineExecutor.RunStartedBy(relationship));
    }

    [Fact]
    public async Task Bug10807_Handle_ARelationshipSentAgainWhileItsRunIsBeingRecorded_BothAreAcceptedOnceItIs()
    {
        var (gateway, _, pipelineId) = ArrangeDemo();
        var creation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gateway.RunCreationHeldUntil = creation.Task;
        await using var factory = new FactoryOver(gateway);
        var client = factory.CreateClient();
        var relationship = Guid.NewGuid();
        try
        {
            var first = client.PostAsync("/handle", Delivery(pipelineId, relationship, Plot.Id));
            await Settle.UntilAsync(() => gateway.RunCreationStarted, "the first delivery is recording its run");
            var again = client.PostAsync("/handle", Delivery(pipelineId, relationship, Plot.Id));
            await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200));
            first.IsCompleted.Should().BeFalse("the run is not recorded yet");
            again.IsCompleted.Should().BeFalse("the run is not recorded yet");

            creation.SetResult();
            (await first).StatusCode.Should().Be(HttpStatusCode.OK);
            (await again).StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            creation.TrySetResult();
        }
        RunsCreated(gateway).Should().Equal(PipelineExecutor.RunStartedBy(relationship));
    }

    [Fact]
    public async Task Handle_AStopSentAgain_IsAnsweredAsAlreadyAnswered_AndLeavesARunStartedSinceGoing()
    {
        var (waiting, gateway) = ArrangeWaiting();
        var stop = Guid.NewGuid();
        gateway.PredicatesByRelationship[stop] = gateway.StopsConnection;
        await using var factory = new FactoryOver(gateway);
        var client = factory.CreateClient();
        var executor = factory.Services.GetRequiredService<PipelineExecutor>();
        var stopRequest = Guid.NewGuid();
        var before = await executor.RunAsync(waiting.PipelineId, default, CancellationToken.None, subject: Plot);

        (await client.PostAsync("/handle", Delivery(Plot.Id, stop, stopRequest))).StatusCode.Should().Be(HttpStatusCode.OK);
        await Settle.UntilAsync(() => gateway.StopMarkedAnswered(stop), "the stop is marked answered once its run is ended");
        var since = await executor.RunAsync(waiting.PipelineId, default, CancellationToken.None, subject: Plot);
        var again = await client.PostAsync("/handle", Delivery(Plot.Id, stop, stopRequest));
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200));

        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("alreadyAnswered").GetBoolean().Should().BeTrue();
        gateway.RunStatusOf(before.RunId).Should().Be(RunStatus.Cancelled);
        gateway.RunStatusOf(since.RunId).Should().NotBe(RunStatus.Cancelled);
    }

    private static StringContent Delivery(Guid target, Guid relationship, Guid subject) => new(JsonSerializer.Serialize(new
    {
        relationshipId = relationship,
        subjectId = subject,
        targetId = target,
        subjectName = "the subject",
        targetName = "the target",
        properties = new { },
    }), Encoding.UTF8, "application/json");

    private sealed class FactoryOver(FakeGateway gateway) : WebApplicationFactory<Program>
    {
        private readonly TestHostSignIn _signIn = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Port", "5000");
            builder.UseSetting("MyceliumUrl", "http://localhost");
            builder.UseSetting("Token", "test-token");
            _signIn.AddSettings(builder);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHttpClientFactory>();
                services.AddSingleton<IHttpClientFactory>(new PerCallHttpClientFactory(new MockHttpMessageHandler(request =>
                    request.RequestUri!.AbsolutePath == TokenRoute.Path
                        ? TestHostSignIn.SwappedToken()
                        : new HttpResponseMessage(HttpStatusCode.OK))));
                services.RemoveAll<IMyceliumGateway>();
                services.AddSingleton<IMyceliumGateway>(gateway);
            });
        }

        protected override void ConfigureClient(HttpClient client)
        {
            base.ConfigureClient(client);
            _signIn.SignIn(client);
        }
    }
}
