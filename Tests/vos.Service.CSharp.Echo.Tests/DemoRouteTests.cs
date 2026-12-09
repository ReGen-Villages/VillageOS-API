using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.CSharp.Echo.Tests;

public class DemoRouteTests : IClassFixture<DemoRouteTests.WithNoPlatform>
{
    private readonly HttpClient _client;

    public DemoRouteTests(WithNoPlatform host) => _client = host.CreateClient();

    [Theory]
    [InlineData("/demo/write-kinds", """{"thingId":"33333333-3333-3333-3333-333333333333"}""")]
    [InlineData("/demo/subscribe", "{}")]
    public async Task A_demo_route_answers_why_the_platform_could_not_be_reached(string route, string body)
    {
        var answer = await _client.PostAsync(route, new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        answer.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        var reason = (await answer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString();
        reason.Should().NotBeNullOrWhiteSpace();
    }

    public sealed class WithNoPlatform : WebApplicationFactory<Program>
    {
        private readonly TestHostSignIn _signIn = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Port", "5000");
            builder.UseSetting("MyceliumUrl", "http://localhost:1");
            _signIn.AddSettings(builder);
        }

        protected override void ConfigureClient(HttpClient client)
        {
            base.ConfigureClient(client);
            _signIn.SignIn(client);
        }
    }
}
