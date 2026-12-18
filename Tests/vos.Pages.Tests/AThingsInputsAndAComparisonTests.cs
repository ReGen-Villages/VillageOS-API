using System.Text.Json;
using Xunit;

namespace vos.Pages.Tests;

public class AThingsInputsAndAComparisonTests
{
    private const string English = "en";
    private static readonly CancellationToken s_none = CancellationToken.None;

    [Fact]
    public async Task An_input_answers_the_bounds_the_nearest_kind_declares_for_it_and_none_where_none_is_declared()
    {
        var inputs = await InputsByTermAsync(HandBuiltModel.UsableCapacity);

        var bounds = inputs["lossFraction"].GetProperty("bounds");
        Assert.Equal((0.0, 0.5, 0.01), (bounds.GetProperty("lowest").GetDouble(), bounds.GetProperty("highest").GetDouble(), bounds.GetProperty("stepSize").GetDouble()));
        Assert.False(inputs[HandBuiltModel.Capacity].TryGetProperty("bounds", out _));
    }

    [Fact]
    public async Task An_input_declared_for_Observations_only_cannot_be_stated_and_says_why()
    {
        var inputs = await InputsByTermAsync(HandBuiltModel.Headroom);

        var level = inputs[HandBuiltModel.Level];
        Assert.False(level.GetProperty("canBeStated").GetBoolean());
        Assert.Equal("observationsOnly", level.GetProperty("cannotBeStatedBecause").GetString());
    }

    [Fact]
    public async Task An_input_the_Thing_neither_carries_nor_inherits_cannot_be_stated_and_says_why()
    {
        var inputs = await InputsByTermAsync(HandBuiltModel.Headroom);

        var depth = inputs[HandBuiltModel.Depth];
        Assert.False(depth.GetProperty("canBeStated").GetBoolean());
        Assert.Equal("notCarried", depth.GetProperty("cannotBeStatedBecause").GetString());
    }

    [Fact]
    public async Task An_input_a_Thing_holds_or_inherits_and_a_person_may_write_can_be_stated()
    {
        var inputs = await InputsByTermAsync(HandBuiltModel.UsableCapacity);

        Assert.All(
            [inputs[HandBuiltModel.Capacity], inputs["lossFraction"]],
            input =>
            {
                Assert.True(input.GetProperty("canBeStated").GetBoolean());
                Assert.False(input.TryGetProperty("cannotBeStatedBecause", out _));
            });
    }

    [Fact]
    public async Task A_figure_that_is_unknown_names_the_inputs_that_are_absent()
    {
        using var reader = new PageReader();

        var read = Parsed(await reader.ListInputsAsync(HandBuiltModel.AsenReservoirId, figure: null, English, WithDeclaredInputs(), s_none));

        var unknown = read.GetProperty("unknownFigures").EnumerateArray().Single(figure => figure.GetProperty("figure").GetString() == HandBuiltModel.Headroom);
        Assert.Equal([$"term={HandBuiltModel.Depth}", $"term={HandBuiltModel.Level}"], Described(unknown.GetProperty("absent")).Order());
    }

    [Fact]
    public async Task A_total_that_is_unknown_names_the_value_each_member_holds_with_the_members_kind()
    {
        using var reader = new PageReader();

        var read = Parsed(await reader.ListInputsAsync(HandBuiltModel.AsenReservoirId, HandBuiltModel.Inflow, English, WithDeclaredInputs(), s_none));

        var unknown = read.GetProperty("unknownFigures").EnumerateArray().Single();
        Assert.Equal(["term=flowLitresPerDay heldByEachMemberOfKind=Spring"], Described(unknown.GetProperty("absent")));
    }

    [Fact]
    public async Task An_input_the_definition_declares_no_direction_for_is_left_out_with_the_reason()
    {
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory(HandBuiltModel.SelectedWithAnInputOfNoDeclaredDirection());

        var read = Parsed(await reader.ListInputsAsync(HandBuiltModel.AsenReservoirId, HandBuiltModel.SpareDepth, English, reads, s_none));

        var leftOut = Assert.Single(read.GetProperty("leftOut").EnumerateArray());
        Assert.Equal(
            (HandBuiltModel.SpareDepth, HandBuiltModel.Level, "noDirection"),
            (leftOut.GetProperty("figure").GetString(), leftOut.GetProperty("term").GetString(), leftOut.GetProperty("reason").GetString()));
        Assert.Equal([HandBuiltModel.Depth], read.GetProperty("inputs").EnumerateArray().Select(input => input.GetProperty("term").GetString()));
    }

