using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using vos.Service.Shared;
using Xunit;
using static vos.Service.Tributary.Tests.MyceliumStub;

namespace vos.Service.Tributary.Tests;

public sealed class RequestBudgetHandleTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private const string ElevationEndpoint = """
    {
      "Endpoint.url":        {"Value":"https://elevation.test/v1/srtm30m?locations=1,2"},
      "Endpoint.httpMethod": {"Value":"GET"}
    }
    """;

    private const string ElevationEndpointTimingOutAfterThirtySeconds = """
    {
      "Endpoint.url":        {"Value":"https://elevation.test/v1/srtm30m?locations=1,2"},
      "Endpoint.httpMethod": {"Value":"GET"},
      "Endpoint.timeout":    {"Value":30}
    }
    """;

    private const string EndpointNamingTheWordsOfAProviderThatIsAway = """
    {
      "Endpoint.url":                   {"Value":"https://elevation.test/v1/srtm30m?locations=1,2"},
      "Endpoint.httpMethod":            {"Value":"GET"},
      "Endpoint.unavailableAnswer":     {"Value":"Service Unavailable"},
      "Endpoint.unavailableRetryAfter": {"Value":1}
    }
    """;

    private const string CachedElevationEndpoint = """
    {
      "Endpoint.url":        {"Value":"https://elevation.test/v1/srtm30m?locations=1,2"},
      "Endpoint.httpMethod": {"Value":"GET"},
      "Endpoint.cacheTtl":   {"Value":"300"}
    }
    """;

    private const string PagedEndpoint = """
    {
      "Endpoint.url":           {"Value":"https://elevation.test/query"},
      "Endpoint.httpMethod":    {"Value":"GET"},
      "Esri.pagingKind":        {"Value":"offset"},
      "Esri.offsetParameter":   {"Value":"resultOffset"},
      "Esri.pageSizeParameter": {"Value":"resultRecordCount"},
      "Esri.pageSize":          {"Value":"2"},
      "Esri.hasMorePath":       {"Value":"exceededTransferLimit"},
      "Esri.itemsPath":         {"Value":"features"}
    }
    """;

    private readonly string _cacheFolder = Directory.CreateTempSubdirectory("tributary-budget-handle-").FullName;

    public void Dispose() => Directory.Delete(_cacheFolder, recursive: true);

    // The deadline's own timer is longer than any wait passed here, so it keeps running.
    private sealed class ClockThatPassesShortWaits(TimeSpan longestWaitPassed) : FakeTimeProvider(RequestBudgetHandleTests.Start)
    {
        public static readonly TimeSpan UnderADeadline = TimeSpan.FromSeconds(25);
        public static readonly TimeSpan WithNoDeadline = TimeSpan.FromMinutes(2);
        private readonly List<TimeSpan> _waits = [];

        public IReadOnlyList<TimeSpan> Waits { get { lock (_waits) return [.. _waits]; } }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            if (dueTime > TimeSpan.Zero && dueTime <= longestWaitPassed)
            {
                lock (_waits) _waits.Add(dueTime);
                _ = Task.Run(() => Advance(dueTime));
            }
            return timer;
        }
    }

    private sealed record Answer(HttpStatusCode Status, string? RetryAfter, string Body);

    private sealed record Handled(IReadOnlyList<Answer> Answers, int Asked, IReadOnlyList<TimeSpan> Waits);

    private async Task<Handled> HandleAsync(
        int calls, Budget[] budgets, string endpoint = ElevationEndpoint, string? limitSeconds = "30",
        Kind[]? kinds = null, Func<HttpRequestMessage, HttpResponseMessage>? provider = null, int answerTakesSeconds = 0, bool asAStep = false)
    {
        var endpointId = Guid.NewGuid();
        var asked = 0;
        var clock = new ClockThatPassesShortWaits(
            limitSeconds is null ? ClockThatPassesShortWaits.WithNoDeadline : ClockThatPassesShortWaits.UnderADeadline);
        await using var factory = new TributaryWebApplicationFactory { CacheDirectory = _cacheFolder };
        await factory.InitializeAsync();
        factory.HandlerCallback = request =>
        {
            if (request.RequestUri!.Host == "elevation.test")
            {
                Interlocked.Increment(ref asked);
                clock.Advance(TimeSpan.FromSeconds(answerTakesSeconds));
                return provider?.Invoke(request) ?? Json("""{"results":[{"elevation":84.2}]}""");
            }
            return RouteFindThing(request, endpointId, "EP")
                ?? RouteEffectiveProperties(request, endpointId, endpoint)
                ?? (kinds is null
                    ? RouteKindsFromProperties(request, endpointId, endpoint, budgets: budgets)
                    : RouteKindsAndBudgets(request, endpointId, budgets, kinds))
                ?? new HttpResponseMessage(HttpStatusCode.NotFound);
        };
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            if (limitSeconds is not null) builder.UseSetting("PassedOnRequestLimitSeconds", limitSeconds);
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(clock));
        });
        using var client = host.CreateClient();

        var call = new { endpointName = "EP" };
        object request = asAStep
            ? new { runId = Guid.NewGuid(), nodeId = Guid.NewGuid(), @params = new { }, inputs = new { call } }
            : call;
        var answers = new List<Answer>();
        while (answers.Count < calls)
        {
            var response = await client.PostAsJsonAsync("/handle", request);
            answers.Add(new Answer(response.StatusCode, response.Headers.RetryAfter?.ToString(), await response.Content.ReadAsStringAsync()));
        }
        return new Handled(answers, asked, clock.Waits);
    }

    private static Budget OneIn(string seconds) => new(Guid.NewGuid(), "OpenTopoDataBudget", "1", seconds);

    [Fact]
    public async Task A_second_call_inside_the_budgets_window_waits_for_its_slot_inside_the_time_left()
    {
        var handled = await HandleAsync(calls: 2, [OneIn("1")]);

        handled.Answers.Select(answer => answer.Status).Should().Equal(HttpStatusCode.OK, HttpStatusCode.OK);
        handled.Asked.Should().Be(2);
        handled.Waits.Should().Equal(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task A_second_call_waits_the_whole_window_after_an_answer_that_took_longer_than_the_window()
    {
        var handled = await HandleAsync(calls: 2, [OneIn("1")], answerTakesSeconds: 3);

        handled.Answers.Select(answer => answer.Status).Should().Equal(HttpStatusCode.OK, HttpStatusCode.OK);
        handled.Waits.Should().Equal(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task A_second_call_waits_the_whole_window_after_one_the_provider_never_answered()
    {
        var handled = await HandleAsync(calls: 2, [OneIn("1")], answerTakesSeconds: 3,
            provider: _ => throw new HttpRequestException("The connection was closed."));

        handled.Asked.Should().Be(2);
        handled.Waits.Should().Equal(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task A_call_whose_slot_falls_past_the_time_left_is_answered_429_with_the_wait_and_asks_nothing()
    {
        var handled = await HandleAsync(calls: 2, [OneIn("86400")]);

        handled.Answers[1].Status.Should().Be(HttpStatusCode.TooManyRequests);
        handled.Answers[1].RetryAfter.Should().Be("86400");
        handled.Answers[1].Body.Should().Contain("OpenTopoDataBudget");
        handled.Asked.Should().Be(1);
    }

    [Fact]
    public async Task With_no_deadline_a_call_waits_up_to_two_minutes_whatever_the_endpoints_timeout()
    {
        var handled = await HandleAsync(calls: 2, [OneIn("120")], limitSeconds: null);

        handled.Answers.Select(answer => answer.Status).Should().Equal(HttpStatusCode.OK, HttpStatusCode.OK);
        handled.Waits.Should().Equal(TimeSpan.FromMinutes(2));
    }

    [Fact]
    public async Task With_no_deadline_a_call_whose_turn_comes_after_two_minutes_is_answered_429()
    {
        var handled = await HandleAsync(calls: 2, [OneIn("121")], limitSeconds: null);

        handled.Answers[1].Status.Should().Be(HttpStatusCode.TooManyRequests);
        handled.Answers[1].RetryAfter.Should().Be("121");
        handled.Asked.Should().Be(1);
    }

    [Theory]
    [InlineData("18", HttpStatusCode.OK)]
    [InlineData("19", HttpStatusCode.TooManyRequests)]
    public async Task A_call_waits_for_its_turn_only_while_its_whole_timeout_still_fits_in_the_time_left(string windowSeconds, HttpStatusCode second)
    {
        var handled = await HandleAsync(calls: 2, [OneIn(windowSeconds)]);

        handled.Answers[1].Status.Should().Be(second, "28 seconds are left and the endpoint may take 10 of them");
    }

    [Fact]
    public async Task A_call_whose_timeout_is_longer_than_the_time_left_goes_at_once_or_not_at_all()
    {
        var handled = await HandleAsync(calls: 2, [OneIn("1")], ElevationEndpointTimingOutAfterThirtySeconds);

        handled.Answers.Select(answer => answer.Status).Should().Equal(HttpStatusCode.OK, HttpStatusCode.TooManyRequests);
        handled.Waits.Should().BeEmpty();
    }

    private static bool SaysNothingWasSent(Answer answer) =>
        JsonDocument.Parse(answer.Body).RootElement.GetProperty("retry").TryGetProperty("nothingSent", out var nothingSent) && nothingSent.GetBoolean();

    [Fact]
    public async Task A_step_refused_its_turn_says_that_nothing_was_sent()
    {
        var handled = await HandleAsync(calls: 2, [OneIn("86400")], asAStep: true);

        handled.Asked.Should().Be(1);
        SaysNothingWasSent(handled.Answers[1]).Should().BeTrue();
    }

    [Fact]
    public async Task A_step_the_provider_itself_refuses_does_not_say_that_nothing_was_sent()
    {
        var handled = await HandleAsync(calls: 1, [OneIn("86400")], asAStep: true,
            provider: _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));

        SaysNothingWasSent(handled.Answers[0]).Should().BeFalse();
    }

    [Fact]
    public async Task A_paged_step_refused_after_its_first_page_does_not_say_that_nothing_was_sent()
    {
        var handled = await HandleAsync(calls: 1, [OneIn("86400")], PagedEndpoint, asAStep: true,
            provider: _ => Json("""{"features":[{"id":1},{"id":2}],"exceededTransferLimit":true}"""));

        handled.Asked.Should().Be(1);
        SaysNothingWasSent(handled.Answers[0]).Should().BeFalse();
    }

    [Fact]
    public async Task A_paged_step_refused_its_first_page_says_that_nothing_was_sent()
    {
        var handled = await HandleAsync(calls: 2, [OneIn("86400")], PagedEndpoint, asAStep: true,
            provider: _ => Json("""{"features":[],"exceededTransferLimit":false}"""));

        handled.Asked.Should().Be(1);
        SaysNothingWasSent(handled.Answers[1]).Should().BeTrue();
    }

    [Fact]
    public async Task A_step_refused_its_second_ask_to_a_provider_that_was_away_does_not_say_that_nothing_was_sent()
    {
        var handled = await HandleAsync(calls: 1, [OneIn("86400")], EndpointNamingTheWordsOfAProviderThatIsAway, asAStep: true,
            provider: _ => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("Service Unavailable") });

        handled.Asked.Should().Be(1);
        SaysNothingWasSent(handled.Answers[0]).Should().BeFalse();
    }

    [Fact]
    public async Task A_cached_answer_takes_no_slot()
    {
        var handled = await HandleAsync(calls: 2, [OneIn("86400")], CachedElevationEndpoint,
            kinds: [new Kind(EndpointKindRoles.Caching, "DiskCache", "cacheTtl")]);

        handled.Answers.Select(answer => answer.Status).Should().Equal(HttpStatusCode.OK, HttpStatusCode.OK);
        handled.Asked.Should().Be(1);
    }

    [Fact]
    public async Task Each_page_of_a_paged_walk_takes_a_slot()
    {
        var handled = await HandleAsync(calls: 1, [OneIn("86400")], PagedEndpoint,
            provider: request => request.RequestUri!.Query.Contains("resultOffset=2")
                ? Json("""{"features":[{"id":3}],"exceededTransferLimit":false}""")
                : Json("""{"features":[{"id":1},{"id":2}],"exceededTransferLimit":true}"""));

        handled.Answers[0].Status.Should().Be(HttpStatusCode.TooManyRequests);
        handled.Answers[0].RetryAfter.Should().Be("86400");
        handled.Asked.Should().Be(1);
    }

    [Fact]
    public async Task A_budget_that_cannot_be_read_refuses_the_call_with_502_and_asks_nothing()
    {
        var handled = await HandleAsync(calls: 1, [new Budget(Guid.NewGuid(), "OpenTopoDataBudget", "0", "1")]);

        handled.Answers[0].Status.Should().Be(HttpStatusCode.BadGateway);
        handled.Answers[0].Body.Should().Contain("OpenTopoDataBudget");
        handled.Asked.Should().Be(0);
    }
}
