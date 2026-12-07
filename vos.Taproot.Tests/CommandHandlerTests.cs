using System.Security.Authentication;
using System.Text.Json;
using Moq;
using Xunit;

namespace vos.Taproot.Tests;

public class CommandHandlerTests
{
    private readonly Mock<MyceliumClient> _myceliumMock;
    private const string MyceliumUrl = "https://localhost:7243";

    public CommandHandlerTests()
    {
        _myceliumMock = new Mock<MyceliumClient>(MyceliumUrl) { CallBase = false };
    }

    private CommandHandler CreateHandler(StringReader reader, StringWriter writer, bool interactiveMode = false)
    {
        return new CommandHandler(reader, writer, _myceliumMock.Object, MyceliumUrl, interactiveMode);
    }

    [Fact]
    public void ShowHelp_DisplaysAllCommands()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer);

        handler.ShowHelp();

        var output = writer.ToString();
        Assert.Contains("Available commands:", output);
        Assert.Contains("create thing", output);
        Assert.Contains("delete thing", output);
        Assert.Contains("delete relationship", output);
        Assert.Contains("delete property", output);
        Assert.Contains("find thing", output);
        Assert.Contains("find relationships", output);
        Assert.Contains("get thing", output);
        Assert.Contains("list things [--type=<kind>]", output);
        Assert.Contains("--count", output);
        Assert.Contains("set", output);
        Assert.Contains("serialize", output);
        Assert.Contains("deserialize", output);
        Assert.Contains("plant", output);
        Assert.Contains("seed", output);
        Assert.Contains("help", output);
        Assert.Contains("exit", output);
        Assert.Contains("logs tail", output);
        Assert.Contains("logs follow", output);
        Assert.Contains("logs download", output);
        Assert.Contains("events watch", output);
        Assert.Contains("requests latest", output);
        Assert.Contains("requests show", output);
    }

    [Fact]
    public async Task HandleCommandAsync_Events_IsRoutedToTheEventsHandler()
    {
        var writer = new StringWriter();
        var handler = CreateHandler(new StringReader(""), writer);
        _myceliumMock.Setup(c => c.WatchEventsAsync(It.IsAny<CancellationToken>())).Returns(OneEvent());

        await handler.HandleCommandAsync("events", "watch --for=1");

        Assert.DoesNotContain("Unknown command", writer.ToString());
        Assert.Contains("ThingCreated", writer.ToString());
    }

    private static async IAsyncEnumerable<ServerSentEvent> OneEvent()
    {
        await Task.Yield();
        yield return new ServerSentEvent("ThingCreated", "{}");
    }

    [Fact]
    public async Task HandleCommandAsync_Call_IsRoutedToTheCallHandler()
    {
        var writer = new StringWriter();
        var handler = CreateHandler(new StringReader(""), writer);
        _myceliumMock.Setup(c => c.PostToEndpointAsync("echo", "{}")).ReturnsAsync("answered");

        await handler.HandleCommandAsync("call", "endpoint echo {}");

        Assert.DoesNotContain("Unknown command", writer.ToString());
        Assert.Contains("answered", writer.ToString());
    }

    [Fact]
    public void ShowHelp_ListsTheCallCommands()
    {
        var writer = new StringWriter();
        CreateHandler(new StringReader(""), writer).ShowHelp();

        Assert.Contains("call endpoint", writer.ToString());
        Assert.Contains("call service", writer.ToString());
    }

    [Fact]
    public void ShowHelp_ListsTheRetryCommand()
    {
        var writer = new StringWriter();
        CreateHandler(new StringReader(""), writer).ShowHelp();

        Assert.Contains("retry call <recordId> [reason]", writer.ToString());
    }

    [Fact]
    public async Task HandleCommandAsync_Retry_IsRoutedToTheRetryHandler()
    {
        var writer = new StringWriter();
        var handler = CreateHandler(new StringReader(""), writer);

        await handler.HandleCommandAsync("retry", "call not-an-id");

        Assert.DoesNotContain("Unknown command", writer.ToString());
        Assert.Contains("not a record identifier", writer.ToString());
    }

    [Fact]
    public void ShowHelp_ListsTheActiveAccountsCommand()
    {
        var writer = new StringWriter();
        CreateHandler(new StringReader(""), writer).ShowHelp();

        Assert.Contains("user active", writer.ToString());
    }

    [Fact]
    public async Task HandleCommandAsync_Pipeline_IsRoutedToThePipelineHandler()
    {
        var writer = new StringWriter();
        var handler = CreateHandler(new StringReader(""), writer);

        await handler.HandleCommandAsync("pipeline", "cancel not-an-id");

        Assert.DoesNotContain("Unknown command", writer.ToString());
        Assert.Contains("Usage: pipeline cancel", writer.ToString());
    }

    [Fact]
    public void ShowHelp_ListsThePipelineCommands()
    {
        var writer = new StringWriter();
        CreateHandler(new StringReader(""), writer).ShowHelp();

        Assert.Contains("pipeline run", writer.ToString());
        Assert.Contains("pipeline history", writer.ToString());
    }

    [Fact]
    public async Task HandleCommandAsync_Logs_IsRoutedToTheLogsHandler()
    {
        var writer = new StringWriter();
        var handler = CreateHandler(new StringReader(""), writer);
        _myceliumMock.Setup(c => c.GetLogTailAsync(null, null))
            .ReturnsAsync(JsonDocument.Parse("{\"file\":\"mycelium.log\",\"lines\":[\"a line\"]}").RootElement);

        await handler.HandleCommandAsync("logs", "tail");

        Assert.DoesNotContain("Unknown command", writer.ToString());
        Assert.Contains("a line", writer.ToString());
    }

    [Fact]
    public async Task HandleCommandAsync_Requests_IsRoutedToTheRequestsHandler()
    {
        var writer = new StringWriter();
        var handler = CreateHandler(new StringReader(""), writer);
        _myceliumMock.Setup(c => c.GetLatestRequestsAsync(null, null)).ReturnsAsync(JsonDocument.Parse("[]").RootElement);

        await handler.HandleCommandAsync("requests", "latest");

        Assert.DoesNotContain("Unknown command", writer.ToString());
        Assert.Contains("No requests in the last day.", writer.ToString());
    }

    [Fact]
    public async Task Bug9067_AnUnknownCommand_IsReportedFailedWithOneErrorLine()
    {
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        var reports = RecordReports();
        var writer = new StringWriter();

        await CreateHandler(new StringReader("unknowncommand\nexit\n"), writer).RunAsync();

        Assert.Contains(("action", "unknowncommand", false), reports);
        Assert.Contains("Error: Unknown command; type help for list of commands.", writer.ToString());
    }

    [Fact]
    public async Task Bug9067_ClearWithoutModel_IsReportedFailedWithErrorBeforeTheUsage()
    {
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        var reports = RecordReports();
        var writer = new StringWriter();

        await CreateHandler(new StringReader("clear things\nexit\n"), writer).RunAsync();

        Assert.Contains(("action", "clear things", false), reports);
        Assert.Contains("Error: Usage: clear model", writer.ToString());
        _myceliumMock.Verify(b => b.ClearModelAsync(), Times.Never);
    }

    [Fact]
    public async Task HandleCommandAsync_Create_DelegatesToCreateCommandHandler()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer);
        var thingId = Guid.NewGuid();
        var json = JsonSerializer.Deserialize<JsonElement>($@"{{""id"":""{thingId}"",""name"":""TestThing""}}");
        _myceliumMock.Setup(b => b.CreateThingAsync("TestThing", false)).ReturnsAsync(json);

        await handler.HandleCommandAsync("create", "thing TestThing");

        _myceliumMock.Verify(b => b.CreateThingAsync("TestThing", false), Times.Once);
    }

    [Fact]
    public async Task HandleCommandAsync_List_DelegatesToListCommandHandler()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer);
        var thingsArray = JsonSerializer.Deserialize<JsonElement>("[]");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(thingsArray);

        await handler.HandleCommandAsync("list", "things");

        _myceliumMock.Verify(b => b.GetAllThingsAsync(), Times.Once);
    }

    [Fact]
    public async Task HandleCommandAsync_Delete_DelegatesToDeleteCommandHandler()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer);
        var thingId = Guid.NewGuid();
        _myceliumMock.Setup(b => b.DeleteThingAsync(thingId)).ReturnsAsync(true);

        await handler.HandleCommandAsync("delete", $"thing {thingId}");

        _myceliumMock.Verify(b => b.DeleteThingAsync(thingId), Times.Once);
    }

    [Fact]
    public async Task HandleCommandAsync_Get_DelegatesToGetCommandHandler()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer);
        var thingId = Guid.NewGuid();
        var json = JsonSerializer.Deserialize<JsonElement>($@"{{""Id"":""{thingId}"",""Name"":""TestThing""}}");
        _myceliumMock.Setup(b => b.GetThingAsync(thingId)).ReturnsAsync(json);

        await handler.HandleCommandAsync("get", $"thing {thingId}");

        _myceliumMock.Verify(b => b.GetThingAsync(thingId), Times.Once);
    }

    [Fact]
    public async Task HandleCommandAsync_Find_DelegatesToFindCommandHandler()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer);
        _myceliumMock.Setup(b => b.GetThingsWithCountAsync(It.IsAny<ThingListNarrowing>()))
            .ReturnsAsync(new ListedThings(JsonSerializer.Deserialize<JsonElement>("[]"), null));

        await handler.HandleCommandAsync("find", "thing Test");

        _myceliumMock.Verify(b => b.GetThingsWithCountAsync(It.Is<ThingListNarrowing>(narrowing => narrowing.NameContains == "Test")), Times.Once);
    }

    [Fact]
    public async Task HandleCommandAsync_Pwd_DelegatesToFileSystemCommandHandler()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer);

        await handler.HandleCommandAsync("pwd", null);

        var output = writer.ToString();
        Assert.Contains("Current directory:", output);
    }

    [Fact]
    public async Task HandleCommandAsync_Plant_IsAliasForDeserialize()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer);

        await handler.HandleCommandAsync("plant", "");

        var output = writer.ToString();
        Assert.Contains("Usage:", output);
    }

    [Fact]
    public async Task HandleCommandAsync_Seed_IsAliasForSerialize()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer);
        var modelJson = @"{""things"":[],""relationships"":[]}";
        _myceliumMock.Setup(b => b.GetModelJsonAsync()).ReturnsAsync(modelJson);

        await handler.HandleCommandAsync("seed", "");

        var output = writer.ToString();
        _myceliumMock.Verify(b => b.GetModelJsonAsync(), Times.Once);
    }

    [Fact]
    public async Task RunAsync_Exit_StopsLoop()
    {
        var reader = new StringReader("exit\n");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        var handler = CreateHandler(reader, writer);

        await handler.RunAsync();

        var output = writer.ToString();
        Assert.Contains("VillageOS CLI", output);
        Assert.Contains("Connected to Mycelium", output);
    }

    [Fact]
    public async Task RunAsync_Help_DisplaysHelpMessage()
    {
        var reader = new StringReader("help\nexit\n");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        var handler = CreateHandler(reader, writer);

        await handler.RunAsync();

        var output = writer.ToString();
        Assert.Contains("Available commands:", output);
    }

    [Fact]
    public async Task RunAsync_EmptyInput_ContinuesLoop()
    {
        var reader = new StringReader("\n\nexit\n");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        var handler = CreateHandler(reader, writer);

        await handler.RunAsync();

        Assert.Contains("VillageOS CLI", writer.ToString());
    }

    [Fact]
    public async Task RunAsync_ExceptionInHandler_DisplaysError()
    {
        var reader = new StringReader("create thing TestThing\nexit\n");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        _myceliumMock.Setup(b => b.CreateThingAsync(It.IsAny<string>(), It.IsAny<bool>())).ThrowsAsync(new InvalidOperationException("Test error"));
        var handler = CreateHandler(reader, writer);

        await handler.RunAsync();

        var output = writer.ToString();
        Assert.Contains("Error:", output);
    }

    private List<(string Kind, string? Description, bool? Succeeded)> RecordReports()
    {
        var reports = new List<(string, string?, bool?)>();
        _myceliumMock.Setup(b => b.ReportActivityAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<bool?>()))
            .Callback<string, string?, bool?>((kind, description, succeeded) => reports.Add((kind, description, succeeded)))
            .Returns(Task.CompletedTask);
        return reports;
    }

    [Fact]
    public async Task RunAsync_ReportsTheSessionAndEveryCommandInTheOrderTheyHappened()
    {
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(JsonDocument.Parse("[]").RootElement);
        var reports = RecordReports();

        await CreateHandler(new StringReader("list things\nhelp\nexit\n"), new StringWriter()).RunAsync();

        Assert.Equal(
            [("sign-in", null, null), ("action", "list things", true), ("sign-out", null, null)],
            reports);
    }

    [Fact]
    public async Task RunAsync_ACommandThatThrowsIsReportedAsFailed()
    {
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        _myceliumMock.Setup(b => b.ClearModelAsync()).ThrowsAsync(new InvalidOperationException("Test error"));
        var reports = RecordReports();

        await CreateHandler(new StringReader("clear model\nexit\n"), new StringWriter()).RunAsync();

        Assert.Contains(("action", "clear model", false), reports);
    }

    [Fact]
    public async Task Bug8569_AHandlerCommandThatThrows_IsReportedFailedAndPrintsOneErrorLine()
    {
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        _myceliumMock.Setup(b => b.CreateThingAsync("Pump", false))
            .ThrowsAsync(new InvalidOperationException("the name is taken"));
        var reports = RecordReports();
        var writer = new StringWriter();

        await CreateHandler(new StringReader("create thing Pump\nexit\n"), writer).RunAsync();

        Assert.Contains(("action", "create thing Pump", false), reports);
        Assert.Single(writer.ToString().Split('\n'), line => line.Contains("Error:"));
        Assert.Contains("Error: " + OperatorMessage.For(new InvalidOperationException("the name is taken")), writer.ToString());
    }

    [Fact]
    public async Task Bug8569_ACommandThatReturns_IsReportedSucceeded()
    {
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(JsonDocument.Parse("[]").RootElement);
        var reports = RecordReports();

        await CreateHandler(new StringReader("list things\nexit\n"), new StringWriter()).RunAsync();

        Assert.Contains(("action", "list things", true), reports);
    }

    [Fact]
    public async Task Bug8569_ACommandToABrokerThatCannotBeReached_PrintsErrorAndTheReason()
    {
        var unreachable = new HttpRequestException("Connection refused");
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        _myceliumMock.Setup(b => b.ClearModelAsync()).ThrowsAsync(unreachable);
        var writer = new StringWriter();

        await CreateHandler(new StringReader("clear model\nexit\n"), writer).RunAsync();

        Assert.Contains("Error: " + OperatorMessage.For(unreachable), writer.ToString());
        Assert.DoesNotContain("Error communicating with Mycelium", writer.ToString());
    }

    [Fact]
    public async Task RunAsync_ACommandCarryingASecretIsReportedMasked()
    {
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        var reports = RecordReports();

        await CreateHandler(new StringReader("set Gateway accessToken abc\nexit\n"), new StringWriter()).RunAsync();

        Assert.Contains(reports, report => report.Description == "set Gateway accessToken ****");
        Assert.DoesNotContain(reports, report => report.Description?.Contains("abc") == true);
    }

    [Fact]
    public async Task RunAsync_AReportThatFailsLeavesTheCommandsOutputAlone()
    {
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(JsonDocument.Parse("[]").RootElement);
        var withReports = new StringWriter();
        RecordReports();
        await CreateHandler(new StringReader("list things\nexit\n"), withReports).RunAsync();

        _myceliumMock.Setup(b => b.ReportActivityAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<bool?>()))
            .ThrowsAsync(new HttpRequestException("Forbidden"));
        var withRefusedReports = new StringWriter();
        await CreateHandler(new StringReader("list things\nexit\n"), withRefusedReports).RunAsync();

        Assert.Equal(withReports.ToString(), withRefusedReports.ToString());
    }

    [Fact]
    public async Task RunAsync_MyceliumConnectionFailure_ShowsWarning()
    {
        var reader = new StringReader("exit\n");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.GetTokenAsync()).ThrowsAsync(new HttpRequestException("Connection refused"));
        var handler = CreateHandler(reader, writer);

        await handler.RunAsync();

        var output = writer.ToString();
        Assert.Contains("Warning:", output);
        Assert.Contains("Could not connect to Mycelium", output);
    }

    private static HttpRequestException RefusedCertificate() => new(
        "The SSL connection could not be established, see inner exception.",
        new AuthenticationException(
            "The remote certificate is invalid because of errors in the certificate chain: UntrustedRoot"));

    [Fact]
    public async Task RunAsync_RefusedCertificateAtStartup_ShowsTheReason()
    {
        var reader = new StringReader("exit\n");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.GetTokenAsync()).ThrowsAsync(RefusedCertificate());
        var handler = CreateHandler(reader, writer);

        await handler.RunAsync();

        Assert.Contains("The remote certificate is invalid", writer.ToString());
    }

    [Fact]
    public async Task RunAsync_RefusedCertificateOnACommand_ShowsTheReason()
    {
        var reader = new StringReader("list things\nexit\n");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ThrowsAsync(RefusedCertificate());
        var handler = CreateHandler(reader, writer);

        await handler.RunAsync();

        Assert.Contains("The remote certificate is invalid", writer.ToString());
    }

    [Theory]
    [InlineData("CREATE thing Test")]
    [InlineData("LIST things")]
    public async Task RunAsync_CommandsAreCaseInsensitive(string input)
    {
        var reader = new StringReader($"{input}\nexit\n");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        var thingId = Guid.NewGuid();
        var json = JsonSerializer.Deserialize<JsonElement>($@"{{""id"":""{thingId}"",""name"":""Test""}}");
        _myceliumMock.Setup(b => b.CreateThingAsync(It.IsAny<string>(), It.IsAny<bool>())).ReturnsAsync(json);
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(JsonSerializer.Deserialize<JsonElement>("[]"));
        var handler = CreateHandler(reader, writer);

        await handler.RunAsync();

        Assert.DoesNotContain("Unknown command", writer.ToString());
    }

    [Fact]
    public async Task HandleCommandAsync_Shutdown_CallsMyceliumShutdown()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.ShutdownMyceliumAsync()).Returns(Task.CompletedTask);
        var handler = CreateHandler(reader, writer);

        await handler.HandleCommandAsync("shutdown", null);

        _myceliumMock.Verify(b => b.ShutdownMyceliumAsync(), Times.Once);
        Assert.Contains("Mycelium shutdown initiated", writer.ToString());
    }

    [Fact]
    public async Task Bug9067_AShutdownTheBrokerRefuses_IsReportedFailedAndDoesNotSayItStarted()
    {
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        _myceliumMock.Setup(b => b.ShutdownMyceliumAsync()).ThrowsAsync(
            new HttpRequestException("403 Forbidden", inner: null, System.Net.HttpStatusCode.Forbidden));
        var reports = RecordReports();
        var writer = new StringWriter();

        await CreateHandler(new StringReader("shutdown\nexit\n"), writer).RunAsync();

        Assert.Contains(("action", "shutdown", false), reports);
        Assert.Contains("Error: Failed to initiate Mycelium shutdown: 403 Forbidden", writer.ToString());
        Assert.DoesNotContain("shutdown initiated", writer.ToString());
    }

    [Fact]
    public async Task Bug9067_AShutdownWhoseConnectionDrops_SaysItStartedAndIsReportedSucceeded()
    {
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        _myceliumMock.Setup(b => b.ShutdownMyceliumAsync()).ThrowsAsync(new HttpRequestException("Connection closed"));
        var reports = RecordReports();
        var writer = new StringWriter();

        await CreateHandler(new StringReader("shutdown\nexit\n"), writer).RunAsync();

        Assert.Contains(("action", "shutdown", true), reports);
        Assert.Contains("Mycelium shutdown initiated (connection closed)", writer.ToString());
    }

    [Fact]
    public async Task HandleCommandAsync_ClearModel_ClearsModel()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.ClearModelAsync()).Returns(Task.CompletedTask);
        var handler = CreateHandler(reader, writer);

        await handler.HandleCommandAsync("clear", "model");

        _myceliumMock.Verify(b => b.ClearModelAsync(), Times.Once);
        Assert.Contains("Model cleared", writer.ToString());
    }

    [Fact]
    public async Task HandleCommandAsync_Clear_WithoutModel_ShowsUsage()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer);

        await handler.HandleCommandAsync("clear", "");

        Assert.Contains("Usage: clear model", writer.ToString());
    }

    [Fact]
    public async Task HandleCommandAsync_Clear_WithInvalidArg_ShowsUsage()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer);

        await handler.HandleCommandAsync("clear", "invalid");

        Assert.Contains("Usage: clear model", writer.ToString());
    }

    [Fact]
    public void Constructor_WithInteractiveModeTrue_AcceptsParameter()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();

        var handler = CreateHandler(reader, writer, interactiveMode: true);

        Assert.NotNull(handler);
    }

    [Fact]
    public void Constructor_WithInteractiveModeFalse_AcceptsParameter()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();

        var handler = CreateHandler(reader, writer, interactiveMode: false);

        Assert.NotNull(handler);
    }

    [Fact]
    public void Constructor_WithoutInteractiveMode_DefaultsToFalse()
    {
        var reader = new StringReader("");
        var writer = new StringWriter();

        var handler = new CommandHandler(reader, writer, _myceliumMock.Object, MyceliumUrl);

        Assert.NotNull(handler);
    }

    [Fact]
    public async Task RunAsync_NonInteractiveMode_WritesPromptToWriter()
    {
        var reader = new StringReader("exit\n");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        var handler = CreateHandler(reader, writer, interactiveMode: false);

        await handler.RunAsync();

        var output = writer.ToString();
        Assert.Contains("> ", output);
    }

    [Fact]
    public async Task RunAsync_NonInteractiveMode_ReadsFromTextReader()
    {
        var reader = new StringReader("help\nexit\n");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        var handler = CreateHandler(reader, writer, interactiveMode: false);

        await handler.RunAsync();

        var output = writer.ToString();
        Assert.Contains("Available commands:", output);
    }

    [Fact]
    public async Task RunAsync_NonInteractiveMode_ProcessesMultipleCommands()
    {
        var thingId = Guid.NewGuid();
        var json = JsonSerializer.Deserialize<JsonElement>($@"{{""id"":""{thingId}"",""name"":""TestThing""}}");
        _myceliumMock.Setup(b => b.CreateThingAsync("TestThing", false)).ReturnsAsync(json);
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        _myceliumMock.Setup(b => b.GetAllThingsAsync()).ReturnsAsync(JsonSerializer.Deserialize<JsonElement>("[]"));

        var reader = new StringReader("create thing TestThing\nlist things\nexit\n");
        var writer = new StringWriter();
        var handler = CreateHandler(reader, writer, interactiveMode: false);

        await handler.RunAsync();

        _myceliumMock.Verify(b => b.CreateThingAsync("TestThing", false), Times.Once);
        _myceliumMock.Verify(b => b.GetAllThingsAsync(), Times.Once);
    }

    [Fact]
    public async Task RunAsync_NonInteractiveMode_HandlesWhitespaceOnlyLines()
    {
        var reader = new StringReader("   \n\t\n\nexit\n");
        var writer = new StringWriter();
        _myceliumMock.Setup(b => b.GetTokenAsync()).ReturnsAsync("test-token");
        var handler = CreateHandler(reader, writer, interactiveMode: false);

        await handler.RunAsync();

        Assert.Contains("VillageOS CLI", writer.ToString());
    }
}
