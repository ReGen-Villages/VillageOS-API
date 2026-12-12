using System.Text.Json;
using Moq;
using Xunit;

namespace vos.Taproot.Tests;

public class GetCommandHandlerTests
{
    private readonly Mock<MyceliumClient> _myceliumMock;
    private readonly StringWriter _writer;

    public GetCommandHandlerTests()
    {
        _myceliumMock = new Mock<MyceliumClient>("https://localhost:7243") { CallBase = false };
        _writer = new StringWriter();
    }

    private Task<bool> ExecuteHandler(string arg) =>
        CommandHandler.RunAsync(new GetCommandHandler(arg, _writer, _myceliumMock.Object).ExecuteAsync, _writer);

    [Fact]
    public async Task Get_NoArgs_ShowsUsage()
    {
        await ExecuteHandler("");

        var output = _writer.ToString();
        Assert.Contains("Usage:", output);
        Assert.Contains("get thing", output);
    }

    [Fact]
    public async Task Get_UnknownCommand_ShowsUsage()
    {
        await ExecuteHandler("unknown");

        Assert.Contains("Usage:", _writer.ToString());
    }

    [Fact]
    public async Task GetThing_NoId_ShowsUsage()
    {
        await ExecuteHandler("thing");

        Assert.Contains("Usage: get thing", _writer.ToString());
    }

    [Fact]
    public async Task GetThing_InvalidNameOrGuid_ShowsError()
    {
        _myceliumMock.Setup(b => b.GetThingByNameAsync("invalid-name")).ReturnsAsync(new ThingByName(null, []));

        await ExecuteHandler("thing invalid-name");

        Assert.Contains("Error", _writer.ToString());
    }

    [Fact]
    public async Task GetThing_WithName_ReturnsJson()
    {
        var thingId = Guid.NewGuid();
        var thingJson = JsonSerializer.Deserialize<JsonElement>($"{{\"Id\":\"{thingId}\",\"Name\":\"MyThing\"}}");
        _myceliumMock.Setup(b => b.GetThingByNameAsync("MyThing")).ReturnsAsync(new ThingByName(thingJson, []));
        _myceliumMock.Setup(b => b.GetThingAsync(thingId)).ReturnsAsync(thingJson);

        await ExecuteHandler("thing MyThing");

        _myceliumMock.Verify(b => b.GetThingAsync(thingId), Times.Once);
        Assert.Contains("MyThing", _writer.ToString());
    }

    [Fact]
    public async Task GetThing_WhenExists_OutputsJson()
    {
        var thingId = Guid.NewGuid();
        var json = JsonSerializer.Deserialize<JsonElement>($"{{\"id\":\"{thingId}\",\"name\":\"TestThing\"}}");
        _myceliumMock.Setup(b => b.GetThingAsync(thingId)).ReturnsAsync(json);

        await ExecuteHandler($"thing {thingId}");

        _myceliumMock.Verify(b => b.GetThingAsync(thingId), Times.Once);
        Assert.Contains("TestThing", _writer.ToString());
    }

    [Fact]
    public async Task Bug9067_GetThing_WhenNotFound_IsReportedFailedSayingSo()
    {
        var thingId = Guid.NewGuid();
        _myceliumMock.Setup(b => b.GetThingAsync(thingId)).ReturnsAsync((JsonElement?)null);

        var succeeded = await ExecuteHandler($"thing {thingId}");

        Assert.False(succeeded);
        Assert.Contains($"Error: Thing {thingId} not found", _writer.ToString());
    }

    [Fact]
    public async Task GetRelationship_PrintsTheRelationshipAsJson()
    {
        var relationshipId = Guid.NewGuid();
        _myceliumMock.Setup(b => b.GetRelationshipAsync(relationshipId))
            .ReturnsAsync(JsonDocument.Parse($"{{\"Id\":\"{relationshipId}\",\"Properties\":{{\"since\":\"2026\"}}}}").RootElement);

        await ExecuteHandler($"relationship {relationshipId}");

        var output = _writer.ToString();
        Assert.Contains($"\"Id\": \"{relationshipId}\"", output);
        Assert.Contains("\"since\": \"2026\"", output);
        Assert.DoesNotContain("not available", output);
    }

    [Fact]
    public async Task Bug9067_GetRelationship_WhenNotFound_IsReportedFailedSayingSo()
    {
        var relationshipId = Guid.NewGuid();
        _myceliumMock.Setup(b => b.GetRelationshipAsync(relationshipId)).ReturnsAsync((JsonElement?)null);

        var succeeded = await ExecuteHandler($"relationship {relationshipId}");

        Assert.False(succeeded);
        Assert.Contains($"Error: Relationship {relationshipId} not found", _writer.ToString());
    }

    [Fact]
    public async Task GetRelationship_WithNoIdOrANameInstead_ShowsUsage()
    {
        await ExecuteHandler("relationship");
        await ExecuteHandler("relationship not-an-id");

        Assert.Contains("Usage: get relationship <id>", _writer.ToString());
        _myceliumMock.Verify(b => b.GetRelationshipAsync(It.IsAny<Guid>()), Times.Never);
    }
}
