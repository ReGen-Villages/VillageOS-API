using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using vos.PlatformClient;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class AThingsInputsAreListedComparedStatedAndResetOnTheTestSeedTests : IClassFixture<TheEngine>
{
    private const string Meadow = "Birchfield meadow";
    private const string Terrace = "Upper terrace";
    private const string Irrigation = "irrigationM3PerHectarePerYear";
    private const string IrrigationPerYear = "irrigationM3PerYear";
    private const string Reason = "The orchard was replanted with a thirstier crop";

    private readonly TheEngine _engine;

    public AThingsInputsAreListedComparedStatedAndResetOnTheTestSeedTests(TheEngine engine) => _engine = engine;

    private async Task<Guid> TheTestSeedAsAModelAsync() =>
        await _engine.CreateModelFromAsync(TestSeeds.Catchments, $"Catchments {Guid.NewGuid():N}"[..20]);

    // A change is reported only in a model that binds a kind to the ActionActivity role, and the test seed binds none.
    private async Task BindTheActionActivityRoleAsync(Guid model)
    {
        using var editor = await _engine.EditorOfAsync(model);
        var binds = (await editor.GetFromJsonAsync<JsonElement>("/api/things?name=binds")).GetProperty("Id").GetGuid();
        var action = Guid.NewGuid();
        foreach (var (identifier, name) in new[] { (OperatorActivityRoles.ActionActivity, "ActionActivity"), (action, "action") })
            (await editor.PostAsJsonAsync("/api/things", new { Id = identifier, Name = name, IsArchetype = false, Properties = new { } }))
                .EnsureSuccessStatusCode();
        (await editor.PostAsJsonAsync("/api/relationships", new { subjectId = OperatorActivityRoles.ActionActivity, predicateId = binds, targetId = action }))
            .EnsureSuccessStatusCode();
    }

    [FactAgainstTheEngine]
    public async Task Every_input_a_page_offers_under_a_held_state_is_listed_with_the_direction_the_page_gives()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer");
        var pond = await IdentifierOfAsync(server, "Meadow pond", seed);
        using var editor = await _engine.EditorOfAsync(seed);
        (await editor.PostAsJsonAsync($"/api/things/{pond}/properties/quantityM3/observations", new { Value = 100.0 })).EnsureSuccessStatusCode();
        await Settle.UntilAsync(
            async () => (await server.CallAsync("get_thing", new() { ["thing"] = Meadow, ["model"] = seed.ToString() }))
                .Structured.GetProperty("currentStates").EnumerateArray().Any(state => state.GetString() == "WaterShortOfTarget"),
            "the meadow is short of its target once its pond reports the water it holds");

        var page = await server.CallAsync("read_page", new() { ["page"] = "Catchments", ["scopes"] = new[] { "Birchfield" }, ["model"] = seed.ToString() });
        var listed = await server.CallAsync("list_inputs", new() { ["thing"] = Meadow, ["figure"] = "daysOfSupply", ["model"] = seed.ToString() });

        page.IsError.Should().BeFalse(page.Text);
        listed.IsError.Should().BeFalse(listed.Text);
        var offered = LeversOf(page.TextAsJson).ToList();
        offered.Should().NotBeEmpty("the page offers the inputs that would take the meadow out of the state it holds");
        var ways = listed.TextAsJson.GetProperty("inputs").EnumerateArray()
            .SelectMany(input => input.GetProperty("toLeave").EnumerateArray()
                .Where(leaving => leaving.GetProperty("state").GetString() == "WaterShortOfTarget")
                .Select(leaving => $"{(leaving.GetProperty("direction").GetString() == "raise" ? "more" : "less")} {AsThePageNames(input)}"));
        ways.Should().BeEquivalentTo(offered);
    }

    private static string AsThePageNames(JsonElement input)
    {
        if (input.TryGetProperty("name", out var declared) && declared.GetString() is { } name) return name;
        var term = input.GetProperty("term").GetString()!;
        return input.TryGetProperty("heldByEachMemberOfKind", out var memberKind) ? $"{term} · {memberKind.GetString()}" : term;
    }

    [FactAgainstTheEngine]
    public async Task Each_input_says_how_the_Thing_holds_it_whether_it_can_be_stated_and_its_declared_bounds()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer");

        var listed = await server.CallAsync("list_inputs", new() { ["thing"] = Meadow, ["model"] = seed.ToString() });

        listed.IsError.Should().BeFalse(listed.Text);
        var inputs = listed.TextAsJson.GetProperty("inputs").EnumerateArray().ToList();
        JsonElement Input(string term) => inputs.First(input => input.GetProperty("term").GetString() == term);

        Input("areaHectares").GetProperty("held").GetString().Should().Be("statedOverInherited");
        Input("runoffCoefficient").GetProperty("held").GetString().Should().Be("inheritedOnly");
        Input("runoffCoefficient").GetProperty("inheritedValue").GetDouble().Should().Be(0.8);
        Input("runoffCoefficient").GetProperty("canBeStated").GetBoolean().Should().BeTrue();
        var bounds = Input("runoffCoefficient").GetProperty("bounds");
        (bounds.GetProperty("lowest").GetDouble(), bounds.GetProperty("highest").GetDouble(), bounds.GetProperty("stepSize").GetDouble())
            .Should().Be((0.0, 1.0, 0.05));
        Input("rainfallMillimetresPerYear").GetProperty("canBeStated").GetBoolean().Should().BeFalse();
        Input("rainfallMillimetresPerYear").GetProperty("cannotBeStatedBecause").GetString().Should().Be("observationsOnly");
        Input("quantityM3").GetProperty("heldByEachMemberOfKind").GetString().Should().Be("Reservoir");
        Input("quantityM3").GetProperty("canBeStated").GetBoolean().Should().BeFalse();
    }

    [FactAgainstTheEngine]
    public async Task A_figure_that_is_unknown_names_its_absent_inputs_and_a_Thing_with_no_derived_figure_answers_none()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer");

        var meadow = await server.CallAsync("list_inputs", new() { ["thing"] = Meadow, ["model"] = seed.ToString() });
        var pond = await server.CallAsync("list_inputs", new() { ["thing"] = "Meadow pond", ["model"] = seed.ToString() });

        meadow.IsError.Should().BeFalse(meadow.Text);
        var harvest = meadow.TextAsJson.GetProperty("unknownFigures").EnumerateArray()
            .Single(figure => figure.GetProperty("figure").GetString() == "harvestM3PerYear");
        harvest.GetProperty("absent").EnumerateArray()
            .Select(absent => string.Join(" ", absent.EnumerateObject().Select(part => $"{part.Name}={part.Value.GetString()}")))
            .Should().Equal("term=rainfallMillimetresPerYear");
        pond.IsError.Should().BeFalse(pond.Text);
        pond.TextAsJson.GetProperty("none").GetString().Should().Contain("Meadow pond");
    }

    [FactAgainstTheEngine]
    public async Task A_comparison_without_a_page_answers_each_Things_figures_the_ranges_that_judge_them_and_the_states_it_holds()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer");

        var compared = await server.CallAsync("compare", new() { ["things"] = new[] { Meadow, Terrace }, ["model"] = seed.ToString() });

        compared.IsError.Should().BeFalse(compared.Text);
        var things = compared.TextAsJson.GetProperty("things").EnumerateArray().ToList();
        things.Select(one => one.GetProperty("thing").GetProperty("name").GetString()).Should().Equal(Meadow, Terrace);
        things.Should().OnlyContain(one => one.GetProperty("statesHeld").EnumerateArray().Any(state => state.GetString() == "WaterNotAssessed"));
        var daysOfSupply = things[0].GetProperty("figures").EnumerateArray().Single(figure => figure.GetProperty("figure").GetString() == "daysOfSupply");
        daysOfSupply.GetProperty("judgedBy").EnumerateArray().Select(judged => judged.GetProperty("state").GetString())
            .Should().Contain(["WaterResilient", "WaterShortOfTarget"]);
        things[0].GetProperty("figures").EnumerateArray().Single(figure => figure.GetProperty("figure").GetString() == IrrigationPerYear)
            .GetProperty("value").GetDouble().Should().Be(45000);
    }

    [FactAgainstTheEngine]
    public async Task A_comparison_with_a_page_answers_one_table_of_its_figures_and_names_a_chart_as_not_compared()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "viewer");

        var compared = await server.CallAsync("compare", new() { ["things"] = new[] { "Ålvik", "Birchfield" }, ["page"] = "Catchments", ["model"] = seed.ToString() });

        compared.IsError.Should().BeFalse(compared.Text);
        compared.TextAsJson.GetProperty("things").EnumerateArray().Select(thing => thing.GetProperty("name").GetString()).Should().Equal("Ålvik", "Birchfield");
        compared.TextAsJson.GetProperty("rows").EnumerateArray()
            .Should().NotBeEmpty().And.OnlyContain(row => row.GetProperty("values").GetArrayLength() == 2);
        compared.TextAsJson.GetProperty("rows").EnumerateArray().Select(row => row.GetProperty("kind").GetString()).Should().Contain("verdict");
        compared.TextAsJson.GetProperty("notCompared").EnumerateArray().Should().NotBeEmpty();
    }

    [FactAgainstTheEngine]
    public async Task A_preview_writes_nothing_and_a_set_moves_the_figure_that_reads_the_input_until_a_reset_returns_it()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await BindTheActionActivityRoleAsync(seed);
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");
        Dictionary<string, object?> Setting(bool preview, string? digest = null) => new()
        {
            ["thing"] = Meadow, ["input"] = Irrigation, ["value"] = 2000.0, ["reason"] = Reason, ["preview"] = preview, ["confirm_digest"] = digest,
            ["model"] = seed.ToString(),
        };
        Dictionary<string, object?> Resetting(bool preview, string? digest = null) => new()
        {
            ["thing"] = Meadow, ["input"] = Irrigation, ["reason"] = Reason, ["preview"] = preview, ["confirm_digest"] = digest, ["model"] = seed.ToString(),
        };

        var previewed = await server.CallAsync("set_input", Setting(preview: true));
        var previewedAgain = await server.CallAsync("set_input", Setting(preview: true));
        var written = await server.CallAsync("set_input", Setting(preview: false, previewed.TextAsJson.GetProperty("digest").GetString()));
        var nothingMore = await server.CallAsync("reset_input", Resetting(preview: true));
        var reset = await server.CallAsync("reset_input", Resetting(preview: false, nothingMore.TextAsJson.GetProperty("digest").GetString()));
        var resetAgain = await server.CallAsync("reset_input", Resetting(preview: false));

        previewed.IsError.Should().BeFalse(previewed.Text);
        previewedAgain.TextAsJson.GetProperty("modelSequenceNumber").GetInt64()
            .Should().Be(previewed.TextAsJson.GetProperty("modelSequenceNumber").GetInt64(), "a preview writes nothing");
        previewedAgain.TextAsJson.GetProperty("digest").GetString().Should().Be(previewed.TextAsJson.GetProperty("digest").GetString());

        written.IsError.Should().BeFalse(written.Text);
        written.TextAsJson.GetProperty("written").GetBoolean().Should().BeTrue();
        written.TextAsJson.GetProperty("sequenceNumber").GetInt64()
            .Should().BeGreaterThan(previewed.TextAsJson.GetProperty("modelSequenceNumber").GetInt64());
        written.TextAsJson.GetProperty("reported").GetBoolean().Should().BeTrue();
        FigureIn(written.TextAsJson.GetProperty("before"), IrrigationPerYear).Should().Be(45000);
        FigureIn(written.TextAsJson.GetProperty("after"), IrrigationPerYear).Should().Be(60000);

        reset.IsError.Should().BeFalse(reset.Text);
        reset.TextAsJson.GetProperty("composed").GetProperty("returnsTo").GetDouble().Should().Be(1500);
        FigureIn(reset.TextAsJson.GetProperty("after"), IrrigationPerYear).Should().Be(45000);
        resetAgain.TextAsJson.GetProperty("nothingToReset").GetString().Should().Contain(Meadow);
    }

    [FactAgainstTheEngine]
    public async Task A_shared_value_moves_every_Thing_that_takes_it_and_not_one_that_states_its_own()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");
        Dictionary<string, object?> On(string tool, string thing, double value, bool preview, string? digest = null) => new()
        {
            [tool == "set_input" ? "thing" : "kind"] = thing, ["input"] = Irrigation, ["value"] = value, ["reason"] = Reason, ["preview"] = preview,
            ["confirm_digest"] = digest, ["model"] = seed.ToString(),
        };
        async Task<ToolAnswer> WrittenAsync(string tool, string thing, double value)
        {
            var shown = await server.CallAsync(tool, On(tool, thing, value, preview: true));
            shown.IsError.Should().BeFalse(shown.Text);
            return await server.CallAsync(tool, On(tool, thing, value, preview: false, shown.TextAsJson.GetProperty("digest").GetString()));
        }
        (await WrittenAsync("set_input", Terrace, 500)).IsError.Should().BeFalse();

        var previewed = await server.CallAsync("set_shared_input", On("set_shared_input", "Catchment", 1000, preview: true));
        var written = await WrittenAsync("set_shared_input", "Catchment", 1000);
        var compared = await server.CallAsync("compare", new() { ["things"] = new[] { Meadow, Terrace }, ["model"] = seed.ToString() });

        previewed.IsError.Should().BeFalse(previewed.Text);
        var taking = previewed.TextAsJson.GetProperty("composed").GetProperty("thingsTakingTheValue");
        taking.GetProperty("count").GetInt32().Should().Be(3);
        taking.GetProperty("statingTheirOwn").GetInt32().Should().Be(1);
        written.IsError.Should().BeFalse(written.Text);
        var things = compared.TextAsJson.GetProperty("things").EnumerateArray().ToList();
        FigureIn(things[0], IrrigationPerYear).Should().Be(30000);
        FigureIn(things[1], IrrigationPerYear).Should().Be(6000);
    }

    [FactAgainstTheEngine]
    public async Task Each_refusal_to_state_an_input_is_worded_by_what_stands_in_the_way()
    {
        var seed = await TheTestSeedAsAModelAsync();
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");
        Task<ToolAnswer> SettingAsync(string thing, string input, object value) => server.CallAsync("set_input", new()
        {
            ["thing"] = thing, ["input"] = input, ["value"] = value, ["reason"] = Reason, ["model"] = seed.ToString(),
        });

        var observationsOnly = await SettingAsync("Meadow pond", "quantityM3", 120.0);
        var derived = await SettingAsync(Meadow, IrrigationPerYear, 1.0);
        var wrongType = await SettingAsync(Meadow, "runoffCoefficient", "most of it");
        var notCarried = await SettingAsync(Meadow, "depthMetres", 2.0);

        new[] { observationsOnly, derived, wrongType, notCarried }.Should().OnlyContain(refused => refused.IsError);
        observationsOnly.Text.Should().Contain("Observations only");
        derived.Text.Should().Contain("derived property");
        wrongType.Text.Should().Contain("number");
        notCarried.Text.Should().Contain("neither carries nor inherits");
    }

    private static async Task<string> IdentifierOfAsync(HyphaAgainstTheEngine server, string name, Guid model)
    {
        var thing = await server.CallAsync("get_thing", new() { ["thing"] = name, ["model"] = model.ToString() });
        thing.IsError.Should().BeFalse(thing.Text);
        return thing.Structured.GetProperty("id").GetString()!;
    }

    private static double FigureIn(JsonElement figuresOfAThing, string figure) =>
        figuresOfAThing.GetProperty("figures").EnumerateArray().Single(one => one.GetProperty("figure").GetString() == figure).GetProperty("value").GetDouble();

    private static IEnumerable<string> LeversOf(JsonElement read) =>
        read.GetProperty("readings").EnumerateArray()
            .SelectMany(reading => reading.GetProperty("sections").EnumerateArray())
            .SelectMany(section => section.GetProperty("widgets").EnumerateArray())
            .Where(widget => widget.GetProperty("type").GetString() == "verdict")
            .SelectMany(widget => widget.GetProperty("rows").EnumerateArray())
            .SelectMany(row => row.GetProperty("verdicts").EnumerateArray())
            .SelectMany(verdict => verdict.GetProperty("levers").EnumerateArray())
            .Select(lever => lever.GetString()!);
}
