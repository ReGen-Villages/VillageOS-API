using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Tributary.Services;
using vos.Tests.Shared;
using Xunit;
using static vos.Service.Tributary.Tests.MyceliumStub;

namespace vos.Service.Tributary.Tests;

public sealed class CallThatRunsOnHandleTests : IDisposable
{
    private static readonly TimeSpan OneVisit = TimeSpan.FromSeconds(20);
    private const string YearOfReadings = """{"year":2025}""";

    private const string YearEndpoint = """
    {
      "Endpoint.url":        {"Value":"https://archive.test/v1/year?of={year}"},
      "Endpoint.httpMethod": {"Value":"GET"},
      "Endpoint.timeout":    {"Value":60},
      "Endpoint.cacheTtl":   {"Value":"2592000"}
    }
    """;

    private static readonly Kind DiskCache = new(EndpointKindRoles.Caching, "DiskCache", "cacheTtl");

    private readonly string _cacheFolder = Directory.CreateTempSubdirectory("tributary-runs-on-").FullName;

    public void Dispose() => Directory.Delete(_cacheFolder, recursive: true);

    [Fact]
    public async Task A_step_whose_source_takes_longer_than_a_visit_is_told_to_come_back_and_finds_the_answer()
    {
        await using var archive = await SlowArchive.StartAsync(_cacheFolder);

        var first = await archive.VisitUntilToldToComeBackAsync();
        archive.Answer(() => Json(YearOfReadings));
        await archive.AnswerIsOnDiskAsync();
        var second = await archive.StepAsync();

        first.GetProperty("result").GetString().Should().Be(NodeResponse.Failed);
        var retry = first.GetProperty("retry");
        retry.GetProperty("afterSeconds").GetDouble().Should().Be(15);
        retry.GetProperty("nothingSent").GetBoolean().Should().BeTrue("coming back for a call under way uses none of the step's attempts");
        second.GetProperty("result").GetString().Should().Be(NodeResponse.Succeeded);
        archive.Asked.Should().Be(1);
    }

    [Fact]
    public async Task A_direct_request_is_answered_503_with_the_wait()
    {
        await using var archive = await SlowArchive.StartAsync(_cacheFolder);

        var asked = archive.RequestAsync();
        await archive.IsAskedAsync(times: 1);
        archive.Clock.Advance(OneVisit);
        await Settle.ForAsync(asked, "Tributary answers after one visit");

        var response = await asked;
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Headers.RetryAfter!.Delta.Should().Be(TimeSpan.FromSeconds(15));
        (await response.Content.ReadAsStringAsync()).Should().Contain("EP").And.Contain("goes on");
    }

    [Fact]
    public async Task A_step_that_comes_back_too_early_joins_the_call_under_way()
    {
        await using var archive = await SlowArchive.StartAsync(_cacheFolder);
        await archive.VisitUntilToldToComeBackAsync();

        var second = archive.StepAsync();
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(100));
        second.IsCompleted.Should().BeFalse("the source has still not answered");
        archive.Answer(() => Json(YearOfReadings));
        await Settle.ForAsync(second, "the call under way is answered");

