using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared.DagNode;
using vos.Service.Shared;
using vos.Service.WaterReserve.Services;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.WaterReserve.Tests;

public class WaterReserveNodeTests
{
    private const string MyceliumUrl = "http://localhost:7243";
    private const string ServiceToken = "svc-jwt-abc";
    private static readonly Guid Run = Guid.Parse("58050000-0000-0000-0000-0000000000aa");
    private static readonly Guid Node = Guid.Parse("58050000-0000-0000-0000-0000000000bb");

    [Fact]
    public async Task HandleNodeAsync_computes_days_of_supply_and_pct()
    {
        var node = BuildNode();
        var root = Envelope("""{"population":1000,"domesticWaterLitresPerResidentPerDay":100,"storageCapacityM3":73000}""");

        var response = await node.HandleNodeAsync(root, PassedOnRequestDeadline.None(CancellationToken.None));

        response.Result.Should().Be(NodeResponse.Succeeded);
        ((double)response.Outputs["daysOfSupply"]!).Should().BeApproximately(730.0, 1e-6);
        ((double)response.Outputs["percentOfAnnualConsumption"]!).Should().BeApproximately(200.0, 1e-9);
        ((double)response.Outputs["emergencyReserveM3"]!).Should().Be(73000);
    }

    [Fact]
    public async Task HandleNodeAsync_takes_the_litres_a_resident_uses_a_day_as_cubic_metres_a_year()
    {
        var node = BuildNode();
        var root = Envelope("""{"population":1000,"domesticWaterLitresPerResidentPerDay":100,"storageCapacityM3":73000}""");

        var response = await node.HandleNodeAsync(root, PassedOnRequestDeadline.None(CancellationToken.None));

        ((double)response.Outputs["domesticConsumptionM3PerYear"]!).Should().BeApproximately(1000 * 100 * 365 / 1000.0, 1e-9);
    }

    // Present-but-null is not absent, and reading it straight through named no port.
    [Fact]
    public async Task HandleNodeAsync_null_input_names_the_port()
    {
        var node = BuildNode();
        var root = Envelope("""{"population":1000,"domesticWaterLitresPerResidentPerDay":100,"storageCapacityM3":null}""");

        var response = await node.HandleNodeAsync(root, PassedOnRequestDeadline.None(CancellationToken.None));

        response.Result.Should().Be(NodeResponse.Failed);
        response.Error.Should().Contain("storageCapacityM3");
    }

    [Fact]
    public async Task HandleNodeAsync_missing_input_reports_failure_not_exception()
    {
        var node = BuildNode();
        var root = Envelope("""{"population":1000,"domesticWaterLitresPerResidentPerDay":100}""");

        var response = await node.HandleNodeAsync(root, PassedOnRequestDeadline.None(CancellationToken.None));

        response.Result.Should().Be(NodeResponse.Failed);
        response.Error.Should().Contain("storageCapacityM3");
        response.Outputs.Should().BeEmpty();
    }

    [Fact]
    public void Ports_advertise_the_three_inputs_and_days_of_supply_output()
    {
        var node = BuildNode();

        node.Ports.Should().ContainSingle(p => p.PortName == "population" && p.Direction == "in" && p.Required);
        node.Ports.Should().ContainSingle(p => p.PortName == "domesticWaterLitresPerResidentPerDay" && p.Direction == "in" && p.Required);
        node.Ports.Should().ContainSingle(p => p.PortName == "storageCapacityM3" && p.Direction == "in" && p.Required);
        node.Ports.Should().ContainSingle(p => p.PortName == "daysOfSupply" && p.Direction == "out");
    }

    private static WaterReserveNode BuildNode()
    {
        // Literal inputs need no ref resolution, so no HTTP is expected.
        var handler = new MockHttpMessageHandler(_ => throw new InvalidOperationException("no HTTP expected"));
        var factory = new TestHttpClientFactory(new HttpClient(handler));
        return new WaterReserveNode(factory, NullLogger<WaterReserveNode>.Instance, MyceliumUrl, new LaunchToken(ServiceToken));
    }

    private static JsonElement Envelope(string inputs) =>
        JsonDocument.Parse($$"""{"runId":"{{Run}}","nodeId":"{{Node}}","params":{},"inputs":{{inputs}}}""").RootElement;
}
