using System.Text.Json;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class AGroupIsRemovedAndHistoryIsStatedOnTheTestSeedTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public AGroupIsRemovedAndHistoryIsStatedOnTheTestSeedTests(TheEngine engine) => _engine = engine;

    private async Task<string> AModelAsync() =>
        (await _engine.CreateModelFromAsync(TestSeeds.Catchments, $"Catchments {Guid.NewGuid():N}"[..20])).ToString();

    private static Dictionary<string, object?> Agreed(Dictionary<string, object?> arguments, JsonElement shown) =>
        new(arguments) { ["preview"] = false, ["confirm_digest"] = shown.GetProperty("digest").GetString() };

    [FactAgainstTheEngine]
    public async Task A_group_shown_stays_until_it_is_agreed_to_and_then_goes_whole()
    {
        var model = await AModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");
        foreach (var (name, fed) in new (string, string[])[] { ("Mill spring", []), ("Lower mill spring", ["Mill spring"]) })
        {
            var adding = new Dictionary<string, object?>
            {
                ["name"] = name, ["kind"] = "Spring", ["reason"] = "the survey was redone", ["model"] = model,
                ["relationships"] = fed.Select(thing => new { predicate = "feeds", thing }).ToArray(),
            };
            var added = await server.CallAsync("create_thing", Agreed(adding, (await server.CallAsync("create_thing", adding)).TextAsJson));
            added.IsError.Should().BeFalse(added.Text);
        }
        var removing = new Dictionary<string, object?>
        {
            ["thing"] = "Lower mill spring", ["predicates"] = new[] { "feeds" }, ["reason"] = "the survey was redone", ["model"] = model,
        };
        Task<bool> IsGoneAsync(string thing) => IsGoneFromAsync(server, model, thing);

        var shown = await server.CallAsync("delete_group", removing);

        shown.IsError.Should().BeFalse(shown.Text);
        var change = shown.TextAsJson.GetProperty("change");
        change.GetProperty("things").EnumerateArray().Select(each => each.GetString()).Should().Equal("Lower mill spring", "Mill spring");
        change.GetProperty("kinds").EnumerateArray().Select(each => (each.GetProperty("kind").GetString(), each.GetProperty("count").GetInt32()))
            .Should().Equal(("Spring", 2));
        (await IsGoneAsync("Mill spring")).Should().BeFalse("only a preview was asked for");

        var removed = await server.CallAsync("delete_group", Agreed(removing, shown.TextAsJson));

        removed.IsError.Should().BeFalse(removed.Text);
        (await IsGoneAsync("Lower mill spring")).Should().BeTrue();
        (await IsGoneAsync("Mill spring")).Should().BeTrue();
    }

    private static async Task<bool> IsGoneFromAsync(HyphaAgainstTheEngine server, string model, string thing) =>
        (await server.CallAsync("get_thing", new() { ["thing"] = thing, ["model"] = model })).IsError;

    [FactAgainstTheEngine]
    public async Task How_much_history_a_property_keeps_is_stated_and_read_back()
    {
        var model = await AModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");
        var stating = new Dictionary<string, object?>
        {
            ["property"] = "flowM3PerDay", ["thing"] = "Spring", ["mode"] = "SampledByTime", ["number"] = 60,
            ["reason"] = "the survey was redone", ["model"] = model,
        };

        var shown = await server.CallAsync("set_history_kept", stating);
        shown.IsError.Should().BeFalse(shown.Text);
        var written = await server.CallAsync("set_history_kept", Agreed(stating, shown.TextAsJson));

        written.IsError.Should().BeFalse(written.Text);
        var read = (await server.CallAsync("read_property", new() { ["thing"] = "Spring", ["path"] = "flowM3PerDay", ["model"] = model })).Structured;
        read.GetProperty("historyKept").GetProperty("mode").GetString().Should().Be("SampledByTime");
        read.GetProperty("historyKept").GetProperty("number").GetInt32().Should().Be(60);
        var described = (await server.CallAsync("describe_model", new() { ["model"] = model })).Structured;
        described.GetProperty("historyKeptByDefault").GetProperty("mode").GetString().Should().Be("FullHistory");
    }
}
