using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared.Contracts.Validation;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Shared.Tests;

public class HistoryDepositTests
{
    private const string MyceliumUrl = "http://localhost:7243";
    private static readonly DateTime FirstHour = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private sealed class Broker(HttpStatusCode status, TimeSpan? retryAfter = null, string answerBody = "{\"error\":\"refused\"}")
    {
        public List<(string Path, string Body)> Asked { get; } = [];

        public HttpResponseMessage Answer(HttpRequestMessage request)
        {
            Asked.Add((request.RequestUri!.AbsolutePath, request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? ""));
            var answer = new HttpResponseMessage(status) { Content = new StringContent(answerBody, Encoding.UTF8, "application/json") };
            if (retryAfter is { } wait) answer.Headers.RetryAfter = new RetryConditionHeaderValue(wait);
            return answer;
        }
    }

    private static TestableMyceliumClient ClientOver(Broker broker) =>
        new(new PerCallHttpClientFactory(new MockHttpMessageHandler(broker.Answer)), NullLogger.Instance, MyceliumUrl,
            new LaunchToken("service-token"));

    private static IReadOnlyList<ObservationSample> Hourly(string property, int hours) =>
        [.. Enumerable.Range(0, hours).Select(hour => new ObservationSample(property, 1.5, FirstHour.AddHours(hour)))];

    [Fact]
    public async Task Every_service_deposits_readings_through_the_bulk_route_in_requests_that_fit_its_limit()
    {
        var broker = new Broker(HttpStatusCode.Accepted);
        var site = Guid.NewGuid();

        var answer = await ClientOver(broker).DepositReadingsAsync(site, Hourly("humidityRatioGramsPerKilogram", MyceliumClientBase.ReadingsPerDeposit + 1));

        answer.Accepted.Should().BeTrue();
        broker.Asked.Select(asked => asked.Path).Should().Equal("/api/sediment", "/api/sediment");
        var first = JsonDocument.Parse(broker.Asked[0].Body).RootElement;
        first.GetArrayLength().Should().Be(MyceliumClientBase.ReadingsPerDeposit);
        first[0].GetProperty("objectId").GetGuid().Should().Be(site);
    }

    [Fact]
    public async Task A_deposit_the_sediment_schema_refuses_is_never_sent()
    {
        var broker = new Broker(HttpStatusCode.Accepted);
        var client = ClientOver(broker);
        client.ViolationModeForTests = SchemaViolationMode.Throw;

        var deposit = () => client.DepositReadingsAsync(Guid.NewGuid(), [new ObservationSample(null!, 1.5, FirstHour)]);

        (await deposit.Should().ThrowAsync<ContractValidationException>()).Which.Message.Should().Contain("sediment-deposit-request");
        broker.Asked.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.RequestTimeout, true)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.NotFound, false)]
    [InlineData(HttpStatusCode.NotModified, false)]
    public async Task A_refused_deposit_stops_and_says_whether_it_can_be_tried_again(HttpStatusCode refusal, bool triedAgain)
    {
        var broker = new Broker(refusal);

        var answer = await ClientOver(broker).DepositReadingsAsync(Guid.NewGuid(), Hourly("windowsOpenOnHourlyAirHours", MyceliumClientBase.ReadingsPerDeposit + 1));

        answer.Accepted.Should().BeFalse();
        answer.CanBeTriedAgain.Should().Be(triedAgain);
        broker.Asked.Should().ContainSingle();
    }

    [Fact]
    public async Task A_deposit_refused_with_429_can_be_tried_again_after_the_wait_its_answer_names()
    {
        var broker = new Broker(HttpStatusCode.TooManyRequests, TimeSpan.FromSeconds(7));

        var answer = await ClientOver(broker).DepositReadingsAsync(Guid.NewGuid(), Hourly("windowsOpenOnHourlyAirHours", MyceliumClientBase.ReadingsPerDeposit + 1));

        answer.CanBeTriedAgain.Should().BeTrue();
        answer.Wait.Should().Be(TimeSpan.FromSeconds(7));
    }

    [Fact]
    public async Task A_refusal_with_error_words_gives_its_status_beside_them()
    {
        var broker = new Broker(HttpStatusCode.Forbidden);

        var answer = await ClientOver(broker).ReportHistoryChangedAsync(Guid.NewGuid());

        answer.Refusal.Should().Be("403: refused");
    }

    [Fact]
    public async Task Bug9815_a_refusal_whose_answer_holds_no_error_words_gives_its_status_alone()
    {
        var broker = new Broker(HttpStatusCode.Forbidden, answerBody: "<html><body><h1>403 Forbidden</h1></body></html>");

        var answer = await ClientOver(broker).DepositReadingsAsync(Guid.NewGuid(), Hourly("windowsOpenOnHourlyAirHours", 1));

        answer.Refusal.Should().Be("HTTP 403");
    }

    [Fact]
    public async Task A_history_change_is_reported_once_for_the_thing()
    {
        var broker = new Broker(HttpStatusCode.OK);
        var site = Guid.NewGuid();

        (await ClientOver(broker).ReportHistoryChangedAsync(site)).Accepted.Should().BeTrue();

        broker.Asked.Select(asked => asked.Path).Should().Equal($"/api/things/{site}/history/changed");
    }
}
