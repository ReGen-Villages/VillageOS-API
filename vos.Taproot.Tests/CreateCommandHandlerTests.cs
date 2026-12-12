using System.Text.Json;
using Moq;
using Xunit;

namespace vos.Taproot.Tests;

public class CreateCommandHandlerTests
{
    private readonly Mock<MyceliumClient> _myceliumMock;
    private readonly StringWriter _writer;

    public CreateCommandHandlerTests()
    {
        _myceliumMock = new Mock<MyceliumClient>("https://localhost:7243") { CallBase = false };
        _writer = new StringWriter();
    }

    [Fact]
    public async Task CreateThing_WithTheArchetypeOption_CreatesADeclaredType()
    {
        var json = JsonSerializer.Deserialize<JsonElement>($"{{\"Id\":\"{Guid.NewGuid()}\",\"Name\":\"Reservoir\"}}");
        _myceliumMock.Setup(b => b.CreateThingAsync("Reservoir", true)).ReturnsAsync(json);

        var handler = new CreateCommandHandler("thing Reservoir --archetype", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        _myceliumMock.Verify(b => b.CreateThingAsync("Reservoir", true), Times.Once);
        Assert.Contains("Created Thing", _writer.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("thing")]
    public async Task CreateThing_Usage_NamesTheArchetypeOption(string arguments)
    {
        var handler = new CreateCommandHandler(arguments, _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        Assert.Contains("--archetype", _writer.ToString());
    }

    [Fact]
    public async Task CreateThing_ValidName_CreatesThing()
    {
        var thingId = Guid.NewGuid();
        var json = JsonSerializer.Deserialize<JsonElement>($"{{\"Id\":\"{thingId}\",\"Name\":\"MyThing\"}}");
        _myceliumMock.Setup(b => b.CreateThingAsync("MyThing", false)).ReturnsAsync(json);

        var handler = new CreateCommandHandler("thing MyThing", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        _myceliumMock.Verify(b => b.CreateThingAsync("MyThing", false), Times.Once);
        Assert.Contains("Created Thing", _writer.ToString());
        Assert.Contains("MyThing", _writer.ToString());
        Assert.DoesNotContain(thingId.ToString(), _writer.ToString());
    }

    [Fact]
    public async Task CreateThing_NoName_ShowsUsage()
    {
        var handler = new CreateCommandHandler("thing", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        Assert.Contains("Usage:", _writer.ToString());
    }

    [Fact]
    public async Task CreateRelation_ValidIds_CreatesRelationship()
    {
        var subjectId = Guid.NewGuid();
        var predicateId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var relationshipId = Guid.NewGuid();
        var json = JsonSerializer.Deserialize<JsonElement>($"{{\"id\":\"{relationshipId}\"}}");
        _myceliumMock.Setup(b => b.CreateRelationshipAsync(subjectId, predicateId, targetId)).ReturnsAsync(json);

        var handler = new CreateCommandHandler($"relation {subjectId} {predicateId} {targetId}", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        _myceliumMock.Verify(b => b.CreateRelationshipAsync(subjectId, predicateId, targetId), Times.Once);
        Assert.Contains("Created Relationship", _writer.ToString());
    }

    [Fact]
    public async Task CreateRelation_InvalidSubjectName_ShowsError()
    {
        var things = JsonSerializer.Deserialize<JsonElement>("[]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var handler = new CreateCommandHandler($"relation not-a-thing {Guid.NewGuid()} {Guid.NewGuid()}", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        Assert.Contains("Error", _writer.ToString());
        Assert.Contains("subject", _writer.ToString().ToLower());
    }

    [Fact]
    public async Task CreateRelation_WithNames_CreatesRelationship()
    {
        var subjectId = Guid.NewGuid();
        var predicateId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var relationshipId = Guid.NewGuid();

        var things = JsonSerializer.Deserialize<JsonElement>(
            $"[{{\"Id\":\"{subjectId}\",\"Name\":\"Subject\"}},{{\"Id\":\"{predicateId}\",\"Name\":\"Predicate\"}},{{\"Id\":\"{targetId}\",\"Name\":\"Target\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var json = JsonSerializer.Deserialize<JsonElement>($"{{\"id\":\"{relationshipId}\"}}");
        _myceliumMock.Setup(b => b.CreateRelationshipAsync(subjectId, predicateId, targetId)).ReturnsAsync(json);

        var handler = new CreateCommandHandler("relation Subject Predicate Target", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        _myceliumMock.Verify(b => b.CreateRelationshipAsync(subjectId, predicateId, targetId), Times.Once);
        Assert.Contains("Created Relationship", _writer.ToString());
    }

    [Fact]
    public async Task CreateRelation_WithAmbiguousName_ShowsError()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var things = JsonSerializer.Deserialize<JsonElement>(
            $"[{{\"Id\":\"{id1}\",\"Name\":\"Duplicate\"}},{{\"Id\":\"{id2}\",\"Name\":\"Duplicate\"}},{{\"Id\":\"{Guid.NewGuid()}\",\"Name\":\"Other\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var handler = new CreateCommandHandler($"relation Duplicate Other {Guid.NewGuid()}", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        Assert.Contains("Ambiguous", _writer.ToString());
    }

    [Fact]
    public async Task CreateRelation_InsufficientArgs_ShowsUsage()
    {
        var handler = new CreateCommandHandler("relation onlyOneArg", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        Assert.Contains("Usage:", _writer.ToString());
    }

    // The set request answers 404 for a property the Thing does not hold yet, so adding one uses the add request.
    [Fact]
    public async Task CreateProperty_ValidArgs_AddsThePropertyRatherThanSettingAnExistingOne()
    {
        var thingId = Guid.NewGuid();
        var json = JsonSerializer.Deserialize<JsonElement>("{}");
        _myceliumMock.Setup(b => b.AddPropertyAsync(thingId, "trees", "int", "120")).ReturnsAsync(json);

        var handler = new CreateCommandHandler($"property {thingId} trees int 120", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        _myceliumMock.Verify(b => b.AddPropertyAsync(thingId, "trees", "int", "120"), Times.Once);
        _myceliumMock.Verify(b => b.SetPropertyAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<object?>()), Times.Never);
        Assert.Contains("Added property", _writer.ToString());
    }

    [Fact]
    public async Task CreateProperty_WithName_AddsProperty()
    {
        var thingId = Guid.NewGuid();
        var things = JsonSerializer.Deserialize<JsonElement>($"[{{\"Id\":\"{thingId}\",\"Name\":\"MyThing\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var json = JsonSerializer.Deserialize<JsonElement>("{}");
        _myceliumMock.Setup(b => b.AddPropertyAsync(thingId, "TestProp", "string", "TestValue")).ReturnsAsync(json);

        var handler = new CreateCommandHandler("property MyThing TestProp string TestValue", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        _myceliumMock.Verify(b => b.AddPropertyAsync(thingId, "TestProp", "string", "TestValue"), Times.Once);
        Assert.Contains("Added property", _writer.ToString());
    }

    [Fact]
    public async Task CreateProperty_WhenThePlatformRefuses_WritesItsReason()
    {
        var thingId = Guid.NewGuid();
        _myceliumMock.Setup(b => b.AddPropertyAsync(thingId, "trees", "banana", "120"))
            .ThrowsAsync(new HttpRequestException("400 Bad Request: {\"error\":\"Invalid type specified.\"}"));

        var handler = new CreateCommandHandler($"property {thingId} trees banana 120", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        Assert.Contains("Error:", _writer.ToString());
        Assert.Contains("Invalid type specified", _writer.ToString());
    }

    [Fact]
    public async Task CreateProperty_InvalidArgCount_ShowsUsage()
    {
        var handler = new CreateCommandHandler("property onlyOneArg", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        Assert.Contains("Usage:", _writer.ToString());
    }

    [Fact]
    public async Task UnknownSubCommand_ShowsUsage()
    {
        var handler = new CreateCommandHandler("unknownsubcommand", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        Assert.Contains("Usage:", _writer.ToString());
    }

    [Fact]
    public async Task CreateThing_WithShowGuidsFlag_ShowsGuid()
    {
        var thingId = Guid.NewGuid();
        var json = JsonSerializer.Deserialize<JsonElement>($"{{\"Id\":\"{thingId}\",\"Name\":\"MyThing\"}}");
        _myceliumMock.Setup(b => b.CreateThingAsync("MyThing", false)).ReturnsAsync(json);

        var handler = new CreateCommandHandler("thing MyThing --showguids", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        var output = _writer.ToString();
        Assert.Contains("Created Thing", output);
        Assert.Contains("MyThing", output);
        Assert.Contains(thingId.ToString(), output);
    }

    [Fact]
    public async Task CreateThing_WithoutShowGuidsFlag_HidesGuid()
    {
        var thingId = Guid.NewGuid();
        var json = JsonSerializer.Deserialize<JsonElement>($"{{\"Id\":\"{thingId}\",\"Name\":\"MyThing\"}}");
        _myceliumMock.Setup(b => b.CreateThingAsync("MyThing", false)).ReturnsAsync(json);

        var handler = new CreateCommandHandler("thing MyThing", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        var output = _writer.ToString();
        Assert.Contains("Created Thing", output);
        Assert.Contains("MyThing", output);
        Assert.DoesNotContain(thingId.ToString(), output);
    }

    [Fact]
    public async Task CreateRelation_WithShowGuidsFlag_ShowsGuids()
    {
        var subjectId = Guid.NewGuid();
        var predicateId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var relationshipId = Guid.NewGuid();

        var things = JsonSerializer.Deserialize<JsonElement>(
            $"[{{\"Id\":\"{subjectId}\",\"Name\":\"Subject\"}},{{\"Id\":\"{predicateId}\",\"Name\":\"Predicate\"}},{{\"Id\":\"{targetId}\",\"Name\":\"Target\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var json = JsonSerializer.Deserialize<JsonElement>($"{{\"Id\":\"{relationshipId}\"}}");
        _myceliumMock.Setup(b => b.CreateRelationshipAsync(subjectId, predicateId, targetId)).ReturnsAsync(json);

        var handler = new CreateCommandHandler("relation Subject Predicate Target --showguids", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        var output = _writer.ToString();
        Assert.Contains("Created Relationship", output);
        Assert.Contains(subjectId.ToString(), output);
        Assert.Contains(targetId.ToString(), output);
        Assert.Contains(relationshipId.ToString(), output);
    }

    [Fact]
    public async Task CreateRelation_WithoutShowGuidsFlag_HidesGuids()
    {
        var subjectId = Guid.NewGuid();
        var predicateId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var relationshipId = Guid.NewGuid();

        var things = JsonSerializer.Deserialize<JsonElement>(
            $"[{{\"Id\":\"{subjectId}\",\"Name\":\"Subject\"}},{{\"Id\":\"{predicateId}\",\"Name\":\"Predicate\"}},{{\"Id\":\"{targetId}\",\"Name\":\"Target\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var json = JsonSerializer.Deserialize<JsonElement>($"{{\"Id\":\"{relationshipId}\"}}");
        _myceliumMock.Setup(b => b.CreateRelationshipAsync(subjectId, predicateId, targetId)).ReturnsAsync(json);

        var handler = new CreateCommandHandler("relation Subject Predicate Target", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        var output = _writer.ToString();
        Assert.Contains("Created Relationship", output);
        Assert.Contains("Subject", output);
        Assert.Contains("Target", output);
        Assert.DoesNotContain(relationshipId.ToString(), output);
    }

    [Fact]
    public async Task CreateProperty_WithShowGuidsFlag_ShowsGuid()
    {
        var thingId = Guid.NewGuid();
        var things = JsonSerializer.Deserialize<JsonElement>($"[{{\"Id\":\"{thingId}\",\"Name\":\"MyThing\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var json = JsonSerializer.Deserialize<JsonElement>("{}");
        _myceliumMock.Setup(b => b.SetPropertyAsync(thingId, "TestProp", "System.String", "TestValue")).ReturnsAsync(json);

        var handler = new CreateCommandHandler("property MyThing TestProp System.String TestValue --showguids", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        var output = _writer.ToString();
        Assert.Contains("Added property", output);
        Assert.Contains("MyThing", output);
        Assert.Contains(thingId.ToString(), output);
    }

    [Fact]
    public async Task CreateProperty_WithoutShowGuidsFlag_HidesGuid()
    {
        var thingId = Guid.NewGuid();
        var things = JsonSerializer.Deserialize<JsonElement>($"[{{\"Id\":\"{thingId}\",\"Name\":\"MyThing\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var json = JsonSerializer.Deserialize<JsonElement>("{}");
        _myceliumMock.Setup(b => b.SetPropertyAsync(thingId, "TestProp", "System.String", "TestValue")).ReturnsAsync(json);

        var handler = new CreateCommandHandler("property MyThing TestProp System.String TestValue", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        var output = _writer.ToString();
        Assert.Contains("Added property", output);
        Assert.Contains("MyThing", output);
        Assert.DoesNotContain(thingId.ToString(), output);
    }

    [Fact]
    public async Task CreateRelation_InvalidPredicateName_ShowsError()
    {
        var subjectId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var things = JsonSerializer.Deserialize<JsonElement>(
            $"[{{\"Id\":\"{subjectId}\",\"Name\":\"Subject\"}},{{\"Id\":\"{targetId}\",\"Name\":\"Target\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var handler = new CreateCommandHandler($"relation Subject NonExistentPredicate Target", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        var output = _writer.ToString();
        Assert.Contains("Error", output);
        Assert.Contains("predicate", output.ToLower());
    }

    [Fact]
    public async Task CreateRelation_InvalidTargetName_ShowsError()
    {
        var subjectId = Guid.NewGuid();
        var predicateId = Guid.NewGuid();
        var things = JsonSerializer.Deserialize<JsonElement>(
            $"[{{\"Id\":\"{subjectId}\",\"Name\":\"Subject\"}},{{\"Id\":\"{predicateId}\",\"Name\":\"Predicate\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var handler = new CreateCommandHandler($"relation Subject Predicate NonExistentTarget", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        var output = _writer.ToString();
        Assert.Contains("Error", output);
        Assert.Contains("target", output.ToLower());
    }

    [Fact]
    public async Task CreateRelation_TwoArgs_ShowsUsage()
    {
        var handler = new CreateCommandHandler("relation arg1 arg2", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        Assert.Contains("Usage:", _writer.ToString());
    }

    [Fact]
    public async Task CreateRelation_MixedGuidsAndNames_Works()
    {
        var subjectId = Guid.NewGuid();
        var predicateId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var relationshipId = Guid.NewGuid();

        var things = JsonSerializer.Deserialize<JsonElement>(
            $"[{{\"Id\":\"{subjectId}\",\"Name\":\"Subject\"}},{{\"Id\":\"{predicateId}\",\"Name\":\"Predicate\"}},{{\"Id\":\"{targetId}\",\"Name\":\"Target\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var json = JsonSerializer.Deserialize<JsonElement>($"{{\"id\":\"{relationshipId}\"}}");
        _myceliumMock.Setup(b => b.CreateRelationshipAsync(subjectId, predicateId, targetId)).ReturnsAsync(json);

        var handler = new CreateCommandHandler($"relation {subjectId} Predicate {targetId}", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        _myceliumMock.Verify(b => b.CreateRelationshipAsync(subjectId, predicateId, targetId), Times.Once);
        Assert.Contains("Created Relationship", _writer.ToString());
    }

    [Fact]
    public async Task CreateRelation_DisplaysNamesInOutput()
    {
        var subjectId = Guid.NewGuid();
        var predicateId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var relationshipId = Guid.NewGuid();

        var things = JsonSerializer.Deserialize<JsonElement>(
            $"[{{\"Id\":\"{subjectId}\",\"Name\":\"Alice\"}},{{\"Id\":\"{predicateId}\",\"Name\":\"likes\"}},{{\"Id\":\"{targetId}\",\"Name\":\"Bob\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var json = JsonSerializer.Deserialize<JsonElement>($"{{\"Id\":\"{relationshipId}\"}}");
        _myceliumMock.Setup(b => b.CreateRelationshipAsync(subjectId, predicateId, targetId)).ReturnsAsync(json);

        var handler = new CreateCommandHandler("relation Alice likes Bob", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        var output = _writer.ToString();
        Assert.Contains("Alice", output);
        Assert.Contains("likes", output);
        Assert.Contains("Bob", output);
    }

    [Fact]
    public async Task CreateProperty_InvalidThingName_ShowsError()
    {
        var things = JsonSerializer.Deserialize<JsonElement>("[]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var handler = new CreateCommandHandler("property NonExistent TestProp System.String Value", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        var output = _writer.ToString();
        Assert.Contains("Error", output);
    }

    [Fact]
    public async Task CreateProperty_ThreeArgs_ShowsUsage()
    {
        var handler = new CreateCommandHandler("property arg1 arg2 arg3", _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);

        Assert.Contains("Usage:", _writer.ToString());
    }
}
