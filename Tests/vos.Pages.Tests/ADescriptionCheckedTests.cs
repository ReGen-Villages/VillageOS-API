using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace vos.Pages.Tests;

public class ADescriptionCheckedTests
{
    private const string PageName = "Reservoir watch";
    private const string Operator = "operator";
    private static readonly CancellationToken s_none = CancellationToken.None;

    [Fact]
    public async Task A_kind_the_model_does_not_hold_and_a_property_its_kind_does_not_hold_are_refused_by_name()
    {
        using var reader = new PageReader();
        var description = Described(
            new { type = "table", title = "Every basin", visibleRows = 5, columns = new object[] { new { key = "name", label = "Basin" } }, rows = new { kind = "thingList", archetype = "Basin" } },
            new { type = "kpi", title = "Silt", value = new { kind = "aggregate", archetype = "Reservoir", reduction = "sum", property = "siltDepthMetres" } },
            new { type = "kpi", title = "Usable", value = new { kind = "aggregate", archetype = "Reservoir", reduction = "sum", property = HandBuiltModel.UsableCapacity } });

        var answer = await CheckedAsync(reader, description, new ReadsAnsweredFromMemory());

        Assert.Equal<(string, string?, string?)[]>(
            [("namesAnUnknownKind", "Basin", "Every basin"), ("namesAnUnknownProperty", "siltDepthMetres", "Silt")],
            Found(answer, "refusals"));
        Assert.False(answer.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task A_predicate_and_a_state_the_model_does_not_hold_are_refused_by_name_after_one_read_of_the_kinds_states()
    {
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory();
        var description = Described(
            new { type = "kpi", title = "Running dry", value = new { kind = "stateCount", state = "RunningDry", archetype = "Reservoir" } },
            new { type = "kpi", title = "Running low", value = new { kind = "stateCount", state = HandBuiltModel.RunningLow, archetype = "Reservoir" } },
            new { type = "kpi", title = "Draining", value = new { kind = "aggregate", archetype = "Reservoir", reduction = "count", scope = new { viaPredicate = "drainsInto" } } });

        var answer = await CheckedAsync(reader, description, reads);

        Assert.Equal<(string, string?, string?)[]>(
            [("namesAnUnknownState", "RunningDry", "Running dry"), ("namesAnUnknownPredicate", "drainsInto", "Draining")],
            Found(answer, "refusals"));
        Assert.Equal($"/api/things/{HandBuiltModel.ReservoirKindId}/ranges", Assert.Single(reads.Got));
    }

    [Fact]
    public async Task Only_the_pages_and_the_names_a_description_holds_are_asked_for_and_no_Thing_of_a_kind()
    {
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory();
        var description = Described(
            new { type = "table", title = "Every reservoir", visibleRows = 5, columns = new object[] { new { key = "name", label = "Reservoir" } }, rows = new { kind = "thingList", archetype = "Reservoir" } },
            new { type = "kpi", title = "Draining", value = new { kind = "aggregate", archetype = "Reservoir", reduction = "count", scope = new { viaPredicate = "drainsInto" } } });

        await CheckedAsync(reader, description, reads);

        var selector = JsonDocument.Parse(Assert.Single(reads.Selectors)).RootElement;
        var names = selector.GetProperty("names").EnumerateArray().Select(name => name.GetString()).ToArray();
        Assert.Contains("Reservoir", names);
        Assert.Contains("drainsInto", names);
        Assert.Equal([HandBuiltModel.PageRoleId], selector.GetProperty("boundTypes").EnumerateArray().Select(role => role.GetString()));
        Assert.False(selector.TryGetProperty("types", out _));
        Assert.False(selector.TryGetProperty("typeIds", out _));
        Assert.False(selector.TryGetProperty("traverse", out _));
    }

    [Fact]
    public async Task A_text_that_cannot_be_read_as_a_page_description_is_refused_in_words_before_anything_is_read()
    {
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory();

        var notJson = await Assert.ThrowsAsync<PageNotReadException>(() => reader.CheckDescriptionAsync(PageName, "{ this is not a page description", reads, s_none));
        var unknownWidget = await Assert.ThrowsAsync<PageNotReadException>(() => reader.CheckDescriptionAsync(
            PageName, Described(new { type = "gauge", title = "Level" }), reads, s_none));
        var unknownBinding = await Assert.ThrowsAsync<PageNotReadException>(() => reader.CheckDescriptionAsync(
            PageName, Described(new { type = "kpi", title = "Level", value = new { kind = "thingsList", archetype = "Reservoir" } }), reads, s_none));

        var tableWithoutColumns = await Assert.ThrowsAsync<PageNotReadException>(() => reader.CheckDescriptionAsync(
            PageName, Described(new { type = "table", title = "Every reservoir", visibleRows = 5, rows = new { kind = "thingList", archetype = "Reservoir" } }), reads, s_none));

        Assert.StartsWith("The description cannot be read as a page", notJson.Message, StringComparison.Ordinal);
        Assert.Contains("\"gauge\"", unknownWidget.Message, StringComparison.Ordinal);
        Assert.Contains("\"thingsList\"", unknownBinding.Message, StringComparison.Ordinal);
        Assert.StartsWith("The description cannot be read as a page", tableWithoutColumns.Message, StringComparison.Ordinal);
        Assert.Empty(reads.Selectors);
    }

    [Fact]
    public async Task A_description_is_not_checked_where_the_states_of_a_kind_it_names_cannot_be_read()
    {
        using var reader = new PageReader();
        var description = Described(new { type = "kpi", title = "Bound", value = new { kind = "stateCount", state = "Bound", archetype = "Role" } });

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.CheckDescriptionAsync(PageName, description, new ReadsAnsweredFromMemory(), s_none));

        Assert.Equal("The states of the kind \"Role\" could not be read, so the description was not checked.", refused.Message);
    }

    [Fact]
    public async Task A_warning_does_not_refuse_the_description_and_is_answered()
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, Described(new { type = "kpi", title = "Not bound yet" }), new ReadsAnsweredFromMemory());

