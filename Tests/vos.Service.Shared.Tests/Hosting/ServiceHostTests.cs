using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using vos.Service.Shared.Configuration;
using vos.Service.Shared.Hosting;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Shared.Tests.Hosting;

[Collection(TheGlobalLogger.Name)]
public class ServiceHostTests
{
    private const string ServiceName = "Echo";
    private const string MyceliumUrl = "http://localhost:7243";

    private static WebApplication BuildApp(
        Func<HttpRequestMessage, HttpResponseMessage>? respond = null,
        bool withMyceliumRegistration = false,
        bool withModelClock = false,
        TimeProvider? time = null,
        string[]? registrationArguments = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        if (time is not null)
            builder.Services.AddSingleton(time);

        var handler = new MockHttpMessageHandler(respond ?? (_ => new HttpResponseMessage(HttpStatusCode.OK)));
        builder.Services.AddSingleton(new EndpointServiceMyceliumClient(
            new PerCallHttpClientFactory(handler),
            NullLogger<EndpointServiceMyceliumClient>.Instance,
            ServiceName,
            MyceliumUrl,
            new LaunchToken("svc-token")));

        if (withMyceliumRegistration)
            builder.Services.AddMyceliumRegistration(ServiceName, ServiceLaunchSettings.Parse(
                ["--port=7100", $"--myceliumUrl={MyceliumUrl}", .. registrationArguments ?? []])!);

        if (withModelClock)
            builder.Services.AddModelClock<EndpointServiceMyceliumClient>(ServiceName);

        return builder.Build();
    }

    // A service that registered the wall clock would write instants into a simulated run carrying the
    // year of the machine playing it rather than the year the model has reached.
    [Fact]
    public async Task AddModelClock_LeavesTheServiceStampingWhatTheBrokerSaysTheTimeIs()
    {
        var modelInstant = new DateTimeOffset(2025, 9, 20, 3, 0, 0, TimeSpan.Zero);
        var answer = "{\"now\":\"" + modelInstant.ToString("o") + "\",\"rate\":60}";
        await using var app = BuildApp(request => request.RequestUri!.AbsolutePath == "/api/time"
            ? new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(answer, Encoding.UTF8, "application/json")
            }
            : new HttpResponseMessage(HttpStatusCode.OK), withModelClock: true);
        await app.StartAsync();

        var clock = app.Services.GetRequiredService<ModelClock>();
        await Settle.UntilAsync(() => clock.IsAnchored, "the service's clock takes the broker's reading");

