using System.Text.Json;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class ThePromptsListedMatchTheModelsPagesTests(TheEngine engine) : IClassFixture<TheEngine>
{
    // The platform's own templates are not in this repository, so a seed composed from them is named here to be checked too.
    private const string AnotherSeedFile = "VOS_PROMPTS_SEED_FILE";

    private const string ConnectionRole = "d5a3c29f-67c1-55a5-b0e4-9241378bd08d";

    [FactAgainstTheEngine]
    public async Task An_editor_of_two_models_made_from_one_seed_is_listed_each_models_pages_with_something_to_press_and_the_general_prompts()
    {
        var seeds = new[] { TestSeeds.Catchments, Environment.GetEnvironmentVariable(AnotherSeedFile) };
        foreach (var seed in seeds.Where(file => !string.IsNullOrEmpty(file)))
        {
            var models = new[]
            {
                await engine.CreateModelFromAsync(seed!, $"Prompts {Guid.NewGuid():N}"[..20]),
                await engine.CreateModelFromAsync(seed!, $"Prompts {Guid.NewGuid():N}"[..20]),
            };
            await using var server = await HyphaAgainstTheEngine.StartAsync(engine, "editor");

            var prompts = (await server.PromptsAsync()).ToList();

            using var declared = JsonDocument.Parse(await File.ReadAllTextAsync(seed!));
            var expected = PagesWithSomethingToPress(declared.RootElement).ToList();
            expected.Should().NotBeEmpty("a seed with nothing to press proves nothing here: {0}", seed);
            foreach (var model in models)
                prompts.Select(prompt => prompt.Name).Where(name => name.EndsWith($"_{model}")).Should()
                    .BeEquivalentTo(expected.Select(page => $"page_{page}_{model}"));
            prompts.Select(prompt => prompt.Name).Should().Contain(["tune_figures", "compare_things"]);
            if (Binds(declared.RootElement, ConnectionRole))
                prompts.Select(prompt => prompt.Name).Should().Contain("follow_service_calls");
        }
    }

    private static IEnumerable<string> PagesWithSomethingToPress(JsonElement seed) =>
        from thing in seed.GetProperty("Things").EnumerateArray()
        where thing.TryGetProperty("Properties", out var properties) && properties.ValueKind == JsonValueKind.Object
              && properties.TryGetProperty("specification", out var held) && WidgetTypesIn(held).Any(type => type is "action" or "form")
        select thing.GetProperty("Id").GetString()!;

    private static IEnumerable<string?> WidgetTypesIn(JsonElement held)
    {
        if (held.GetProperty("value").GetString() is not { Length: > 0 } written) return [];
        using var description = JsonDocument.Parse(written);
        return description.RootElement.GetProperty("sections").EnumerateArray()
            .SelectMany(section => section.GetProperty("widgets").EnumerateArray())
            .Select(widget => widget.GetProperty("type").GetString())
            .ToList();
    }

    private static bool Binds(JsonElement seed, string role)
    {
        var binds = seed.GetProperty("Things").EnumerateArray()
            .Where(thing => thing.TryGetProperty("Name", out var name) && name.GetString() == "binds")
            .Select(thing => thing.GetProperty("Id").GetString())
            .ToHashSet();
        return seed.GetProperty("Relationships").EnumerateArray().Any(relationship =>
            relationship.GetProperty("Subject").GetString() == role && binds.Contains(relationship.GetProperty("Predicate").GetString()));
    }
}
