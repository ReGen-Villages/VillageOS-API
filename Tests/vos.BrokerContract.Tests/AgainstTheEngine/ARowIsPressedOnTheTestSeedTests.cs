using System.Net.Http.Json;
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

    [FactAgainstTheEngine]
    public async Task A_forms_check_leaves_the_models_sequence_number_as_it_was_and_answers_the_refusal_of_a_service_that_is_not_running()
    {
        var seed = await _engine.CreateModelFromAsync(TestSeeds.Catchments, $"Catchments {Guid.NewGuid():N}"[..20]);
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");
        using var editor = await _engine.EditorOfAsync(seed);
        var before = await SequenceNumberAsync(editor);

        var answer = await server.CallAsync("check_form", new()
        {
            ["page"] = Page, ["widget"] = "Report a spring", ["model"] = seed.ToString(),
            ["answers"] = new Dictionary<string, object> { ["name"] = "Moss spring", ["flowM3PerDay"] = 4.5, ["catchment"] = "Upper terrace" },
        });

        answer.IsError.Should().BeFalse(answer.Text);
        Answered(answer).GetProperty("check").GetString().Should().Be("Check the report");
        Answered(answer).GetProperty("refused").GetString().Should().NotBeNullOrWhiteSpace();
        (await SequenceNumberAsync(editor)).Should().Be(before);
    }

    private static async Task<long> SequenceNumberAsync(HttpClient editor)
    {
        var read = await editor.PostAsJsonAsync("/api/snapshots", new { names = new[] { ColdSpring } });
        read.EnsureSuccessStatusCode();
        return (await read.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("watermark").GetInt64();
    }

    private static JsonElement Answered(ToolAnswer answer) => JsonDocument.Parse(answer.Text).RootElement;
}