        (await second).GetProperty("result").GetString().Should().Be(NodeResponse.Succeeded);
        archive.Asked.Should().Be(1);
    }

    [Fact]
    public async Task A_call_that_fails_between_visits_is_reported_once_and_then_asked_again()
    {
        await using var archive = await SlowArchive.StartAsync(_cacheFolder);
        await archive.VisitUntilToldToComeBackAsync();
        archive.Answer(() => throw new HttpRequestException("The archive closed the connection."));

        var second = await archive.StepAsync();
        archive.Answer(() => Json(YearOfReadings));
        var third = await archive.StepAsync();

        second.GetProperty("error").GetString().Should().Contain("The archive closed the connection.");
        second.GetProperty("retry").TryGetProperty("nothingSent", out _).Should().BeFalse("a call that failed uses one attempt");
        third.GetProperty("result").GetString().Should().Be(NodeResponse.Succeeded);
        archive.Asked.Should().Be(2);
    }

    [Fact]
    public async Task An_answer_too_large_for_the_disk_waits_for_the_step_that_comes_back()
    {
        await using var archive = await SlowArchive.StartAsync(_cacheFolder, cacheLimitInBytes: "20");
        await archive.VisitUntilToldToComeBackAsync();
        archive.Answer(() => Json(YearOfReadings));

        var second = await archive.StepAsync();

        second.GetProperty("result").GetString().Should().Be(NodeResponse.Succeeded);
        archive.Asked.Should().Be(1);
    }

    [Fact]
    public async Task The_budgets_place_stays_taken_until_the_call_has_ended()
    {
        await using var archive = await SlowArchive.StartAsync(_cacheFolder, budgets: [new Budget(Guid.NewGuid(), "ArchiveBudget", "1", "1")]);
        await archive.VisitUntilToldToComeBackAsync();

        var another = archive.StepAsync(year: "2024");
        for (var second = 0; second < 5; second++)
        {
            await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(50));
            archive.Clock.Advance(TimeSpan.FromSeconds(1));
        }
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(100));
        archive.Asked.Should().Be(1, "the budget allows one call at a time and the first has not ended");

        archive.Answer(() => Json(YearOfReadings));
        await archive.AnswerIsOnDiskAsync();
        await Settle.UntilAsync(() =>
        {
            archive.Clock.Advance(TimeSpan.FromMilliseconds(100));
            return another.IsCompleted;
        }, "the second year is asked for once the first has ended");
        archive.Asked.Should().Be(2);
    }

    [Fact]
    public async Task A_registration_that_keeps_nothing_on_disk_is_cut_off_at_the_deadline_as_before()
    {
        await using var archive = await SlowArchive.StartAsync(_cacheFolder, kinds: []);

        var asked = archive.RequestAsync();
        await archive.IsAskedAsync(times: 1);
        archive.Clock.Advance(OneVisit);
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(100));
        asked.IsCompleted.Should().BeFalse("only a kept answer can be come back for");
        archive.Clock.Advance(TimeSpan.FromSeconds(8));
        await Settle.ForAsync(asked, "Tributary answers at its deadline");

        (await asked).StatusCode.Should().Be(HttpStatusCode.GatewayTimeout);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task Only_a_call_that_cannot_run_on_is_warned_about_for_outlasting_the_platforms_limit(bool keepsItsAnswers, int warnings)
    {
        await using var archive = await SlowArchive.StartAsync(_cacheFolder, kinds: keepsItsAnswers ? [DiskCache] : []);
        archive.Answer(() => Json(YearOfReadings));

        await archive.RequestAsync();

        archive.LimitLog.Lines.Should().HaveCount(warnings);
    }

    private sealed class SlowArchive : IAsyncDisposable
    {
        private readonly TributaryWebApplicationFactory _factory;
        private readonly IAsyncDisposable _host;
        private readonly HttpClient _client;
        private readonly string _cacheFolder;
        private TaskCompletionSource<Func<HttpResponseMessage>> _answer = NewAnswer();
        private int _asked;

        public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
        public CapturingLogger<PassedOnRequestLimitWarnings> LimitLog { get; } = new();
        public int Asked => Volatile.Read(ref _asked);

        private SlowArchive(TributaryWebApplicationFactory factory, string cacheFolder, Kind[] kinds, Budget[] budgets, string? cacheLimitInBytes)
        {
            _factory = factory;
            _cacheFolder = cacheFolder;
            var endpointId = Guid.NewGuid();
            var handler = MockHttpMessageHandler.ObservingCancellation(async (request, cancellationToken) =>
            {
                if (request.RequestUri!.Host == "archive.test")
                {
                    Interlocked.Increment(ref _asked);
                    return (await _answer.Task.WaitAsync(cancellationToken))();
                }
                return RouteFindThing(request, endpointId, "EP")
                    ?? RouteEffectiveProperties(request, endpointId, YearEndpoint)
                    ?? RouteKindsAndBudgets(request, endpointId, budgets, kinds)
                    ?? new HttpResponseMessage(HttpStatusCode.NotFound);
            });
            var host = factory.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("PassedOnRequestLimitSeconds", "30");
                if (cacheLimitInBytes is not null) builder.UseSetting(DiskResponseCache.LimitSetting, cacheLimitInBytes);
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IHttpClientFactory>();
                    services.AddSingleton<IHttpClientFactory>(new PerCallHttpClientFactory(handler));
                    services.AddSingleton<TimeProvider>(Clock);
                    services.AddSingleton<ILogger<PassedOnRequestLimitWarnings>>(LimitLog);
                });
            });
            _host = host;
            _client = host.CreateClient();
        }

        public static async Task<SlowArchive> StartAsync(
            string cacheFolder, Kind[]? kinds = null, Budget[]? budgets = null, string? cacheLimitInBytes = null)
        {
            var factory = new TributaryWebApplicationFactory { CacheDirectory = cacheFolder };
            await factory.InitializeAsync();
            return new SlowArchive(factory, cacheFolder, kinds ?? [DiskCache], budgets ?? [], cacheLimitInBytes);
        }

        public void Answer(Func<HttpResponseMessage> with)
        {
            if (_answer.Task.IsCompleted) _answer = NewAnswer();
            _answer.SetResult(with);
        }

        public Task<HttpResponseMessage> RequestAsync() => _client.PostAsJsonAsync("/handle", CallFor("2025"));

        public async Task<JsonElement> StepAsync(string year = "2025")
        {
            var response = await _client.PostAsJsonAsync("/handle",
                new { runId = Guid.NewGuid(), nodeId = Guid.NewGuid(), @params = new { }, inputs = new { call = CallFor(year) } });
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        public async Task<JsonElement> VisitUntilToldToComeBackAsync()
        {
            var visit = StepAsync();
            await IsAskedAsync(times: 1);
            Clock.Advance(OneVisit);
            await Settle.ForAsync(visit, "Tributary answers after one visit");
            return await visit;
        }

        public Task IsAskedAsync(int times) => Settle.UntilAsync(() => Asked == times, "the archive is asked");

        public Task AnswerIsOnDiskAsync() => Settle.UntilAsync(
            () => Directory.EnumerateFiles(_cacheFolder, "*.json", SearchOption.AllDirectories).Any(file => !file.Contains("request-budgets")),
            "the answer is written to the disk");

        private static object CallFor(string year) =>
            new { endpointName = "EP", addressParameters = new Dictionary<string, string> { ["year"] = year } };

        private static TaskCompletionSource<Func<HttpResponseMessage>> NewAnswer() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask DisposeAsync()
        {
            _client.Dispose();
            await _host.DisposeAsync();
            await _factory.DisposeAsync();
        }
    }
}