        clock.Rate.Should().Be(60, "the rate the broker answered with, not a default");
        // A day of model time, not five seconds: at sixty times real speed a tolerance in model time is
        // that tolerance divided by sixty on the agent's clock, and five seconds of it is eighty-three
        // milliseconds of a machine that is also building. A day leaves the assertion about the clock.
        clock.GetUtcNow().Should().BeOnOrAfter(modelInstant, "the clock runs on from what the broker said")
            .And.BeBefore(modelInstant.AddDays(1), "it runs on from that instant, not from this machine's");
        clock.OffsetFromWallClock().Should().BeLessThan(TimeSpan.FromDays(-1),
            "a model anchored a year back stands a year behind this machine");
    }

    [Fact]
    public async Task AddModelClock_TakesAChangeTheBrokerAnnouncesOnTheSystemEvents()
    {
        var modelInstant = new DateTimeOffset(2025, 9, 20, 3, 0, 0, TimeSpan.Zero);
        var firstReading = "{\"now\":\"" + modelInstant.ToString("o") + "\",\"rate\":60}";
        var announcements = new Pipe();
        await using var app = BuildApp(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/time" => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(firstReading, Encoding.UTF8, "application/json"),
            },
            "/api/events/stream" => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(announcements.Reader.AsStream()),
            },
            _ => new HttpResponseMessage(HttpStatusCode.OK),
        }, withModelClock: true);
        await app.StartAsync();
        var clock = app.Services.GetRequiredService<ModelClock>();
        await Settle.UntilAsync(() => clock.Rate == 60, "the first reading anchors the clock at the rate the broker answered");

        var announced = "event: ModelClockChanged\ndata: {\"Now\":\"" + modelInstant.AddHours(1).ToString("o") + "\",\"Rate\":300,\"Simulated\":true}\n\n";
        await announcements.Writer.WriteAsync(Encoding.UTF8.GetBytes(announced));

        await Settle.UntilAsync(() => clock.Rate == 300, "the announced rate reaches the service's clock");
        clock.GetUtcNow().Should().BeOnOrAfter(modelInstant.AddHours(1), "the clock runs on from the announced instant");
        await announcements.Writer.CompleteAsync();
    }

    [Fact]
    public async Task MapHealthAndStats_ReportsTheServiceAsHealthy()
    {
        await using var app = BuildApp();
        app.MapHealthAndStats(ServiceName, MyceliumUrl);
        await app.StartAsync();

        var body = await app.GetTestClient().GetFromJsonAsync<JsonElement>("/health");

        body.GetProperty("status").GetString().Should().Be("Healthy");
        body.GetProperty("service").GetString().Should().Be(ServiceName);
    }

    // The platform reads a daemon it did not launch through the process the daemon reports here: it
    // holds no handle to one it never started, and the health probe is where it already visits every
    // daemon each interval.
    [Fact]
    public async Task MapHealth_ReportsTheProcessTheServiceIsRunningAs()
    {
        await using var app = BuildApp();
        app.MapHealth(ServiceName);
        await app.StartAsync();

        var body = await app.GetTestClient().GetFromJsonAsync<JsonElement>("/health");

        body.GetProperty("processId").GetInt32().Should().Be(Environment.ProcessId);
    }

    [Fact]
    public async Task MapHealthAndStats_ReportsTheHandlerIdentityAndBrokerAddress()
    {
        await using var app = BuildApp();
        app.MapHealthAndStats(ServiceName, MyceliumUrl);
        await app.StartAsync();

        var expectedHandlerId = app.Services.GetRequiredService<EndpointServiceMyceliumClient>().HandlerId;

        var body = await app.GetTestClient().GetFromJsonAsync<JsonElement>("/stats");

        body.GetProperty("service").GetString().Should().Be(ServiceName);
        body.GetProperty("handlerId").GetString().Should().Be(expectedHandlerId.ToString());
        body.GetProperty("myceliumUrl").GetString().Should().Be(MyceliumUrl);
        body.GetProperty("version").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task MapShutdown_AnswersBeforeStoppingSoTheCallerSeesTheAcknowledgement()
    {
        await using var app = BuildApp();
        app.MapShutdown(ServiceName);
        await app.StartAsync();

        var response = await app.GetTestClient().PostAsync("/shutdown", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Contain(ServiceName);
    }

    [Fact]
    public async Task MapShutdown_StopsTheService()
    {
        await using var app = BuildApp();
        app.MapShutdown(ServiceName);
        await app.StartAsync();

        var stopping = new TaskCompletionSource();
        app.Lifetime.ApplicationStopping.Register(stopping.SetResult);

        await app.GetTestClient().PostAsync("/shutdown", content: null);

        await Settle.ForAsync(stopping.Task, "the shutdown endpoint stops the host");
    }

    [Fact]
    public async Task AddMyceliumRegistration_AnnouncesTheServiceOnceItIsUp()
    {
        var registered = new TaskCompletionSource<HttpRequestMessage>();
        await using var app = BuildApp(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/mycelium/register")
                registered.TrySetResult(request);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }, withMyceliumRegistration: true);

        await app.StartAsync();

        await Settle.ForAsync(registered.Task, "startup announces the service to the broker");
        (await registered.Task).Method.Should().Be(HttpMethod.Post);
    }

    [Fact]
    public async Task AddMyceliumRegistration_AnnouncesThePrefixTheHostWritesItsLogUnder()
    {
        const string prefix = "service-host-registration-test-";
        foreach (var stale in LogFilesNamed(prefix)) stale.Delete();
        var registered = new TaskCompletionSource<JsonElement>();
        try
        {
            ServiceHost.ConfigureLogging("ServiceHostRegistrationTest", $"{prefix}.log", logDirectory: null);
            await using var app = BuildApp(request =>
            {
                if (request.RequestUri!.AbsolutePath == "/api/mycelium/register")
                    registered.TrySetResult(JsonDocument.Parse(request.Content!.ReadAsStringAsync().Result).RootElement.Clone());
                return new HttpResponseMessage(HttpStatusCode.OK);
            }, withMyceliumRegistration: true);

            await app.StartAsync();

            await Settle.ForAsync(registered.Task, "startup announces the service to the broker");
            (await registered.Task).GetProperty("logFilePrefix").GetString().Should().Be(prefix);
            (await registered.Task).TryGetProperty("logDirectory", out _).Should().BeFalse(
                "a service writing to the default folder leaves the broker to find it beside the executable");
        }
        finally
        {
            Serilog.Log.CloseAndFlush();
            foreach (var file in LogFilesNamed(prefix)) file.Delete();
        }
    }

    [Fact]
    public async Task AddMyceliumRegistration_AnnouncesTheFolderTheServiceWasToldToWriteItsLogIn()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"service-host-log-folder-{Guid.NewGuid():N}"));
        var registered = new TaskCompletionSource<JsonElement>();
        try
        {
            ServiceHost.ConfigureLogging("ServiceHostLogFolderTest", "service-host-log-folder-.log", Path.Combine(folder.FullName, "nested", ".."));
            await using var app = BuildApp(request =>
            {
                if (request.RequestUri!.AbsolutePath == "/api/mycelium/register")
                    registered.TrySetResult(JsonDocument.Parse(request.Content!.ReadAsStringAsync().Result).RootElement.Clone());
                return new HttpResponseMessage(HttpStatusCode.OK);
            }, withMyceliumRegistration: true);

            await app.StartAsync();

            await Settle.ForAsync(registered.Task, "startup announces the service to the broker");
            (await registered.Task).GetProperty("logDirectory").GetString().Should().Be(folder.FullName,
                "the broker compares the folder as a full path");
        }
        finally
        {
            Serilog.Log.CloseAndFlush();
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void ConfigureLogging_WithTheFileSinkOff_AnnouncesNoFolder()
    {
        ServiceHost.ConfigureLogging("ServiceHostNoFileFolderTest", "no-file-.log", logDirectory: "/var/log/villageos", writeToFile: false);

        ServiceHost.LogDirectory.Should().BeNull("there is no file for the broker to find");
    }

    // Shutdown does not ask: the broker's liveness monitor removes a registration after repeated failed
    // health checks, unless the broker supervises the service.
    [Fact]
    public async Task AddMyceliumRegistration_DoesNotAskTheBrokerToWithdrawOnShutdown()
    {
        var deleted = new TaskCompletionSource<HttpRequestMessage>();
        await using var app = BuildApp(request =>
        {
            if (request.Method == HttpMethod.Delete)
                deleted.TrySetResult(request);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }, withMyceliumRegistration: true);

        await app.StartAsync();
        await app.StopAsync();

        deleted.Task.IsCompleted.Should().BeFalse("a service cannot deregister itself, so shutdown must not try");
    }

    [Fact]
    public async Task Bug8746_AddMyceliumRegistration_WhenTheStartingBrokerAnswers503_AsksAgainUntilItIsTaken()
    {
        var time = new FakeTimeProvider();
        var askedAt = new ConcurrentQueue<DateTimeOffset>();
        await using var app = BuildApp(request =>
        {
            if (request.RequestUri!.AbsolutePath != "/api/mycelium/register")
                return new HttpResponseMessage(HttpStatusCode.OK);
            askedAt.Enqueue(time.GetUtcNow());
            return askedAt.Count < 3 ? StillStarting() : new HttpResponseMessage(HttpStatusCode.OK);
        }, withMyceliumRegistration: true, time: time);

        await app.StartAsync();

        await Settle.UntilAsync(() =>
        {
            time.Advance(TimeSpan.FromSeconds(1));
            return askedAt.Count == 3;
        }, "the service asks again each time the broker's Retry-After runs out, until the broker takes it");
        var asks = askedAt.ToArray();
        asks.Zip(asks.Skip(1), (earlier, later) => later - earlier).Should().AllSatisfy(
            gap => gap.Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task AddMyceliumRegistration_StopsAskingWhenTheServiceStops()
    {
        var time = new PauseWatchingClock();
        var asks = 0;
        await using var app = BuildApp(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/mycelium/register")
                Interlocked.Increment(ref asks);
            return StillStarting();
        }, withMyceliumRegistration: true, time: time);
        await app.StartAsync();
        await Settle.ForAsync(time.PauseBegun, "the service pauses after the broker's 503");

        await app.StopAsync();
        time.Advance(TimeSpan.FromSeconds(5));

        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200));
        Volatile.Read(ref asks).Should().Be(1);
    }

    private sealed record RegistrationTraffic(Func<int> Registrations, Func<int> Checks);

    private static async Task<(WebApplication App, RegistrationTraffic Traffic)> StartedRegisteringAsync(
        PausesRecordingClock time, Func<int, HttpStatusCode?> checkAnswer, params string[] registrationArguments)
    {
        var registrations = 0;
        var checks = 0;
        var app = BuildApp(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/mycelium/register")
                Interlocked.Increment(ref registrations);
            if (request.Method == HttpMethod.Get && path.StartsWith("/api/mycelium/services/"))
                return checkAnswer(Interlocked.Increment(ref checks)) is { } status
                    ? new HttpResponseMessage(status)
                    : throw new HttpRequestException("connection refused");
            return new HttpResponseMessage(HttpStatusCode.OK);
        }, withMyceliumRegistration: true, time: time, registrationArguments: registrationArguments);
        await app.StartAsync();
        await Settle.UntilAsync(() => registrations == 1 && time.Pauses.Count == 1,
            "the service registers, then waits for its first check");
        return (app, new RegistrationTraffic(() => registrations, () => checks));
    }

    [Fact]
    public async Task Bug8767_AHostWhoseRegistrationTheBrokerNoLongerHolds_RegistersAgainAtItsNextCheck()
    {
        var time = new PausesRecordingClock();
        var (app, traffic) = await StartedRegisteringAsync(time, check => check == 1 ? HttpStatusCode.NotFound : HttpStatusCode.OK);
        await using var running = app;

        time.Advance(ServiceLaunchSettings.DefaultRegistrationCheck);

        await Settle.UntilAsync(() => traffic.Registrations() == 2,
            "a 404 for its own registration means the broker lost it, so the service registers again");
    }

    [Fact]
    public async Task Bug8767_AHostWhoseRegistrationTheBrokerStillHolds_DoesNotRegisterAgain()
    {
        var time = new PausesRecordingClock();
        var (app, traffic) = await StartedRegisteringAsync(time, _ => HttpStatusCode.OK);
        await using var running = app;

        time.Advance(ServiceLaunchSettings.DefaultRegistrationCheck);

        await Settle.UntilAsync(() => traffic.Checks() == 1 && time.Pauses.Count == 2,
            "the service checks, then waits for its next check");
        traffic.Registrations().Should().Be(1, "the broker still holds the registration");
    }

    [Fact]
    public async Task Bug8767_ACheckTheBrokerDoesNotAnswer_RegistersNothingAndChecksAgain()
    {
        var time = new PausesRecordingClock();
        var (app, traffic) = await StartedRegisteringAsync(time, check => check switch
        {
            1 => null,
            2 => HttpStatusCode.ServiceUnavailable,
            _ => HttpStatusCode.OK,
        });
        await using var running = app;

        foreach (var check in new[] { 1, 2, 3 })
        {
            time.Advance(ServiceLaunchSettings.DefaultRegistrationCheck);
            await Settle.UntilAsync(() => traffic.Checks() == check && time.Pauses.Count == check + 1,
                "the service checks, then waits for its next check");
        }

        traffic.Registrations().Should().Be(1,
            "a check with no answer, or an answer neither 200 nor 404, says nothing about the registration");
    }

    [Fact]
    public async Task Bug8767_TheCheckRunsAtTheFrequencySetAndNotBefore()
    {
        var time = new PausesRecordingClock();
        var (app, traffic) = await StartedRegisteringAsync(time, _ => HttpStatusCode.OK, "--registrationCheckSeconds=10");
        await using var running = app;

        time.Pauses.Single().Should().Be(TimeSpan.FromSeconds(10));
        time.Advance(TimeSpan.FromSeconds(9));
        traffic.Checks().Should().Be(0, "nine seconds is before the check is due");

        time.Advance(TimeSpan.FromSeconds(1));
        await Settle.UntilAsync(() => traffic.Checks() == 1, "the check runs once ten seconds have passed");
    }

    [Fact]
    public async Task Bug8767_WithNoFrequencySet_TheCheckRunsEverySixtySeconds()
    {
        var time = new PausesRecordingClock();
        var (app, _) = await StartedRegisteringAsync(time, _ => HttpStatusCode.OK);
        await using var running = app;

        time.Pauses.Single().Should().Be(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task Bug8767_AnUnusableFrequency_IsReadAsSixtySecondsAndNamedInAWarning()
    {
        var sink = new CollectingSink();
        var before = Log.Logger;
        Log.Logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        try
        {
            var time = new PausesRecordingClock();
            var (app, _) = await StartedRegisteringAsync(time, _ => HttpStatusCode.OK, "--registrationCheckSeconds=ten");
            await using var running = app;

            time.Pauses.Single().Should().Be(TimeSpan.FromSeconds(60));
            sink.MessagesWritten().Should().Contain(message => message.Contains("registrationCheckSeconds") && message.Contains("ten"));
        }
        finally
        {
            Log.Logger = before;
        }
    }

    private sealed class PausesRecordingClock : FakeTimeProvider
    {
        private readonly ConcurrentQueue<TimeSpan> _pauses = new();

        public IReadOnlyCollection<TimeSpan> Pauses => _pauses;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _pauses.Enqueue(dueTime);
            return base.CreateTimer(callback, state, dueTime, period);
        }
    }

    private sealed class PauseWatchingClock : FakeTimeProvider
    {
        private readonly TaskCompletionSource _pauseBegun = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task PauseBegun => _pauseBegun.Task;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            _pauseBegun.TrySetResult();
            return timer;
        }
    }

    private static HttpResponseMessage StillStarting()
    {
        var refused = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        refused.Headers.Add("Retry-After", "5");
        return refused;
    }

    // A broker that is slow, absent or refusing must not stop the service coming up.
    [Fact]
    public async Task AddMyceliumRegistration_WhenTheBrokerFails_TheServiceStillServes()
    {
        await using var app = BuildApp(
            _ => throw new HttpRequestException("mycelium is unreachable"),
            withMyceliumRegistration: true);
        app.MapHealthAndStats(ServiceName, MyceliumUrl);

        await app.StartAsync();

        var response = await app.GetTestClient().GetAsync("/health");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // Mirrors the path ConfigureLogging builds — a shared folder four levels above the binary.
    private static DirectoryInfo LogDirectory() => new(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "logs"));

    private static FileInfo[] LogFilesNamed(string prefix)
    {
        var directory = LogDirectory();
        return directory.Exists ? directory.GetFiles($"{prefix}*.log") : [];
    }

    [Fact]
    public void ConfigureLogging_WithoutTheFileSink_WritesNoLogFile()
    {
        const string prefix = "service-host-no-file-test-";
        var before = LogFilesNamed(prefix).Length;

        ServiceHost.ConfigureLogging("ServiceHostTest", $"{prefix}.log", logDirectory: null, writeToFile: false);
        Serilog.Log.Information("a message that must not reach a file");
        Serilog.Log.CloseAndFlush();

        LogFilesNamed(prefix).Should().HaveCount(before);
    }

    [Fact]
    public void ConfigureLogging_WithTheFileSink_WritesTheMessageAndNamesTheService()
    {
        const string prefix = "service-host-file-test-";
        foreach (var stale in LogFilesNamed(prefix)) stale.Delete();

        try
        {
            ServiceHost.ConfigureLogging("ServiceHostFileTest", $"{prefix}.log", logDirectory: null);
            ServiceHost.LogFilePrefix.Should().Be(prefix, "the broker is told what the file is written under");
            Serilog.Log.Information("a message that must reach the file");
            Serilog.Log.CloseAndFlush();

            var written = LogFilesNamed(prefix);
            written.Should().ContainSingle();
            File.ReadAllText(written[0].FullName).Should().Contain("a message that must reach the file");
        }
        finally
        {
            foreach (var file in LogFilesNamed(prefix)) file.Delete();
        }
    }

    [Fact]
    public void ConfigureLogging_WithAFolder_WritesTheFileThere()
    {
        var folder = Directory.CreateTempSubdirectory("service-host-folder-test-");
        try
        {
            ServiceHost.ConfigureLogging("ServiceHostFolderTest", "folder-test-.log", folder.FullName);
            Serilog.Log.Information("a message that must reach the chosen folder");
            Serilog.Log.CloseAndFlush();

            var written = folder.GetFiles("folder-test-*.log");
            written.Should().ContainSingle();
            File.ReadAllText(written[0].FullName).Should().Contain("a message that must reach the chosen folder");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // An HTTP client writing information lines for every call would let a service retrying a refused
    // call every few seconds fill its log and the broker's.
    [Fact]
    public async Task LevelsAndEnrichment_KeepsTheHttpClientsInformationLinesOutOfTheLog()
    {
        var sink = new CollectingSink();
        using var logger = ServiceHost.LevelsAndEnrichment(ServiceName).WriteTo.Sink(sink).CreateLogger();
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddSerilog(logger));
        services.AddHttpClient(Options.DefaultName).ConfigurePrimaryHttpMessageHandler(
            () => new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)));
        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<IHttpClientFactory>().CreateClient().GetAsync($"{MyceliumUrl}/api/time");
        provider.GetRequiredService<ILogger<ServiceHostTests>>().LogInformation("a line of the service's own");

        sink.SourcesWritten().Should().NotContain(source => source.StartsWith("System.Net.Http.HttpClient"),
            "a routine call is not worth a line; a failing one is logged by the service that made it");
        sink.MessagesWritten().Should().Contain("a line of the service's own");
    }

    private sealed class CollectingSink : ILogEventSink
    {
        private readonly ConcurrentQueue<LogEvent> _events = new();

        public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);

        public IEnumerable<string> SourcesWritten() => _events
            .Select(logEvent => logEvent.Properties.TryGetValue(Constants.SourceContextPropertyName, out var source)
                ? ((ScalarValue)source).Value?.ToString() ?? ""
                : "");

        public IEnumerable<string> MessagesWritten() => _events.Select(logEvent => logEvent.RenderMessage());
    }

    [Fact]
    public void ConfigureLogging_WithTheFileSinkOff_LeavesNoLogFilePrefix()
    {
        ServiceHost.ConfigureLogging("ServiceHostNoFileTest", "no-file-.log", logDirectory: null, writeToFile: false);

        ServiceHost.LogFilePrefix.Should().BeNull("there is no file for the broker to find");
    }

    [Theory]
    [InlineData("metabolism-outgoing-.log", "metabolism-outgoing-")]
    [InlineData("intake-.log", "intake-")]
    public void LogFilePrefixOf_IsTheFileNameWithoutItsExtension(string logFileName, string prefix) =>
        ServiceHost.LogFilePrefixOf(logFileName).Should().Be(prefix);

    [Fact]
    public void FailedToStart_ReturnsExitCode1AndWritesTheReasonToStandardError()
    {
        var standardError = Console.Error;
        var written = new StringWriter();
        Console.SetError(written);
        try
        {
            ServiceHost.FailedToStart(ServiceName, new IOException("address already in use"))
                .Should().Be(1);
        }
        finally
        {
            Console.SetError(standardError);
        }

        written.ToString().Should().Contain($"{ServiceName} could not start: address already in use");
    }

    [Fact]
    public void FailedToStart_LetsTheTestHostsStopThrough()
    {
        var stop = new HostAbortedException();

        var failedToStart = () => ServiceHost.FailedToStart(ServiceName, stop);

        failedToStart.Should().Throw<HostAbortedException>().Which.Should().BeSameAs(stop);
    }
}
