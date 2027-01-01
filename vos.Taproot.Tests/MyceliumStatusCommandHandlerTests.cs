using System.Text.Json;
using Moq;
using Xunit;
using static vos.Taproot.Tests.BrokerAnswers;

namespace vos.Taproot.Tests;

public class MyceliumStatusCommandHandlerTests
{
    private readonly Mock<MyceliumClient> _myceliumMock;
    private readonly StringWriter _writer;

    public MyceliumStatusCommandHandlerTests()
    {
        _myceliumMock = new Mock<MyceliumClient>("https://localhost:7243") { CallBase = false };
        _writer = new StringWriter();
    }

    private async Task ExecuteHandler(string arg)
    {
        var handler = new MyceliumStatusCommandHandler(arg, _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);
    }

    [Fact]
    public async Task Execute_NoArgs_ShowsUsage()
    {
        await ExecuteHandler("");

        var output = _writer.ToString();
        Assert.Contains("Usage:", output);
        Assert.Contains("mycelium status", output);
        Assert.Contains("mycelium endpoints", output);
    }

    [Fact]
    public async Task Execute_UnknownSubcommand_ShowsUsage()
    {
        await ExecuteHandler("unknown");

        Assert.Contains("Usage:", _writer.ToString());
    }

    [Fact]
    public async Task Status_DelegatesToMycelium_AndPrintsJson()
    {
        _myceliumMock.Setup(b => b.GetSeedStatusAsync())
            .ReturnsAsync(Parse("{\"loaded\":true,\"count\":3}"));

        await ExecuteHandler("status");

        var output = _writer.ToString();
        Assert.Contains("loaded", output);
        Assert.Contains("count", output);
    }

    private void ThePlatformIsReadyWithAService(string health, int failures)
    {
        _myceliumMock.Setup(b => b.GetSeedStatusAsync()).ReturnsAsync(Parse("""{"IsLoading":false,"Phase":"Done"}"""));
        _myceliumMock.Setup(b => b.GetAllConnectionsAsync()).ReturnsAsync(Parse("""
            [{"ConnectionId":"0b0f6a52-6a0e-4a0f-9a53-0d6a3f3f7c11","Name":"Drains","BindsService":true},
             {"ConnectionId":"7f6d2f0e-3b0c-4a55-8a0b-5a5d1f0c2e44","Name":"Gauges","BindsService":false}]
            """));
        _myceliumMock.Setup(b => b.GetAllServicesAsync()).ReturnsAsync(Parse($$"""
            [{"HandlerId":"0b0f6a52-6a0e-4a0f-9a53-0d6a3f3f7c11","HealthStatus":"{{health}}","ConsecutiveFailures":{{failures}},
              "IsRunning":false,"LastContactTime":"2026-09-01T07:59:00Z"}]
            """));
    }

    [Theory]
    [InlineData("Unreachable", 3)]
    [InlineData("Unhealthy", 0)]
    [InlineData("Unknown", 1)]
    public async Task Status_names_each_connection_whose_service_needs_attention(string health, int failures)
    {
        ThePlatformIsReadyWithAService(health, failures);

        await ExecuteHandler("status");

        var output = _writer.ToString();
        Assert.Contains($"Drains: {health}, failures in a row: {failures}, last contact 2026-09-01T07:59:00", output);
        Assert.DoesNotContain("Gauges", output);
    }

    [Fact]
    public async Task Status_says_so_when_no_connection_needs_attention()
    {
        ThePlatformIsReadyWithAService("Healthy", 0);

        await ExecuteHandler("status");

        Assert.Contains("No connection needs attention.", _writer.ToString());
    }

    [Fact]
    public async Task Status_reads_no_connections_while_the_platform_starts_up()
    {
        _myceliumMock.Setup(b => b.GetSeedStatusAsync()).ReturnsAsync(Parse("""{"IsLoading":true,"Phase":"Replaying"}"""));

        await ExecuteHandler("status");

        Assert.DoesNotContain("attention", _writer.ToString());
        _myceliumMock.Verify(b => b.GetAllConnectionsAsync(), Times.Never);
    }

    [Fact]
    public async Task Endpoints_NoneRegistered_ShowsFriendlyMessage()
    {
        _myceliumMock.Setup(b => b.GetEndpointsAsync()).ReturnsAsync(Parse("[]"));

        await ExecuteHandler("endpoints");

        Assert.Contains("No endpoint services registered.", _writer.ToString());
    }

    [Fact]
    public async Task Endpoints_NotAnArray_ShowsFriendlyMessage()
    {
        _myceliumMock.Setup(b => b.GetEndpointsAsync()).ReturnsAsync(Parse("{}"));

        await ExecuteHandler("endpoints");

        Assert.Contains("No endpoint services registered.", _writer.ToString());
    }

    [Fact]
    public async Task Bug10888_Endpoints_as_the_route_answers_them_are_listed_with_their_connection_and_port()
    {
        _myceliumMock.Setup(b => b.GetEndpointsAsync()).ReturnsAsync(Parse("""
            [{ "ObjectId": "0b0f6a52-6a0e-4a0f-9a53-0d6a3f3f7c11", "Name": "EchoConnection", "Subdomain": "echo",
               "ServicePort": "5601", "AcceptsAnonymousCallers": false, "Stats": {} },
             { "ObjectId": "7f6d2f0e-3b0c-4a55-8a0b-5a5d1f0c2e44", "Name": "MetaConnection", "Subdomain": "meta",
               "ServicePort": "5602", "AcceptsAnonymousCallers": true, "Stats": {} }]
            """));

        await ExecuteHandler("endpoints");

        var output = _writer.ToString();
        Assert.Contains("Endpoint services:", output);
        Assert.Contains("echo → EchoConnection, port 5601", output);
        Assert.Contains("meta → MetaConnection, port 5602", output);
        Assert.DoesNotContain("unknown", output);
    }

    [Fact]
    public async Task Endpoints_MissingFields_FallsBackToUnknown()
    {
        _myceliumMock.Setup(b => b.GetEndpointsAsync()).ReturnsAsync(Parse("[{}]"));

        await ExecuteHandler("endpoints");

        Assert.Contains("unknown", _writer.ToString());
    }

    [Fact]
    public async Task MyceliumThrows_ErrorWritten()
    {
        _myceliumMock.Setup(b => b.GetSeedStatusAsync()).ThrowsAsync(new HttpRequestException("offline"));

        await ExecuteHandler("status");

        var output = _writer.ToString();
        Assert.Contains("Error:", output);
        Assert.Contains("offline", output);
    }
}
