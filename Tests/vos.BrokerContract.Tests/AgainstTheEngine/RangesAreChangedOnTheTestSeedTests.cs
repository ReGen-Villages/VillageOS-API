using System.Text.Json;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class RangesAreChangedOnTheTestSeedTests : IClassFixture<TheEngine>
{
    private const string NorthSlope = "Ålvik north slope";

    private readonly TheEngine _engine;

    public RangesAreChangedOnTheTestSeedTests(TheEngine engine) => _engine = engine;

    private async Task<string> AModelAsync() =>
        (await _engine.CreateModelFromAsync(TestSeeds.Catchments, $"Catchments {Guid.NewGuid():N}"[..20])).ToString();

    private static async Task<JsonElement> WrittenAsync(HyphaAgainstTheEngine server, string tool, Dictionary<string, object?> arguments)
    {
        var shown = await server.CallAsync(tool, arguments);
        shown.IsError.Should().BeFalse(shown.Text);

        var answer = await server.CallAsync(tool, new(arguments)
        {
            ["preview"] = false, ["confirm_digest"] = shown.TextAsJson.GetProperty("digest").GetString(),
        });

        answer.IsError.Should().BeFalse(answer.Text);
        answer.TextAsJson.GetProperty("written").GetBoolean().Should().BeTrue(answer.Text);
        return answer.TextAsJson.GetProperty("change").Clone();
    }

    [FactAgainstTheEngine]
    public async Task A_range_is_added_to_a_kind_then_replaced_under_the_same_name_and_removed()
    {
        var model = await AModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");
        Dictionary<string, object?> OnSprings(string? condition = null)
        {
            var asked = new Dictionary<string, object?> { ["range"] = "Strong", ["thing"] = "Spring", ["reason"] = "the survey was redone", ["model"] = model };
            if (condition is not null) asked["condition"] = condition;
            return asked;
        }

        var added = await WrittenAsync(server, "set_range", OnSprings("flowM3PerDay >= 0"));

        added.GetProperty("held").GetString().Should().Be("notHeld");
        added.GetProperty("wouldEnter").GetArrayLength().Should().BePositive();
        var replaced = await WrittenAsync(server, "set_range", OnSprings("flowM3PerDay < 0"));
        replaced.GetProperty("from").GetString().Should().Be("flowM3PerDay >= 0");
        replaced.GetProperty("wouldLeave").GetArrayLength().Should().Be(added.GetProperty("wouldEnter").GetArrayLength());
        (await WrittenAsync(server, "delete_range", OnSprings())).GetProperty("from").GetString().Should().Be("flowM3PerDay < 0");
        (await server.CallAsync("delete_range", OnSprings())).IsError.Should().BeTrue();
    }

    [FactAgainstTheEngine]
    public async Task A_state_a_connection_watches_is_shown_with_its_service_and_its_declaring_Thing_is_named()
    {
        var model = await AModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");
        Dictionary<string, object?> On(string thing) => new()
        {
            ["range"] = "CatchmentAwaitingSurvey", ["thing"] = thing, ["condition"] = "surveyedAt IS KNOWN", ["reason"] = "the survey was redone", ["model"] = model,
        };

        var onOne = await server.CallAsync("set_range", On(NorthSlope));
        var onTheKind = await server.CallAsync("set_range", On("Catchment"));

        onOne.IsError.Should().BeFalse(onOne.Text);
        var change = onOne.TextAsJson.GetProperty("change");
        change.GetProperty("inheritedFrom").GetString().Should().Be("Catchment");
        var mayStart = change.GetProperty("mayStart").EnumerateArray().Should().ContainSingle().Subject;
        mayStart.GetProperty("connection").GetString().Should().Be("surveysCatchment");
        mayStart.GetProperty("service").GetString().Should().NotBeNullOrEmpty();
        onTheKind.IsError.Should().BeTrue();
        onTheKind.Text.Should().Contain("is declared by a Thing of its own").And.Contain("CatchmentAwaitingSurvey");
    }
}
