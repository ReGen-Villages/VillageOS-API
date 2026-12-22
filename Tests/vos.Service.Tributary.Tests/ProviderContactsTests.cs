using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using vos.Service.Tributary.Helpers;
using vos.Service.Tributary.Services;
using Xunit;
using static vos.Service.Tributary.Tests.MyceliumStub;

namespace vos.Service.Tributary.Tests;

public class ProviderContactsTests
{
    private const string Contact = "https://example.org/contact";
    private const string NamingTheContact = $"{OutboundRequest.DefaultUserAgent} ({Contact})";

    private static ProviderContacts Configured(string? host = "map.test", string? contact = Contact) =>
        ProviderContacts.FromConfiguration(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ProviderContacts:0:Host"] = host,
                ["ProviderContacts:0:Contact"] = contact,
            })
            .Build());

    [Theory]
    [InlineData("https://map.test/query", Contact)]
    [InlineData("https://MAP.test/query", Contact)]
    [InlineData("https://elsewhere.test/query?from=map.test", null)]
    [InlineData("https://tiles.map.test/query", null)]
    [InlineData("https://map.test.elsewhere.test/query", null)]
    public void A_contact_is_given_to_the_host_it_is_set_for_and_to_no_other(string address, string? contact) =>
        Configured().For(new Uri(address)).Should().Be(contact);

    [Theory]
    [InlineData("map.test", null)]
    [InlineData("map.test", " ")]
    [InlineData(null, Contact)]
    public void An_entry_without_a_host_or_a_contact_gives_none(string? host, string? contact) =>
        Configured(host, contact).For(new Uri("https://map.test/query")).Should().BeNull();

    [Fact]
    public void No_setting_gives_no_contact() =>
        ProviderContacts.FromConfiguration(new ConfigurationBuilder().Build()).For(new Uri("https://map.test/query")).Should().BeNull();

    [Fact]
    public async Task A_host_with_two_contacts_stops_the_service_from_starting()
    {
        await using var factory = new TributaryWebApplicationFactory();
        await factory.InitializeAsync();
        await using var configured = factory.WithWebHostBuilder(builder => builder
            .UseSetting("ProviderContacts:0:Host", "map.test")
            .UseSetting("ProviderContacts:0:Contact", Contact)
            .UseSetting("ProviderContacts:1:Host", "MAP.test")
            .UseSetting("ProviderContacts:1:Contact", "https://example.org/another"));

        var starting = () => configured.CreateClient();

        starting.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("map.test", NamingTheContact)]
    [InlineData("elsewhere.test", OutboundRequest.DefaultUserAgent)]
    public async Task A_call_names_the_contact_to_the_provider_it_is_set_for_and_to_no_other(string calledHost, string userAgent)
    {
        var endpoint = $$"""{ "Endpoint.url": {"Value":"https://{{calledHost}}/query"}, "Endpoint.httpMethod": {"Value":"GET"} }""";
        var endpointId = Guid.NewGuid();
        string? sent = null;
        await using var factory = new TributaryWebApplicationFactory();
        await factory.InitializeAsync();
        factory.HandlerCallback = request =>
        {
            if (request.RequestUri!.Host != calledHost)
                return RouteEndpoint(request, endpointId, endpoint) ?? new HttpResponseMessage(HttpStatusCode.NotFound);
            sent = request.Headers.GetValues("User-Agent").Single();
            return Json("""{"ok":true}""");
        };
        await using var configured = factory.WithWebHostBuilder(builder => builder
            .UseSetting("ProviderContacts:0:Host", "map.test")
            .UseSetting("ProviderContacts:0:Contact", Contact));
        using var client = configured.CreateClient();

        await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        sent.Should().Be(userAgent);
    }

    // The runtime sends the User-Agent on to wherever a provider redirects, which can be another host.
    [Fact]
    public async Task The_client_that_names_a_contact_follows_no_redirect()
    {
        var followed = false;
        await using var provider = WebApplication.CreateSlimBuilder().Build();
        provider.Urls.Add("http://127.0.0.1:0");
        provider.MapGet("/query", () => Results.Redirect("/elsewhere"));
        provider.MapGet("/elsewhere", () => followed = true);
        await provider.StartAsync();
        var address = provider.Urls.Single();
        var services = new ServiceCollection();
        ProviderContacts.AddClientTo(services);
        await using var built = services.BuildServiceProvider();
        using var client = built.GetRequiredService<IHttpClientFactory>().CreateClient(ProviderContacts.ClientName);

        using var answer = await client.GetAsync($"{address}/query");

        answer.StatusCode.Should().Be(HttpStatusCode.Redirect);
        followed.Should().BeFalse();
    }

    [Theory]
    [InlineData("map.test", ProviderContacts.ClientName)]
    [InlineData("elsewhere.test", "")]
    public void Only_a_host_with_a_contact_is_called_through_that_client(string host, string clientName) =>
        Configured().ClientNameFor(new Uri($"https://{host}/query")).Should().Be(clientName);
}
