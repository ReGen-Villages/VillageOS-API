using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Metabolism.Configuration;
using vos.Service.Metabolism.Models;
using vos.Service.Metabolism.Services;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

// The unit tests hold the request against a schema kept in this repository. Only the engine can say
// whether it takes that request and moves both values.
public class MetabolismMovesAQuantityAndItsRunningTotalTests(TheEngine engine) : IClassFixture<TheEngine>
{
    private const decimal StoredAtTheStart = 100m;

    [FactAgainstTheEngine]
    public Task A_tick_that_consumes_lowers_the_target_and_raises_the_total() =>
        OneTickLeavesAsync(ResourceDirection.Consumes, stored: 94.5m);

    [FactAgainstTheEngine]
    public Task A_tick_that_produces_raises_the_target_and_the_total() =>
        OneTickLeavesAsync(ResourceDirection.Produces, stored: 105.5m);

    private async Task OneTickLeavesAsync(ResourceDirection direction, decimal stored)
    {
        var reservoir = await DeclareReservoirAsync();
        var building = await engine.DeclareAsync($"Building {Guid.NewGuid():N}");
        var flow = await RelateAsync(building, await engine.DeclareOnceAsync(direction.LaunchArgument), reservoir);
        var client = new MyceliumClient(engine.ClientFactory, NullLogger<MyceliumClient>.Instance, TheEngine.Url,
            direction, new LaunchToken(engine.AdminToken));
        var metabolism = new Metabolism(client, NullLogger<Metabolism>.Instance, direction);

        var simulation = metabolism.Register(new SimulationConfig(
            flow.ToString(), building.ToString(), reservoir.ToString(), "Building", 5.5m, "m3", "quantity", 3600m,
            DateTime.UtcNow.AddSeconds(-10), DateTime.UtcNow.AddHours(2)), HeldModelToken.None);
        try
        {
            await Settle.UntilAsync(() => simulation.TickCount == 1 || simulation.LastError is not null, "the flow's first tick is answered");
        }
        finally
        {
            await metabolism.StopAllAsync();
        }

        simulation.LastError.Should().BeNull();
        (await PropertyAsync($"/api/things/{reservoir}", "quantity")).GetProperty("value").GetDecimal().Should().Be(stored);
        (await PropertyAsync($"/api/relationships/{flow}", direction.TrackingPropertyName)).GetDecimal().Should().Be(5.5m);
    }

    // TheEngine writes a number as a double, and the engine moves decimals only.
    private async Task<Guid> DeclareReservoirAsync()
    {
        var id = Guid.NewGuid();
        var written = await engine.Admin.PostAsJsonAsync("/api/things", new
        {
            Id = id,
            Name = $"Reservoir {id:N}",
            Properties = new { quantity = new { typeInfo = "vos.Decimal", value = StoredAtTheStart } },
        });
        written.EnsureSuccessStatusCode();
        return id;
    }

    private async Task<Guid> RelateAsync(Guid subjectId, Guid predicateId, Guid targetId)
    {
        var related = await engine.Admin.PostAsJsonAsync("/api/relationships", new { subjectId, predicateId, targetId });
        related.EnsureSuccessStatusCode();
        return (await related.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Id").GetGuid();
    }

    private async Task<JsonElement> PropertyAsync(string path, string property) =>
        (await engine.Admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("Properties").GetProperty(property);
}
