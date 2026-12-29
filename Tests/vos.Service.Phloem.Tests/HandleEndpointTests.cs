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
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phloem.Tests;

// The /handle surface in vos.Service.Phloem/Program.cs driven end to end for a relationship the broker sends:
// the broker posts one body for a `runs` write and for a state entry, and what the target starts is read
// from the model. The resolution rule is pinned in PipelineStartTests; these cover what the route does
// with the answer.
public class HandleEndpointTests
{
    private static readonly Guid Drawn = Guid.Parse("d0000000-0000-0000-0000-000000000001");
    private static readonly Guid Watching = Guid.Parse("c0000000-0000-0000-0000-000000000001");
    private static readonly Guid Loose = Guid.Parse("c0000000-0000-0000-0000-000000000002");
    private static readonly Guid Drains = Guid.Parse("c0000000-0000-0000-0000-000000000003");
    private static readonly Guid DrawnFromDrains = Guid.Parse("d0000000-0000-0000-0000-000000000002");
    private static readonly Guid Submission = Guid.Parse("50000000-0000-0000-0000-000000000042");
    private static readonly Guid WaitingNodeRun = Guid.Parse("e0000000-0000-0000-0000-000000000001");

    [Fact]
    public async Task Handle_AStateEntry_StartsThePipelineDrawnFromItsConnection()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", StateEntry(target: Watching));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("accepted").GetBoolean().Should().BeTrue();
        body.GetProperty("pipelineId").GetGuid().Should().Be(Drawn);

