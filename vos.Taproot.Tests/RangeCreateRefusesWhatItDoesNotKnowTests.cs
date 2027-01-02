using System.Text.Json;
using Moq;
using Xunit;

namespace vos.Taproot.Tests;

public class RangeCreateRefusesWhatItDoesNotKnowTests
{
    private readonly Guid _reservoir = Guid.NewGuid();
    private readonly StringWriter _writer = new();
    private readonly Mock<MyceliumClient> _mycelium = new("http://localhost:5000");

    public RangeCreateRefusesWhatItDoesNotKnowTests()
    {
        _mycelium.Setup(client => client.CreateRangeAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(JsonDocument.Parse("{}").RootElement);
    }

    private Task<bool> CreateAsync(string options) => CommandHandler.RunAsync(
        new RangeCommandHandler($"create {_reservoir} nominal \"temp >= 20\" {options}", _writer, _mycelium.Object).ExecuteAsync, _writer);

    private void NothingIsSent() => _mycelium.Verify(
        client => client.CreateRangeAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);

    [Theory]
    [InlineData("--property temp", "--property")]
    [InlineData("--bounds-min 20", "--bounds-min")]
    [InlineData("--bounds-max 80", "--bounds-max")]
    [InlineData("--BOUNDS-MAX 80", "--BOUNDS-MAX")]
    [InlineData("--preview --bounds-max 80", "--bounds-max")]
    public async Task A_limit_beside_the_condition_is_refused_and_the_refusal_says_how_to_write_it_in_the_condition(
        string options, string named)
    {
        var succeeded = await CreateAsync(options);

        Assert.False(succeeded);
        Assert.Contains(named, _writer.ToString());
        Assert.Contains("temp >= 20 AND temp <= 80", _writer.ToString());
        NothingIsSent();
    }

    [Theory]
    [InlineData("--colour red", "--colour")]
    [InlineData("--previw", "--previw")]
    [InlineData("--preview extra", "extra")]
    [InlineData("AND", "AND")]
    public async Task A_word_after_the_condition_that_the_command_does_not_know_is_refused_by_name(string options, string named)
    {
        var succeeded = await CreateAsync(options);

        Assert.False(succeeded);
        Assert.Contains($"'{named}'", _writer.ToString());
        NothingIsSent();
    }

    [Theory]
    [InlineData("range create")]
    [InlineData("range")]
    public async Task The_help_no_longer_offers_limits_beside_the_condition(string typed)
    {
        var argument = typed["range".Length..].Trim();

        await CommandHandler.RunAsync(new RangeCommandHandler(argument, _writer, _mycelium.Object).ExecuteAsync, _writer);

        Assert.Contains("--preview", _writer.ToString());
        Assert.DoesNotContain("--property", _writer.ToString());
        Assert.DoesNotContain("--bounds", _writer.ToString());
    }
}
