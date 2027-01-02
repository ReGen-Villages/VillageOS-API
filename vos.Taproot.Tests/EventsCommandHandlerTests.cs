using FluentAssertions;
using Moq;
using Xunit;
using vos.Tests.Shared;
using static vos.Taproot.Tests.BrokerAnswers;

namespace vos.Taproot.Tests;

public class EventsCommandHandlerTests
{
    private readonly Mock<MyceliumClient> _myceliumMock = new("https://localhost:7243") { CallBase = false };
    private readonly StringWriter _writer = new();
    private static readonly DateTime Noon = new(2026, 9, 20, 12, 0, 0);

    private Task<bool> Execute(string arg) =>
        CommandHandler.RunAsync(new EventsCommandHandler(arg, _writer, _myceliumMock.Object, () => Noon).ExecuteAsync, _writer);

    [Fact]
    public async Task Execute_WithoutWatch_ShowsUsage()
    {
        await Execute("");
        await Execute("listen");

        _writer.ToString().Should().Contain("Usage:").And.Contain("events watch");
    }

    [Fact]
    public async Task Watch_PrintsEachEventWithItsTimeNameAndPayloadAndCountsThem()
    {
        _myceliumMock.Setup(c => c.WatchEventsAsync(It.IsAny<CancellationToken>()))
            .Returns(Events(new ServerSentEvent("ThingCreated", "{\"Id\":\"a\"}"), new ServerSentEvent("PropertyChanged", "{\"Id\":\"b\"}")));

        await TestCulture.InAsync(TestCulture.DottedTime, () => Execute("watch --for=5"));

        _writer.ToString().Should().Be(
            "12:00:00  ThingCreated  {\"Id\":\"a\"}\n"
            + "12:00:00  PropertyChanged  {\"Id\":\"b\"}\n"
            + "Watched 2 event(s) in 5 s.\n");
    }

    [Fact]
    public async Task Bug9067_Watch_EndsWhenTheWindowClosesSaysWhenNothingArrivedAndIsReportedSucceeded()
    {
        _myceliumMock.Setup(c => c.WatchEventsAsync(It.IsAny<CancellationToken>()))
            .Returns((CancellationToken token) => EndlessAfter(token));

        var succeeded = await Execute("watch --for=1");

        succeeded.Should().BeTrue();
        _writer.ToString().Should().Be("Nothing happened in 1 s.\n");
    }

    [Fact]
    public async Task Watch_WhenTheStreamCannotBeOpened_WritesTheOperatorMessage()
    {
        _myceliumMock.Setup(c => c.WatchEventsAsync(It.IsAny<CancellationToken>()))
            .Returns(Throwing(new HttpRequestException("offline")));

        await Execute("watch");

        _writer.ToString().Should().Contain("Error:").And.Contain("offline").And.NotContain("Nothing happened");
    }

    private static async IAsyncEnumerable<ServerSentEvent> Throwing(Exception exception)
    {
        await Task.Yield();
        throw exception;
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }
}
