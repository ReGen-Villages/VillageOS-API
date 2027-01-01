using System.Text.Json;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class ThingsAndRelationshipsAreChangedOnTheTestSeedTests : IClassFixture<TheEngine>
{
    private const string NorthSlope = "Ålvik north slope";

    private readonly TheEngine _engine;

    public ThingsAndRelationshipsAreChangedOnTheTestSeedTests(TheEngine engine) => _engine = engine;

    private static async Task<JsonElement> WrittenAsync(
        HyphaAgainstTheEngine server, string tool, string? model, Dictionary<string, object?> arguments)
    {
        arguments["reason"] = "the survey was redone";
        arguments["model"] = model;
        var shown = await server.CallAsync(tool, arguments);
        shown.IsError.Should().BeFalse(shown.Text);
        arguments["preview"] = false;
        arguments["confirm_digest"] = shown.TextAsJson.GetProperty("digest").GetString();

        var answer = await server.CallAsync(tool, arguments);

        answer.IsError.Should().BeFalse(answer.Text);
        answer.TextAsJson.GetProperty("written").GetBoolean().Should().BeTrue(answer.Text);
        return answer.TextAsJson;
    }

    [FactAgainstTheEngine]
    public async Task A_Thing_is_added_renamed_related_and_removed_and_its_relationships_values_are_set_and_removed()
    {
        var model = (await _engine.CreateModelFromAsync(TestSeeds.Catchments, $"Catchments {Guid.NewGuid():N}"[..20])).ToString();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");
        Task<JsonElement> ChangedAsync(string tool, Dictionary<string, object?> arguments) => WrittenAsync(server, tool, model, arguments);
        async Task<JsonElement> ReadAsync(string holder, string which, string path)
        {
            var read = await server.CallAsync("read_property", new() { [holder] = which, ["path"] = path, ["model"] = model });
            read.IsError.Should().BeFalse(read.Text);
            return read.Structured.GetProperty("value").Clone();
        }

        var added = await ChangedAsync("create_thing", new()
        {
            ["name"] = "Mill spring", ["kind"] = "Spring", ["values"] = new Dictionary<string, object> { ["flowM3PerDay"] = 12 },
            ["relationships"] = new object[] { new { predicate = "feeds", thing = NorthSlope } },
        });
        var spring = added.GetProperty("thing").GetProperty("id").GetString()!;
        (await ReadAsync("thing", spring, "flowM3PerDay")).GetDouble().Should().Be(12);

        await ChangedAsync("rename_thing", new() { ["thing"] = spring, ["name"] = "Weir spring" });
        await ChangedAsync("add_property", new() { ["thing"] = "Weir spring", ["property"] = "keeper", ["value"] = "the parish" });
        (await ReadAsync("thing", spring, "keeper")).GetString().Should().Be("the parish");

        var related = (await ChangedAsync("relate", new() { ["subject"] = spring, ["predicate"] = "feeds", ["target"] = "North pond" }))
            .GetProperty("relationship").GetString()!;
        await ChangedAsync("set_relationship_value", new() { ["relationship"] = related, ["property"] = "share", ["value"] = 0.5 });
        (await ReadAsync("relationship", related, "share")).GetDouble().Should().Be(0.5);
        await ChangedAsync("delete_relationship_value", new() { ["relationship"] = related, ["property"] = "share" });
        var unrelated = await ChangedAsync("delete_relationship", new() { ["relationship"] = related });
        unrelated.GetProperty("change").GetProperty("valuesThatGo").EnumerateObject().Select(value => value.Name)
            .Should().NotContain("share", "it was removed before the relationship was");

        var removed = await ChangedAsync("delete_thing", new() { ["thing"] = spring });
        removed.GetProperty("change").GetProperty("relationshipsThatGo").EnumerateArray()
            .Select(each => (each.GetProperty("predicate").GetString(), each.GetProperty("things")[0].GetString()))
            .Should().BeEquivalentTo([("is", "Spring"), ("feeds", NorthSlope)]);
        (await server.CallAsync("get_thing", new() { ["thing"] = spring, ["model"] = model })).IsError.Should().BeTrue();
    }

    [FactAgainstTheEngine]
    public async Task A_relationship_along_a_predicate_that_calls_a_service_is_shown_with_the_service()
    {
        var engine = new TheEngine { SeedFile = TestSeeds.Catchments };
        await engine.InitializeAsync();
        try
        {
            var drainsInto = await engine.DeclareAsync("drainsInto");
            await engine.RelateAsync(drainsInto, await engine.TheOnlyThingNamedAsync("notifies"), await engine.TheOnlyThingNamedAsync("echo"));
            await using var server = await HyphaAgainstTheEngine.StartAsync(engine, "editor");

            var shown = await server.CallAsync("relate", new()
            {
                ["subject"] = NorthSlope, ["predicate"] = "drainsInto", ["target"] = "North pond", ["reason"] = "the survey was redone",
            });

            shown.IsError.Should().BeFalse(shown.Text);
            var calls = shown.TextAsJson.GetProperty("change").GetProperty("calls");
            (calls.GetProperty("connection").GetString(), calls.GetProperty("service").GetString()).Should().Be(("echo", "Echo service"));
        }
        finally
        {
            await engine.DisposeAsync();
        }
    }
}
