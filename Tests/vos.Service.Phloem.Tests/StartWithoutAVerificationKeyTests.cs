using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phloem.Tests;

public class StartWithoutAVerificationKeyTests
{
    [Fact]
    public async Task A_service_started_without_a_verification_key_does_not_start()
    {
        var broker = new MockHttpMessageHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK));
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Port", "5000");
            builder.UseSetting("MyceliumUrl", "http://localhost");
            builder.UseSetting("Token", "test-token");
            builder.UseSetting("Issuer", TestHostSignIn.Issuer);
            builder.UseSetting("Audience", TestHostSignIn.Audience);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHttpClientFactory>();
                services.AddSingleton<IHttpClientFactory>(new PerCallHttpClientFactory(broker));
            });
        });

        factory.Invoking(started => started.CreateClient()).Should().Throw<Exception>();
        broker.Requests.Should().BeEmpty();
    }
}
