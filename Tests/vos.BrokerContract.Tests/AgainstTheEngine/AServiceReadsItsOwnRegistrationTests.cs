using System.Net;
using System.Net.Http.Headers;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class AServiceReadsItsOwnRegistrationTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public AServiceReadsItsOwnRegistrationTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task A_service_token_reads_its_own_registration_and_one_the_broker_does_not_hold_is_404()
    {
        var token = await _engine.ServiceTokenAsync("registration check");
        var registering = new EndpointServiceMyceliumClient(_engine.ClientFactory,
            NullLogger<EndpointServiceMyceliumClient>.Instance, "registration-check", TheEngine.Url, new LaunchToken(token));
        (await registering.RegisterAsync(45123, "registration-check", EndpointServiceMyceliumClient.StartCommand))
            .Outcome.Should().Be(RegistrationOutcome.Accepted);
        using var client = _engine.ClientFactory.CreateClient();
        client.BaseAddress = new Uri(TheEngine.Url);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var held = await client.GetAsync($"/api/mycelium/services/{registering.HandlerId}");
        var neverHeld = await client.GetAsync($"/api/mycelium/services/{Guid.NewGuid()}");

        held.StatusCode.Should().Be(HttpStatusCode.OK, "the service's own token may read the registration it made");
        neverHeld.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
