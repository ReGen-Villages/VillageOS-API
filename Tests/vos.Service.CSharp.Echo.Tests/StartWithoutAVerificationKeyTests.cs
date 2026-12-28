using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace vos.Service.CSharp.Echo.Tests;

public class StartWithoutAVerificationKeyTests
{
    [Fact]
    public async Task A_service_started_without_a_verification_key_does_not_start()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Port", "5000");
            builder.UseSetting("MyceliumUrl", "http://localhost:1");
            builder.UseSetting("Token", "test-token");
            builder.UseSetting("Issuer", "VillageOS");
            builder.UseSetting("Audience", "echo-handler");
        });

        factory.Invoking(started => started.CreateClient()).Should().Throw<Exception>();
    }
}
