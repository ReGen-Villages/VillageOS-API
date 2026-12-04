using System.Text.Json;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class ARowIsPressedOnTheTestSeedTests : IClassFixture<TheEngine>
{
    private const string Page = "Catchments";
    private const string Springs = "Springs waiting for a decision";
    private const string ColdSpring = "Cold spring";

    private readonly TheEngine _engine;

    public ARowIsPressedOnTheTestSeedTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task A_press_relates_and_stamps_the_row_which_leaves_the_waiting_rows_and_a_second_press_is_refused_with_what_was_decided()
    {
        var seed = (await _engine.CreateModelFromAsync(TestSeeds.Catchments, $"Catchments {Guid.NewGuid():N}"[..20])).ToString();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");
        var offered = await server.CallAsync("list_actions", new() { ["page"] = Page, ["widget"] = Springs, ["row"] = ColdSpring, ["model"] = seed });
        offered.IsError.Should().BeFalse(offered.Text);
        var capped = Answered(offered).GetProperty("actionLists")[0].GetProperty("choices").EnumerateArray()
            .Single(choice => choice.TryGetProperty("standsFor", out var thing) && thing.GetProperty("name").GetString() == "capped")
            .GetProperty("key").GetString();
        Dictionary<string, object?> Capping(string? digest) => new()
        {
            ["page"] = Page, ["widget"] = Springs, ["row"] = ColdSpring, ["choice"] = capped, ["model"] = seed,
            ["reason"] = "The spring runs dry each August", ["preview"] = digest is null, ["confirm_digest"] = digest,
        };
        var previewed = await server.CallAsync("press", Capping(digest: null));
        previewed.IsError.Should().BeFalse(previewed.Text);
        var digest = Answered(previewed).GetProperty("digest").GetString();

        var pressed = await server.CallAsync("press", Capping(digest));
        var waiting = await server.CallAsync("list_actions", new() { ["page"] = Page, ["model"] = seed });
        var again = await server.CallAsync("press", Capping(digest));

        pressed.IsError.Should().BeFalse(pressed.Text);
        Answered(pressed).GetProperty("sent").GetBoolean().Should().BeTrue();
        Answered(pressed).GetProperty("sequenceNumber").GetInt64().Should().BePositive();
        waiting.IsError.Should().BeFalse(waiting.Text);
        Answered(waiting).GetProperty("actionLists")[0].GetProperty("rows").EnumerateArray().Select(row => row.GetProperty("name").GetString())
            .Should().NotContain(ColdSpring).And.NotBeEmpty();
        again.IsError.Should().BeTrue();
        again.Text.Should().Contain(ColdSpring).And.Contain("already decided").And.Contain("capped");
    }

    private static JsonElement Answered(ToolAnswer answer) => JsonDocument.Parse(answer.Text).RootElement;
}