        // The run is recorded against the pipeline the connection was resolved to, after the request returned.
        await Settle.UntilAsync(() => factory.RunsRecordedFor(Drawn) == 1, "the run record reaches the broker");
    }

    [Fact]
    public async Task Handle_AStateEntry_ReportsToItsCallRecord_AndARunsRelationshipReportsToNothing()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();
        var callRecord = Guid.NewGuid();

        await client.PostAsync("/handle", StateEntry(target: Watching, relationship: callRecord));
        await client.PostAsync("/handle", StateEntry(target: Drawn));
        await Settle.UntilAsync(() => factory.RunsRecordedFor(Drawn) == 2, "both runs are recorded");
        await Settle.UntilAsync(() => factory.ReportRoutesPosted().Contains($"/api/relationships/{callRecord}/report"),
            "the state entry's run reports to its call record");

        factory.ReportRoutesPosted().Should().OnlyContain(route => route == $"/api/relationships/{callRecord}/report");
    }

    [Fact]
    public async Task Handle_TheAnswerToAWaitingNodeRun_ResumesItsRunRatherThanStartingOne()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", StateEntry(target: WaitingNodeRun));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("accepted").GetBoolean().Should().BeTrue();
        body.GetProperty("resumes").GetGuid().Should().Be(WaitingNodeRun);
        factory.RunsRecordedFor(Drawn).Should().Be(0);
    }

    [Theory]
    [InlineData("startAgain")]
    [InlineData("carryOn")]
    public async Task Handle_AskingToStartAgainOrCarryOnARunNoRestartStopped_IsRefusedSayingSo(string asked)
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();
        var run = Guid.NewGuid();

        var response = await client.PostAsync("/handle", new StringContent($"{{\"{asked}\": \"{run}\"}}", Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("error").GetString().Should().Be($"Run {run} is not one a restart of the orchestrator stopped part way through a call.");
    }

    [Fact]
    public async Task Handle_AConnectionNothingIsDrawnFrom_IsRefusedByName()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", StateEntry(target: Loose));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("error").GetString().Should().Contain("looseConnection");
        factory.RunsRecordedFor(Drawn).Should().Be(0);
    }

    [Fact]
    public async Task Handle_ARunsRelationshipNamingThePipeline_StillStartsIt()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", StateEntry(target: Drawn));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("pipelineId").GetGuid().Should().Be(Drawn);
    }

    [Fact]
    public async Task Handle_ARelationshipAlongAPredicateNamingAConnection_StartsThePipelineDrawnFromThePredicate()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", StateEntry(target: Joined, relationship: WrittenAlongDrains));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("pipelineId").GetGuid().Should().Be(DrawnFromDrains);
        await Settle.UntilAsync(() => factory.RunsRecordedFor(DrawnFromDrains) == 1, "the run record reaches the broker");
    }

    [Fact]
    public async Task Handle_ARelationshipWrittenAlongTheStopsConnection_IsAcknowledgedAsAStop_AndStartsNothing()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", StateEntry(target: Joined, relationship: WrittenAlongStops));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("stops").GetGuid().Should().Be(Joined);
        body.TryGetProperty("pipelineId", out _).Should().BeFalse();
        factory.RunsRecordedFor(Drawn).Should().Be(0);
    }

    [Fact]
    public async Task Handle_AStopAlreadyAnswered_IsAcknowledgedSayingSo_AndReadsNoRunsToStop()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", StateEntry(target: Joined, relationship: AnsweredStop));
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("alreadyAnswered").GetBoolean().Should().BeTrue();
        body.GetProperty("stops").GetGuid().Should().Be(Joined);
        factory.SnapshotSelectorsPosted().Should().NotContain(selector => selector.Contains(PipelineRoles.RunSubject.Id.ToString()));
    }

    [Fact]
    public async Task Handle_ARelationshipStartingARun_AnswersTheRunsIdentifierDerivedFromIt()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();
        var relationship = Guid.NewGuid();

        var response = await client.PostAsync("/handle", StateEntry(target: Watching, relationship: relationship));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("runId").GetGuid().Should().Be(PipelineExecutor.RunStartedBy(relationship));
        await Settle.UntilAsync(() => factory.RunsRecordedFor(Drawn) == 1, "the run record reaches the broker");
    }

    [Fact]
    public async Task Handle_AStopNamingNoStopRequest_IsRefused()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", new StringContent(
            JsonSerializer.Serialize(new { relationshipId = WrittenAlongStops, targetId = Joined }), Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Handle_ARelationshipTheModelDoesNotHold_IsRefused()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", StateEntry(target: Joined));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        factory.RunsRecordedFor(Drawn).Should().Be(0);
    }

    private static readonly Guid Joined = Guid.Parse("70000000-0000-0000-0000-000000000001");
    private static readonly Guid WrittenAlongDrains = Guid.Parse("a0000000-0000-0000-0000-000000000007");
    private static readonly Guid WrittenAlongStops = Guid.Parse("a0000000-0000-0000-0000-000000000008");
    private static readonly Guid AnsweredStop = Guid.Parse("a0000000-0000-0000-0000-000000000009");
    private static readonly Guid StopsConnection = Guid.Parse("c0000000-0000-0000-0000-000000000009");

    public enum Start { ByHandAnsweredAtOnce, ByHandAwaited, ByAServiceCall }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_ARunAskedForByHand_IsRecordedAsARehearsalOnlyWhenOneWasAskedFor(bool async)
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", new StringContent(
            JsonSerializer.Serialize(new { pipelineId = Drawn, async, rehearsal = true }), Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await Settle.UntilAsync(() => factory.RunsRecordedFor(Drawn) == 1, "the run record reaches the broker");
        JsonDocument.Parse(factory.RunRecordFor(Drawn)).RootElement.GetProperty("properties")
            .GetProperty(ModelNames.Rehearsal).GetProperty("value").GetString().Should().Be("true");
    }

    [Fact]
    public async Task Handle_ARunStartedByHandThatCannotBeRecorded_IsAnsweredWithTheReason_NotAccepted()
    {
        var (drawing, pipelineId) = ADrawingThatRuns();
        await using var factory = new PhloemWebApplicationFactory { Drawing = drawing };
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", new StringContent(
            JsonSerializer.Serialize(new { pipelineId, async = true, parameters = new { note = Unrecordable } }), Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.TryGetProperty("accepted", out _).Should().BeFalse();
        body.GetProperty("error").GetString().Should().Contain("The broker takes no writes now");
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden, HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound, HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Conflict, HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable)]
    public async Task Bug10807_Handle_ARelationshipWhoseRunTheBrokerRefuses_IsRefusedOnlyWhereSendingItAgainCannotHelp(
        HttpStatusCode brokersAnswer, HttpStatusCode expected)
    {
        var (drawing, pipelineId) = ADrawingThatRuns();
        await using var factory = new PhloemWebApplicationFactory { Drawing = drawing, RunRecordsAreAnswered = brokersAnswer };
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", StateEntry(target: pipelineId));

        response.StatusCode.Should().Be(expected);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString().Should().Contain("The broker does not take this run");
    }

    [Fact]
    public async Task Handle_ARelationshipWhoseDrawingIsRefused_IsAccepted_BecauseTheRunRecordsTheRefusal()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", StateEntry(target: Drawn));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonDocument.Parse(factory.RunRecordFor(Drawn)).RootElement.GetProperty("properties")
            .GetProperty(ModelNames.Status).GetProperty("value").GetString().Should().Be(RunStatus.Refused);
    }

    private static readonly Guid Unrecordable =Guid.Parse("50000000-0000-0000-0000-000000000097");

    private static (string Drawing, Guid PipelineId) ADrawingThatRuns()
    {
        var (fixture, pipelineId) = TestGraphs.DemoPipeline();
        fixture.Playing("Run", PipelineRoles.PipelineRun);
        fixture.Playing("Step run", PipelineRoles.NodeRun);
        fixture.Playing("runsPipeline", PipelineRoles.RunOf);
        fixture.Playing("keepsNodeRun", PipelineRoles.HoldsNodeRun);
        fixture.Playing("recordsStep", PipelineRoles.NodeRunOf);
        return (fixture.AsSnapshot(), pipelineId);
    }

    [Fact]
    public async Task Handle_ARunStartedByHandWhoseDrawingIsRefused_IsAccepted_BecauseTheRunRecordsTheRefusal()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", new StringContent(
            JsonSerializer.Serialize(new { pipelineId = Loose, async = true }), Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        factory.RunsRecordedFor(Loose).Should().Be(1);
        JsonDocument.Parse(factory.RunRecordFor(Loose)).RootElement.GetProperty("properties")
            .GetProperty(ModelNames.Status).GetProperty("value").GetString().Should().Be(RunStatus.Refused);
    }

    [Fact]
    public async Task Handle_ARunStartedByHand_IsAnsweredOnceItIsRecorded_WhileItStillRuns()
    {
        var theRunMayGoOn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (drawing, pipelineId) = ADrawingThatRuns();
        await using var factory = new PhloemWebApplicationFactory { Drawing = drawing, WritesAfterTheRunRecordWaitFor = theRunMayGoOn.Task };
        var client = factory.CreateClient();
        try
        {
            var posting = client.PostAsync("/handle", new StringContent(
                JsonSerializer.Serialize(new { pipelineId, async = true }), Encoding.UTF8, "application/json"));

            await Settle.ForAsync(posting, "the start is answered while the run waits for its next write");

            (await posting).StatusCode.Should().Be(HttpStatusCode.OK);
            factory.RunsRecordedFor(pipelineId).Should().Be(1);
            await Settle.UntilAsync(() => factory.WritesAfterTheRunRecord > 0, "the run reaches its next write");
        }
        finally
        {
            theRunMayGoOn.SetResult();
        }
    }

    [Theory]
    [InlineData(Start.ByHandAnsweredAtOnce)]
    [InlineData(Start.ByHandAwaited)]
    [InlineData(Start.ByAServiceCall)]
    public async Task Handle_RecordsTheBrokersRequestIdentifierOnTheRun_HoweverTheRunIsStarted(Start start)
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();
        var requestId = Guid.NewGuid();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/handle")
        {
            Content = start == Start.ByAServiceCall
                ? StateEntry(target: Watching)
                : new StringContent(
                    JsonSerializer.Serialize(new { pipelineId = Drawn, async = start == Start.ByHandAnsweredAtOnce }),
                    Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Vos-Request-Id", requestId.ToString());

        (await client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.OK);

        await Settle.UntilAsync(() => factory.RunsRecordedFor(Drawn) == 1, "the run record reaches the broker");
        factory.RunRecordFor(Drawn).Should().Contain(requestId.ToString());
    }

    [Fact]
    public async Task Handle_ARunStartedByHand_RecordsTheParametersItWasGiven()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();
        var body = JsonSerializer.Serialize(new { pipelineId = Drawn, parameters = new { site = "north" }, async = true });

        (await client.PostAsync("/handle", new StringContent(body, Encoding.UTF8, "application/json"))).StatusCode
            .Should().Be(HttpStatusCode.OK);

        await Settle.UntilAsync(() => factory.RunsRecordedFor(Drawn) == 1, "the run record reaches the broker");
        factory.RunRecordFor(Drawn).Should().Contain("north");
    }

    [Fact]
    public async Task Handle_AHeaderThatIsNoIdentifier_StillStartsTheRun_WhichRecordsNoRequest()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/handle") { Content = StateEntry(target: Watching) };
        request.Headers.Add("Vos-Request-Id", "not an identifier");

        (await client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.OK);

        await Settle.UntilAsync(() => factory.RunsRecordedFor(Drawn) == 1, "the run record reaches the broker");
        factory.RunRecordFor(Drawn).Should().NotContain("requestId");
    }

    public static TheoryData<bool, object> SubjectsNamingTheSubmission => new()
    {
        { true, Submission.ToString() },
        { false, Submission.ToString() },
        { true, new { id = Submission.ToString(), name = "a name the model does not hold" } },
        { false, new { id = Submission.ToString(), name = "a name the model does not hold" } },
    };

    [Theory]
    [MemberData(nameof(SubjectsNamingTheSubmission))]
    public async Task Handle_ARunStartedByHand_CarriesItsSubjectAsTheModelHoldsIt(bool async, object subject)
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", ByHand(async, subject));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await Settle.UntilAsync(() => factory.RunsRecordedFor(Drawn) == 1, "the run record reaches the broker");
        var parameters = JsonDocument.Parse(JsonDocument.Parse(factory.RunRecordFor(Drawn)).RootElement
            .GetProperty("properties").GetProperty(ModelNames.Parameters).GetProperty("value").GetString()!).RootElement;
        parameters.GetProperty("subject").GetProperty("id").GetGuid().Should().Be(Submission);
        parameters.GetProperty("subject").GetProperty("name").GetString().Should().Be("Submission 42");
    }

    public static TheoryData<bool, object, string> SubjectsNamingNoThing => new()
    {
        { true, Unheld.ToString(), Unheld.ToString() },
        { false, Unheld.ToString(), Unheld.ToString() },
        { true, new { id = Unheld.ToString(), name = "Submission 42" }, Unheld.ToString() },
        { true, "Submission 42", "Submission 42" },
        { false, "Submission 42", "Submission 42" },
    };

    [Theory]
    [MemberData(nameof(SubjectsNamingNoThing))]
    public async Task Handle_ARunStartedByHandWhoseSubjectNamesNoThing_IsRefusedNamingIt_AndNoRunIsRecorded(bool async, object subject, string named)
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/handle", ByHand(async, subject));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("error").GetString().Should().Contain(named);
        body.TryGetProperty("runId", out _).Should().BeFalse();
        factory.RunsRecordedFor(Drawn).Should().Be(0);
    }

    [Fact]
    public async Task Handle_AStateEntry_LogsHowLongEachStepTookBeforeItWasAnswered()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        await client.PostAsync("/handle", StateEntry(target: Watching));

        factory.Log.Lines.Should().ContainSingle(line => line.StartsWith("Answered", StringComparison.Ordinal))
            .Which.Should().MatchRegex(
                $@"^Answered 200 for {Watching} in \d+ ms: swapping the call's token \d+ ms, checking for a stop \d+ ms, looking up the node run \d+ ms, "
                + @"checking for the run it already started \d+ ms, finding the pipeline it starts \d+ ms$");
    }

    [Fact]
    public async Task Handle_WhenAStepFails_StillLogsHowLongEachStepTook()
    {
        await using var factory = new PhloemWebApplicationFactory();
        var client = factory.CreateClient();

        var posting = () => client.PostAsync("/handle", StateEntry(target: Unreadable));

        await posting.Should().ThrowAsync<HttpRequestException>("the test host passes the endpoint's failure through");
        factory.Log.Lines.Should().ContainSingle(line => line.StartsWith("Gave no answer", StringComparison.Ordinal))
            .Which.Should().MatchRegex($@"^Gave no answer for {Unreadable} after \d+ ms: .*looking up the node run \d+ ms; .*503");
    }

    private static readonly Guid Unreadable = Guid.Parse("50000000-0000-0000-0000-000000000098");

    private static readonly Guid Unheld = Guid.Parse("50000000-0000-0000-0000-000000000099");

    private static StringContent ByHand(bool async, object subject) => new(
        JsonSerializer.Serialize(new { pipelineId = Drawn, parameters = new { subject }, async }), Encoding.UTF8, "application/json");

    private static StringContent StateEntry(Guid target, Guid? relationship = null) => new(JsonSerializer.Serialize(new
    {
        relationshipId = relationship ?? Guid.NewGuid(),
        subjectId = Submission,
        targetId = target,
        subjectName = "Submission 42",
        targetName = "whatever the model calls it",
        properties = new { },
    }), Encoding.UTF8, "application/json");

    // Settings arrive through UseSetting because the settings reader falls back to those when no
    // command-line flags are present, and IHttpClientFactory is replaced so every call to the broker
    // reaches the stand-in below. The model holds one drawing: a start node standing for `watching`, held
    // by the pipeline `Drawn`, beside a connection nothing is drawn from.
    private sealed class PhloemWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly MockHttpMessageHandler _broker;
        private readonly TestHostSignIn _signIn = new();

        private int _fragmentsWritten;

        public PhloemWebApplicationFactory() => _broker = MockHttpMessageHandler.AnsweringAsynchronously(async request =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/model/fragment" && Interlocked.Increment(ref _fragmentsWritten) > 1
                && WritesAfterTheRunRecordWaitFor is { } released)
                await released;
            if (request.RequestUri!.AbsolutePath == "/api/model/fragment" && RunRecordsAreAnswered is { } answered)
                return new HttpResponseMessage(answered)
                    { Content = new StringContent("""{"error":"The broker does not take this run"}""", Encoding.UTF8, "application/json") };
            return Respond(request, Drawing);
        });

        public HttpStatusCode? RunRecordsAreAnswered { get; init; }

        public string Drawing { get; init; } = OneDrawing();

        public Task? WritesAfterTheRunRecordWaitFor { get; init; }

        public int WritesAfterTheRunRecord => Math.Max(0, Volatile.Read(ref _fragmentsWritten) - 1);

        public CapturingLogger<Program> Log { get; } = new();

        public int RunsRecordedFor(Guid pipelineId) => _broker.Requests.Count(request =>
            IsACreation(request) && request.Content!.ReadAsStringAsync().Result.Contains(pipelineId.ToString()));

        public string RunRecordFor(Guid pipelineId) => _broker.Requests
            .Where(IsACreation)
            .Select(request => request.Content!.ReadAsStringAsync().Result)
            .Where(body => body.Contains(pipelineId.ToString()))
            .Select(body => JsonDocument.Parse(body).RootElement)
            .Select(body => body.TryGetProperty("things", out var things) ? things[0].GetRawText() : body.GetRawText())
            .Single();

        public IReadOnlyList<string> ReportRoutesPosted() => _broker.Requests
            .Where(request => request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath.EndsWith("/report", StringComparison.Ordinal))
            .Select(request => request.RequestUri!.AbsolutePath)
            .ToList();

        public IReadOnlyList<string> SnapshotSelectorsPosted() => _broker.Requests
            .Where(request => request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/api/snapshots")
            .Select(request => request.Content!.ReadAsStringAsync().Result)
            .ToList();

        private static bool IsACreation(HttpRequestMessage request) =>
            request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath is "/api/things" or "/api/model/fragment";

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
                services.AddSingleton<IHttpClientFactory>(new PerCallHttpClientFactory(_broker));
                services.AddSingleton<Microsoft.Extensions.Logging.ILogger<Program>>(Log);
            });
        }

        protected override void ConfigureClient(HttpClient client)
        {
            base.ConfigureClient(client);
            _signIn.SignIn(client);
        }

        private static HttpResponseMessage Respond(HttpRequestMessage request, string drawing)
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath == TokenRoute.Path)
                return TestHostSignIn.SwappedToken();
            if (uri.AbsolutePath == "/api/snapshots" && request.Method == HttpMethod.Post)
            {
                var selector = request.Content!.ReadAsStringAsync().Result;
                if (selector.Contains(Unreadable.ToString())) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                return Json(selector.Contains(WaitingNodeRun.ToString()) ? TheWaitingNodeRun()
                    : selector.Contains(PipelineRoles.RunStopping.Id.ToString()) ? TheStopsConnection()
                    : drawing);
            }
            if (uri.AbsolutePath == "/api/things" && uri.Query.Contains("name="))
                return Json(JsonSerializer.Serialize(new { Id = Guid.NewGuid(), Name = "a predicate", Properties = new { } }));
            if (uri.AbsolutePath == $"/api/things/{Submission}" && request.Method == HttpMethod.Get)
                return Json(JsonSerializer.Serialize(new { Id = Submission, Name = "Submission 42", Properties = new { } }));
            if (uri.AbsolutePath == $"/api/things/{Unheld}" && request.Method == HttpMethod.Get)
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            if (uri.AbsolutePath.StartsWith("/api/relationships/", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
                return uri.AbsolutePath.EndsWith(WrittenAlongDrains.ToString(), StringComparison.Ordinal)
                    ? Json(JsonSerializer.Serialize(new { Id = WrittenAlongDrains, SubjectId = Submission, PredicateId = Drains, TargetId = Joined, Properties = new { } }))
                    : uri.AbsolutePath.EndsWith(WrittenAlongStops.ToString(), StringComparison.Ordinal)
                        ? Json(JsonSerializer.Serialize(new { Id = WrittenAlongStops, SubjectId = Submission, PredicateId = StopsConnection, TargetId = Joined, Properties = new { } }))
                        : uri.AbsolutePath.EndsWith(AnsweredStop.ToString(), StringComparison.Ordinal)
                            ? Json(JsonSerializer.Serialize(new
                            {
                                Id = AnsweredStop, SubjectId = Submission, PredicateId = StopsConnection, TargetId = Joined,
                                Properties = new Dictionary<string, object> { [ModelNames.AnsweredUtc] = "2026-12-11T08:00:00Z" },
                            }))
                            : new HttpResponseMessage(HttpStatusCode.NotFound);
            if (uri.AbsolutePath == "/api/model/fragment" && request.Content!.ReadAsStringAsync().Result.Contains(Unrecordable.ToString()))
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    { Content = new StringContent("""{"error":"The broker takes no writes now"}""", Encoding.UTF8, "application/json") };
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        private static string TheStopsConnection()
        {
            var binds = Guid.NewGuid();
            return JsonSerializer.Serialize(new
            {
                snapshot = new
                {
                    things = new object[]
                    {
                        new { id = PipelineRoles.RunStopping.Id, name = "runStopping role", properties = new Dictionary<string, object>() },
                        new { id = binds, name = "binds", properties = new Dictionary<string, object>() },
                        new { id = StopsConnection, name = "stops", properties = new Dictionary<string, object>() },
                    },
                    relationships = new object[]
                    {
                        new { id = Guid.NewGuid(), subjectId = PipelineRoles.RunStopping.Id, predicateId = binds, targetId = StopsConnection, properties = new Dictionary<string, object>() },
                    },
                },
            });
        }

        private static string TheWaitingNodeRun()
        {
            var binds = Guid.NewGuid();
            var keepsNodeRun = Guid.NewGuid();
            var recordsStep = Guid.NewGuid();
            var isPredicate = Guid.NewGuid();
            var nodeRunArchetype = Guid.NewGuid();
            var run = Guid.NewGuid();
            return JsonSerializer.Serialize(new
            {
                snapshot = new
                {
                    things = new object[]
                    {
                        new { id = WaitingNodeRun, name = "NodeRun Review", properties = new Dictionary<string, object>() },
                        new { id = PipelineRoles.NodeRunOf.Id, name = "nodeRunOf role", properties = new Dictionary<string, object>() },
                        new { id = recordsStep, name = "recordsStep", properties = new Dictionary<string, object>() },
                        new { id = PipelineRoles.NodeRun.Id, name = "nodeRun role", properties = new Dictionary<string, object>() },
                        new { id = nodeRunArchetype, name = "NodeRun", properties = new Dictionary<string, object>() },
                        new { id = isPredicate, name = "is", properties = new Dictionary<string, object>() },
                        new { id = binds, name = "binds", properties = new Dictionary<string, object>() },
                        new { id = keepsNodeRun, name = "keepsNodeRun", properties = new Dictionary<string, object>() },
                        new { id = PipelineRoles.HoldsNodeRun.Id, name = "holdsNodeRun role", properties = new Dictionary<string, object>() },
                        new { id = run, name = "PipelineRun", properties = new Dictionary<string, object>() },
                    },
                    relationships = new[]
                    {
                        new { id = Guid.NewGuid(), subjectId = PipelineRoles.NodeRun.Id, predicateId = binds, targetId = nodeRunArchetype },
                        new { id = Guid.NewGuid(), subjectId = WaitingNodeRun, predicateId = isPredicate, targetId = nodeRunArchetype },
                        new { id = Guid.NewGuid(), subjectId = PipelineRoles.HoldsNodeRun.Id, predicateId = binds, targetId = keepsNodeRun },
                        new { id = Guid.NewGuid(), subjectId = run, predicateId = keepsNodeRun, targetId = WaitingNodeRun },
                        new { id = Guid.NewGuid(), subjectId = PipelineRoles.NodeRunOf.Id, predicateId = binds, targetId = recordsStep },
                        new { id = Guid.NewGuid(), subjectId = WaitingNodeRun, predicateId = recordsStep, targetId = Guid.NewGuid() },
                    },
                },
            });
        }

        private static string OneDrawing()
        {
            var pipelineArchetype = Guid.NewGuid();
            var startArchetype = Guid.NewGuid();
            var connectionArchetype = Guid.NewGuid();
            var isPredicate = Guid.NewGuid();
            var containsBox = Guid.NewGuid();
            var runsPipeline = Guid.NewGuid();
            var standsFor = Guid.NewGuid();
            var arrival = Guid.NewGuid();
            var binds = Guid.NewGuid();
            var runArchetype = Guid.NewGuid();
            var nodeRunArchetype = Guid.NewGuid();
            var notifies = Guid.NewGuid();
            var arrivalAlongDrains = Guid.NewGuid();

            object Thing(Guid id, string name) => new { id, name, properties = new Dictionary<string, object>() };
            object Published(Guid id, string name) =>
                new { id, name, properties = new Dictionary<string, object> { [ModelNames.Published] = new { value = true, typeInfo = "vos.Boolean" } } };
            object Edge(Guid subject, Guid predicate, Guid target) =>
                new { id = Guid.NewGuid(), subjectId = subject, predicateId = predicate, targetId = target };

            return JsonSerializer.Serialize(new
            {
                snapshot = new
                {
                    things = new[]
                    {
                        Thing(pipelineArchetype, "Workflow"),
                        Thing(startArchetype, "Beginning"),
                        Thing(connectionArchetype, "Binding"),
                        Thing(isPredicate, "is"),
                        Thing(containsBox, "containsBox"),
                        Thing(PipelineRoles.HoldsBox.Id, "holdsBox role"),
                        Thing(runsPipeline, "runsPipeline"),
                        Thing(PipelineRoles.RunOf.Id, "runOf role"),
                        Thing(binds, "binds"),
                        Thing(standsFor, "standsFor"),
                        Thing(PipelineRoles.Pipeline.Id, "pipeline role"),
                        Thing(PipelineRoles.PipelineInput.Id, "pipelineInput role"),
                        Thing(PipelineRoles.Connection.Id, "connection role"),
                        Thing(PipelineRoles.StandsFor.Id, "standsFor role"),
                        Thing(Watching, "watchingConnection"),
                        Thing(Loose, "looseConnection"),
                        Thing(arrival, "Arrival"),
                        Thing(runArchetype, "Run"),
                        Thing(nodeRunArchetype, "Step run"),
                        Thing(PipelineRoles.PipelineRun.Id, "pipelineRun role"),
                        Thing(PipelineRoles.NodeRun.Id, "nodeRun role"),
                        Thing(PipelineRoles.NotifiedConnection.Id, "notifiedConnection role"),
                        Thing(notifies, "notifies"),
                        Thing(Drains, "drains"),
                        Thing(arrivalAlongDrains, "Drained"),
                        Published(Drawn, "Drawn from the state"),
                        Published(DrawnFromDrains, "Drawn from drains"),
                    },
                    relationships = new[]
                    {
                        Edge(PipelineRoles.Pipeline.Id, binds, pipelineArchetype),
                        Edge(PipelineRoles.PipelineInput.Id, binds, startArchetype),
                        Edge(PipelineRoles.Connection.Id, binds, connectionArchetype),
                        Edge(PipelineRoles.StandsFor.Id, binds, standsFor),
                        Edge(PipelineRoles.PipelineRun.Id, binds, runArchetype),
                        Edge(PipelineRoles.NodeRun.Id, binds, nodeRunArchetype),
                        Edge(PipelineRoles.HoldsBox.Id, binds, containsBox),
                        Edge(PipelineRoles.RunOf.Id, binds, runsPipeline),
                        Edge(Watching, isPredicate, connectionArchetype),
                        Edge(Loose, isPredicate, connectionArchetype),
                        Edge(arrival, isPredicate, startArchetype),
                        Edge(arrival, standsFor, Watching),
                        Edge(Drawn, containsBox, arrival),
                        Edge(Drawn, isPredicate, pipelineArchetype),
                        Edge(PipelineRoles.NotifiedConnection.Id, binds, notifies),
                        Edge(Drains, notifies, Watching),
                        Edge(arrivalAlongDrains, isPredicate, startArchetype),
                        Edge(arrivalAlongDrains, standsFor, Drains),
                        Edge(DrawnFromDrains, containsBox, arrivalAlongDrains),
                        Edge(DrawnFromDrains, isPredicate, pipelineArchetype),
                    },
                },
            });
        }

        private static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
