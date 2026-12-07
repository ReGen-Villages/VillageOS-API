using System.Text.Json;
using System.Text.Json.Nodes;
using Moq;
using Xunit;

namespace vos.Taproot.Tests;

public class FindCommandHandlerTests
{
    private readonly Mock<MyceliumClient> _myceliumMock;
    private readonly StringWriter _writer;

    public FindCommandHandlerTests()
    {
        _myceliumMock = new Mock<MyceliumClient>("https://localhost:7243") { CallBase = false };
        _writer = new StringWriter();
        ThePlatformSelecting.Answers(_myceliumMock, () => _held, () => _named);
    }

    private string _held = "[]";
    private string _named = "[]";

    private void TheThingHolds(JsonElement relationships) => _held = relationships.GetRawText();

    private void TheFarEndsAreNamed(JsonElement things) => _named = things.GetRawText();

    private async Task ExecuteHandler(string arg)
    {
        var handler = new FindCommandHandler(arg, _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);
    }

    [Fact]
    public async Task Find_NoArgs_ShowsUsage()
    {
        await ExecuteHandler("");

        var output = _writer.ToString();
        Assert.Contains("Usage:", output);
        Assert.Contains("find thing", output);
        Assert.Contains("find relationships", output);
    }

    [Fact]
    public async Task Find_UnknownCommand_ShowsUsage()
    {
        await ExecuteHandler("unknown");

        var output = _writer.ToString();
        Assert.Contains("Usage:", output);
    }

    [Fact]
    public async Task FindThing_NoPattern_ShowsUsage()
    {
        await ExecuteHandler("thing");

        Assert.Contains("Usage: find thing <pattern>", _writer.ToString());
    }

    private void ThePlatformFinds(string part, string json) =>
        _myceliumMock
            .Setup(b => b.GetThingsWithCountAsync(It.Is<ThingListNarrowing>(narrowing => narrowing.NameContains == part && narrowing.Limit == null)))
            .ReturnsAsync(new ListedThings(JsonSerializer.Deserialize<JsonElement>(json), null));

    [Fact]
    public async Task FindThing_NoMatches_ShowsNotFoundMessage()
    {
        ThePlatformFinds("NonExistent", "[]");

        await ExecuteHandler("thing NonExistent");

        Assert.Contains("No things found matching 'NonExistent'", _writer.ToString());
    }

    [Fact]
    public async Task FindThing_WithMatches_ListsWhatThePlatformFoundAndNeverReadsEveryThing()
    {
        var thing1Id = Guid.NewGuid();
        var thing2Id = Guid.NewGuid();
        ThePlatformFinds("Test", $@"[
            {{""Id"":""{thing1Id}"",""Name"":""TestThing1""}},
            {{""Id"":""{thing2Id}"",""Name"":""TestThing2""}}
        ]");

        await ExecuteHandler("thing Test");

        var output = _writer.ToString();
        Assert.Contains("Found 2 thing(s) matching 'Test'", output);
        Assert.DoesNotContain(thing1Id.ToString(), output);
        Assert.Contains("TestThing1", output);
        Assert.DoesNotContain(thing2Id.ToString(), output);
        Assert.Contains("TestThing2", output);
        _myceliumMock.Verify(b => b.GetAllThingsAsync(), Times.Never);
    }

    [Fact]
    public async Task FindThing_SendsThePatternAsTyped_ForThePlatformToMatchWithoutRegardToCase()
    {
        var thingId = Guid.NewGuid();
        ThePlatformFinds("test", $@"[{{""Id"":""{thingId}"",""Name"":""TestThing""}}]");

        await ExecuteHandler("thing test");

        var output = _writer.ToString();
        Assert.Contains("Found 1 thing(s)", output);
        Assert.Contains("TestThing", output);
    }

    [Fact]
    public async Task FindThing_MultiWordPattern_Works()
    {
        var thingId = Guid.NewGuid();
        ThePlatformFinds("Test Thing", $@"[{{""Id"":""{thingId}"",""Name"":""My Test Thing""}}]");

        await ExecuteHandler("thing Test Thing");

        var output = _writer.ToString();
        Assert.Contains("Found 1 thing(s) matching 'Test Thing'", output);
    }

