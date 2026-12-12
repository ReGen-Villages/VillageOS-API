using System.Text.Json;
using Moq;
using Xunit;
using static vos.Taproot.Tests.BrokerAnswers;

namespace vos.Taproot.Tests;

public class SeedCommandHandlerTests
{
    private readonly Mock<MyceliumClient> _myceliumMock;
    private readonly StringWriter _writer;

    public SeedCommandHandlerTests()
    {
        _myceliumMock = new Mock<MyceliumClient>("https://localhost:7243") { CallBase = false };
        _writer = new StringWriter();
    }

    private async Task ExecuteHandler(string arg)
    {
        var handler = new SeedCommandHandler(arg, _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);
    }

    [Fact]
    public async Task Execute_NoArgs_ShowsUsage()
    {
        await ExecuteHandler("");

        var output = _writer.ToString();
        Assert.Contains("Usage:", output);
        Assert.Contains("seed status", output);
        Assert.Contains("seed list", output);
        Assert.Contains("seed load", output);
        Assert.Contains("seed save", output);
        Assert.Contains("seed reload", output);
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
        _myceliumMock.Setup(b => b.GetSeedStatusAsync()).ReturnsAsync(Parse("{\"loaded\":2}"));

        await ExecuteHandler("status");

        Assert.Contains("loaded", _writer.ToString());
    }

    [Fact]
    public async Task List_NoSeeds_ShowsFriendlyMessage()
    {
        _myceliumMock.Setup(b => b.ListLibrarySeedsAsync()).ReturnsAsync(Parse("[]"));

        await ExecuteHandler("list");

        Assert.Contains("No library seeds found.", _writer.ToString());
    }

    [Fact]
    public async Task List_NotAnArray_ShowsFriendlyMessage()
    {
        _myceliumMock.Setup(b => b.ListLibrarySeedsAsync()).ReturnsAsync(Parse("{}"));

        await ExecuteHandler("list");

        Assert.Contains("No library seeds found.", _writer.ToString());
    }

    [Fact]
    public async Task List_PrintsEachSeedsNameAndSizeFromTheBrokersAnswer()
    {
        _myceliumMock.Setup(b => b.ListLibrarySeedsAsync()).ReturnsAsync(Parse(
            "[{\"name\":\"MarthasVineyard.seed.json\",\"sizeMb\":12.3},{\"name\":\"Submissions.seed.json\",\"sizeMb\":0.4}]"));

        await ExecuteHandler("list");

        var lines = _writer.ToString().Split(Environment.NewLine);
        Assert.Contains("Library seeds:", lines);
        Assert.Contains("  MarthasVineyard.seed.json (12.3 MB)", lines);
        Assert.Contains("  Submissions.seed.json (0.4 MB)", lines);
    }

    [Fact]
    public async Task Load_NoArg_ShowsUsage()
    {
        await ExecuteHandler("load");

        Assert.Contains("Usage:", _writer.ToString());
    }

    [Fact]
    public async Task Load_DelegatesToMycelium_PrintsConfirmation()
    {
        _myceliumMock.Setup(b => b.LoadLibrarySeedAsync("forest")).ReturnsAsync(Parse("{}"));

        await ExecuteHandler("load forest");

        var output = _writer.ToString();
        Assert.Contains("Loading seed 'forest'...", output);
        Assert.Contains("Seed 'forest' loaded.", output);
        _myceliumMock.Verify(b => b.LoadLibrarySeedAsync("forest"), Times.Once);
    }

    [Fact]
    public async Task Save_NoArg_ShowsUsage()
    {
        await ExecuteHandler("save");

        Assert.Contains("Usage:", _writer.ToString());
    }

    [Fact]
    public async Task Save_DelegatesToMycelium_PrintsConfirmation()
    {
        _myceliumMock.Setup(b => b.SaveLibrarySeedAsync("village")).ReturnsAsync(Parse("{}"));

        await ExecuteHandler("save village");

        var output = _writer.ToString();
        Assert.Contains("Saving current model as seed 'village'...", output);
        Assert.Contains("Model saved as seed 'village'.", output);
        _myceliumMock.Verify(b => b.SaveLibrarySeedAsync("village"), Times.Once);
    }

    [Fact]
    public async Task Reload_DelegatesToMycelium_PrintsConfirmation()
    {
        _myceliumMock.Setup(b => b.ReloadSeedsAsync()).ReturnsAsync(Parse("{}"));

        await ExecuteHandler("reload");

        var output = _writer.ToString();
        Assert.Contains("Reloading seeds from disk...", output);
        Assert.Contains("Seeds reloaded.", output);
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