        Assert.Empty(Found(answer, "refusals"));
        Assert.Equal<(string, string?, string?)[]>([("widgetBoundToNothing", (string?)null, "Not bound yet")], Found(answer, "warnings"));
        Assert.True(answer.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task The_description_answered_for_a_new_page_carries_the_designers_mark_and_everything_it_was_sent()
    {
        using var reader = new PageReader();
        var sent = Described(new { type = "kpi", title = "Reservoirs", value = new { kind = "aggregate", archetype = "Reservoir", reduction = "count" } });

        var answer = await CheckedAsync(reader, sent, new ReadsAnsweredFromMemory());

        var composed = JsonNode.Parse(answer.GetProperty("description").GetString()!)!.AsObject();
        Assert.True((bool)composed["designed"]!);
        composed.Remove("designed");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(sent), composed));
    }

    [Fact]
    public async Task A_ranking_by_a_text_is_refused_where_a_Thing_held_shows_the_text()
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, s_rankedByOperator, new ReadsAnsweredFromMemory(WithAnOperator(shownByAThing: true)));

        Assert.Equal<(string, string?, string?)[]>([("comparedPropertyIsText", Operator, "By operator")], Found(answer, "refusals"));
    }

    // The check asks for no Thing of a kind, so on the platform this is the answer whatever the reservoirs hold.
    [Fact]
    public async Task A_ranking_by_a_text_is_not_refused_where_only_the_kinds_declaration_is_held()
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, s_rankedByOperator, new ReadsAnsweredFromMemory(WithAnOperator(shownByAThing: false)));

        Assert.Empty(Found(answer, "refusals"));
    }

    private static readonly string s_rankedByOperator = JsonSerializer.Serialize(new
    {
        title = PageName,
        icon = "droplet",
        compare = new { label = "Reservoir", archetype = "Reservoir" },
        sections = new object[]
        {
            new
            {
                title = "Watch",
                widgets = new object[]
                {
                    new { type = "leaderboard", title = "By operator", entities = new { kind = "compareEntities", properties = new[] { Operator } }, metrics = Array.Empty<object>() },
                },
            },
        },
    });

    private static SelectedThings WithAnOperator(bool shownByAThing)
    {
        var selected = HandBuiltModel.Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        JsonNode PropertiesOf(string id) => things.Single(thing => (string?)thing!["Id"] == id)!["Properties"]!;
        PropertiesOf(HandBuiltModel.ReservoirKindId)[Operator] = new JsonObject { ["typeInfo"] = "vos.String" };
        if (shownByAThing)
            foreach (var reservoir in new[] { HandBuiltModel.AsenReservoirId, HandBuiltModel.OstraReservoirId, HandBuiltModel.SpringReservoirId })
                PropertiesOf(reservoir)[Operator] = new JsonObject { ["typeInfo"] = "vos.String", ["value"] = "Northern water board" };
        return new SelectedThings(things.ToJsonString(), selected.RelationshipsJson);
    }

    private static string Described(params object[] widgets) => JsonSerializer.Serialize(new
    {
        title = PageName,
        icon = "droplet",
        sections = new object[] { new { title = "Watch", widgets } },
    });

    private static async Task<JsonElement> CheckedAsync(PageReader reader, string description, ReadsAnsweredFromMemory reads) =>
        JsonDocument.Parse(await reader.CheckDescriptionAsync(PageName, description, reads, s_none)).RootElement;

    private static (string Code, string? Named, string? Widget)[] Found(JsonElement answer, string severity) =>
        [.. answer.GetProperty(severity).EnumerateArray().Select(finding => (
            finding.GetProperty("code").GetString()!,
            finding.TryGetProperty("named", out var named) ? named.GetString() : null,
            finding.TryGetProperty("widget", out var widget) ? widget.GetString() : null))];
}
