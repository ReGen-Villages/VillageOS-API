using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using vos.Service.Forage.Services;
using Xunit;

namespace vos.Service.Forage.Tests;

public class PassedOnRequestWaitTests
{
    [Theory]
    [InlineData("30", 35)]
    [InlineData("60", 65)]
    public async Task Forage_WaitsForALookupFiveSecondsLongerThanTheBrokersLimit(
        string passedOnRequestLimitSeconds, int waitSeconds)
    {
        var reader = await ReaderStartedWith(passedOnRequestLimitSeconds);

        reader.WaitForAPassedOnRequest.Should().Be(TimeSpan.FromSeconds(waitSeconds));
    }

    [Fact]
    public async Task Forage_StartedWithNoPassedOnRequestLimit_WaitsThirtyFiveSeconds()
    {
        var reader = await ReaderStartedWith(passedOnRequestLimitSeconds: null);

        reader.WaitForAPassedOnRequest.Should().Be(TimeSpan.FromSeconds(35));
    }

    private static async Task<EndpointBodyReader> ReaderStartedWith(string? passedOnRequestLimitSeconds)
    {
        await using var factory = new ForageWebApplicationFactory();
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            if (passedOnRequestLimitSeconds is not null)
                builder.UseSetting("PassedOnRequestLimitSeconds", passedOnRequestLimitSeconds);
        });
        return host.Services.GetRequiredService<IEndpointBodyReader>().Should().BeOfType<EndpointBodyReader>().Subject;
    }
}
