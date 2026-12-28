using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class OneToolAnswersForEachModelItIsAskedTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public OneToolAnswersForEachModelItIsAskedTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task A_tool_answers_from_the_model_it_is_given_by_identifier_or_name_and_from_its_own_while_the_key_reaches_one()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var inTheFirst = $"Upper spring {run}";
        var inTheSecond = $"Lower spring {run}";
        var secondName = $"Second catchment {run}";
        await _engine.DeclareAsync(inTheFirst);
        var first = await _engine.TheModelAsync();

        await using (var whileOne = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer"))
            (await FindAsync(whileOne, inTheFirst)).Should().Be(inTheFirst, "a key that reaches one model answers from it when given none");

        var seed = ASeedHolding(inTheSecond);
        var second = await _engine.CreateModelFromAsync(seed, secondName);
        File.Delete(seed);
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer");

        var refused = await server.CallAsync("get_thing", new Dictionary<string, object?> { ["thing"] = inTheFirst });
        refused.IsError.Should().BeTrue();
        refused.Text.Should().StartWith("This key reaches more than one model; name one with `model`:")
            .And.Contain($"{first.Name} ({first.Id})").And.Contain($"{secondName} ({second})");

        (await FindAsync(server, inTheFirst, first.Name)).Should().Be(inTheFirst);
        (await FindAsync(server, inTheFirst, first.Id.ToString())).Should().Be(inTheFirst);
        (await FindAsync(server, inTheSecond, secondName)).Should().Be(inTheSecond);
        (await FindAsync(server, inTheSecond, second.ToString())).Should().Be(inTheSecond);

        var missing = await server.CallAsync("get_thing", new Dictionary<string, object?> { ["thing"] = inTheFirst, ["model"] = second.ToString() });
        missing.IsError.Should().BeTrue("the second model holds no such Thing");
        missing.Text.Should().Contain($"No thing found with name '{inTheFirst}'.");
    }

    private static async Task<string> FindAsync(HyphaAgainstTheEngine server, string name, string? model = null)
    {
        var arguments = new Dictionary<string, object?> { ["thing"] = name };
        if (model is not null) arguments["model"] = model;

        var answer = await server.CallAsync("get_thing", arguments);
        answer.IsError.Should().BeFalse(answer.Text);
        return answer.Structured.GetProperty("name").GetString()!;
    }

    private static string ASeedHolding(string thingName)
    {
        var file = Path.Combine(Path.GetTempPath(), $"second-model-{Guid.NewGuid():N}.seed.json");
        File.WriteAllText(file, JsonSerializer.Serialize(new
        {
            Id = Guid.NewGuid(),
            Name = "a template",
            Things = new[] { thingName, "is", "binds" }.Select(name => new { Id = Guid.NewGuid(), Name = name, Properties = new { } }),
            Relationships = Array.Empty<object>(),
        }));
        return file;
    }
}