    [Fact]
    public async Task The_figures_a_Thing_derives_are_named_and_a_Thing_that_derives_none_names_none()
    {
        using var reader = new PageReader();

        var reservoir = Parsed(await reader.ListInputsAsync(HandBuiltModel.AsenReservoirId, figure: null, English, WithDeclaredInputs(), s_none));
        var page = Parsed(await reader.ListInputsAsync(HandBuiltModel.ReservoirLevelsPageId, figure: null, English, WithDeclaredInputs(), s_none));

        Assert.Equal(
            [HandBuiltModel.UsableCapacity, HandBuiltModel.Inflow, HandBuiltModel.Headroom],
            reservoir.GetProperty("derivedFigures").EnumerateArray().Select(figure => figure.GetString()));
        Assert.Equal(0, page.GetProperty("derivedFigures").GetArrayLength());
    }

    [Fact]
    public async Task A_Things_figures_are_answered_with_the_states_it_holds()
    {
        using var reader = new PageReader();

        var read = Parsed(await reader.FiguresOfAsync(HandBuiltModel.AsenReservoirId, English, WithDeclaredInputs(), s_none));

        Assert.Equal("Åsen reservoir", read.GetProperty("thing").GetProperty("name").GetString());
        Assert.Equal(
            [HandBuiltModel.UsableCapacity, HandBuiltModel.Inflow, HandBuiltModel.Headroom],
            read.GetProperty("figures").EnumerateArray().Select(figure => figure.GetProperty("figure").GetString()));
        Assert.All(read.GetProperty("figures").EnumerateArray(), figure => Assert.Equal(JsonValueKind.Array, figure.GetProperty("judgedBy").ValueKind));
        Assert.Equal([HandBuiltModel.RunningLow], read.GetProperty("statesHeld").EnumerateArray().Select(state => state.GetString()));
    }

    [Fact]
    public async Task A_page_compared_for_several_Things_is_fetched_once_and_answers_each_figure_as_one_row()
    {
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory();
        var once = new ReadsAnsweredFromMemory();
        await reader.ReadPageAsync(HandBuiltModel.ReservoirLevelsPageId, [HandBuiltModel.AsenReservoirId], English, once, s_none);

        var compared = Parsed(await reader.ComparePageAsync(
            HandBuiltModel.ReservoirLevelsPageId, [HandBuiltModel.AsenReservoirId, HandBuiltModel.OstraReservoirId], English, reads, s_none));

        Assert.Equal(once.Selectors.Count, reads.Selectors.Count);
        Assert.Equal(["Åsen reservoir", "Östra reservoir"], compared.GetProperty("things").EnumerateArray().Select(thing => thing.GetProperty("name").GetString()));
        var capacity = compared.GetProperty("rows").EnumerateArray().Single(row => row.GetProperty("widget").GetString() == "Capacity");
        Assert.Equal("figure", capacity.GetProperty("kind").GetString());
        Assert.Equal([100.0, 300.0], capacity.GetProperty("values").EnumerateArray().Select(value => value.GetProperty("value").GetDouble()));
        Assert.Equal(["100", "300"], capacity.GetProperty("values").EnumerateArray().Select(value => value.GetProperty("worded").GetString()));
    }

    [Fact]
    public async Task A_chart_and_a_table_on_a_compared_page_are_named_as_not_compared()
    {
        using var reader = new PageReader();

        var compared = Parsed(await reader.ComparePageAsync(
            HandBuiltModel.ReservoirLevelsPageId, [HandBuiltModel.AsenReservoirId, HandBuiltModel.OstraReservoirId], English, new ReadsAnsweredFromMemory(), s_none));

        var notCompared = compared.GetProperty("notCompared").EnumerateArray().ToDictionary(
            widget => widget.GetProperty("widget").GetString()!, widget => widget.GetProperty("type").GetString());
        Assert.Equal("table", notCompared["Reservoirs"]);
        Assert.Equal("lineSeries", notCompared["Inflow asked the wrong way round"]);
        Assert.DoesNotContain(compared.GetProperty("rows").EnumerateArray(), row => row.GetProperty("widget").GetString() == "Reservoirs");
    }

    private static async Task<Dictionary<string, JsonElement>> InputsByTermAsync(string figure)
    {
        using var reader = new PageReader();
        var read = Parsed(await reader.ListInputsAsync(HandBuiltModel.AsenReservoirId, figure, English, WithDeclaredInputs(), s_none));
        return read.GetProperty("inputs").EnumerateArray().ToDictionary(input => input.GetProperty("term").GetString()!);
    }

    private static ReadsAnsweredFromMemory WithDeclaredInputs() => new(HandBuiltModel.SelectedWithDeclaredInputs());

    private static JsonElement Parsed(string json) => JsonDocument.Parse(json).RootElement;

    private static IEnumerable<string> Described(JsonElement absent) =>
        absent.EnumerateArray().Select(entry => string.Join(" ", entry.EnumerateObject().Select(part => $"{part.Name}={part.Value.GetString()}")));
}