    [Fact]
    public async Task FindThings_Alias_Works()
    {
        var thingId = Guid.NewGuid();
        ThePlatformFinds("Test", $@"[{{""Id"":""{thingId}"",""Name"":""TestThing""}}]");

        await ExecuteHandler("things Test");

        var output = _writer.ToString();
        Assert.Contains("Found 1 thing(s)", output);
    }

    [Fact]
    public async Task FindRelationships_NoThingId_ShowsUsage()
    {
        await ExecuteHandler("relationships");

        Assert.Contains("Usage: find relationships", _writer.ToString());
    }

    [Fact]
    public async Task FindRelationships_InvalidNameOrGuid_ShowsError()
    {
        var things = JsonSerializer.Deserialize<JsonElement>("[]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        await ExecuteHandler("relationships invalid-name");

        Assert.Contains("Error", _writer.ToString());
    }

    [Fact]
    public async Task FindRelationships_WithName_FindsRelationships()
    {
        var thingId = Guid.NewGuid();
        var things = JsonSerializer.Deserialize<JsonElement>($"[{{\"Id\":\"{thingId}\",\"Name\":\"MyThing\"}}]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(things);

        var thingJson = JsonSerializer.Deserialize<JsonElement>($"{{\"Id\":\"{thingId}\",\"Name\":\"MyThing\"}}");
        _myceliumMock.Setup(b => b.GetThingAsync(thingId)).ReturnsAsync(thingJson);

        var emptyRelationships = JsonSerializer.Deserialize<JsonElement>("[]");
        TheThingHolds(emptyRelationships);

        await ExecuteHandler("relationships MyThing");

        Assert.Contains("No relationships found for thing 'MyThing'", _writer.ToString());
    }

    [Fact]
    public async Task FindRelationships_ThingNotFound_ShowsError()
    {
        var thingId = Guid.NewGuid();
        _myceliumMock.Setup(b => b.GetThingAsync(thingId)).ReturnsAsync((JsonElement?)null);

        await ExecuteHandler($"relationships {thingId}");

        Assert.Contains($"Thing {thingId} not found", _writer.ToString());
    }

    [Fact]
    public async Task FindRelationships_NoRelationships_ShowsMessage()
    {
        var thingId = Guid.NewGuid();
        var thingJson = JsonSerializer.Deserialize<JsonElement>($@"{{""Id"":""{thingId}"",""Name"":""TestThing""}}");
        var emptyRelationships = JsonSerializer.Deserialize<JsonElement>("[]");

        _myceliumMock.Setup(b => b.GetThingAsync(thingId)).ReturnsAsync(thingJson);
        TheThingHolds(emptyRelationships);

        await ExecuteHandler($"relationships {thingId}");

        Assert.Contains("No relationships found for thing 'TestThing'", _writer.ToString());
        Assert.DoesNotContain(thingId.ToString(), _writer.ToString());
    }

    [Fact]
    public async Task FindRelationships_AsSubject_ListsOutgoingRelationships()
    {
        var subjectId = Guid.NewGuid();
        var predicateId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var relationshipId = Guid.NewGuid();

        var thingJson = JsonSerializer.Deserialize<JsonElement>($@"{{""Id"":""{subjectId}"",""Name"":""Subject""}}");
        var relationshipsJson = JsonSerializer.Deserialize<JsonElement>($@"[
            {{""Id"":""{relationshipId}"",""SubjectId"":""{subjectId}"",""PredicateId"":""{predicateId}"",""TargetId"":""{targetId}""}}
        ]");

        _myceliumMock.Setup(b => b.GetThingAsync(subjectId)).ReturnsAsync(thingJson);
        TheThingHolds(relationshipsJson);

        await ExecuteHandler($"relationships {subjectId}");

        var output = _writer.ToString();
        Assert.Contains("Relationships for thing 'Subject'", output);
        Assert.DoesNotContain(subjectId.ToString(), output);
        Assert.Contains("As Subject (1)", output);
    }

    [Fact]
    public async Task FindRelationships_AsTarget_ListsIncomingRelationships()
    {
        var subjectId = Guid.NewGuid();
        var predicateId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var relationshipId = Guid.NewGuid();

        var thingJson = JsonSerializer.Deserialize<JsonElement>($@"{{""Id"":""{targetId}"",""Name"":""Target""}}");
        var relationshipsJson = JsonSerializer.Deserialize<JsonElement>($@"[
            {{""Id"":""{relationshipId}"",""SubjectId"":""{subjectId}"",""PredicateId"":""{predicateId}"",""TargetId"":""{targetId}""}}
        ]");

        _myceliumMock.Setup(b => b.GetThingAsync(targetId)).ReturnsAsync(thingJson);
        TheThingHolds(relationshipsJson);

        await ExecuteHandler($"relationships {targetId}");

        var output = _writer.ToString();
        Assert.Contains("Relationships for thing 'Target'", output);
        Assert.DoesNotContain(targetId.ToString(), output);
        Assert.Contains("As Target (1)", output);
    }

    [Fact]
    public async Task FindRelations_Alias_Works()
    {
        var thingId = Guid.NewGuid();
        var thingJson = JsonSerializer.Deserialize<JsonElement>($@"{{""Id"":""{thingId}"",""Name"":""TestThing""}}");
        var emptyRelationships = JsonSerializer.Deserialize<JsonElement>("[]");

        _myceliumMock.Setup(b => b.GetThingAsync(thingId)).ReturnsAsync(thingJson);
        TheThingHolds(emptyRelationships);

        await ExecuteHandler($"relations {thingId}");

        Assert.Contains("No relationships found", _writer.ToString());
    }

    [Fact]
    public async Task FindThing_WithShowGuidsFlag_ShowsGuids()
    {
        var thingId = Guid.NewGuid();
        ThePlatformFinds("Test", $@"[{{""Id"":""{thingId}"",""Name"":""TestThing""}}]");

        await ExecuteHandler("thing Test --showguids");

        var output = _writer.ToString();
        Assert.Contains("TestThing", output);
        Assert.Contains(thingId.ToString(), output);
    }

    [Fact]
    public async Task FindThing_WithoutShowGuidsFlag_HidesGuids()
    {
        var thingId = Guid.NewGuid();
        ThePlatformFinds("Test", $@"[{{""Id"":""{thingId}"",""Name"":""TestThing""}}]");

        await ExecuteHandler("thing Test");

        var output = _writer.ToString();
        Assert.Contains("TestThing", output);
        Assert.DoesNotContain(thingId.ToString(), output);
    }

    [Fact]
    public async Task FindRelationships_WithShowGuidsFlag_ShowsGuids()
    {
        var subjectId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var relationshipId = Guid.NewGuid();

        var thingsJson = JsonSerializer.Deserialize<JsonElement>(
            $@"[{{""Id"":""{subjectId}"",""Name"":""Subject""}},{{""Id"":""{targetId}"",""Name"":""Target""}}]");
        var thingJson = JsonSerializer.Deserialize<JsonElement>($@"{{""Id"":""{subjectId}"",""Name"":""Subject""}}");
        var relationshipsJson = JsonSerializer.Deserialize<JsonElement>($@"[
            {{""Id"":""{relationshipId}"",""SubjectId"":""{subjectId}"",""TargetId"":""{targetId}"",""Name"":""Predicate""}}
        ]");

        TheFarEndsAreNamed(thingsJson);
        _myceliumMock.Setup(b => b.GetThingAsync(subjectId)).ReturnsAsync(thingJson);
        TheThingHolds(relationshipsJson);

        await ExecuteHandler($"relationships {subjectId} --showguids");

        var output = _writer.ToString();
        Assert.Contains("Subject", output);
        Assert.Contains("Target", output);
        Assert.Contains(subjectId.ToString(), output);
        Assert.Contains(targetId.ToString(), output);
        Assert.Contains(relationshipId.ToString(), output);
    }

    [Fact]
    public async Task FindRelationships_WithoutShowGuidsFlag_HidesGuids()
    {
        var subjectId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var relationshipId = Guid.NewGuid();

        var thingsJson = JsonSerializer.Deserialize<JsonElement>(
            $@"[{{""Id"":""{subjectId}"",""Name"":""Subject""}},{{""Id"":""{targetId}"",""Name"":""Target""}}]");
        var thingJson = JsonSerializer.Deserialize<JsonElement>($@"{{""Id"":""{subjectId}"",""Name"":""Subject""}}");
        var relationshipsJson = JsonSerializer.Deserialize<JsonElement>($@"[
            {{""Id"":""{relationshipId}"",""SubjectId"":""{subjectId}"",""TargetId"":""{targetId}"",""Name"":""Predicate""}}
        ]");

        TheFarEndsAreNamed(thingsJson);
        _myceliumMock.Setup(b => b.GetThingAsync(subjectId)).ReturnsAsync(thingJson);
        TheThingHolds(relationshipsJson);

        await ExecuteHandler($"relationships {subjectId}");

        var output = _writer.ToString();
        Assert.Contains("Subject", output);
        Assert.Contains("Target", output);
        Assert.DoesNotContain(relationshipId.ToString(), output);
    }

    [Fact]
    public async Task FindThing_NonArrayResponse_ShowsNotFound()
    {
        ThePlatformFinds("Test", "{}");

        await ExecuteHandler("thing Test");

        var output = _writer.ToString();
        Assert.Contains("No things found", output);
    }

    [Fact]
    public async Task FindThing_EmptyPattern_ShowsUsage()
    {
        await ExecuteHandler("thing");

        Assert.Contains("Usage: find thing <pattern>", _writer.ToString());
    }

    [Fact]
    public async Task FindThing_PartialMatch_FindsThings()
    {
        ThePlatformFinds("Sensor", $@"[
            {{""Id"":""{Guid.NewGuid()}"",""Name"":""TemperatureSensor""}},
            {{""Id"":""{Guid.NewGuid()}"",""Name"":""PressureSensor""}}
        ]");

        await ExecuteHandler("thing Sensor");

        var output = _writer.ToString();
        Assert.Contains("Found 2 thing(s)", output);
        Assert.Contains("TemperatureSensor", output);
        Assert.Contains("PressureSensor", output);
        Assert.DoesNotContain("Motor", output);
    }

    [Fact]
    public async Task FindRelationships_BothSubjectAndTarget_ShowsBothSections()
    {
        var thingId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var rel1Id = Guid.NewGuid();
        var rel2Id = Guid.NewGuid();

        var thingsJson = JsonSerializer.Deserialize<JsonElement>(
            $@"[{{""Id"":""{thingId}"",""Name"":""Center""}},{{""Id"":""{otherId}"",""Name"":""Other""}}]");
        var thingJson = JsonSerializer.Deserialize<JsonElement>($@"{{""Id"":""{thingId}"",""Name"":""Center""}}");
        var relationshipsJson = JsonSerializer.Deserialize<JsonElement>($@"[
            {{""Id"":""{rel1Id}"",""SubjectId"":""{thingId}"",""TargetId"":""{otherId}"",""Name"":""outgoing""}},
            {{""Id"":""{rel2Id}"",""SubjectId"":""{otherId}"",""TargetId"":""{thingId}"",""Name"":""incoming""}}
        ]");

        TheFarEndsAreNamed(thingsJson);
        _myceliumMock.Setup(b => b.GetThingAsync(thingId)).ReturnsAsync(thingJson);
        TheThingHolds(relationshipsJson);

        await ExecuteHandler($"relationships {thingId}");

        var output = _writer.ToString();
        Assert.Contains("As Subject (1)", output);
        Assert.Contains("As Target (1)", output);
        Assert.Contains("outgoing", output);
        Assert.Contains("incoming", output);
    }

    [Fact]
    public async Task FindRelationships_ReadsOnlyTheThingsOwnRelationshipsAndTheThingsTheyName()
    {
        var thingId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var predicateId = Guid.NewGuid();
        var elsewhere = Guid.NewGuid();
        _myceliumMock.Setup(b => b.GetThingAsync(thingId))
            .ReturnsAsync(JsonSerializer.Deserialize<JsonElement>($@"{{""Id"":""{thingId}"",""Name"":""Center""}}"));
        TheThingHolds(JsonSerializer.Deserialize<JsonElement>($@"[
            {{""Id"":""{Guid.NewGuid()}"",""SubjectId"":""{thingId}"",""PredicateId"":""{predicateId}"",""TargetId"":""{otherId}""}},
            {{""Id"":""{Guid.NewGuid()}"",""SubjectId"":""{elsewhere}"",""PredicateId"":""{predicateId}"",""TargetId"":""{elsewhere}""}}
        ]"));
        TheFarEndsAreNamed(JsonSerializer.Deserialize<JsonElement>($@"[
            {{""Id"":""{otherId}"",""Name"":""Other""}},{{""Id"":""{predicateId}"",""Name"":""feeds""}},{{""Id"":""{elsewhere}"",""Name"":""Elsewhere""}}
        ]"));

        await ExecuteHandler($"relationships {thingId}");

        var output = _writer.ToString();
        Assert.Contains("As Subject (1)", output);
        Assert.Contains("Center --[feeds]--> Other", output);
        Assert.DoesNotContain("Elsewhere", output);
        _myceliumMock.Verify(b => b.GetAllRelationshipsAsync(), Times.Never);
        _myceliumMock.Verify(b => b.GetAllThingsAsync(), Times.Never);
        var selectors = _myceliumMock.Invocations
            .Where(call => call.Method.Name == nameof(MyceliumClient.ReadSelectionAsync))
            .Select(call => (JsonNode)call.Arguments[0]).ToList();
        Assert.Equal(2, selectors.Count);
        Assert.Equal([thingId.ToString()], selectors[0]["ids"]!.AsArray().Select(id => id!.GetValue<string>()));
        Assert.Equal(
            new[] { otherId.ToString(), predicateId.ToString() }.Order(),
            selectors[1]["ids"]!.AsArray().Select(id => id!.GetValue<string>()).Order());
    }

    [Fact]
    public async Task FindRelationships_MultipleAsSubject_ListsAll()
    {
        var subjectId = Guid.NewGuid();
        var target1Id = Guid.NewGuid();
        var target2Id = Guid.NewGuid();

        var thingsJson = JsonSerializer.Deserialize<JsonElement>(
            $@"[{{""Id"":""{subjectId}"",""Name"":""Subject""}},{{""Id"":""{target1Id}"",""Name"":""Target1""}},{{""Id"":""{target2Id}"",""Name"":""Target2""}}]");
        var thingJson = JsonSerializer.Deserialize<JsonElement>($@"{{""Id"":""{subjectId}"",""Name"":""Subject""}}");
        var relationshipsJson = JsonSerializer.Deserialize<JsonElement>($@"[
            {{""Id"":""{Guid.NewGuid()}"",""SubjectId"":""{subjectId}"",""TargetId"":""{target1Id}"",""Name"":""likes""}},
            {{""Id"":""{Guid.NewGuid()}"",""SubjectId"":""{subjectId}"",""TargetId"":""{target2Id}"",""Name"":""owns""}}
        ]");

        TheFarEndsAreNamed(thingsJson);
        _myceliumMock.Setup(b => b.GetThingAsync(subjectId)).ReturnsAsync(thingJson);
        TheThingHolds(relationshipsJson);

        await ExecuteHandler($"relationships {subjectId}");

        var output = _writer.ToString();
        Assert.Contains("As Subject (2)", output);
        Assert.Contains("likes", output);
        Assert.Contains("owns", output);
        Assert.Contains("Target1", output);
        Assert.Contains("Target2", output);
    }

    [Fact]
    public async Task FindRelationships_ApiThrowsException_ShowsError()
    {
        var thingId = Guid.NewGuid();
        var thingJson = JsonSerializer.Deserialize<JsonElement>($@"{{""Id"":""{thingId}"",""Name"":""Test""}}");

        _myceliumMock.Setup(b => b.GetThingAsync(thingId)).ReturnsAsync(thingJson);
        _myceliumMock.Setup(b => b.ReadSelectionAsync(It.IsAny<JsonNode>())).ThrowsAsync(new HttpRequestException("Connection failed"));

        await ExecuteHandler($"relationships {thingId}");

        var output = _writer.ToString();
        Assert.Contains("Error", output);
    }
}
