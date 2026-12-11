using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Intake.Tests;

public class PassedOnRequestWaitTests
{
    [Theory]
    [InlineData("30", 35)]
    [InlineData("60", 65)]
    public async Task Intake_WaitsForARequestThroughTheBrokerFiveSecondsLongerThanTheBrokersLimit(
        string passedOnRequestLimitSeconds, int waitSeconds)
    {
        await using var factory = new IntakeWebApplicationFactory();
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("PassedOnRequestLimitSeconds", passedOnRequestLimitSeconds));

        host.Services.GetRequiredService<IntakeMyceliumClient>().WaitForAPassedOnRequest
            .Should().Be(TimeSpan.FromSeconds(waitSeconds));
    }

    [Fact]
    public async Task Intake_StartedWithNoPassedOnRequestLimit_WaitsThirtyFiveSeconds()
    {
        await using var factory = new IntakeWebApplicationFactory();

        factory.Services.GetRequiredService<IntakeMyceliumClient>().WaitForAPassedOnRequest
            .Should().Be(TimeSpan.FromSeconds(35));
    }

    [Fact]
    public async Task CallEndpoint_GivesTheRequestTheWholeWait()
    {
        var wait = TimeSpan.FromSeconds(65);
        using var answering = new HttpClient(new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") }));
        var mycelium = new IntakeMyceliumClient(
            new TestHttpClientFactory(answering),
            NullLogger<IntakeMyceliumClient>.Instance,
            "http://localhost",
            new LaunchToken("test-token"),
            wait);

        var body = await mycelium.CallEndpointAsync("fetcher", new { }, CancellationToken.None);

        body.Should().Be("{}");
        answering.Timeout.Should().Be(wait);
    }

    [Fact]
    public async Task CallEndpoint_WhoseWaitRunsOut_AnswersNoBodyAndSaysItRanOutOfTime()
    {
        var log = new CapturingLogger<IntakeMyceliumClient>();
        var mycelium = new IntakeMyceliumClient(
            new PerCallHttpClientFactory(new MockHttpMessageHandler(_ => throw ElapsedClientTimeout.New())),
            log,
            "http://localhost",
            new LaunchToken("test-token"),
            TimeSpan.FromSeconds(35));

        var body = await mycelium.CallEndpointAsync("fetcher", new { }, CancellationToken.None);

        body.Should().BeNull();
        log.Lines.Should().ContainSingle().Which.Should().Contain("ran out of time");
    }
}
