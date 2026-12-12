using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class AThingsRelationshipsAreListedAndWalkedOnTheTestSeedTests : IClassFixture<TheEngine>
{
    private const string NorthSlope = "Ålvik north slope";

    private readonly TheEngine _engine;

    public AThingsRelationshipsAreListedAndWalkedOnTheTestSeedTests(TheEngine engine) => _engine = engine;

    private async Task<string> TheTestSeedAsAModelAsync() =>
        (await _engine.CreateModelFromAsync(TestSeeds.Catchments, $"Catchments {Guid.NewGuid():N}"[..20])).ToString();

    private static IEnumerable<(string? Predicate, string Direction, string? Thing)> Listed(ToolAnswer answer) =>
        answer.Structured.GetProperty("relationships").EnumerateArray().Select(each => (
            each.GetProperty("predicate").GetString(), each.GetProperty("direction").GetString()!,
            each.GetProperty("thingName").GetString()));

    private static IEnumerable<string?> Names(ToolAnswer answer) =>
        answer.Structured.GetProperty("things").EnumerateArray().Select(thing => thing.GetProperty("name").GetString());

    private static Dictionary<string, object?> Step(string predicate, string? direction = null, string? kind = null) =>
        new() { ["predicate"] = predicate, ["direction"] = direction, ["kind"] = kind };

    [FactAgainstTheEngine]
    public async Task A_Things_relationships_are_listed_each_way_with_the_names_of_their_far_ends()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer");

        var listed = await server.CallAsync("list_relationships", new() { ["thing"] = NorthSlope, ["model"] = seed });

        listed.IsError.Should().BeFalse(listed.Text);
        Listed(listed).Should().Contain(
        [
            ("is", "outgoing", "Catchment"), ("has", "incoming", "Ålvik"),
            ("has", "outgoing", "North pond"), ("has", "outgoing", "North cistern"),
            ("feeds", "incoming", "Cold spring"), ("feeds", "incoming", "Fern spring"),
        ]);
        Listed(listed).Should().OnlyContain(each => each.Predicate != null && each.Thing != null);
    }

    [FactAgainstTheEngine]
    public async Task A_predicate_and_a_direction_answer_only_the_relationships_that_way()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer");

        var incoming = await server.CallAsync("list_relationships", new()
        {
            ["thing"] = NorthSlope, ["predicate"] = "has", ["direction"] = "incoming", ["model"] = seed,
        });
        var outgoing = await server.CallAsync("list_relationships", new()
        {
            ["thing"] = NorthSlope, ["predicate"] = "has", ["direction"] = "outgoing", ["model"] = seed,
        });

        incoming.IsError.Should().BeFalse(incoming.Text);
        Listed(incoming).Should().Equal(("has", "incoming", "Ålvik"));
        Listed(outgoing).Should().BeEquivalentTo([("has", "outgoing", "North pond"), ("has", "outgoing", "North cistern")]);
    }

    [FactAgainstTheEngine]
    public async Task A_predicate_no_Thing_is_named_as_is_refused_and_not_answered_as_nothing()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer");

        var refused = await server.CallAsync("list_relationships", new()
        {
            ["thing"] = NorthSlope, ["predicate"] = "drains", ["model"] = seed,
        });

        refused.IsError.Should().BeTrue();
        refused.Text.Should().EndWith("No Thing is named 'drains'.");
    }

    [FactAgainstTheEngine]
    public async Task A_walk_keeps_the_kind_each_step_names_and_answers_the_Things_the_last_step_reaches()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer");

        var walked = await server.CallAsync("walk", new()
        {
            ["thing"] = "Ålvik",
            ["steps"] = new[] { Step("has", kind: "Catchment"), Step("has", "outgoing", "Reservoir") },
            ["model"] = seed,
        });
        var toTheSprings = await server.CallAsync("walk", new()
        {
            ["thing"] = "Ålvik",
            ["steps"] = new[] { Step("has", kind: "Catchment"), Step("feeds", "incoming", "Spring") },
            ["model"] = seed,
        });

        walked.IsError.Should().BeFalse(walked.Text);
        walked.Structured.GetProperty("steps").EnumerateArray().Select(step => step.GetProperty("reached").GetInt32())
            .Should().Equal(2, 3);
        Names(walked).Should().BeEquivalentTo(["North pond", "North cistern", "South pond"]);
        Names(toTheSprings).Should().BeEquivalentTo(["Cold spring", "Fern spring"]);
    }

    [FactAgainstTheEngine]
    public async Task The_most_steps_is_what_the_model_asked_states_and_ninety_nine_in_a_model_that_states_none()
    {
        var seed = await TheTestSeedAsAModelAsync();
        var first = (await _engine.TheModelAsync()).Id.ToString();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer");
        Dictionary<string, object?> AWalkOf(int steps, string model) => new()
        {
            ["thing"] = "Ålvik", ["steps"] = Enumerable.Repeat(Step("has"), steps).ToArray(), ["model"] = model,
        };

        var threeOnTheSeed = await server.CallAsync("walk", AWalkOf(3, seed));
        var fourOnTheSeed = await server.CallAsync("walk", AWalkOf(4, seed));
        var fourOnTheFirst = await server.CallAsync("walk", AWalkOf(4, first));
        var oneHundredOnTheFirst = await server.CallAsync("walk", AWalkOf(100, first));

        threeOnTheSeed.IsError.Should().BeFalse(threeOnTheSeed.Text);
        fourOnTheSeed.IsError.Should().BeTrue();
        fourOnTheSeed.Text.Should().EndWith("This walk takes 4 steps, and the model lets a walk take at most 3.");
        fourOnTheFirst.Text.Should().NotContain("at most");
        oneHundredOnTheFirst.IsError.Should().BeTrue();
        oneHundredOnTheFirst.Text.Should().EndWith("This walk takes 100 steps, and the model lets a walk take at most 99.");
    }
}
