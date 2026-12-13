using vos.Service.Tributary.Services;
using FluentAssertions;
using ISubscriptionClient = vos.Service.Shared.Subscriptions.ISubscriptionClient;
using JsonataTransform = vos.Service.Shared.JsonataTransform;
using ModelClock = vos.Service.Shared.ModelClock;
using NSubstitute;
using Xunit;

namespace vos.Service.Tributary.Tests;

// The Energy slice's source: a solar-resource endpoint reshapes an Open-Meteo response into a
// reading Tributary ingests as a shortwave-radiation observation on the Site. That resource, summed over
// the year, and the panel area — rolled up over the classified SolarArray is-relationships — are the two
// inputs the EnergyBalance node multiplies into solar generation.
public class SolarResourceEndpointTests
{
    // Open-Meteo hourly shortwave radiation -> a Site reading { name, properties:{shortwaveRadiation}, observedAt }.
    private const string SolarResourceReshape =
        "{\"name\": \"ExampleSite\", \"properties\": {\"shortwaveRadiation\": hourly.shortwave_radiation[0]}, \"observedAt\": hourly.time[0]}";

    [Fact]
    public void Reshape_maps_open_meteo_solar_radiation_to_a_site_reading()
    {
        var sut = new ObservationIngestService(
            Substitute.For<IEndpointMyceliumClient>(),
            Substitute.For<ISubscriptionClient>(),
            new ModelClock());
        var query = new JsonataTransform(SolarResourceReshape);
        var upstream = """
        {
          "latitude": -25.75,
          "longitude": 28.19,
          "hourly": {
            "time": ["2026-07-09T11:00", "2026-07-09T12:00"],
            "shortwave_radiation": [612.0, 690.5]
          }
        }
        """;

        var ok = sut.TryTransform(upstream, query, out var transformed, out var error);

        ok.Should().BeTrue(error);
        transformed.Should().Contain("\"name\":\"ExampleSite\"");
        transformed.Should().Contain("\"shortwaveRadiation\":612");
        transformed.Should().Contain("\"observedAt\":\"2026-07-09T11:00\"");
    }
}
